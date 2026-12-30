using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Docks
{
    [DataContract] class Spent { [DataMember] public string Name, Path; [DataMember] public double Seconds; }
    [DataContract] class DaySpent { [DataMember] public string Day; [DataMember] public List<Spent> Apps = new List<Spent>(); }

    /// <summary>
    /// Le temps passé dans chaque application : celle qui est devant, tant que quelqu'un est là.
    /// Les sept derniers jours, puis un total par mois pendant un an, dans un fichier chiffré pour cette session de Windows ; rien ne sort du PC.
    /// </summary>
    static class ScreenTime
    {
        public const int Days = 7; static readonly string File_ = Path.Combine(Log.Dir, "temps.bin");
        /// <summary>Sans clavier ni souris pendant ce temps, on est parti, sauf devant une vidéo ou un jeu. Les essais le raccourcissent.</summary>
        static readonly int Away = int.TryParse(Environment.GetEnvironmentVariable("DOCKS_ABSENT"), out var n) ? n : 300;
        static List<DaySpent> all; static bool dirty; static Task writing = Task.CompletedTask;
        static readonly Stopwatch since = Stopwatch.StartNew(), saved = Stopwatch.StartNew();
        static readonly Dictionary<string, Spent> names = new Dictionary<string, Spent>(StringComparer.OrdinalIgnoreCase);
        static IntPtr front; static uint owner; static string key;

        static string Id(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        /// <summary>Un jour (« 2026-12-26 ») ou un mois entier (« 2026-12 ») : les jours récents du mois, et le total de ceux d'avant.</summary>
        static IEnumerable<Spent> Of(string span) { Load(); return all.Where(d => d.Day.StartsWith(span, StringComparison.Ordinal)).SelectMany(d => d.Apps); }
        public static bool Any { get { Load(); return all.Any(d => d.Apps.Count > 0); } }
        public const int Year = 12;
        /// <summary>Les douze mois, d'il y a onze mois à celui-ci.</summary>
        public static DateTime[] Months { get { var m = DateTime.Today.AddDays(1 - DateTime.Today.Day); return Enumerable.Range(1 - Year, Year).Select(i => m.AddMonths(i)).ToArray(); } }
        static string Month(DateTime d) => Id(d).Substring(0, 7);
        /// <summary>Ces jours, ou ces mois, tels qu'ils sont rangés.</summary>
        public static string[] Spans(IEnumerable<DateTime> dates, bool months) => dates.Select(d => months ? Month(d) : Id(d)).ToArray();
        /// <summary>Les sept jours, d'il y a six jours à aujourd'hui.</summary>
        public static DateTime[] Week => Enumerable.Range(1 - Days, Days).Select(i => DateTime.Today.AddDays(i)).ToArray();
        public static double Total(DateTime day, string app = null) => Total(Id(day), app);
        public static double Total(string span, string app = null) => Of(span).Where(a => app == null || a.Name == app).Sum(a => a.Seconds);
        public static List<Spent> Apps(params DateTime[] days) => Apps(Spans(days, false));
        /// <summary>Les applications de ces jours, de la plus utilisée à la moins utilisée.</summary>
        public static List<Spent> Apps(string[] spans) => spans.SelectMany(Of).GroupBy(a => a.Name).Select(g => new Spent { Name = g.Key, Path = g.Last().Path, Seconds = g.Sum(a => a.Seconds) }).OrderByDescending(a => a.Seconds).ToList();
        public static string Say(double seconds) { int m = (int)(seconds / 60); return m >= 60 ? $"{m / 60} h {m % 60:00}" : m > 0 || seconds < 1 ? m + " min" : "< 1 min"; }
        public static void Clear() { Load(); all.Clear(); dirty = true; Save(); }

        /// <summary>Appelé chaque seconde, aussi pendant un jeu.</summary>
        public static void Tick()
        {
            double dt = since.Elapsed.TotalSeconds; since.Restart(); if (dirty && saved.Elapsed.TotalSeconds >= 60) Save();
            if (!Settings.Current.Times || dt > 5) return; // au-delà, le PC dormait
            var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) return; Native.GetWindowThreadProcessId(h, out var pid);
            if (h != front || pid != owner || key == null) { front = h; owner = pid; key = Who(h, pid); }
            if (key == null || Gone(h) || !names.TryGetValue(key, out var who) || who == null) return;
            Load(); var id = Id(DateTime.Today); var day = all.FirstOrDefault(d => d.Day == id); if (day == null) { all.Add(day = new DaySpent { Day = id }); Trim(); }
            var a = day.Apps.FirstOrDefault(x => x.Name == who.Name); if (a == null) day.Apps.Add(a = new Spent { Name = who.Name }); a.Path = who.Path; a.Seconds += dt; dirty = true;
        }
        static readonly HashSet<string> shell = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LockApp", "LogonUI", "ShellExperienceHost", "ShellHost", "StartMenuExperienceHost", "SearchHost", "SearchApp", "TextInputHost", "ScreenClippingHost", "consent" };
        /// <summary>L'application de cette fenêtre ; null pour le bureau, les menus de Windows et le dock.</summary>
        static string Who(IntPtr h, uint pid)
        {
            if (pid == Process.GetCurrentProcess().Id) return null; var w = Running.Identify(h, pid); var file = w.Exe == null ? null : Path.GetFileNameWithoutExtension(w.Exe);
            if (file == null || shell.Contains(file) || file.Equals("explorer", StringComparison.OrdinalIgnoreCase) && Native.Class(h) != "CabinetWClass" || w.Aumid == null && file.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return null;
            var k = w.Aumid + "|" + w.Exe; if (!names.ContainsKey(k)) { names[k] = null; Name(k, w, file); } return k;
        }
        /// <summary>Le nom et l'icône, comme dans le dock. Deux versions d'une même application portent le même nom : leur temps s'ajoute.</summary>
        static async void Name(string k, AppWindow w, string file)
        {
            names[k] = await Task.Run(() => Called(w, file));
        }
        static Spent Called(AppWindow w, string file)
        {
            var store = w.Aumid == null ? null : Docks.Apps.AppsFolder + w.Aumid; var name = store == null ? null : Icons.DisplayName(store);
            return new Spent { Name = name ?? Docks.Apps.Describe(w.Exe) ?? file, Path = name != null ? store : w.Exe };
        }
        /// <summary>Le nom et l'icône de l'application de cette fenêtre ; null si ce n'en est pas une.</summary>
        public static Spent Look(IntPtr h, uint pid)
        {
            var k = Who(h, pid); if (k == null) return null; if (names.TryGetValue(k, out var had) && had != null) return had;
            var w = Running.Identify(h, pid); return Called(w, Path.GetFileNameWithoutExtension(w.Exe));
        }

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
        [DllImport("user32")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        /// <summary>Depuis combien de millisecondes personne n'a touché ni la souris ni le clavier.</summary>
        public static uint Idle { get { var i = new LASTINPUTINFO { Size = 8 }; return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Time) : uint.MaxValue; } }
        [DllImport("powrprof")] static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, out uint state, uint size);
        /// <summary>Personne au clavier ni à la souris depuis un moment. Un film ou une manette n'y touchent pas : le plein écran compte, et ce qui garde l'écran allumé, sauf si c'est le dock.</summary>
        static bool Gone(IntPtr h)
        {
            if (Idle < Away * 1000) return false;
            return !Running.Fullscreen(h) && (Awake.Active || CallNtPowerInformation(16, IntPtr.Zero, 0, out var state, 4) != 0 || (state & 2) == 0);
        }

        /// <summary>Un jour de plus d'une semaine rejoint le total de son mois ; un mois de plus d'un an s'en va.</summary>
        static void Trim()
        {
            var old = Id(DateTime.Today.AddDays(1 - Days)); var first = Month(Months[0]); all.RemoveAll(d => string.CompareOrdinal(d.Day, first) < 0);
            foreach (var d in all.Where(d => d.Day.Length == 10 && string.CompareOrdinal(d.Day, old) < 0).ToList())
            {
                all.Remove(d); var id = d.Day.Substring(0, 7); var m = all.FirstOrDefault(x => x.Day == id); if (m == null) all.Add(m = new DaySpent { Day = id });
                foreach (var a in d.Apps) { var had = m.Apps.FirstOrDefault(x => x.Name == a.Name); if (had == null) m.Apps.Add(a); else { had.Seconds += a.Seconds; had.Path = a.Path; } } dirty = true;
            }
        }
        static void Load()
        {
            if (all != null) return; all = new List<DaySpent>(); if (!File.Exists(File_)) return;
            try { using (var m = new MemoryStream(ProtectedData.Unprotect(File.ReadAllBytes(File_), null, DataProtectionScope.CurrentUser))) all = (List<DaySpent>)new DataContractJsonSerializer(typeof(List<DaySpent>)).ReadObject(m) ?? all; Trim(); }
            catch (Exception e) { Log.Write("Temps d'écran illisible", e); }
        }
        static void Save()
        {
            dirty = false; saved.Restart(); var m = new MemoryStream(); new DataContractJsonSerializer(typeof(List<DaySpent>)).WriteObject(m, all); var data = m.ToArray();
            writing = writing.ContinueWith(_ =>
            {
                try { Directory.CreateDirectory(Log.Dir); var tmp = File_ + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)); if (File.Exists(File_)) File.Replace(tmp, File_, null); else File.Move(tmp, File_); }
                catch (Exception e) { Log.Write("Temps d'écran non enregistré", e); }
            });
        }
        public static void Finish() { if (dirty) Save(); try { writing.Wait(2000); } catch (AggregateException) { } }

        // ------------------------------------------------------------------ Dessins

        static Border Gray(Border b, bool lit) { b.SetResourceReference(Border.BackgroundProperty, lit ? "Accent" : "Fg2"); b.Opacity = lit ? 1 : .55; return b; }
        /// <summary>Une barre par jour, ou par mois pour l'année.</summary>
        /// <param name="chosen">Le jour en bleu ; -1 : tous.</param>
        /// <param name="pick">Avec un clic par jour, les heures et les lignes ; null pour un widget, tout simple.</param>
        /// <param name="tall">La hauteur d'où part chaque barre, puis celle où elle arrive ; NaN : elle y est déjà.</param>
        public static UIElement Chart(string app, int chosen, double high, Action<int> pick = null, double[] tall = null, bool year = false)
        {
            var days = year ? Months : Week; int Days = days.Length; var v = Spans(days, year).Select(d => Total(d, app)).ToArray(); double top = v.Max(), step = new[] { 5, 10, 15, 30, 60, 120, 180, 240, 360, 480, 720, 1200, 1800, 3000, 6000, 12000, 24000 }.Select(x => x * 60.0).First(x => 2 * x >= Math.Min(top, year ? 2678400 : 86400)); top = pick == null ? Math.Max(top, 60) : 2 * step;
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(high + (pick == null ? 0 : 10)) /* la place du chiffre d'en haut */ }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); foreach (var _ in days) g.ColumnDefinitions.Add(new ColumnDefinition());
            if (pick != null)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
                for (int i = 0; i < 3; i++)
                {
                    var l = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, (high - 1) * i / 2) }; l.SetResourceReference(Border.BackgroundProperty, "Sep"); l.Opacity = i == 0 ? 1 : .55; Grid.SetColumnSpan(l, Days); g.Children.Add(l);
                    var t = Ui.Text(i == 0 ? "0" : step * i % 3600 == 0 ? step * i / 3600 + " h" : Say(step * i), 11, false, "Fg2"); t.VerticalAlignment = VerticalAlignment.Bottom; t.Margin = new Thickness(8, 0, 0, Math.Max(0, (high - 1) * i / 2 - 7)); Grid.SetColumn(t, Days); g.Children.Add(t);
                }
            }
            for (int i = 0; i < Days; i++)
            {
                int me = i; bool lit = chosen < 0 || chosen == i; var bar = Gray(new Border { CornerRadius = new CornerRadius(pick == null ? 2.5 : 4, pick == null ? 2.5 : 4, 0, 0), VerticalAlignment = VerticalAlignment.Bottom, Height = v[i] < 1 ? 0 : Math.Max(2, v[i] / top * (high - 1)), Margin = new Thickness(pick == null ? 2 : 0, 0, pick == null ? 2 : 0, 0) }, lit);
                var name = Ui.Text(year ? days[i].ToString("MMM", Day.French).Replace(".", "") : days[i].ToString(pick == null ? "ddd" : "ddd d", Day.French).Substring(0, pick == null ? 1 : days[i].ToString("ddd d", Day.French).Length).Replace(".", ""), pick == null ? 10 : 11, pick != null && chosen == i, pick != null && chosen == i ? "Fg" : "Fg2"); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, pick == null ? 3 : 6, 0, 0); Grid.SetRow(name, 1);
                Grid.SetColumn(name, i); g.Children.Add(name); if (pick == null) { Grid.SetColumn(bar, i); g.Children.Add(bar); continue; }
                if (year) { bar.MaxWidth = 36; bar.Margin = new Thickness(5, 0, 5, 0); } else bar.Width = 36; if (tall != null) { if (Anim.On && !double.IsNaN(tall[i]) && Math.Abs(tall[i] - bar.Height) > 1) bar.BeginAnimation(FrameworkElement.HeightProperty, new System.Windows.Media.Animation.DoubleAnimation(tall[i], bar.Height, TimeSpan.FromMilliseconds(320)) { EasingFunction = Anim.Out }); tall[i] = bar.Height; } var inside = new Grid { Background = Brushes.Transparent, Height = high - 1 }; inside.Children.Add(bar); name.IsHitTestVisible = false;
                var say = Day.Cap(days[i].ToString(year ? "MMMM yyyy" : "dddd d MMMM", Day.French)) + " : " + Say(v[i]); var b = new Button { Content = inside, Style = (Style)Application.Current.Resources["Bare"], Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 1), MinHeight = 0, Height = high - 1, VerticalAlignment = VerticalAlignment.Bottom, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, ToolTip = say };
                AutomationProperties.SetName(b, say); AutomationProperties.SetAutomationId(b, (year ? "time-month-" : "time-day-") + i); AutomationProperties.SetItemStatus(b, chosen == i ? "activé" : "désactivé"); b.Click += (s, e) => pick(me); Grid.SetColumn(b, i); g.Children.Add(b);
            }
            return g;
        }
        /// <summary>Les icônes déjà montrées : la liste se refait sans clignoter.</summary>
        static readonly Dictionary<string, ImageSource> faces = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        public static Image Face(Spent a, double side)
        {
            var i = new Image { Width = side, Height = side, StretchDirection = StretchDirection.DownOnly }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Load_(); return i;
            async void Load_() { if (a.Path == null) return; if (faces.TryGetValue(a.Path, out var had)) i.Source = had; i.Source = faces[a.Path] = await Task.Run(() => Icons.Get(a.Path)); }
        }
        /// <summary>Une application : son icône, son nom sur une barre, et son temps.</summary>
        /// <param name="most">Le temps de la première : sa barre remplit la ligne.</param>
        public static Button Line(Spent a, double most, bool on, Action click)
        {
            var g = new Grid(); foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            double part = Math.Max(.01, Math.Min(1, a.Seconds / Math.Max(1, most))); var track = new Grid { Margin = new Thickness(0, 5, 0, 0) }; track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) }); track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) }); track.Children.Add(Gray(new Border { Height = 4, CornerRadius = new CornerRadius(2) }, on));
            var icon = Face(a, 28); icon.Margin = new Thickness(0, 0, 12, 0); var mid = Ui.Stack(Ui.Text(a.Name, 13), track); mid.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(mid, 1); var t = Ui.Text(Say(a.Seconds), 13, false, "Fg2"); t.Margin = new Thickness(12, 0, 0, 0); Grid.SetColumn(t, 2);
            g.Children.Add(icon); g.Children.Add(mid); g.Children.Add(t); var b = new Button { Content = g, Style = (Style)Application.Current.Resources["Row"], MinHeight = 48, Padding = new Thickness(10, 5, 10, 5) };
            AutomationProperties.SetName(b, a.Name + ", " + Say(a.Seconds)); AutomationProperties.SetAutomationId(b, "time-app"); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); b.Click += (s, e) => click(); return b;
        }
    }

    static partial class Faces
    {
        /// <summary>Le total du jour et la semaine en barres ; en grand, les applis du jour à côté.</summary>
        static (UIElement, Action) Spent_(bool big) => Live(() => (DateTime.Today, string.Join(" ", ScreenTime.Apps(DateTime.Today).Take(3).Select(a => a.Name + (int)(a.Seconds / 60))), (int)(ScreenTime.Total(DateTime.Today) / 60)), () =>
        {
            var d = new DockPanel(); d.Children.Add(Side(Cap("Temps d'écran", "Indigo"), Dock.Top)); d.Children.Add(Side(Num(ScreenTime.Say(ScreenTime.Total(DateTime.Today)), 25).With(t => t.Margin = new Thickness(2, 2, 0, 0)), Dock.Top)); d.Children.Add(((FrameworkElement)ScreenTime.Chart(null, ScreenTime.Days - 1, 46)).With(c => c.VerticalAlignment = VerticalAlignment.Bottom));
            if (!big) return d; var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.Children.Add(d);
            var s = new UniformGrid { Columns = 1, Rows = 3 }; Grid.SetColumn(s, 2); g.Children.Add(s);
            foreach (var a in ScreenTime.Apps(DateTime.Today).Take(3)) { var l = new DockPanel { VerticalAlignment = VerticalAlignment.Center }; l.Children.Add(ScreenTime.Face(a, 28).With(i => i.Margin = new Thickness(0, 0, 10, 0))); l.Children.Add(Ui.Stack(Ui.Text(a.Name, 12, true), Ui.Text(ScreenTime.Say(a.Seconds), 12, false, "Fg2"))); s.Children.Add(l); }
            return g;
        });
    }
}
