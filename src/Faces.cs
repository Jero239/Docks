using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Docks
{
    [DataContract] class Job { [DataMember] public string Text; [DataMember] public bool Done; }

    /// <summary>Un anneau rempli de 0 à 1, depuis le haut.</summary>
    class Dial : FrameworkElement
    {
        static readonly DependencyProperty Part = DependencyProperty.Register("Part", typeof(double), typeof(Dial), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        double goal; string color = "Accent"; public double Thick = 9; public Dial() => SetResourceReference(Theme.Ink, "Track");
        public void Set(double v, string c)
        {
            v = Math.Max(0, Math.Min(1, v)); if (Math.Abs(v - goal) < .0005 && c == color) return; bool far = Math.Abs(v - goal) > .015; goal = v; if (c != color) { color = c; InvalidateVisual(); }
            // Un petit pas (le minuteur, chaque seconde) se dessine d'un coup : inutile d'animer pour si peu.
            if (far && Anim.On) BeginAnimation(Part, new DoubleAnimation(v, TimeSpan.FromMilliseconds(700)) { EasingFunction = Anim.Out }); else { BeginAnimation(Part, null); SetValue(Part, v); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            double value = (double)GetValue(Part), r = (Math.Min(ActualWidth, ActualHeight) - Thick) / 2; if (r <= 0) return; var o = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(null, new Pen((Brush)FindResource("Track"), Thick), o, r, r); if (value <= 0) return; double a = Math.Min(.9999, value) * 2 * Math.PI;
            var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(new Point(o.X, o.Y - r), false, false); x.ArcTo(new Point(o.X + r * Math.Sin(a), o.Y - r * Math.Cos(a)), new Size(r, r), 0, value > .5, SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, new Pen((Brush)FindResource(color), Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
    }

    /// <summary>Une horloge à aiguilles.</summary>
    class HandClock : FrameworkElement
    {
        public Func<DateTime> Now = () => DateTime.Now; public bool Full = true; public HandClock() => SetResourceReference(Theme.Ink, "Fg");
        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2; if (r <= 0) return; var n = Now(); var o = new Point(ActualWidth / 2, ActualHeight / 2); Brush ink = (Brush)FindResource("Fg"), soft = (Brush)FindResource("Fg2");
            dc.DrawEllipse((Brush)FindResource("Fill"), null, o, r, r);
            Point At(double turn, double d) { double a = turn * 2 * Math.PI; return new Point(o.X + d * Math.Sin(a), o.Y - d * Math.Cos(a)); }
            Pen P(Brush b, double w) => new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            for (int i = 0; i < (Full ? 60 : 12); i++) { bool hour = !Full || i % 5 == 0; if (Full && hour) continue; dc.DrawLine(P(hour ? ink : soft, r * .018), At(i / (Full ? 60.0 : 12), r * .93), At(i / (Full ? 60.0 : 12), r * .88)); }
            if (Full) for (int h = 1; h <= 12; h++) { var t = new FormattedText(h.ToString(), Day.French, FlowDirection.LeftToRight, Words.Face, r * .21, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip); var p = At(h / 12.0, r * .8); dc.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2)); }
            dc.DrawLine(P(ink, r * .09), o, At((n.Hour % 12 + n.Minute / 60.0) / 12, r * .46)); dc.DrawLine(P(ink, r * .065), o, At((n.Minute + n.Second / 60.0) / 60, r * .72));
            if (Full) { var red = (Brush)FindResource("Orange"); dc.DrawLine(P(red, r * .025), At(n.Second / 60.0 + .5, r * .15), At(n.Second / 60.0, r * .82)); dc.DrawEllipse(red, null, o, r * .055, r * .055); } else dc.DrawEllipse(ink, null, o, r * .07, r * .07);
        }
    }

    /// <summary>Le minuteur et le chronomètre continuent même sans leur widget.</summary>
    static class Chrono
    {
        static Settings S => Settings.Current; static DateTime? end; static TimeSpan? rest;
        public static TimeSpan Length => TimeSpan.FromMinutes(S.TimerMinutes > 0 ? S.TimerMinutes : 10);
        public static bool Running => end != null;
        public static TimeSpan Left => end is DateTime e ? (e > DateTime.Now ? e - DateTime.Now : TimeSpan.Zero) : rest ?? Length;
        public static void Toggle() { if (end != null) { rest = Left; end = null; } else { end = DateTime.Now + Left; rest = null; } }
        public static void Reset() { end = null; rest = null; }
        public static void Start(int minutes) { S.TimerMinutes = minutes; Settings.Save(); Reset(); Toggle(); }
        public static readonly System.Diagnostics.Stopwatch Watch = new System.Diagnostics.Stopwatch();
        public static void Tick(DockWindow dock)
        {
            if (end == null || DateTime.Now < end) return; Reset(); System.Media.SystemSounds.Exclamation.Play();
            dock.Notify(() => Toast.Badge("\uE916", "Orange"), "Minuteur terminé", Length.TotalMinutes + (Length.TotalMinutes > 1 ? " minutes" : " minute"), keep: false);
        }
        public static string Say(TimeSpan t, bool up = false) { if (up) t = TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds)); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}"; }
    }

    static partial class Faces
    {
        static Settings S => Settings.Current; static DockWindow Host => Widgets.Host;

        static (UIElement, Action) More(string kind, bool big)
        {
            switch (kind)
            {
                case "analog": return Hands();
                case "world": return World(big);
                case "date": return Date();
                case "progress": return Passed();
                case "countdown": return Goal();
                case "timer": return Timer();
                case "watch": return Watch();
                case "holiday": return Holiday();
                case "hours": return Hours();
                case "air": return Air();
                case "sun": return Sun();
                case "moon": return Moon();
                case "cpu": return Gauge("Processeur", () => Perf.Cpu, () => null);
                case "gpu": return Gauge("Graphique", () => Perf.Gpu, () => Perf.GpuTemp > 0 ? Perf.GpuTemp + "°" : null);
                case "ram": return Gauge("Mémoire", () => Perf.Ram, () => Perf.RamTotal > 0 ? $"{Math.Round(Perf.RamUsed)} / {Math.Round(Perf.RamTotal)} Go" : null);
                case "disks": return Space(big);
                case "net": return Flow(big);
                case "uptime": return Uptime();
                case "spent": return Spent_(big);
                case "batteries": return Cells(big);
                case "volume": return Volume();
                case "bright": return Light();
                case "modes": return ModeKeys();
                case "downloads": return Files("Téléchargements", () => Slow("downloads", 5, () => Recent(DockWindow.Downloads)));
                case "shots": return Files("Captures", () => Slow("shots", 5, () => Shots.Dir == null ? new List<string>() : Recent(Shots.Dir)));
                case "tray": return Files("Étagère", () => S.Tray.Take(4).ToList());
                case "trash": return Bin();
                case "photo": return Photo();
                case "note": return Note(big);
                case "todo": return Todo(big);
                case "clips": return Copies();
                case "colors": return Palette();
                case "notifs": return Past_();
                case "calc": return Calculator();
                case "proverb": return Proverb();
                case "dice": return Dice();
                case "water": return Water();
            }
            throw new ArgumentException(kind);
        }

        /// <summary>Ce qu'un clic sur un widget ouvre à côté de lui, ou null.</summary>
        public static Func<PanelWindow, UIElement> Page(string kind)
        {
            switch (kind)
            {
                case "clock": case "calendar": case "date": case "analog": case "moon": case "holiday": case "progress": return Day.Panel;
                case "weather": case "hours": case "air": case "sun": return S.City != null ? (Func<PanelWindow, UIElement>)Day.Panel : w => ControlCenter.Page(w, "Heure et météo", () => w.Navigate(Day.Panel), Day.Cities);
                case "battery": return Panels.Mouse;
                case "batteries": return Panels.Bluetooth;
                case "net": return Panels.Network;
                case "volume": return Panels.Sound;
                case "world": return Towns;
                case "countdown": return GoalPage;
                case "timer": return TimerPage;
                case "note": return NotePage;
                case "todo": return TodoPage;
                case "photo": return PhotoPage;
                case "clips": return S.Clips ? w => Panels.Clipboard(w, Host) : (Func<PanelWindow, UIElement>)null;
                case "colors": return w => Panels.Colors(w, Host);
                case "notifs": return w => History.Panel(w, () => { w.Dismiss(); Prefs.Open(Host, "notifs"); });
            }
            return null;
        }
        /// <summary>Ce qu'un clic ouvre dans Windows ; null : rien.</summary>
        public static string Opens(string kind)
        {
            switch (kind)
            {
                case "perf": case "cpu": case "gpu": case "ram": return "taskmgr.exe";
                case "disks": return "ms-settings:storagesense";
                case "downloads": return DockWindow.Downloads;
                case "shots": return Shots.Dir;
                case "trash": return Trash.Path;
            }
            return null;
        }

        // ------------------------------------------------------------------ Modifier un widget

        /// <summary>La page qui règle ce que montre ce widget ; null s'il n'y a rien à régler.</summary>
        public static Func<PanelWindow, UIElement> Edit(Spot spot, Action<PanelWindow> redraw)
        {
            switch (spot.Kind)
            {
                case "apps": return w => EditApps(w, spot);
                case "quick": return w => EditKeys(w, spot, redraw);
                case "weather": case "hours": case "air": case "sun": return w => ControlCenter.Page(w, "Heure et météo", () => w.Navigate(Day.Panel), Day.Cities);
                case "water": return w => { var g = new UniformGrid { Columns = 4 }; foreach (var n in new[] { 4, 5, 6, 7, 8, 10, 12, 15 }) g.Children.Add(Ui.Pill(n.ToString(), () => { S.WaterGoal = n; Settings.Save(); w.Dismiss(); Widgets.Tick(); }, Goal_ == n ? "Accent" : null).With(b => b.Margin = new Thickness(3))); return Ui.Stack(Ui.Title("Verres par jour"), g).With(s => s.Width = 300); };
                case "world": case "countdown": case "timer": case "note": case "todo": case "photo": return Page(spot.Kind);
            }
            return null;
        }
        /// <summary>Les applis du widget : un clic en change une, la croix la retire. Tant qu'on n'y touche pas, ce sont celles du dock.</summary>
        static UIElement EditApps(PanelWindow w, Spot spot)
        {
            int room = Room(spot.Big); var now = Mine(spot).Take(room).ToList(); var root = new StackPanel { Width = 300 }; root.Children.Add(Ui.Title("Applis du widget"));
            void Keep(List<Favorite> l) { spot.Apps = l; Settings.Save(); Widgets.Tick(); w.Navigate(x => EditApps(x, spot)); }
            void Choose(int at) => w.Navigate(x => ControlCenter.Page(x, "Choisir une appli", () => x.Navigate(y => EditApps(y, spot)), y => Ui.Stack(Ui.Title("Choisir une appli"), Panels.AllApps(y, a => { var f = a.ToFavorite(); var l = now.ToList(); if (at < l.Count) l[at] = f; else l.Add(f); Keep(l.GroupBy(z => z.Path).Select(z => z.First()).ToList()); }))));
            for (int i = 0; i < now.Count; i++)
            {
                int me = i; var f = now[i]; var line = new DockPanel(); line.Children.Add(Side(Ui.Cross("Retirer " + f.Name, () => Keep(now.Where((_, n) => n != me).ToList())), Dock.Right));
                if (i > 0) line.Children.Add(Side(Ui.Icon("\uE70E", "Monter " + f.Name, () => { var l = now.ToList(); l.RemoveAt(me); l.Insert(me - 1, f); Keep(l); }, 10), Dock.Right));
                var c = new DockPanel(); c.Children.Add(Side(Pic(26, () => Icons.Get(f.Path, 64)), Dock.Left)); c.Children.Add(Ui.Text(f.Name, 13).With(t => t.Margin = new Thickness(11, 0, 0, 0)));
                var b = new Button { Content = c, Style = (Style)Application.Current.Resources["Row"], MinHeight = 38 }; b.Click += (s, e) => Choose(me); AutomationProperties.SetName(b, "Changer " + f.Name); AutomationProperties.SetAutomationId(b, "edit-app"); line.Children.Add(b); root.Children.Add(line);
            }
            if (now.Count < room) root.Children.Add(Ui.Row("\uE710", "Ajouter une appli…", () => Choose(now.Count)));
            if (spot.Apps != null) { root.Children.Add(Ui.Line()); root.Children.Add(Ui.Row("\uE72C", "Reprendre celles du dock", () => Keep(null))); } return root;
        }
        static UIElement EditKeys(PanelWindow w, Spot spot, Action<PanelWindow> redraw)
        {
            var root = new StackPanel { Width = 280 }; Fill(); return root;
            void Fill()
            {
                root.Children.Clear(); root.Children.Add(Ui.Title("Boutons du widget")); var l = Picked(spot, spot.Big);
                foreach (var k in keys)
                {
                    bool on = l.Contains(k.id);
                    root.Children.Add(Ui.Row(k.glyph, k.name, () => { if (on) { if (l.Count == 1) return; l.Remove(k.id); } else { if (l.Count >= Room(spot.Big)) l.RemoveAt(0); l.Add(k.id); } spot.Keys = l; Settings.Save(); redraw(w); Fill(); }, on ? Ui.Glyph("\uE73E", 13, "Link") : null));
                }
            }
        }

        // ------------------------------------------------------------------ Aides

        static readonly Dictionary<string, (DateTime next, object value)> slow = new Dictionary<string, (DateTime, object)>();
        /// <summary>Lu sur un autre fil, et relu au plus toutes les « seconds » ; null tant que rien n'est arrivé.</summary>
        static T Slow<T>(string id, double seconds, Func<T> read) where T : class
        {
            slow.TryGetValue(id, out var e); if (DateTime.Now >= e.next) { slow[id] = (DateTime.Now.AddSeconds(seconds), e.value); Load(); } return (T)e.value;
            async void Load() { try { var v = await Task.Run(read); slow[id] = (slow[id].next, v); } catch (Exception x) { Log.Write("Widget " + id, x); } }
        }
        static void Soon(string id) { if (slow.TryGetValue(id, out var e)) slow[id] = (DateTime.MinValue, e.value); }

        static TextBlock Cap(string t, string color = "Fg2") => Ui.Text(t, 12, true, color).With(x => { x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(2, -2, 0, 0); });
        static T Mid<T>(T e) where T : FrameworkElement { e.HorizontalAlignment = HorizontalAlignment.Center; e.VerticalAlignment = VerticalAlignment.Center; return e; }
        static T Side<T>(T e, Dock d) where T : UIElement { DockPanel.SetDock(e, d); return e; }
        static Button Key(string glyph, string name, Action click, double size = 32, double font = 14) => Ui.Icon(glyph, name, click, font).With(b => { b.Width = size; b.MinHeight = b.Height = size; b.Focusable = false; b.SetResourceReference(Control.BackgroundProperty, "Fill"); });
        static StackPanel Keys(params Button[] all) { var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; foreach (var b in all) { b.Margin = new Thickness(4, 0, 4, 0); s.Children.Add(b); } return s; }
        static string Heat(double p) => p > .85 ? "Red" : p > .7 ? "Orange" : "Green";
        static Border Bar(double part, string color, double width, double high = 6)
        {
            var fill = new Border { CornerRadius = new CornerRadius(high / 2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(0, Math.Min(1, part)) * width }; fill.SetResourceReference(Border.BackgroundProperty, color);
            return new Border { Height = high, Width = width, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(high / 2), Child = fill }.With(t => t.SetResourceReference(Border.BackgroundProperty, "Track"));
        }
        /// <summary>Une ligne « nom … valeur » et sa barre.</summary>
        static StackPanel Meter(string name, string value, double part, string color, double width, double gap) { var d = new DockPanel { Margin = new Thickness(0, gap, 0, 4), Width = width, HorizontalAlignment = HorizontalAlignment.Left }; d.Children.Add(Side(Ui.Text(value, 12, true), Dock.Right)); d.Children.Add(Ui.Text(name, 12, false, "Fg2")); return Ui.Stack(d, Bar(part, color, width)); }
        static UIElement Empty(string glyph, string text) => Mid(Ui.Stack(Ui.Glyph(glyph, 30, "Fg2"), Ui.Text(text, 12, false, "Fg2").With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); })));
        /// <summary>Un anneau, ce qu'il dit au milieu, et des boutons dessous.</summary>
        static Grid Around(Dial dial, double size, UIElement center) { var g = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center }; g.Children.Add(dial); g.Children.Add(center); return g; }
        static Button Bare(UIElement content, string name, Action click) => new Button { Content = content, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(4, 2, 4, 2), MinHeight = 26, Focusable = false }.With(b => { AutomationProperties.SetName(b, name); b.Click += (s, e) => click(); });
        static string Plural(int n, string one, string many) => n + " " + (n > 1 ? many : one);

        // ------------------------------------------------------------------ Temps

        static (UIElement, Action) Hands() { var c = new HandClock(); return (c, c.InvalidateVisual); }

        static readonly (string city, string zone)[] towns =
        {
            ("Paris", "Romance Standard Time"), ("Londres", "GMT Standard Time"), ("New York", "Eastern Standard Time"), ("Los Angeles", "Pacific Standard Time"), ("Chicago", "Central Standard Time"), ("Montréal", "Eastern Standard Time"), ("Mexico", "Central Standard Time (Mexico)"), ("São Paulo", "E. South America Standard Time"),
            ("Fort-de-France", "SA Western Standard Time"), ("Dakar", "Greenwich Standard Time"), ("Abidjan", "Greenwich Standard Time"), ("Casablanca", "Morocco Standard Time"), ("Alger", "W. Central Africa Standard Time"), ("Tunis", "W. Central Africa Standard Time"), ("Kinshasa", "W. Central Africa Standard Time"), ("Le Caire", "Egypt Standard Time"),
            ("Istanbul", "Turkey Standard Time"), ("Moscou", "Russian Standard Time"), ("Dubaï", "Arabian Standard Time"), ("La Réunion", "Mauritius Standard Time"), ("New Delhi", "India Standard Time"), ("Bangkok", "SE Asia Standard Time"), ("Pékin", "China Standard Time"), ("Séoul", "Korea Standard Time"), ("Tokyo", "Tokyo Standard Time"), ("Sydney", "AUS Eastern Standard Time"), ("Nouméa", "Central Pacific Standard Time"), ("Papeete", "Hawaiian Standard Time"),
        };
        static List<string> Chosen { get { if (S.World == null || S.World.Count == 0) S.World = new List<string> { "New York", "Londres", "Tokyo", "Sydney" }; return S.World; } }
        static DateTime There(string city) { try { return TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "UTC", towns.First(t => t.city == city).zone); } catch (TimeZoneNotFoundException) { return DateTime.Now; } }
        static string Apart(string city) { double h = Math.Round((There(city) - DateTime.Now).TotalHours * 2) / 2; return h == 0 ? "ici" : (h > 0 ? "+" : "−") + Math.Abs(h).ToString("0.#", Day.French) + " h"; }
        static (UIElement, Action) World(bool big) => Live(() => (DateTime.Now.ToString("HH:mm"), string.Join("|", Chosen), Theme.Dark), () =>
        {
            var g = new UniformGrid { Rows = big ? 1 : 4, Columns = big ? 4 : 1 };
            foreach (var c in Chosen.Take(4))
            {
                if (!big) { var d = new DockPanel { Margin = new Thickness(3, 0, 3, 0) }; d.Children.Add(Side(Num(There(c).ToString("HH:mm"), 16), Dock.Right)); d.Children.Add(Ui.Text(c, 12, false, "Fg2")); g.Children.Add(d); continue; }
                var s = Ui.Stack(new HandClock { Now = () => There(c), Full = false, Width = 62, Height = 62, Margin = new Thickness(0, 0, 0, 8) }, Ui.Text(c, 12, true), Ui.Text(There(c).ToString("HH:mm") + "", 12), Ui.Text(Apart(c), 11, false, "Fg2")); foreach (FrameworkElement x in s.Children) x.HorizontalAlignment = HorizontalAlignment.Center; s.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(s);
            }
            return g;
        });
        static UIElement Towns(PanelWindow w)
        {
            var root = new StackPanel { Width = 280 }; Fill(); return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 560 };
            void Fill()
            {
                root.Children.Clear(); root.Children.Add(Ui.Title("Heures du monde"));
                foreach (var (c, _) in towns) { bool on = Chosen.Contains(c); root.Children.Add(Ui.Row(null, c, () => { if (on) { if (Chosen.Count > 1) Chosen.Remove(c); } else { if (Chosen.Count > 3) Chosen.RemoveAt(0); Chosen.Add(c); } Settings.Save(); Fill(); Widgets.Tick(); }, on ? Ui.Glyph("\uE73E", 13, "Accent") : Ui.Text(Apart(c), 12, false, "Fg2"))); }
            }
        }

        /// <summary>Le numéro de la semaine : la première de l'année est celle qui y a au moins quatre jours.</summary>
        static int Week(DateTime d) => (Day.WeekStart(d).AddDays(3).DayOfYear - 1) / 7 + 1;
        static (UIElement, Action) Date() => Live(() => (DateTime.Today, S.FirstDay), () =>
        {
            var n = DateTime.Today; var s = Ui.Stack(Ui.Text(Day.Cap(n.ToString("dddd", Day.French)), 15, true, "Red"), Num(n.Day.ToString(), 62).With(t => t.Margin = new Thickness(0, -10, 0, -6)), Ui.Text(Day.Cap(n.ToString("MMMM", Day.French)), 13, true), Ui.Text("Semaine " + Week(n), 12, false, "Fg2")); foreach (FrameworkElement x in s.Children) x.HorizontalAlignment = HorizontalAlignment.Center; return Mid(s);
        });

        static (UIElement, Action) Passed() => Live(() => (DateTime.Now.ToString("d HH:mm"), S.FirstDay), () =>
        {
            var n = DateTime.Now; var t = n.Date; var week = Day.WeekStart(t); var month = new DateTime(t.Year, t.Month, 1); var year = new DateTime(t.Year, 1, 1); var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var (name, from, to, color) in new[] { ("Jour", t, t.AddDays(1), "Accent"), ("Semaine", week, week.AddDays(7), "Green"), ("Mois", month, month.AddMonths(1), "Orange"), ("Année", year, year.AddYears(1), "Red") })
            { double p = (n - from).TotalSeconds / (to - from).TotalSeconds; s.Children.Add(Meter(name, Math.Floor(p * 100) + " %", p, color, 124, s.Children.Count > 0 ? 7 : 0)); }
            return s;
        });

        static DateTime When => S.GoalDate != null && DateTime.TryParse(S.GoalDate, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : new DateTime(DateTime.Today.Year + 1, 1, 1);
        static (UIElement, Action) Goal() => Live(() => (DateTime.Today, S.GoalDate, S.GoalName), () =>
        {
            int left = (When - DateTime.Today).Days; var s = new DockPanel(); s.Children.Add(Side(Cap(string.IsNullOrWhiteSpace(S.GoalName) ? "Nouvel An" : S.GoalName, "Orange"), Dock.Top)); s.Children.Add(Side(Ui.Text(When.ToString("d MMMM yyyy", Day.French), 12, false, "Fg2").With(t => t.Margin = new Thickness(2, 0, 0, 0)), Dock.Bottom));
            s.Children.Add(Ui.Stack(Num(left == 0 ? "Jour J" : Math.Abs(left).ToString(), left == 0 ? 34 : 54).With(t => t.Margin = new Thickness(0, -4, 0, -6)), left == 0 ? null : Ui.Text(left < 0 ? "jours passés" : left == 1 ? "jour" : "jours", 13, true).With(t => t.Margin = new Thickness(2, 0, 0, 0))).With(x => x.VerticalAlignment = VerticalAlignment.Center)); return s;
        });
        static UIElement GoalPage(PanelWindow w)
        {
            var first = new DateTime(When.Year, When.Month, 1); var month = new Border(); var name = Field("Nom", S.GoalName ?? "Nouvel An", t => { S.GoalName = t; Settings.Save(); Widgets.Tick(); }); name.MaxLength = 24; Fill(); return Ui.Stack(Ui.Title("Compte à rebours"), name, month).With(s => s.Width = 300);
            void Fill()
            {
                var head = new DockPanel { Margin = new Thickness(8, 6, 0, 4) }; foreach (var (glyph, what, by) in new[] { ("\uE76C", "Mois suivant", 1), ("\uE76B", "Mois précédent", -1) }) head.Children.Add(Side(Ui.Icon(glyph, what, () => { first = first.AddMonths(by); Fill(); }, 12), Dock.Right)); head.Children.Add(Ui.Text(Day.Cap(first.ToString("MMMM yyyy", Day.French)), 13, true));
                var g = new UniformGrid { Columns = 7 }; foreach (var d in Day.Initials) g.Children.Add(Mid(Ui.Text(d.ToString(), 11, true, "Fg2"))); var from = Day.WeekStart(first);
                for (int i = 0; i < 42; i++)
                {
                    var d = from.AddDays(i); bool on = d == When; var t = Mid(Ui.Text(d.Day.ToString(), 13, on, d.Month == first.Month ? "Fg" : "Fg2")); if (on) t.Foreground = Brushes.White; var b = Bare(t, d.ToString("d MMMM yyyy", Day.French), () => { S.GoalDate = d.ToString("yyyy-MM-dd"); if (S.GoalName == null) S.GoalName = "Mon événement"; Settings.Save(); Fill(); Widgets.Tick(); }); b.MinHeight = 32; if (on) b.SetResourceReference(Control.BackgroundProperty, "Accent"); g.Children.Add(b);
                }
                month.Child = Ui.Stack(head, g);
            }
        }

        static (UIElement, Action) Timer()
        {
            var dial = new Dial { Thick = 7 }; var text = Mid(Num("", 21)); AutomationProperties.SetAutomationId(text, "timer-left"); Action tick = null; Button play = Key("", "Démarrer le minuteur", () => { Chrono.Toggle(); tick(); }); AutomationProperties.SetAutomationId(play, "timer-go"); var root = Mid(Ui.Stack(Around(dial, 86, text), Keys(play, Key("\uE72C", "Remettre à zéro", () => { Chrono.Reset(); tick(); })).With(k => k.Margin = new Thickness(0, 8, 0, -2))));
            tick = () => { var l = Chrono.Left; text.Text = Chrono.Say(l, true); text.FontSize = text.Text.Length > 5 ? 16 : 21; dial.Set(l.TotalSeconds / Math.Max(1, Chrono.Length.TotalSeconds), "Orange"); ((TextBlock)play.Content).Text = Chrono.Running ? "\uE769" : "\uE768"; }; return (root, tick);
        }
        static UIElement TimerPage(PanelWindow w)
        {
            var g = new UniformGrid { Columns = 4 }; foreach (var m in new[] { 1, 3, 5, 10, 15, 20, 25, 30, 45, 60, 90, 120 }) g.Children.Add(Ui.Pill(m + " min", () => { Chrono.Start(m); w.Dismiss(); Widgets.Tick(); }, Chrono.Length.TotalMinutes == m ? "Accent" : null).With(b => { b.Margin = new Thickness(3); b.Padding = new Thickness(4, 8, 4, 8); }));
            return Ui.Stack(Ui.Title("Minuteur"), g).With(s => s.Width = 300);
        }
        static (UIElement, Action) Watch()
        {
            var text = Mid(Num("", 38)); AutomationProperties.SetAutomationId(text, "watch-time"); Action tick = null; Button play = Key("", "Démarrer le chronomètre", () => { if (Chrono.Watch.IsRunning) Chrono.Watch.Stop(); else Chrono.Watch.Start(); tick(); }, 38, 16); AutomationProperties.SetAutomationId(play, "watch-go");
            var d = new DockPanel(); d.Children.Add(Side(Cap("Chronomètre", "Orange"), Dock.Top)); d.Children.Add(Side(Keys(play, Key("\uE72C", "Remettre à zéro", () => { Chrono.Watch.Reset(); tick(); }, 38, 16)), Dock.Bottom)); d.Children.Add(text);
            tick = () => { text.Text = Chrono.Say(Chrono.Watch.Elapsed); text.FontSize = text.Text.Length > 5 ? 28 : 38; ((TextBlock)play.Content).Text = Chrono.Watch.IsRunning ? "\uE769" : "\uE768"; }; return (d, tick);
        }

        static IEnumerable<(DateTime day, string name)> Holidays(int y)
        {
            int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451; var easter = new DateTime(y, (h + l - 7 * m + 114) / 31, (h + l - 7 * m + 114) % 31 + 1);
            return new[] { (new DateTime(y, 1, 1), "Jour de l'An"), (easter.AddDays(1), "Lundi de Pâques"), (new DateTime(y, 5, 1), "Fête du Travail"), (new DateTime(y, 5, 8), "Victoire 1945"), (easter.AddDays(39), "Ascension"), (easter.AddDays(50), "Lundi de Pentecôte"), (new DateTime(y, 7, 14), "Fête nationale"), (new DateTime(y, 8, 15), "Assomption"), (new DateTime(y, 11, 1), "Toussaint"), (new DateTime(y, 11, 11), "Armistice 1918"), (new DateTime(y, 12, 25), "Noël") }.OrderBy(x => x.Item1);
        }
        static (UIElement, Action) Holiday() => Live(() => DateTime.Today, () =>
        {
            var (day, name) = Holidays(DateTime.Today.Year).Concat(Holidays(DateTime.Today.Year + 1)).First(x => x.day >= DateTime.Today); int left = (day - DateTime.Today).Days; var d = new DockPanel();
            d.Children.Add(Side(Cap("Prochain jour férié", "Red"), Dock.Top)); d.Children.Add(Side(Ui.Text(Day.Cap(day.ToString("dddd d MMMM", Day.French)), 12, false, "Fg2").With(t => t.Margin = new Thickness(2, 0, 0, 0)), Dock.Bottom));
            d.Children.Add(Ui.Stack(Ui.Text(name, 17, true).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; }), Ui.Text(left == 0 ? "aujourd'hui" : left == 1 ? "demain" : "dans " + left + " jours", 14).With(t => t.Margin = new Thickness(0, 3, 0, 0))).With(s => { s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(2, 0, 0, 0); })); return d;
        });

        // ------------------------------------------------------------------ Météo

        /// <summary>Ce qu'on montre tant qu'il n'y a pas de météo, ou le dessin voulu.</summary>
        static (UIElement, Action) Outside(Func<object> also, Func<UIElement> draw)
        {
            var (face, tick) = Live(() => (S.City?.Name, Weather.Now, Weather.Failed, Theme.Dark, also()), () => S.City == null || Weather.Now == null ? Empty("\uE753", S.City == null ? "Choisir ma ville" : Weather.Failed ? "Météo indisponible" : "Chargement…") : draw()); return (face, () => { _ = Weather.Refresh(); tick(); });
        }
        static (UIElement, Action) Hours() => Outside(() => DateTime.Now.Hour, () =>
        {
            var h = Weather.ByHour; var top = new DockPanel { Margin = new Thickness(2, -2, 2, 8) }; top.Children.Add(Side(Num(Weather.Degrees(Weather.Now.Temp), 17), Dock.Right)); top.Children.Add(Ui.Text(S.City.Name, 13, true)); var row = new UniformGrid { Rows = 1 }; int from = h?.Dates == null ? -1 : Array.FindIndex(h.Dates, t => DateTime.TryParse(t, out var x) && x > Weather.Local);
            if (from < 0) return Empty("\uE753", "Météo indisponible");
            for (int i = from; i < from + 6 && i < h.Dates.Length && i < (h.Temps?.Length ?? 0) && i < (h.Codes?.Length ?? 0); i++)
            { var s = Ui.Stack(Ui.Text(DateTime.Parse(h.Dates[i]).Hour + " h", 12, false, "Fg2"), Weather.Icon(h.Codes[i] ?? 0, h.IsDay != null && i < h.IsDay.Length && h.IsDay[i] == 0, 30), Ui.Text(h.Temps[i] is double v ? Weather.Degrees(v) : "–", 13, true)); foreach (FrameworkElement x in s.Children) { x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(0, 3, 0, 3); } row.Children.Add(s); }
            return Ui.Stack(top, row);
        });
        static (UIElement, Action) Air() => Outside(() => 0, () =>
        {
            var n = Weather.Now; var s = new UniformGrid { Columns = 1, Rows = 3 };
            foreach (var (glyph, name, v) in new[] { ("\uE9CA", "Ressenti", n.Feels is double f ? Weather.Degrees(f) : "–"), ("\uEBE7", "Vent", n.Wind is double w ? Math.Round(w) + " km/h" : "–"), ("\uEB42", "Humidité", n.Humidity is double h ? Math.Round(h) + " %" : "–") })
            { var d = new DockPanel(); d.Children.Add(Ui.Glyph(glyph, 17, "Accent").With(g => { g.Width = 24; g.Margin = new Thickness(0, 0, 8, 0); })); d.Children.Add(Ui.Stack(Ui.Text(v, 15, true), Ui.Text(name, 11, false, "Fg2")).With(x => x.VerticalAlignment = VerticalAlignment.Center)); s.Children.Add(d); }
            return s;
        });
        static (UIElement, Action) Sun() => Outside(() => DateTime.Now.ToString("HH:mm"), () =>
        {
            if (Weather.Days.Rises?.Length > 0 != true || Weather.Days.Sets?.Length > 0 != true || !DateTime.TryParse(Weather.Days.Rises[0], out var up) || !DateTime.TryParse(Weather.Days.Sets[0], out var down)) return Empty("\uE706", "Météo indisponible");
            double p = (Weather.Local - up).TotalMinutes / Math.Max(1, (down - up).TotalMinutes); bool day = p >= 0 && p <= 1; const double W = 116, R = 50; var c = new Canvas { Width = W, Height = 60, HorizontalAlignment = HorizontalAlignment.Center };
            var arc = new Path { StrokeThickness = 3, StrokeDashArray = new DoubleCollection { 1, 1.6 }, StrokeDashCap = PenLineCap.Round, Data = Geometry.Parse(FormattableString.Invariant($"M{W / 2 - R},56 A{R},{R} 0 0 1 {W / 2 + R},56")) }; arc.SetResourceReference(Shape.StrokeProperty, "Fg2"); arc.Opacity = .6; c.Children.Add(arc);
            var line = new Rectangle { Width = W, Height = 1.5 }; line.SetResourceReference(Shape.FillProperty, "Sep"); Canvas.SetTop(line, 57); c.Children.Add(line);
            if (day) { double a = Math.PI * (1 - p); var dot = new Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(Color.FromRgb(255, 204, 0)) }; Canvas.SetLeft(dot, W / 2 + R * Math.Cos(a) - 9); Canvas.SetTop(dot, 56 - R * Math.Sin(a) - 9); c.Children.Add(dot); }
            UIElement T(string name, DateTime t, HorizontalAlignment h) { var s = Ui.Stack(Ui.Text(name, 11, false, "Fg2"), Num(t.ToString("HH:mm"), 17)); foreach (FrameworkElement x in s.Children) x.HorizontalAlignment = h; s.HorizontalAlignment = h; return s; }
            var g = new Grid { Margin = new Thickness(2, 10, 2, 0) }; g.Children.Add(T("Lever", up, HorizontalAlignment.Left)); g.Children.Add(T("Coucher", down, HorizontalAlignment.Right)); return Ui.Stack(c, g).With(s => s.VerticalAlignment = VerticalAlignment.Center);
        });

        const double Month_ = 29.530588853;
        static (UIElement, Action) Moon() => Live(() => (DateTime.Now.ToString("d HH"), Theme.Dark), () =>
        {
            double age = ((DateTime.UtcNow - new DateTime(2000, 1, 6, 18, 14, 0)).TotalDays % Month_ + Month_) % Month_, p = age / Month_; bool grows = p <= .5; double q = grows ? p : 1 - p, R = 32, e = Math.Abs(Math.Cos(2 * Math.PI * q)) * R; var c = new Grid { Width = 2 * R, Height = 2 * R, HorizontalAlignment = HorizontalAlignment.Center };
            c.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(72, 72, 80)) }); c.Children.Add(new Path { Fill = new SolidColorBrush(Color.FromRgb(240, 236, 220)), Data = Geometry.Parse(FormattableString.Invariant($"M{R},0 A{R},{R} 0 0 1 {R},{2 * R} A{Math.Max(.01, e)},{R} 0 0 {(q < .25 ? 0 : 1)} {R},0 Z")), RenderTransform = new ScaleTransform(grows ? 1 : -1, 1, R, R) });
            string name = p < .03 || p > .97 ? "Nouvelle lune" : p < .22 ? "Premier croissant" : p < .28 ? "Premier quartier" : p < .47 ? "Gibbeuse croissante" : p < .53 ? "Pleine lune" : p < .72 ? "Gibbeuse décroissante" : p < .78 ? "Dernier quartier" : "Dernier croissant";
            var full = DateTime.Now.AddDays(((.5 - p + 1) % 1) * Month_); var s = Ui.Stack(c, Ui.Text(name, 13, true).With(t => t.Margin = new Thickness(0, 9, 0, 1)), Ui.Text("Pleine le " + full.ToString("d MMM", Day.French), 12, false, "Fg2")); foreach (FrameworkElement x in s.Children) x.HorizontalAlignment = HorizontalAlignment.Center; return Mid(s);
        });

        // ------------------------------------------------------------------ Le PC

        static (UIElement, Action) Gauge(string name, Func<float[]> read, Func<string> under)
        {
            var dial = new Dial { Thick = 10 }; var v = Mid(Num("–", 24)); var more = Mid(Ui.Text("", 11, false, "Fg2")); var center = Mid(Ui.Stack(v, more)); var label = Mid(Ui.Text(name, 13, true)); label.Margin = new Thickness(0, 7, 0, -2);
            return (Mid(Ui.Stack(Around(dial, 104, center), label)), () => { var a = read(); v.Text = Part(a); var t = under(); more.Text = t ?? ""; more.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; if (a.Length > 0) dial.Set(a[a.Length - 1], Heat(a[a.Length - 1])); });
        }

        static (UIElement, Action) Space(bool big) => Live(() => string.Join("|", (Slow("disks", 30, Disks.Read) ?? new List<(string name, long free, long total)>()).Select(d => d.name + (d.free >> 28) + d.total)), () =>
        {
            var all = Slow("disks", 30, Disks.Read); if (all == null) return Ui.Text("", 12); var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var (name, free, total) in all.Take(3)) { double p = 1 - (double)free / Math.Max(1, total); s.Children.Add(Meter(big ? $"Disque {name}  ·  {Math.Round(p * 100)} % utilisés" : name, big ? $"{Disks.Size(free)} libres sur {Disks.Size(total)}" : Disks.Size(free), p, p > .9 ? "Red" : p > .8 ? "Orange" : "Accent", big ? 290 : 124, s.Children.Count > 0 ? 12 : 0)); }
            var d = new DockPanel(); d.Children.Add(Side(Cap(big ? "Disques" : "Place libre", "Accent"), Dock.Top)); d.Children.Add(s); return d;
        });

        static long inn, outt; static DateTime read; static float[] pace = new float[0]; static double down, up;
        static object Traffic()
        {
            long a = 0, b = 0;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                try { if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.GetIPProperties().GatewayAddresses.All(g => g.Address.ToString() == "0.0.0.0")) continue; var s = n.GetIPStatistics(); a += s.BytesReceived; b += s.BytesSent; } catch (NetworkInformationException) { }
            var now = DateTime.UtcNow; double dt = (now - read).TotalSeconds; if (inn > 0 && dt < 30 && dt > 0 && a >= inn && b >= outt) { down = (a - inn) / dt; up = (b - outt) / dt; } else down = up = 0; inn = a; outt = b; read = now;
            var l = pace.ToList(); l.Add((float)down); pace = l.Skip(Math.Max(0, l.Count - Perf.Keep)).ToArray(); return now;
        }
        static string Rate(double b) => b >= 1 << 20 ? (b / (1 << 20)).ToString("0.0", Day.French) + " Mo/s" : Math.Round(b / 1024) + " Ko/s";
        static (UIElement, Action) Flow(bool big)
        {
            TextBlock d = Num("", big ? 22 : 19), u = Num("", big ? 22 : 19), name = Cap("", "Accent"); UIElement Row(string glyph, TextBlock t, string what) { var p = new DockPanel { Margin = new Thickness(0, 5, 0, 5) }; p.Children.Add(Ui.Glyph(glyph, 14, "Fg2").With(g => { g.Width = 20; g.Margin = new Thickness(0, 0, 6, 0); })); p.Children.Add(Ui.Stack(t, Ui.Text(what, 11, false, "Fg2"))); return p; }
            var s = Ui.Stack(Row("\uE896", d, "Reçu"), Row("\uE898", u, "Envoyé")); s.VerticalAlignment = VerticalAlignment.Center; var root = new DockPanel(); root.Children.Add(Side(name, Dock.Top)); var graph = new ControlCenter.Graph { Color = "Accent", Margin = new Thickness(12, 6, 0, 2) };
            if (big) { s.Width = 128; root.Children.Add(Side(s, Dock.Left)); root.Children.Add(graph); } else root.Children.Add(s);
            return (root, () => { Slow("traffic", .9, Traffic); d.Text = Rate(down); u.Text = Rate(up); name.Text = Net.Type == Net.Kind.None ? "Non connecté" : Net.Type == Net.Kind.Ethernet ? "Ethernet" : Net.Name; float top = Math.Max(100 * 1024, pace.DefaultIfEmpty().Max()); graph.Values = pace.Select(x => x / top).ToArray(); });
        }

        [DllImport("kernel32")] static extern ulong GetTickCount64();
        static (UIElement, Action) Uptime() => Live(() => DateTime.Now.ToString("HH:mm"), () =>
        {
            var t = TimeSpan.FromMilliseconds(GetTickCount64()); var since = DateTime.Now - t; var d = new DockPanel(); d.Children.Add(Side(Cap("PC allumé depuis", "Green"), Dock.Top)); d.Children.Add(Side(Ui.Text(Day.Cap(since.ToString("ddd d MMM, HH:mm", Day.French)), 12, false, "Fg2").With(x => x.Margin = new Thickness(2, 0, 0, 0)), Dock.Bottom));
            d.Children.Add(Ui.Stack(t.TotalDays >= 1 ? Num(Plural((int)t.TotalDays, "jour", "jours"), 25) : null, Num($"{t.Hours} h {t.Minutes:00}", t.TotalDays >= 1 ? 25 : 34)).With(s => { s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(2, 0, 0, 0); })); return d;
        });

        static List<(string glyph, string name, int percent, bool charging)> AllCells()
        {
            var l = Fake != null ? Batteries().Select((b, i) => (b.glyph, i == 0 ? "Souris" : "Casque", b.percent, b.charging)).ToList() : new List<(string, string, int, bool)>(); if (Fake == null && MouseBattery.Percent >= 0) l.Add(("\uE962", MouseBattery.Name, MouseBattery.Percent, MouseBattery.Charging));
            foreach (var b in Docks.Bluetooth.Devices.Where(b => b.Connected && b.Battery >= 0)) if (!(b.IsMouse && l.Count > 0)) l.Add((Sort(b), b.Name, b.Battery, false));
            var p = System.Windows.Forms.SystemInformation.PowerStatus; if (((int)p.BatteryChargeStatus & 128) == 0 && p.BatteryLifePercent <= 1) l.Add(("\uE7F8", "PC", (int)Math.Round(p.BatteryLifePercent * 100), p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online)); return l;
        }
        static (UIElement, Action) Cells(bool big) => Live(() => string.Join("|", AllCells()), () =>
        {
            var all = AllCells(); if (all.Count == 0) return Empty("\uE83F", "Aucune batterie"); var g = new UniformGrid { Rows = big || all.Count < 3 ? 1 : 2, Columns = big ? Math.Max(2, Math.Min(4, all.Count)) : 2 };
            foreach (var (glyph, name, percent, charging) in all.Take(4))
            {
                double size = big ? 60 : 44; var dial = new Dial { Thick = big ? 5.5 : 4.5 }; dial.Set(percent / 100.0, charging || percent > 30 ? "Green" : percent > 15 ? "Orange" : "Red");
                var s = Ui.Stack(Around(dial, size, Mid(Ui.Glyph(glyph, size * .36))), Ui.Text(percent + " %", big ? 14 : 11.5, true).With(t => t.Margin = new Thickness(0, big ? 7 : 1, 0, 0)), big ? Ui.Text(name, 11, false, "Fg2").With(t => t.MaxWidth = 68) : null); foreach (FrameworkElement x in s.Children) x.HorizontalAlignment = HorizontalAlignment.Center; s.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(s);
            }
            return g;
        });

        // ------------------------------------------------------------------ Commandes

        static (UIElement, Action) Volume()
        {
            var pct = Num("", 36); var name = Ui.Text("", 12, false, "Fg2"); bool self = false; Action tick = null; var mute = Key("", "Couper le son", () => { Audio.Muted = !Audio.Muted; tick(); }, 36, 17); mute.VerticalAlignment = VerticalAlignment.Top;
            var s = Ui.Level("Volume", 0, 1, Math.Max(0, Audio.Volume), v => { if (self) return; Audio.Volume = (float)v; if (Audio.Muted && v > 0) Audio.Muted = false; tick(); }); s.Focusable = false; var top = new DockPanel(); top.Children.Add(Side(mute, Dock.Right)); top.Children.Add(Ui.Stack(pct.With(p => p.Margin = new Thickness(0, -8, 0, 0)), name));
            var d = new DockPanel(); d.Children.Add(Side(s, Dock.Bottom)); d.Children.Add(top);
            tick = () => { float v = Audio.Volume; bool cut = v < 0 || Audio.Muted; self = true; if (v >= 0 && !s.IsMouseCaptureWithin) s.Value = v; self = false; s.IsEnabled = mute.IsEnabled = v >= 0; pct.Text = v < 0 ? "–" : Math.Round(v * 100) + ""; name.Text = v < 0 ? "Aucune sortie" : cut ? "Coupé" : "Volume"; ((TextBlock)mute.Content).Text = cut ? "\uE74F" : "\uE767"; }; return (d, tick);
        }
        static (UIElement, Action) Light()
        {
            var pct = Num("–", 36); var name = Ui.Text("Luminosité", 12, false, "Fg2"); bool self = false; List<Screen_> all = null;
            var s = Ui.Level("Luminosité", 0, 100, 50, v => { if (self || all == null) return; foreach (var x in all) { x.Value = x.Min + (int)Math.Round((x.Max - x.Min) * v / 100); Brightness.Set(x, x.Value); } pct.Text = Math.Round(v) + ""; }); s.Focusable = false; s.IsEnabled = false;
            var d = new DockPanel(); d.Children.Add(Side(s, Dock.Bottom)); d.Children.Add(Side(Ui.Glyph("\uE706", 20, "Orange"), Dock.Right).With(g => { g.VerticalAlignment = VerticalAlignment.Top; g.Margin = new Thickness(0, 6, 6, 0); })); d.Children.Add(Ui.Stack(pct.With(p => p.Margin = new Thickness(0, -8, 0, 0)), name));
            return (d, () => { var l = Slow("bright" + Brightness.Stamp, 120, () => Brightness.Read().Result); if (l == null || s.IsMouseCaptureWithin) return; if (l.Count == 0) { name.Text = "Écran non réglable"; name.TextWrapping = TextWrapping.Wrap; return; } if (l == all) return; all = l; double v = 100.0 * (l[0].Value - l[0].Min) / Math.Max(1, l[0].Max - l[0].Min); self = true; s.Value = v; self = false; s.IsEnabled = true; pct.Text = Math.Round(v) + ""; });
        }
        static readonly (string id, string glyph, string name, Action run, Func<bool> on, string color)[] keys =
        {
            ("dnd", "\uE708", "Ne pas déranger", async () => { bool want = !Dnd.Now; if (!await Task.Run(() => Dnd.Set(want))) Shell.Open("ms-settings:notifications"); }, () => Dnd.Now, "Indigo"), ("awake", "\uEC32", "Garder l'écran allumé", () => Awake.Set(!Awake.Active), () => Awake.Active, "Orange"),
            ("lock", "\uE72E", "Verrouiller", Power.Lock, null, null), ("sleep", "\uE7E8", "Mettre en veille", Power.Sleep, null, null), ("off", "\uE7F4", "Éteindre les écrans", () => Power.ScreensOff(Host.Handle), null, null),
            ("dark", "\uE793", "Mode sombre", () => Theme.SetDark(!Theme.Dark), () => Theme.Dark, "Accent"), ("mute", "\uE74F", "Couper le son", () => Audio.Muted = !Audio.Muted, () => Audio.Muted, "Red"),
            ("shot", "\uE722", "Capture d'écran", () => Host.TakeShot(), null, null), ("pick", "\uEF3C", "Pipette", () => Host.PickColor(), null, null),
            ("mic", "\uF781", "Couper le micro", () => { if (Audio.HasMic) Audio.MicMuted = !Audio.MicMuted; }, () => Audio.HasMic && Audio.MicMuted, "Red"), ("game", "\uE7FC", "Mode Jeu", () => { var m = S.Modes.FirstOrDefault(); if (m != null) _ = Modes.Use(Modes.Active == m ? null : m); }, () => Modes.Active != null && Modes.Active == S.Modes.FirstOrDefault(), "Accent"),
        };
        static List<string> Picked(Spot spot, bool big) => spot?.Keys ?? (big ? keys.Take(8).Select(k => k.id) : new[] { "dnd", "awake", "dark", "mute" }).ToList();
        static (UIElement, Action) Quick(bool big, Spot spot)
        {
            var g = new UniformGrid { Rows = 2, Columns = big ? 4 : 2 }; Action tick = null; var marks = new List<(ControlCenter.Round r, Func<bool> on, string color)>();
            void Add(string glyph, string name, string id, Action run, Func<bool> on = null, string color = "Accent") { var r = Mid(new ControlCenter.Round(glyph, name, "quick-" + id, () => { run(); tick(); }) { Width = 54, Height = 54, Focusable = false, ToolTip = name }); ((TextBlock)r.Content).FontSize = 21; g.Children.Add(r); if (on != null) marks.Add((r, on, color)); }
            foreach (var id in Picked(spot, big)) if (keys.FirstOrDefault(k => k.id == id) is var k && k.id != null) Add(k.glyph, k.name, k.id, k.run, k.on, k.color);
            tick = () => { foreach (var (r, on, color) in marks) r.Active(on() ? color : null); }; return (g, tick);
        }
        static (UIElement, Action) ModeKeys()
        {
            var host = new Border(); Action tick = null; string was = null; tick = () =>
            {
                var k = string.Join("|", S.Modes.Select(m => m.Name + m.Glyph)) + S.Modes.IndexOf(Modes.Active) + Theme.Dark; if (k == was) return; was = k; var s = new UniformGrid { Columns = 1 };
                foreach (var m in S.Modes.Take(3)) { bool on = Modes.Active == m; var c = new StackPanel { Orientation = Orientation.Horizontal }; var g = Ui.Glyph(m.Glyph, 16); var t = Ui.Text(m.Name, 13, true); t.Margin = new Thickness(10, 0, 0, 0); if (on) g.Foreground = t.Foreground = Brushes.White; c.Children.Add(g); c.Children.Add(t); var b = Ui.Pill("", async () => { await Modes.Use(Modes.Active == m ? null : m); tick(); }, on ? "Accent" : null); b.Content = c; b.Focusable = false; b.Margin = new Thickness(0, 2, 0, 2); AutomationProperties.SetName(b, "Mode " + m.Name); s.Children.Add(b); }
                host.Child = s;
            }; return (host, tick);
        }

        // ------------------------------------------------------------------ Applis et fichiers

        static Image Pic(double side, Func<ImageSource> load, bool app = false) { var i = new Image { Width = side, Height = side, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Load(); return i; async void Load() { try { if (app) await Tint.Into(i, Task.Run(load), 128); else i.Source = await Task.Run(load); } catch (Exception e) { Log.Write("Image d'un widget", e); } } }
        static int Room(bool big) => big ? 8 : 4;
        static List<Favorite> Mine(Spot spot) => spot?.Apps ?? S.Favorites;
        static (UIElement, Action) Favorites(bool big, Spot spot) => Live(() => string.Join("|", Mine(spot).Select(f => f.Path)), () =>
        {
            if (Mine(spot).Count == 0) return Empty("\uE71D", "Aucun favori"); var g = new UniformGrid { Rows = 2, Columns = big ? 4 : 2 };
            foreach (var f in Mine(spot).Take(Room(big))) { var b = Mid(Bare(Pic(46, () => Icons.Get(f.Path, 96), true), f.Name, () => Task.Run(() => Shell.Open(f.Path)))); b.ToolTip = f.Name; b.Padding = new Thickness(6); g.Children.Add(b); } return g;
        });

        static List<string> Recent(string dir) => !Directory.Exists(dir) ? new List<string>() : new DirectoryInfo(dir).GetFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).OrderByDescending(f => f.LastWriteTime).Take(4).Select(f => f.FullName).ToList();
        static (UIElement, Action) Files(string name, Func<List<string>> read) => Live(() => read() is List<string> l ? string.Join("|", l) : null, () =>
        {
            var l = read(); if (l == null) return Ui.Text("", 12); if (l.Count == 0) return Empty("\uE8B7", name + " : rien"); var g = new UniformGrid { Rows = 1, Columns = 4 };
            foreach (var p in l)
            {
                var title = System.IO.Path.GetFileName(p.TrimEnd('\\')); var pic = Pic(58, () => Icons.Preview(p, 128)); var b = Bare(Ui.Stack(pic, Ui.Text(title, 11).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxHeight = 30; t.Margin = new Thickness(0, 6, 0, 0); })), title, () => Shell.Open(p)); b.ToolTip = title; b.VerticalAlignment = VerticalAlignment.Top; Panels.Draggable(null, b, () => new[] { p }, () => pic.Source, _ => { }); g.Children.Add(b);
            }
            var d = new DockPanel(); d.Children.Add(Side(Cap(name, "Accent").With(t => t.Margin = new Thickness(4, -3, 0, 5)), Dock.Top)); d.Children.Add(g); return d;
        });

        static (UIElement, Action) Bin() => Live(() => Slow("trash", 4, () => (object)Trash.Count()), () =>
        {
            int n = Slow("trash", 4, () => (object)Trash.Count()) is long c ? (int)c : 0; var d = new DockPanel(); d.Children.Add(Side(Cap("Corbeille"), Dock.Top)); var empty = Ui.Pill("Vider", () => Widgets.Beside("trash", w => Ui.Confirm(w, "Vider la corbeille ?", "Les éléments seront supprimés définitivement.", "Vider la corbeille", () => { Trash.Empty(); Soon("trash"); }))); empty.Focusable = false; empty.IsEnabled = n > 0; d.Children.Add(Side(empty, Dock.Bottom));
            d.Children.Add(Ui.Stack(Num(n.ToString(), 34).With(t => t.Margin = new Thickness(2, -4, 0, -5)), Ui.Text(n > 1 ? "éléments" : "élément", 13).With(t => t.Margin = new Thickness(2, 0, 0, 0))).With(s => s.VerticalAlignment = VerticalAlignment.Center)); return d;
        });

        static readonly string[] pictures = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".heic" };
        static (UIElement, Action) Photo()
        {
            var host = new Border(); object was = new object(); return (host, () =>
            {
                long turn = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute / 10; var p = S.Photo; var img = p == null ? null : Slow("photo " + p + turn, 1e6, () => Decode(p, turn)); object k = p == null ? "" : img; if (Equals(k, was)) return; was = k;
                if (img == null) { host.Margin = new Thickness(0); host.Background = null; host.Child = Empty("\uE91B", p == null ? "Choisir une photo" : "…"); return; } host.Child = null; host.Margin = new Thickness(-12); host.CornerRadius = new CornerRadius(21); host.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; foreach (var o in slow.Keys.Where(x => x.StartsWith("photo ") && x != "photo " + p + turn).ToList()) slow.Remove(o);
            });
        }
        static BitmapSource Decode(string p, long turn)
        {
            if (Directory.Exists(p)) { var l = Directory.GetFiles(p).Where(f => pictures.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(); if (l.Count == 0) return null; p = l[(int)(turn % l.Count)]; }
            if (!File.Exists(p)) return null; try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelWidth = 720; b.UriSource = new Uri(p); b.EndInit(); b.Freeze(); return b; } catch (Exception e) when (e is NotSupportedException || e is IOException || e is COMException || e is UnauthorizedAccessException) { return null; }
        }
        static UIElement PhotoPage(PanelWindow w)
        {
            void Set(string p) { if (p == null) return; S.Photo = p; Settings.Save(); Widgets.Tick(); }
            return Ui.Stack(Ui.Row("\uE91B", "Choisir une photo…", () => { w.Dismiss(); var d = new Microsoft.Win32.OpenFileDialog { Filter = "Images|" + string.Join(";", pictures.Select(x => "*" + x)) }; if (d.ShowDialog(DockWindow.Here) == true) Set(d.FileName); }),
                Ui.Row("\uE8B7", "Diaporama d'un dossier…", () => { w.Dismiss(); using (var d = new System.Windows.Forms.FolderBrowserDialog { ShowNewFolderButton = false }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Set(d.SelectedPath); }),
                S.Photo == null ? null : Ui.Row("\uE8A7", "Ouvrir", () => { w.Dismiss(); Shell.Open(S.Photo); })).With(s => s.Width = 240);
        }

        // ------------------------------------------------------------------ À moi

        static TextBox Field(string name, string text, Action<string> set) { var b = new TextBox { Style = (Style)Application.Current.Resources["Field"], Text = text }; AutomationProperties.SetName(b, name); b.TextChanged += (s, e) => set(b.Text); b.Loaded += (s, e) => { b.Focus(); b.CaretIndex = b.Text.Length; }; return b; }
        static (UIElement, Action) Note(bool big) => Live(() => S.Note, () =>
        {
            var d = new DockPanel(); d.Children.Add(Side(Cap("Note", "Orange"), Dock.Top)); bool none = string.IsNullOrWhiteSpace(S.Note); d.Children.Add(Ui.Text(none ? "Clique pour écrire" : S.Note, big ? 15 : 13, false, none ? "Fg2" : "Fg").With(t => { t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(2, 6, 0, 0); })); return d;
        });
        static UIElement NotePage(PanelWindow w)
        {
            var b = Field("Note", S.Note ?? "", t => { S.Note = t; Widgets.Tick(); }); b.AcceptsReturn = true; b.TextWrapping = TextWrapping.Wrap; b.Height = 220; b.FontSize = 13; b.VerticalContentAlignment = VerticalAlignment.Top; b.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; AutomationProperties.SetAutomationId(b, "note-text"); w.Closed += (s, e) => Settings.Save(); return Ui.Stack(Ui.Title("Note"), b).With(s => s.Width = 340);
        }

        static List<Job> Jobs => S.Jobs ?? (S.Jobs = new List<Job>());
        static Button Tick_(Job j, Action then) => Bare(Ui.Glyph(j.Done ? "\uEC61" : "\uEA3A", 17, j.Done ? "Green" : "Fg2"), (j.Done ? "Refaire : " : "Fait : ") + j.Text, () => { j.Done = !j.Done; Settings.Save(); then(); }).With(b => { b.Padding = new Thickness(2); b.Width = 26; });
        static (UIElement, Action) Todo(bool big)
        {
            Action tick = null; var (face, t) = Live(() => string.Join("|", Jobs.Select(j => j.Text + j.Done)), () =>
            {
                int left = Jobs.Count(j => !j.Done); var head = new DockPanel(); head.Children.Add(Side(Ui.Text(Jobs.Count == 0 ? "" : left.ToString(), 13, true).With(x => x.Margin = new Thickness(0, -3, 3, 0)), Dock.Right)); head.Children.Add(Cap("À faire", "Accent")); var d = new DockPanel(); d.Children.Add(Side(head, Dock.Top)); if (Jobs.Count == 0) { d.Children.Add(Empty("\uE9D5", "Clique pour ajouter")); return d; }
                var s = new StackPanel { Margin = new Thickness(-2, 5, 0, 0) }; foreach (var j in Jobs.OrderBy(j => j.Done).Take(4)) { var l = new DockPanel(); l.Children.Add(Side(Tick_(j, () => tick()), Dock.Left)); l.Children.Add(Ui.Text(j.Text, 13, false, j.Done ? "Fg2" : "Fg").With(x => { x.Margin = new Thickness(5, 0, 0, 0); if (j.Done) x.TextDecorations = TextDecorations.Strikethrough; })); s.Children.Add(l); } d.Children.Add(s); return d;
            }); tick = t; return (face, t);
        }
        static UIElement TodoPage(PanelWindow w)
        {
            var list = new StackPanel(); var box = Field("Nouvelle tâche", "", _ => { }); AutomationProperties.SetAutomationId(box, "todo-new"); box.PreviewKeyDown += (s, e) => { if (e.Key != System.Windows.Input.Key.Enter) return; e.Handled = true; var t = box.Text.Trim(); if (t == "") return; Jobs.Add(new Job { Text = t }); box.Text = ""; Fill(); }; Fill(false);
            return Ui.Stack(Ui.Title("À faire"), box, new ScrollViewer { Content = list, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 0) }).With(s => s.Width = 330);
            void Fill(bool save = true)
            {
                if (save) { Settings.Save(); Widgets.Tick(); } list.Children.Clear();
                foreach (var j in Jobs.ToList()) { var l = new DockPanel { Margin = new Thickness(4, 1, 4, 1) }; l.Children.Add(Side(Tick_(j, () => Fill()), Dock.Left)); l.Children.Add(Side(Ui.Icon("\uE711", "Retirer " + j.Text, () => { Jobs.Remove(j); Fill(); }, 10), Dock.Right)); l.Children.Add(Ui.Text(j.Text, 13, false, j.Done ? "Fg2" : "Fg").With(x => { x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(8, 4, 0, 4); if (j.Done) x.TextDecorations = TextDecorations.Strikethrough; })); list.Children.Add(l); }
            }
        }

        static (UIElement, Action) Copies() => Live(() => (S.Clips, Clips.All), () =>
        {
            if (!S.Clips || Clips.All.Length == 0) return Empty("\uE77F", S.Clips ? "Rien de copié" : "Historique des copies coupé"); var s = new StackPanel();
            foreach (var c in Clips.All.Take(4)) { var d = new DockPanel(); d.Children.Add(Ui.Glyph(c.Kind == 'i' ? "\uE91B" : c.Kind == 'f' ? "\uE8B7" : "\uE8C8", 13, "Fg2").With(g => g.Margin = new Thickness(0, 0, 9, 0))); var text = (c.Text ?? "").Replace("\r", "").Replace("\n", " ").Trim(); d.Children.Add(Ui.Text(text == "" ? "Image" : text, 13)); s.Children.Add(Bare(d, "Recopier : " + text, () => _ = Clips.Put(c)).With(b => b.Height = b.MinHeight = 32)); } return s;
        });

        static (UIElement, Action) Palette() => Live(() => string.Join("|", S.Colors), () =>
        {
            var g = new UniformGrid { Columns = 4, Rows = 3 }; g.Children.Add(Mid(Key("\uEF3C", "Pipette", () => Host.PickColor(), 30, 14)));
            foreach (var code in S.Colors.Take(11)) { var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(code)) }; dot.SetResourceReference(Border.BorderBrushProperty, "Sep"); g.Children.Add(Mid(Bare(dot, code, () => Host.CopyColor(code)).With(b => { b.Padding = new Thickness(2); b.ToolTip = code; }))); }
            return g;
        });

        static (UIElement, Action) Past_() => Live(() => (History.All.Count, History.All.FirstOrDefault()?.When, DateTime.Now.ToString("HH:mm")), () =>
        {
            if (History.All.Count == 0) return Empty("\uEA8F", "Aucune notification"); var s = new UniformGrid { Columns = 1, Rows = 3 };
            foreach (var p in History.All.Take(3))
            {
                var d = new DockPanel { VerticalAlignment = VerticalAlignment.Center }; d.Children.Add(new Image { Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0), Source = p.Icon == null ? null : Clips.Decode(p.Icon) }); d.Children.Add(Side(Ui.Text(History.Ago(p.When), 11, false, "Fg2").With(t => { t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(6, 1, 0, 0); }), Dock.Right));
                d.Children.Add(Ui.Stack(Ui.Text(p.Title, 13, true), string.IsNullOrEmpty(p.Text) ? null : Ui.Text(p.Text.Replace("\n", " "), 12, false, "Fg2"))); s.Children.Add(d);
            }
            return s;
        });

        static string sum = "";
        static (UIElement, Action) Calculator()
        {
            var show = Num("0", 24); show.HorizontalAlignment = HorizontalAlignment.Right; show.TextTrimming = TextTrimming.None; show.Margin = new Thickness(0, -6, 4, 0); AutomationProperties.SetAutomationId(show, "calc-show"); var g = new UniformGrid { Columns = 7, Rows = 3 }; void Say() => show.Text = sum == "" ? "0" : sum.Length > 20 ? "…" + sum.Substring(sum.Length - 19) : sum;
            foreach (var k in "789÷()C456×0,⌫123−+%=")
            {
                var b = Ui.Pill(k.ToString(), () => { if (k == 'C') sum = ""; else if (k == '⌫') sum = sum.Length > 0 ? sum.Substring(0, sum.Length - 1) : ""; else if (k == '=') sum = Calc.Solve(sum)?.Replace(" ", "").Replace("\u202f", "").Replace("\u00a0", "") ?? sum; else sum += k; Say(); }, k == '=' ? "Accent" : null);
                b.Focusable = false; b.MinHeight = 0; b.Padding = new Thickness(0); b.Margin = new Thickness(2); b.FontSize = 15; AutomationProperties.SetName(b, "Touche " + k); g.Children.Add(b);
            }
            var d = new DockPanel(); d.Children.Add(Side(show, Dock.Top)); d.Children.Add(g); return (d, Say);
        }

        static readonly string[] proverbs =
        {
            "Petit à petit, l'oiseau fait son nid.", "C'est en forgeant qu'on devient forgeron.", "Après la pluie, le beau temps.", "Qui ne tente rien n'a rien.", "La nuit porte conseil.", "Mieux vaut tard que jamais.", "Rien ne sert de courir, il faut partir à point.", "L'union fait la force.", "Chaque chose en son temps.", "Qui va doucement va sûrement.",
            "Les petits ruisseaux font les grandes rivières.", "Il n'est jamais trop tard pour bien faire.", "À cœur vaillant, rien d'impossible.", "Vouloir, c'est pouvoir.", "Patience et longueur de temps font plus que force ni que rage.", "Tout vient à point à qui sait attendre.", "Un tiens vaut mieux que deux tu l'auras.", "Qui sème le vent récolte la tempête.", "Les bons comptes font les bons amis.", "L'appétit vient en mangeant.",
            "Il faut battre le fer pendant qu'il est chaud.", "Aux grands maux, les grands remèdes.", "Le monde appartient à ceux qui se lèvent tôt.", "On n'est jamais si bien servi que par soi-même.", "Pierre qui roule n'amasse pas mousse.", "Loin des yeux, loin du cœur.", "Plus on est de fous, plus on rit.", "À chaque jour suffit sa peine.", "La fortune sourit aux audacieux.", "Une hirondelle ne fait pas le printemps.", "Quand on veut, on peut.",
        };
        static (UIElement, Action) Proverb() => Live(() => DateTime.Today, () => { var d = new DockPanel(); d.Children.Add(Side(Cap("Proverbe du jour", "Indigo"), Dock.Top)); d.Children.Add(Ui.Text(proverbs[DateTime.Today.DayOfYear % proverbs.Length], 17, true).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.Margin = new Thickness(2, 0, 4, 0); })); return d; });

        static readonly Random chance = new Random(); static int pips = 5;
        static (UIElement, Action) Dice()
        {
            var host = new Border { Width = 92, Height = 92, CornerRadius = new CornerRadius(20), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; int seen = 0; bool rolling = false; Button roll = null; void Show() { if (seen == pips) return; seen = pips; var g = new UniformGrid { Rows = 3, Columns = 3, Margin = new Thickness(14) }; var on = new[] { "", "4", "26", "246", "0268", "02468", "035268" }[pips]; for (int i = 0; i < 9; i++) g.Children.Add(new Ellipse { Width = 15, Height = 15, Fill = new SolidColorBrush(Color.FromRgb(29, 29, 31)), Visibility = on.Contains((char)('0' + i)) ? Visibility.Visible : Visibility.Hidden }); host.Child = g; AutomationProperties.SetName(roll, "Dé : " + pips); }
            roll = Bare(host, "Dé", async () => { if (rolling) return; rolling = true; for (int i = 0; i < 9; i++) { int n; do n = chance.Next(1, 7); while (n == pips); pips = n; Show(); await Task.Delay(40 + 14 * i); } pips = chance.Next(1, 7); Show(); rolling = false; }); return (Mid(roll).With(b => { b.Padding = new Thickness(8); }), Show);
        }

        static int Goal_ => S.WaterGoal > 0 ? S.WaterGoal : 8;
        static int Drunk { get => S.WaterDay == DateTime.Today.ToString("yyyy-MM-dd") ? S.Water : 0; set { S.Water = Math.Max(0, value); S.WaterDay = DateTime.Today.ToString("yyyy-MM-dd"); Settings.Save(); } }
        static (UIElement, Action) Water()
        {
            var dial = new Dial { Thick = 7 }; var n = Mid(Num("", 23)); Action tick = null; var root = Mid(Ui.Stack(Around(dial, 86, Mid(Ui.Stack(n, Mid(Ui.Text("verres d'eau", 10, false, "Fg2"))))), Keys(Key("\uE738", "Un verre de moins", () => { Drunk--; tick(); }), Key("\uE710", "Un verre d'eau", () => { Drunk++; tick(); })).With(k => k.Margin = new Thickness(0, 8, 0, -2))));
            tick = () => { Anim.Say(n, Drunk + "/" + Goal_); dial.Set(Drunk / (double)Goal_, "Accent"); }; return (root, tick);
        }
    }
}
