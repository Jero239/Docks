using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Une notification passée.</summary>
    [DataContract]
    class Past
    {
        [DataMember] public DateTime When;
        [DataMember] public string Title, Text, From, Aumid;
        [DataMember] public byte[] Icon;
        [DataMember] public bool Seen;
        /// <summary>Ce que fait un clic, tant que le dock tourne ; ensuite, un clic ouvre l'application.</summary>
        public Action Click;
        public bool Opens => Click != null || Aumid != null;
        public void Run() { if (Click != null) Click(); else if (Aumid != null) Shell.Open(Apps.AppsFolder + Aumid); }
    }

    /// <summary>
    /// Les notifications des sept derniers jours, y compris celles arrivées pendant un jeu ou en « Ne pas déranger ».
    /// Le fichier est chiffré pour cette session de Windows : ce sont souvent des messages privés.
    /// </summary>
    static class History
    {
        const int Most = 100; static readonly string File_ = Path.Combine(Log.Dir, "notifications.bin");
        static List<Past> all; static Task writing = Task.CompletedTask;
        public static event Action Changed;

        /// <summary>De la plus récente à la plus ancienne.</summary>
        public static IReadOnlyList<Past> All { get { Load(); return all; } }
        public static int Unseen { get { Load(); return all.Count(p => !p.Seen); } }

        public static Past Add(UIElement icon, string title, string text, Action click = null, string from = null, string aumid = null)
        {
            Load(); var p = new Past { When = DateTime.Now, Title = title, Text = text, From = from, Aumid = aumid, Icon = Picture(icon), Click = click };
            all.Insert(0, p); all.RemoveAll(x => x.When < DateTime.Now.AddDays(-7)); if (all.Count > Most) all.RemoveRange(Most, all.Count - Most);
            Save(); return p;
        }
        public static void See(Past p) { if (p == null || p.Seen) return; p.Seen = true; Save(); }
        public static void SeeAll() { if (Unseen == 0) return; foreach (var p in all) p.Seen = true; Save(); }
        public static void Remove(Past p) { Load(); if (all.Remove(p)) Save(); }
        public static void Clear() { Load(); all.Clear(); Save(); }

        static void Load()
        {
            if (all != null) return; all = new List<Past>();
            try
            {
                if (!File.Exists(File_)) return;
                using (var m = new MemoryStream(ProtectedData.Unprotect(File.ReadAllBytes(File_), null, DataProtectionScope.CurrentUser))) all = (List<Past>)new DataContractJsonSerializer(typeof(List<Past>)).ReadObject(m) ?? all;
            }
            catch (Exception e) { Log.Write("Historique des notifications illisible", e); }
        }
        static void Save()
        {
            Changed?.Invoke(); var m = new MemoryStream(); new DataContractJsonSerializer(typeof(List<Past>)).WriteObject(m, all); var data = m.ToArray();
            writing = writing.ContinueWith(_ =>
            {
                try { Directory.CreateDirectory(Log.Dir); var tmp = File_ + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)); if (File.Exists(File_)) File.Replace(tmp, File_, null); else File.Move(tmp, File_); }
                catch (Exception e) { Log.Write("Historique des notifications non enregistré", e); }
            });
        }
        public static void Finish() { try { writing.Wait(2000); } catch (Exception) { } }

        /// <summary>L'icône telle qu'elle était, en image.</summary>
        static byte[] Picture(UIElement e)
        {
            try
            {
                e.Measure(new Size(48, 48)); var s = e.DesiredSize; if (s.Width < 1 || s.Height < 1) return null; e.Arrange(new Rect(s)); e.UpdateLayout();
                var r = VisualTreeHelper.GetDescendantBounds(e); if (r.IsEmpty) return null; var d = new DrawingVisual(); using (var c = d.RenderOpen()) c.DrawRectangle(new VisualBrush(e), null, new Rect(r.Size)); // certains dessins dépassent de leur case
                var b = new RenderTargetBitmap((int)Math.Ceiling(r.Width * 2), (int)Math.Ceiling(r.Height * 2), 192, 192, PixelFormats.Pbgra32); b.Render(d);
                var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); var m = new MemoryStream(); p.Save(m); return m.ToArray();
            }
            catch (Exception x) { Log.Write("Icône d'une notification", x); return null; }
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t; if (d.TotalMinutes < 1) return "à l'instant"; if (d.TotalMinutes < 60) return $"il y a {(int)d.TotalMinutes} min";
            var hour = t.ToString("HH:mm"); return t.Date == DateTime.Today ? hour : t.Date == DateTime.Today.AddDays(-1) ? "hier, " + hour : t.ToString("ddd d MMM, HH:mm", Day.French);
        }

        public static UIElement Panel(PanelWindow w, Func<PanelWindow, UIElement> settings, Func<PanelWindow, UIElement> back)
        {
            var root = new StackPanel { Width = 350 }; var list = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            Button clear = null; clear = Ui.Row("\uE74D", "Tout effacer", () => { Clear(); Fill(); });
            root.Children.Add(Ui.Title("Notifications")); root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Min(520, SystemParameters.WorkArea.Height - 190) });
            root.Children.Add(Ui.Line()); root.Children.Add(clear);
            root.Children.Add(Ui.Row("\uE713", "Choisir les notifications…", () => w.Navigate(x => ControlCenter.Page(x, "Notifications", () => x.Navigate(back), settings))));
            int shown = -1; Fill(); w.Refresh += () => { if (All.Count > 0 && All.Count != shown) Fill(); }; return root;

            void Fill()
            {
                list.Children.Clear(); shown = All.Count; foreach (var p in All) list.Children.Add(Line(p)); SeeAll();
                if (shown == 0) list.Children.Add(Ui.Wrap("Aucune notification pour l'instant.")); clear.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            UIElement Line(Past p)
            {
                var icon = new Image { Width = 34, Height = 34, Margin = new Thickness(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top, Source = p.Icon == null ? null : Clips.Decode(p.Icon) }; RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                var head = new DockPanel(); var when = Ui.Text(Ago(p.When), 11, false, "Fg2"); when.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(when, Dock.Right); head.Children.Add(when); head.Children.Add(Ui.Text(p.From ?? p.Title, p.From == null ? 13 : 11, p.From == null, p.From == null ? "Fg" : "Fg2"));
                TextBlock body = null; if (!string.IsNullOrEmpty(p.Text)) { body = Ui.Wrap(p.Text); body.Margin = new Thickness(0, 1, 0, 0); body.MaxHeight = 50; body.TextTrimming = TextTrimming.CharacterEllipsis; }
                var d = new DockPanel(); d.Children.Add(icon); d.Children.Add(Ui.Stack(head, p.From == null ? null : Ui.Text(p.Title, 13, true), body));
                var b = new Button { Content = d, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 7, 8, 8) }; AutomationProperties.SetName(b, p.Title + ". " + p.Text); AutomationProperties.SetAutomationId(b, "past");
                b.Click += (s, e) => { if (!p.Opens) return; w.Dismiss(); p.Run(); }; b.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Delete) { Remove(p); Fill(); } };
                var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.Children.Add(b);
                var x = Ui.Icon("\uE711", "Effacer", () => { Remove(p); Fill(); }, 10); x.Width = 28; x.Focusable = false; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, 4, 0, 0); Grid.SetColumn(x, 1); g.Children.Add(x); return g;
            }
        }
    }
}
