using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>L'appel en cours : une appli de discussion qui se sert du micro. Windows note lui-même qui l'utilise et depuis quand ; rien n'est lu dans l'appli.</summary>
    class Call
    {
        public string Name, Exe /*null : appli du Microsoft Store*/, Package; public DateTime Since;
        static readonly (string exe, string name)[] apps = { ("Discord", "Discord"), ("DiscordPTB", "Discord"), ("DiscordCanary", "Discord"), ("Vesktop", "Discord"), ("Teams", "Teams"), ("ms-teams", "Teams"), ("Zoom", "Zoom"), ("Skype", "Skype"), ("WhatsApp", "WhatsApp"), ("Telegram", "Telegram"), ("Signal", "Signal") };
        static readonly (string start, string name)[] packages = { ("MSTeams_", "Teams"), ("5319275A.WhatsAppDesktop", "WhatsApp"), ("Microsoft.SkypeApp", "Skype") };

        public static Call Now()
        {
            using (var mic = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone"))
            {
                if (mic == null) return null;
                using (var plain = mic.OpenSubKey("NonPackaged")) foreach (var k in plain?.GetSubKeyNames() ?? new string[0])
                    {
                        var file = k.Substring(k.LastIndexOf('#') + 1); var it = apps.FirstOrDefault(a => file.Equals(a.exe + ".exe", StringComparison.OrdinalIgnoreCase)); if (it.name == null || !(Used(plain, k) is DateTime at)) continue;
                        var running = Process.GetProcessesByName(it.exe); foreach (var p in running) p.Dispose(); if (running.Length > 0) return new Call { Name = it.name, Exe = k.Replace('#', '\\'), Since = at }; // plantée, l'appli resterait notée
                    }
                foreach (var k in mic.GetSubKeyNames()) { var it = packages.FirstOrDefault(a => k.StartsWith(a.start, StringComparison.OrdinalIgnoreCase)); if (it.name != null && Used(mic, k) is DateTime at) return new Call { Name = it.name, Package = k, Since = at }; }
            }
            return null;
        }
        static DateTime? Used(RegistryKey k, string name) { using (var a = k.OpenSubKey(name)) return a?.GetValue("LastUsedTimeStop") is long stop && stop == 0 && a.GetValue("LastUsedTimeStart") is long start && start > 0 ? DateTime.FromFileTimeUtc(start) : (DateTime?)null; }
        public ImageSource Icon() => Exe != null ? Icons.Get(Exe, 96) : null;
        public void Open()
        {
            var w = Exe == null ? null : Running.Windows().FirstOrDefault(x => string.Equals(x.Exe, Exe, StringComparison.OrdinalIgnoreCase)); if (w != null) { Running.Activate(w.Hwnd); return; }
            if (Exe != null) Shell.Open(Exe); // rangée près de l'heure : la relancer la fait revenir
        }
    }

    /// <summary>L'île, en haut de l'écran principal, comme sur iPhone : l'appel en cours, et les fichiers qui arrivent. Elle n'existe que s'il se passe quelque chose, et jamais en jeu.</summary>
    class Island : Window
    {
        const double Wide = 460, Deep = 190, Top_ = 8, Small = 36; static Island open; static DispatcherTimer clock; static int beats;
        static Call call; static Offer offer; static (string path, string from, int many)? got; static DateTime until; static bool failed;

        readonly Border pill = new Border { CornerRadius = new CornerRadius(Small / 2), Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Top_, 0, 0), ClipToBounds = true, BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)) };
        IntPtr hwnd; string shown; bool leaving; Action tell;

        // ------------------------------------------------------------------ Ce qui se passe

        public static void Start() { if (clock != null) return; clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; clock.Tick += (s, e) => Beat(); clock.Start(); }
        static bool reading;
        static async void Beat()
        {
            try
            {
                if (got != null && DateTime.UtcNow > until && open?.IsMouseOver != true) { got = null; Sync(); }
                if (offer != null && offer.Folder != null && DateTime.UtcNow - offer.Last > TimeSpan.FromSeconds(40)) { offer.Stop = true; End(offer); } // le téléphone est parti
                if (beats++ % 2 == 0 && !reading) { reading = true; try { var now = Settings.Current.IslandCalls ? await Task.Run((Func<Call>)Call.Now) : null; bool same = now?.Name == call?.Name && now?.Since == call?.Since; call = now; if (!same) Sync(); } finally { reading = false; } }
                open?.tell?.Invoke();
            }
            catch (Exception e) { Log.Write("Île", e); }
        }
        /// <summary>Un téléphone propose des fichiers.</summary>
        public static void Ask(Offer o) { if (DockWindow.Here == null || DockWindow.Here.InPlay) { o.Reply("jeu"); return; } offer = o; got = null; failed = false; Sync(); Await(o); }
        static async void Await(Offer o) { await Task.Run(() => o.Said.Wait(61000)); if (offer == o && o.Answer != "oui") { offer = null; Sync(); } }
        public static void Moved(Offer o) { if (offer == o) open?.tell?.Invoke(); }
        public static void End(Offer o)
        {
            if (offer != o) return; offer = null; failed = o.Kept < o.Files.Length; var first = o.Paths.FirstOrDefault(p => p != null); if (first == null && o.Stop) { Sync(); return; }
            Got(first, o.Who, o.Kept);
        }
        /// <summary>Des fichiers sont là.</summary>
        public static void Got(string path, string from, int many)
        {
            var past = path == null ? null : History.Add(Toast.Badge("\uE896", "Accent"), many == 1 ? Path.GetFileName(path) : many + " fichiers", "Dans " + Path.GetFileName(Path.GetDirectoryName(path)), () => Explorer.Show(path), from, null);
            if (DockWindow.Here?.InPlay != false) return; if (past != null) History.See(past); got = (path, from, many); until = DateTime.UtcNow.AddSeconds(7); Sync(true);
        }
        public static void Playing(bool on) { if (on && offer != null && offer.Answer == null) { offer.Reply("jeu"); offer = null; } Sync(); }

        static void Sync(bool again = false)
        {
            bool any = (offer != null || got != null || call != null) && DockWindow.Here?.InPlay == false; if (!any) { open?.Leave(); return; }
            if (open == null) open = new Island(); if (again) open.shown = null; open.Draw();
        }

        // ------------------------------------------------------------------ La fenêtre

        Island()
        {
            Title = "Île"; AutomationProperties.SetAutomationId(this, "island"); WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false; ShowActivated = false; Width = Wide; Height = Deep; SetResourceReference(FontFamilyProperty, "Font");
            pill.Width = Small; pill.Height = Small; Content = new Grid { Children = { pill } }; pill.MouseEnter += (s, e) => Sync(); pill.MouseLeave += (s, e) => { if (got != null) until = DateTime.UtcNow.AddSeconds(3); Sync(); }; // en repartant, il n'y a peut-être plus rien à montrer
            hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            Place(); Show(); Place(); Closed += (s, e) => { if (open == this) open = null; };
        }
        void Place() { var b = WinForms.Screen.PrimaryScreen.Bounds; double k = Native.GetDpiForWindow(hwnd) / 96.0; Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, b.Left + (int)((b.Width - Wide * k) / 2), b.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }
        void Leave()
        {
            if (leaving) return; leaving = true; tell = null; IsHitTestVisible = false; pill.Child = null; Size(Small, Small); Anim.Glide(pill, OpacityProperty, 0, 260, 60);
            var end = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Anim.On ? 340 : 1) }; end.Tick += (s, e) => { end.Stop(); if (leaving) Close(); }; end.Start();
        }
        /// <summary>Elle change de taille avec un peu d'élan, et ses coins suivent.</summary>
        void Size(double w, double h) { Anim.Glide(pill, WidthProperty, w, 420, 0, w > pill.Width ? Anim.Spring : null); Anim.Glide(pill, HeightProperty, h, 420, 0, h > pill.Height ? Anim.Spring : null); pill.CornerRadius = new CornerRadius(h > 60 ? 30 : h / 2); }

        void Draw()
        {
            if (leaving) { leaving = false; IsHitTestVisible = true; Anim.Glide(pill, OpacityProperty, 1, 120); shown = null; } Place();
            bool over = pill.IsMouseOver; var what = offer != null ? offer.Answer == null ? "ask" : "take" : got != null ? "got" : over ? "call" : "call-small"; if (what == shown) { tell?.Invoke(); return; }
            shown = what; tell = null; FrameworkElement view; double w, h;
            switch (what)
            {
                case "ask": (view, w, h) = (Asking(offer), 400, 132); break;
                case "take": (view, w, h) = (Taking(offer), 250, 52); break;
                case "got": (view, w, h) = (Arrived(got.Value), 360, 76); break;
                case "call": (view, w, h) = (Talking(call), 340, 76); break;
                default: (view, w, h) = (Quiet(call), 144, Small); break;
            }
            view = new Grid { Children = { view } }; view.Width = w - 2; view.Height = h - 2; view.HorizontalAlignment = HorizontalAlignment.Center; view.VerticalAlignment = VerticalAlignment.Center; pill.Child = view; Size(w, h); if (Anim.On) { view.Opacity = 0; Anim.Glide(view, OpacityProperty, 1, 260, 90); }
            AutomationProperties.SetItemStatus(this, what); tell?.Invoke();
        }

        // ------------------------------------------------------------------ Les dessins : toujours du blanc sur du noir, même en clair

        static readonly Brush soft = Still("#98989F"), green = Still("#30D158"), red = Still("#FF453A"), grey = Still("#3A3A3C"), blue = Still("#0A84FF"); static Brush Still(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
        static TextBlock Text(string t, double size = 13, bool bold = false, Brush color = null) { var b = Ui.Text(t, size, bold); b.Foreground = color ?? Brushes.White; b.TextTrimming = TextTrimming.CharacterEllipsis; return b; }
        static Button Round(string glyph, string name, string id, Action click) { var g = Ui.Glyph(glyph, 16); g.Foreground = Brushes.White; return Bare(g, name, id, click, 42, 42, grey); }
        static Button Pill(string text, string id, Action click, Brush back) => Bare(Text(text, 13, true).With(t => t.Margin = new Thickness(16, 0, 16, 0)), text, id, click, double.NaN, 34, back);
        static Button Bare(FrameworkElement face, string name, string id, Action click, double w, double h, Brush back)
        {
            var b = new Button { Content = face, Style = (Style)Application.Current.Resources["Slab"], Tag = new CornerRadius(h / 2), Width = w, Height = h, Background = back, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); b.Click += (s, e) => { e.Handled = true; click(); }; return b;
        }
        static Image Picture(double size, Func<ImageSource> read)
        {
            var i = new Image { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Load(); return i;
            async void Load() { try { i.Source = await Task.Run(read); } catch (Exception e) { Log.Write("Image de l'île", e); } }
        }
        static FrameworkElement Line(FrameworkElement left, FrameworkElement middle, params FrameworkElement[] right)
        {
            var d = new DockPanel { Margin = new Thickness(16, 0, 16, 0) }; left.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(left); foreach (var r in right.Reverse()) { DockPanel.SetDock(r, Dock.Right); r.Margin = new Thickness(8, 0, 0, 0); d.Children.Add(r); } middle.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(middle); return d;
        }
        static string Long(DateTime since) { var t = DateTime.UtcNow - since; if (t < TimeSpan.Zero) t = TimeSpan.Zero; return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}"; }

        FrameworkElement Quiet(Call c)
        {
            var time = Text("", 13, true, green); time.HorizontalAlignment = HorizontalAlignment.Right; var cut = Ui.Glyph("\uF781", 13); cut.Foreground = red; cut.HorizontalAlignment = HorizontalAlignment.Left; cut.Margin = new Thickness(28, 0, 0, 0); var pic = Picture(20, c.Icon); pic.HorizontalAlignment = HorizontalAlignment.Left;
            var g = new Grid { Children = { new Grid { Margin = new Thickness(12, 0, 14, 0), Children = { pic, cut, time } } }, Background = Brushes.Transparent }; AutomationProperties.SetAutomationId(time, "island-time");
            tell = () => { if (call == null) return; time.Text = Long(call.Since); cut.Visibility = Audio.HasMic && Audio.MicMuted ? Visibility.Visible : Visibility.Collapsed; }; return g;
        }
        FrameworkElement Talking(Call c)
        {
            var time = Text("", 13, false, green); AutomationProperties.SetAutomationId(time, "island-time"); var mic = Round("\uE720", "Couper le micro", "island-mic", () => { Audio.MicMuted = !Audio.MicMuted; tell?.Invoke(); }); mic.IsEnabled = Audio.HasMic; void Go() { call?.Open(); }
            var back = Round("\uE8A7", "Revenir à " + c.Name, "island-back", Go); var texts = Ui.Stack(Text(c.Name, 15, true), time); var line = Line(Picture(40, c.Icon), texts, mic, back); var g = new Grid { Background = Brushes.Transparent, Children = { line } }; g.MouseLeftButtonUp += (s, e) => Go();
            tell = () => { if (call == null) return; time.Text = Long(call.Since); bool cut = Audio.HasMic && Audio.MicMuted; ((TextBlock)mic.Content).Text = cut ? "\uF781" : "\uE720"; ((TextBlock)mic.Content).Foreground = cut ? red : Brushes.White; mic.Background = cut ? Brushes.White : grey; AutomationProperties.SetName(mic, cut ? "Remettre le micro" : "Couper le micro"); }; return g;
        }

        static string What(Offer o) => o.Files.Length == 1 ? o.Files[0].name : o.Files.Length + " fichiers";
        static FrameworkElement Face(Offer o, double size)
        {
            if (o.Picture != null)
                try
                {
                    // Tournée et réduite par le téléphone ; sa taille est revue ici avant d'être lue.
                    var head = BitmapDecoder.Create(new MemoryStream(o.Picture), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; if (head.PixelWidth <= 640 && head.PixelHeight <= 640) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(o.Picture); b.EndInit(); b.Freeze(); return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 5), Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }, VerticalAlignment = VerticalAlignment.Center }; }
                }
                catch (Exception e) { Log.Write("Image proposée par le téléphone", e); }
            var g = Ui.Glyph("\uE8EA", size * .5); g.Foreground = Brushes.White; return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 5), Background = grey, Child = g, VerticalAlignment = VerticalAlignment.Center };
        }
        FrameworkElement Asking(Offer o)
        {
            var no = Pill("Refuser", "island-no", () => o.Reply("non"), grey); var yes = Pill("Accepter", "island-yes", () => { o.Folder = DockWindow.Downloads; o.Last = DateTime.UtcNow; o.Reply("oui"); Draw(); }, blue); no.Width = yes.Width = double.NaN; no.HorizontalAlignment = yes.HorizontalAlignment = HorizontalAlignment.Stretch;
            var two = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(16, 0, 16, 16), VerticalAlignment = VerticalAlignment.Bottom }; no.Margin = new Thickness(0, 0, 5, 0); yes.Margin = new Thickness(5, 0, 0, 0); two.Children.Add(no); two.Children.Add(yes);
            var top = Line(Face(o, 48), Ui.Stack(Text(What(o), 15, true), Text(o.Who + "  ·  " + FileSize(o.Total), 13, false, soft))); top.VerticalAlignment = VerticalAlignment.Top; top.Margin = new Thickness(16, 16, 16, 0); return new Grid { Children = { top, two } };
        }
        FrameworkElement Taking(Offer o)
        {
            var part = Text("", 13, true); part.MinWidth = 38; part.TextAlignment = TextAlignment.Right; part.VerticalAlignment = VerticalAlignment.Center; const double Bar = 92; var fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = blue, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            var bar = new Grid { Width = Bar, HorizontalAlignment = HorizontalAlignment.Left, Children = { new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = grey }, fill } }; var stop = Round("\uE711", "Arrêter", "island-stop", () => { o.Stop = true; End(o); }); stop.Width = stop.Height = 28; stop.Tag = new CornerRadius(14); ((TextBlock)stop.Content).FontSize = 11;
            tell = () => { double p = o.Total > 0 ? Math.Min(1, o.Done / (double)o.Total) : 0; part.Text = Math.Round(p * 100) + " %"; Anim.Glide(fill, WidthProperty, p * Bar, 160); }; return Line(Face(o, 30), bar, part, stop);
        }
        FrameworkElement Arrived((string path, string from, int many) x)
        {
            bool none = x.path == null; var name = none ? "Rien n'est arrivé" : x.many == 1 ? Path.GetFileName(x.path) : x.many + " fichiers"; var pic = none ? (FrameworkElement)Ui.Glyph("\uE783", 26).With(g => g.Foreground = red) : Picture(44, () => Icons.Preview(x.path, 96)); var sub = failed && !none ? "L'envoi s'est arrêté" : x.from;
            var texts = Ui.Stack(Text(name, 15, true), Text(sub, 13, false, failed ? red : soft)); if (none) return Line(pic, texts); return Line(pic, texts, Pill(x.many == 1 ? "Ouvrir" : "Voir", "island-open", () => { got = null; Sync(); if (x.many == 1) DockWindow.Here.OpenFile(x.path); else Explorer.Show(x.path); }, blue));
        }
        public static string FileSize(long n) => n < 1000 ? n + " o" : n < 1000000 ? Math.Round(n / 1e3) + " ko" : n < 1e9 ? (n / 1e6).ToString(n < 1e7 ? "0.0" : "0", Day.French) + " Mo" : (n / 1e9).ToString("0.0", Day.French) + " Go";
    }
}
