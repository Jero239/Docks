using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Path = System.IO.Path;

namespace Docks
{
    /// <summary>Le jeu en cours : ce qui remplit l'écran, ou que Windows connaît comme un jeu, même dans une fenêtre.</summary>
    static class Playing
    {
        static IntPtr seen; static bool known; static DateTime last = DateTime.MinValue; static HashSet<string> games; static DateTime read;
        /// <summary>Secondes où l'on compte encore comme en jeu : le temps de garder un moment après l'avoir quitté. Les essais le raccourcissent.</summary>
        static readonly int Lasts = int.TryParse(Environment.GetEnvironmentVariable("DOCKS_JEU"), out var n) ? n : 120;
        public static bool Near => (DateTime.UtcNow - last).TotalSeconds < Lasts;

        /// <summary>Appelé chaque seconde.</summary>
        public static void Tick()
        {
            var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) return; if (h != seen) { seen = h; known = Known(h); }
            if (known || Running.Fullscreen(h)) last = DateTime.UtcNow;
        }
        /// <summary>Le nom et le programme du jeu devant ; null si ce n'en est pas un.</summary>
        public static Spent Now()
        {
            var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero || !Running.Fullscreen(h) && !Known(h)) return null;
            Native.GetWindowThreadProcessId(h, out var pid); return ScreenTime.Look(h, pid);
        }
        static bool Known(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out var pid); var exe = pid == 0 ? null : Running.ExeOf(pid); if (exe == null) return false;
            if (games == null || (DateTime.UtcNow - read).TotalMinutes > 1) { read = DateTime.UtcNow; games = Read(); } return games.Contains(exe);
        }
        /// <summary>Les jeux que Windows a déjà reconnus, pour sa propre barre de jeu.</summary>
        static HashSet<string> Read()
        {
            var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                    foreach (var n in k?.GetSubKeyNames() ?? new string[0]) using (var g = k.OpenSubKey(n)) if (g?.GetValue("MatchedExeFullPath") is string s && s != "") all.Add(s);
            }
            catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException) { Log.Write("Jeux connus de Windows", e); }
            return all;
        }
    }

    /// <summary>Une vidéo gardée.</summary>
    class Reel
    {
        public string Path, Stamp, Game /*null : hors d'un jeu*/, Title, Note; public DateTime When; public long Bytes; public TimeSpan Length; public BitmapSource Image;
        static readonly Regex Ours = new Regex(@"^(?:(?<what>Écran \d+), |(?<what>Dernières secondes|Enregistrement) )?\d{4}-\d\d-\d\d à \d\d\.\d\d\.\d\d(?: \((?<copy>coupe|Discord)\))?(?: \d+)?", RegexOptions.Compiled);
        public Reel(FileInfo f, string root)
        {
            Path = f.FullName; Bytes = f.Length; When = f.LastWriteTime; Stamp = f.LastWriteTimeUtc.Ticks + "|" + f.Length; Game = string.Equals(f.DirectoryName, root, StringComparison.OrdinalIgnoreCase) ? null : f.Directory.Name;
            var name = System.IO.Path.GetFileNameWithoutExtension(f.Name); var m = Ours.Match(name); bool auto = m.Success && m.Length == name.Length; var day = Say(When);
            var copy = auto ? m.Groups["copy"].Value : ""; Title = copy == "coupe" ? "Coupe" : copy != "" ? "Pour " + copy : auto ? day : name; Note = string.Join("  ·  ", new[] { auto && copy == "" ? m.Groups["what"].Value.StartsWith("Écran") ? m.Groups["what"].Value : "" : day, $"{Math.Max(.1, Bytes / 1e6):0.0} Mo" }.Where(x => x != ""));
        }
        static string Say(DateTime t) { int d = (DateTime.Today - t.Date).Days; return (d == 0 ? "Aujourd'hui" : d == 1 ? "Hier" : t.ToString(t.Year == DateTime.Today.Year ? "d MMMM" : "d MMMM yyyy", Day.French)) + t.ToString(" à HH:mm", Day.French); }
    }

    /// <summary>L'application Clips : toutes les vidéos gardées, rangées par jeu ; on les regarde, on les coupe et on les partage.</summary>
    class Reels : Pane
    {
        static Settings S => Settings.Current; static Reels open; const double Pad = 22, Between = 16, Least = 224;
        /// <summary>Où vont les vidéos ; un dossier par jeu dedans.</summary>
        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Enregistrements");
        /// <summary>Le dossier de ce jeu, créé au besoin.</summary>
        public static string Folder(Spent game)
        {
            var n = game == null ? "" : new string(game.Name.Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim().TrimEnd('.'); if (n.Length > 60) n = n.Substring(0, 60).Trim();
            if (n != "" && game.Path != null) { S.Games = S.Games ?? new Dictionary<string, string>(); if (!S.Games.TryGetValue(n, out var had) || had != game.Path) { S.Games[n] = game.Path; Settings.Save(); } }
            return Directory.CreateDirectory(Path.Combine(Root, n)).FullName;
        }

        /// <summary>L'ouvre, la ramène devant, ou la réduit si elle y est déjà.</summary>
        public static void Open(DockWindow dock)
        {
            if (open == null) { open = new Reels(dock); open.Appear(1040, 680); } else if (Native.GetForegroundWindow() == open.Handle) Moves.Minimize(open.Handle); else open.Come();
        }
        /// <summary>L'ouvre sur cette vidéo.</summary>
        public static void Show(DockWindow dock, string path)
        {
            if (open == null) { open = new Reels(dock); open.wish = path; open.Appear(1040, 680); } else { open.Come(); open.wish = path; } open.Load();
        }
        protected override bool Full { get => S.ReelsFull; set => S.ReelsFull = value; }

        List<Reel> all = new List<Reel>(); string game /*"" : tout ; null : hors d'un jeu*/ = ""; string wish; bool loaded; int turn;
        readonly StackPanel games = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }; readonly TextBlock title = Ui.Text("", 22, true), none = Ui.Text("Aucune vidéo", 15, false, "Fg2"); readonly Grid page = new Grid();
        readonly DockPanel shelf = new DockPanel(); readonly WrapPanel wall = new WrapPanel { Margin = new Thickness(Pad, 0, Pad - Between, Pad), VerticalAlignment = VerticalAlignment.Top }; readonly ScrollViewer view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        FileSystemWatcher watch; readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; Cinema film; double wide;

        Reels(DockWindow dock) : base(dock, "Clips", "reels", "reels-", 214)
        {
            MinWidth = 760; MinHeight = 520; Icon = Mark;
            var side = new Border { Padding = new Thickness(0, 44, 0, 0), Child = new ScrollViewer { Content = games, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };
            title.Margin = new Thickness(Pad, 0, 14, 0); AutomationProperties.SetAutomationId(title, "reels-title");
            var bar = new DockPanel { Height = 60 }; var tools = Ui.Bunch(Tool("\uE8B7", "Ouvrir le dossier", "folder", () => dock.OpenFile(Directory.CreateDirectory(game == "" || game == null ? Root : Path.Combine(Root, game)).FullName)), Tool("\uE713", "Réglages", "settings", () => Prefs.Open(dock, "keys")));
            tools.Margin = new Thickness(0, 0, Pad, 0); DockPanel.SetDock(tools, Dock.Right); bar.Children.Add(tools); bar.Children.Add(title); DockPanel.SetDock(bar, Dock.Top); shelf.Children.Add(bar);
            view.Content = wall; none.HorizontalAlignment = HorizontalAlignment.Center; none.IsHitTestVisible = false; var middle = new Grid(); middle.Children.Add(view); middle.Children.Add(none); shelf.Children.Add(middle); page.Children.Add(shelf); Frame(side, page);
            view.SizeChanged += (s, e) => Fit(); view.ScrollChanged += (s, e) => { if (e.ViewportWidthChange != 0) Fit(); /* la barre de défilement vient de prendre sa place */ if (view.VerticalOffset > view.ScrollableHeight - 400) More(); }; soon.Tick += (s, e) => { soon.Stop(); Load(); };
            PreviewKeyDown += (s, e) =>
            {
                if (Keyboard.FocusedElement is TextBox) return;
                if (e.Key == Key.Escape || e.Key == Key.BrowserBack) { e.Handled = true; if (film != null) Back(); else if (e.Key == Key.Escape) Close(); } else if (e.Key == Key.F5) Load(); else if (film != null) e.Handled = film.Press(e.Key);
            };
            PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1 && film != null) { e.Handled = true; Back(); } };
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) film?.Play(false); };
            Closed += (s, e) => { open = null; turn++; soon.Stop(); watch?.Dispose(); watch = null; film?.Stop(); film = null; }; Loaded += (s, e) => { Watch(); if (!loaded) Load(); };
        }
        public static Button Tool(string glyph, string name, string id, Action click) { var b = Ui.Icon(glyph, name, click, 14); b.Focusable = false; b.ToolTip = name; AutomationProperties.SetAutomationId(b, "reels-" + id); WindowChrome.SetIsHitTestVisibleInChrome(b, true); return b; }

        // ------------------------------------------------------------------ Ce qu'il y a

        void Watch()
        {
            try
            {
                Directory.CreateDirectory(Root); var w = new FileSystemWatcher(Root, "*.*") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                void Tell() => Dispatcher.BeginInvoke(new Action(() => { soon.Stop(); soon.Start(); })); w.Created += (s, e) => Tell(); w.Deleted += (s, e) => Tell(); w.Renamed += (s, e) => Tell(); w.Changed += (s, e) => Tell(); w.EnableRaisingEvents = true; watch = w;
            }
            catch (Exception e) { Log.Write("Dossier des vidéos", e); }
        }
        async void Load()
        {
            loaded = true; int me = ++turn; var had = all.ToDictionary(r => r.Path, StringComparer.OrdinalIgnoreCase); bool busy = false;
            var l = await Task.Run(() =>
            {
                var got = new List<Reel>();
                try
                {
                    var root = Root; if (!Directory.Exists(root)) return got;
                    foreach (var f in new[] { root }.Concat(Directory.GetDirectories(root)).SelectMany(d => new DirectoryInfo(d).GetFiles("*.mp4")))
                    {
                        if (f.Name.StartsWith(Cinema.Draft)) continue; try { using (f.Open(FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) { } } catch (IOException) { busy = true; continue; } // encore en train de s'écrire
                        var r = new Reel(f, root); got.Add(had.TryGetValue(r.Path, out var old) && old.Stamp == r.Stamp ? old : r);
                    }
                }
                catch (Exception e) { Log.Write("Lecture des vidéos", e); }
                return got.OrderByDescending(r => r.When).ToList();
            });
            if (me != turn) return; if (busy) { soon.Stop(); soon.Start(); }
            bool same = l.SequenceEqual(all) && wall.Children.Count > 0; all = l; if (game != "" && !all.Any(r => r.Game == game)) game = "";
            if (!same) { Games_(); Wall(); }
            if (wish != null && all.FirstOrDefault(r => Same(r.Path, wish)) is Reel want) { wish = null; Watch_(want); }
            else if (film != null && !all.Any(r => Same(r.Path, film.Path)) && !busy) Back();
        }
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>La colonne : tout, puis chaque jeu.</summary>
        void Games_()
        {
            games.Children.Clear(); Add("", "Tous les clips", () => Ui.Glyph("\uE8B2", 15)); var by = all.Where(r => r.Game != null).GroupBy(r => r.Game).OrderByDescending(g => g.Max(r => r.When)).ToList(); if (by.Count == 0) return;
            if (all.Any(r => r.Game == null)) Add(null, "Bureau", () => Ui.Glyph("\uE7F4", 15)); games.Children.Add(Ui.Text("Jeux", 11, true, "Fg2").With(t => t.Margin = new Thickness(8, 12, 8, 4)));
            foreach (var g in by) Add(g.Key, g.Key, () => S.Games != null && S.Games.TryGetValue(g.Key, out var p) ? (FrameworkElement)ScreenTime.Face(new Spent { Path = p }, 20) : Ui.Glyph("\uE7FC", 15));
            void Add(string id, string name, Func<FrameworkElement> face)
            {
                bool on = id == game && film == null || film != null && id == film.Of; var d = new DockPanel(); var sign = face(); sign.VerticalAlignment = VerticalAlignment.Center; var box = new Border { Width = 22, Child = sign, Margin = new Thickness(0, 0, 9, 0) }; d.Children.Add(box);
                var n = Ui.Text(all.Count(r => id == "" || r.Game == id).ToString(), 12, false, "Fg2"); n.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); d.Children.Add(Ui.Text(name, 13, on));
                var b = new Button { Content = d, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 10, 5), MinHeight = 34, Margin = new Thickness(0, 0, 0, 2), ToolTip = name.Length > 18 ? name : null }; if (on) b.SetResourceReference(BackgroundProperty, "FillHover");
                AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, "reels-game"); AutomationProperties.SetItemStatus(b, on ? "affiché" : ""); b.Click += (s, e) => { bool other = game != id || film != null; game = id; if (film != null) Back(); else { Games_(); Wall(); } if (other) { view.ScrollToTop(); Anim.Cascade(wall, 0, 14); } }; games.Children.Add(b);
            }
        }
        IEnumerable<Reel> Chosen => all.Where(r => game == "" || r.Game == game);

        // ------------------------------------------------------------------ La grille

        void Wall()
        {
            title.Text = game == "" ? "Tous les clips" : game ?? "Bureau"; wall.Children.Clear(); none.Visibility = Chosen.Any() ? Visibility.Collapsed : Visibility.Visible; More();
        }
        /// <summary>Les vidéos suivantes : seulement quand on arrive près du bas.</summary>
        void More() { foreach (var r in Chosen.Skip(wall.Children.Count).Take(24).ToList()) wall.Children.Add(Card(r)); Fit(); }
        void Fit()
        {
            double w = view.ViewportWidth - 2 * Pad + Between; if (w < Least) return; wide = Math.Floor(w / Math.Max(1, Math.Floor(w / (Least + Between)))) - Between;
            foreach (FrameworkElement c in wall.Children) { c.Width = wide; ((FrameworkElement)((Panel)((Button)c).Content).Children[0]).Height = Math.Round(wide * 9 / 16); }
        }
        Button Card(Reel r)
        {
            var pic = new Rectangle { RadiusX = Metric.Card, RadiusY = Metric.Card }; pic.SetResourceReference(Shape.FillProperty, "Fill"); var edge = new Rectangle { RadiusX = Metric.Card, RadiusY = Metric.Card, StrokeThickness = 1 }; edge.SetResourceReference(Shape.StrokeProperty, "Track");
            var time = Ui.Text("", 11, true); time.Foreground = Brushes.White; var tag = new Border { Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(8), Child = time, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
            var go = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), Child = Ui.Glyph("\uE768", 17).With(g => g.Foreground = Brushes.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
            var top = new Grid(); foreach (var e in new UIElement[] { pic, edge, go, tag }) top.Children.Add(e);
            var name = Ui.Text(r.Title, 13, true); name.Margin = new Thickness(2, 8, 2, 0); var note = Ui.Text(string.Join("  ·  ", new[] { game == "" ? r.Game : null, r.Note }.Where(x => !string.IsNullOrEmpty(x))), 12, false, "Fg2"); note.Margin = new Thickness(2, 2, 2, 0);
            var b = new Button { Content = Ui.Stack(top, name, note), Style = (Style)Application.Current.Resources["Bare"], Margin = new Thickness(0, 0, Between, Between + 4), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetName(b, r.Title); AutomationProperties.SetAutomationId(b, "reels-clip"); AutomationProperties.SetHelpText(b, r.Path);
            b.MouseEnter += (s, e) => Anim.Glide(go, OpacityProperty, 1, 140); b.MouseLeave += (s, e) => Anim.Glide(go, OpacityProperty, 0, 200); b.Click += (s, e) => Watch_(r);
            Point? press = null; b.PreviewMouseLeftButtonDown += (s, e) => press = e.GetPosition(this);
            b.PreviewMouseMove += (s, e) => { if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press.Value).Length < 6) return; press = null; b.ReleaseMouseCapture(); Dragging.File(this, r.Path, r.Image, DragDropEffects.Copy); };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Menu(r); }; Paint(); return b;

            async void Paint()
            {
                try { if (r.Image == null) r.Image = await Task.Run(() => { var (img, real) = Icons.Look(r.Path, 512); return real ? img : null; }); if (r.Image != null) { pic.Fill = new ImageBrush(r.Image) { Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); } } catch (Exception e) { Log.Write("Vignette de vidéo", e); }
                try { if (r.Length == TimeSpan.Zero) r.Length = (await (await StorageFile.GetFileFromPathAsync(r.Path)).Properties.GetVideoPropertiesAsync()).Duration; } catch (Exception e) { Log.Write("Durée de vidéo", e); }
                if (r.Length > TimeSpan.Zero) { time.Text = RecordBar.Length(r.Length); tag.Visibility = Visibility.Visible; }
            }
        }
        void Menu(Reel r)
        {
            PanelWindow.AtMouse(w => Ui.Menu(w, ("Regarder", () => Watch_(r)), (null, null), ("Copier", () => Shots.CopyFile(r.Path)), ("Alléger pour Discord", () => { Watch_(r); film?.Light(); }), ("Montrer dans le dossier", () => Where(r.Path)), (null, null), ("Mettre à la corbeille", () => Bin(r.Path))));
        }
        public void Where(string path) { if (S.Files) Finder.Open(dock, Path.GetDirectoryName(path), path); else Shell.Open("explorer.exe", "/select,\"" + path + "\""); }
        public void Bin(string path) { if (film != null) Back(); if (File.Exists(path)) Trash.Put(new[] { path }); }

        // ------------------------------------------------------------------ Une vidéo

        void Watch_(Reel r)
        {
            film?.Stop(); if (film != null) page.Children.Remove(film); film = new Cinema(this, r); shelf.Visibility = Visibility.Hidden; page.Children.Add(film); Games_(); Anim.Enter(film, 0, 14); Focus(); film.Play(true);
        }
        public void Back()
        {
            if (film == null) return; film.Stop(); page.Children.Remove(film); film = null; shelf.Visibility = Visibility.Visible; Games_(); Wall(); Anim.Enter(shelf, 0, -8, 240);
        }
        /// <summary>Le nouveau fichier prend la place de celui qu'on regarde.</summary>
        public void Next(string path) { wish = path; Load(); }

        // ------------------------------------------------------------------ L'icône : une image et ses deux poignées

        public static readonly ImageSource Mark = Draw();
        static ImageSource Draw()
        {
            var fill = new LinearGradientBrush(Color.FromRgb(0xFF, 0xB3, 0x40), Color.FromRgb(0xFF, 0x3B, 0x5C), 60); var ink = new LinearGradientBrush(Color.FromRgb(0xFF, 0x8A, 0x3C), Color.FromRgb(0xFF, 0x45, 0x58), 60);
            var g = new DrawingGroup(); g.Children.Add(new GeometryDrawing(fill, null, new RectangleGeometry(new Rect(0, 0, 64, 64), 15, 15)));
            g.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(11, 17, 42, 30), 8, 8))); g.Children.Add(new GeometryDrawing(ink, null, Geometry.Parse("M27.6,25.4 A1.5,1.5 0 0 1 29.9,24.1 L39.2,30.7 A1.6,1.6 0 0 1 39.2,33.3 L29.9,39.9 A1.5,1.5 0 0 1 27.6,38.6 Z")));
            foreach (var x in new[] { 16.0, 45.4 }) g.Children.Add(new GeometryDrawing(ink, null, new RectangleGeometry(new Rect(x, 26, 2.6, 12), 1.3, 1.3)));
            var i = new DrawingImage(g); i.Freeze(); return i;
        }
    }

    /// <summary>Une vidéo en grand, avec sa pellicule : les deux poignées choisissent ce qu'on garde.</summary>
    class Cinema : DockPanel
    {
        /// <summary>Le début du nom d'un fichier pas encore fini.</summary>
        public const string Draft = "~clip ";
        const double High = 52, Grip = 14; const long Discord = 9_600_000; // il refuse au-delà de 10 Mo
        readonly Reels home; readonly Reel reel; public string Path => reel.Path; public string Of => reel.Game;
        readonly MediaElement m = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true, Volume = 1, Stretch = Stretch.Uniform }; readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        readonly TextBlock glyph = Ui.Glyph("\uE769", 18), time = Ui.Text("0:00", 12, false, "Fg2"), wait = Ui.Text("", 13, false, "Fg2"); readonly Grid head = new Grid(); readonly Button cut, light;
        readonly Grid strip = new Grid { Height = High, Background = Brushes.Transparent, ClipToBounds = false }; readonly UniformGrid_ shots = new UniformGrid_(); readonly Border frame = new Border { BorderThickness = new Thickness(Grip, 3, Grip, 3), CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left }, before = Dim(), after = Dim(), needle = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -3, 0, -3), BorderThickness = new Thickness(.5), BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)) };
        double length, from, to; bool playing, gone, working; int held /*1 début, 2 fin, 3 lecture*/; bool again;
        class UniformGrid_ : System.Windows.Controls.Primitives.UniformGrid { }
        static Border Dim() { var b = new Border { HorizontalAlignment = HorizontalAlignment.Left, Opacity = .72, IsHitTestVisible = false }; b.SetResourceReference(Border.BackgroundProperty, "Bubble"); return b; }

        public Cinema(Reels home, Reel r)
        {
            this.home = home; reel = r;
            var bar = new DockPanel { Height = 60, Margin = new Thickness(16, 0, 22, 0) }; var back = Ui.Bunch(Reels.Tool("\uE76B", "Retour", "back", home.Back)); bar.Children.Add(back);
            var tools = Ui.Bunch(Reels.Tool("\uE8AC", "Renommer", "rename", Rename), Reels.Tool("\uE8C8", "Copier la vidéo", "copy", () => Shots.CopyFile(Path)), Reels.Tool("\uE838", "Montrer dans le dossier", "where", () => home.Where(Path)), Reels.Tool("\uE74D", "Mettre à la corbeille", "drop", () => home.Bin(Path))); DockPanel.SetDock(tools, Dock.Right); bar.Children.Add(tools);
            head.Margin = new Thickness(14, 0, 14, 0); bar.Children.Add(head); Name_(); SetDock(bar, Dock.Top); Children.Add(bar);

            var play = Ui.Icon("\uE769", "Lecture ou pause", () => Play(!playing)); play.Content = glyph; play.Focusable = false; play.Width = 44; play.Margin = new Thickness(0, 0, 8, 0); AutomationProperties.SetAutomationId(play, "reels-play"); AutomationProperties.SetAutomationId(time, "reels-time");
            cut = Ui.Pill("Enregistrer la coupe", Cut, "Accent"); cut.Focusable = false; cut.Visibility = Visibility.Collapsed; cut.Margin = new Thickness(8, 0, 0, 0); AutomationProperties.SetAutomationId(cut, "reels-cut"); light = Ui.Pill("Alléger pour Discord", Light); light.Focusable = false; AutomationProperties.SetAutomationId(light, "reels-light"); light.Visibility = reel.Bytes > Discord ? Visibility.Visible : Visibility.Collapsed;
            wait.Margin = new Thickness(0, 0, 12, 0); AutomationProperties.SetAutomationId(wait, "reels-wait"); var end = new StackPanel { Orientation = Orientation.Horizontal, Children = { wait, light, cut }, VerticalAlignment = VerticalAlignment.Center }; var foot = new DockPanel { Height = 40, Margin = new Thickness(0, 10, 0, 0), LastChildFill = false }; foot.Children.Add(play); foot.Children.Add(time); SetDock(end, Dock.Right); foot.Children.Add(end);

            shots.Rows = 1; var film = new Border { CornerRadius = new CornerRadius(9), Child = shots, Margin = new Thickness(Grip, 3, Grip, 3) }; film.SetResourceReference(Border.BackgroundProperty, "Fill"); shots.ClipToBounds = true;
            frame.Child = Grips(); frame.SetResourceReference(Border.BorderBrushProperty, "Track"); foreach (var e in new UIElement[] { film, before, after, frame, needle }) strip.Children.Add(e); needle.IsHitTestVisible = false; strip.Margin = new Thickness(0, 14, 0, 0); var reach = new UserControl { Content = strip, Focusable = false, IsTabStop = false }; AutomationProperties.SetName(reach, "Pellicule"); AutomationProperties.SetAutomationId(reach, "reels-strip");
            strip.SizeChanged += (s, e) => Lay(); strip.MouseLeftButtonDown += Down; strip.MouseMove += (s, e) => { if (held != 0) Move(e.GetPosition(strip).X); else strip.Cursor = At(e.GetPosition(strip).X) == 3 ? Cursors.Arrow : Cursors.SizeWE; }; strip.MouseLeftButtonUp += (s, e) => strip.ReleaseMouseCapture(); strip.LostMouseCapture += (s, e) => { if (held == 0) return; held = 0; Play(again); };

            var under = Ui.Stack(reach, foot); under.Margin = new Thickness(22, 0, 22, 14); SetDock(under, Dock.Bottom); Children.Add(under);
            m.HorizontalAlignment = HorizontalAlignment.Center; m.VerticalAlignment = VerticalAlignment.Center; var stage = new Grid { Background = Brushes.Transparent, Margin = new Thickness(22, 0, 22, 0) }; stage.Children.Add(m); m.SizeChanged += (s, e) => m.Clip = new RectangleGeometry(new Rect(m.RenderSize), Metric.Card, Metric.Card); stage.MouseLeftButtonUp += (s, e) => Play(!playing); Children.Add(stage);

            m.MediaOpened += (s, e) => { if (gone || !m.NaturalDuration.HasTimeSpan) return; length = m.NaturalDuration.TimeSpan.TotalSeconds; from = 0; to = length; Lay(); Frames(); };
            m.MediaEnded += (s, e) => { m.Position = TimeSpan.FromSeconds(from); Play(false); }; m.MediaFailed += (s, e) => { if (gone) return; Log.Write("Clips : lecture impossible, " + e.ErrorException?.GetType().Name); Play(false); wait.Text = "Lecture impossible"; };
            tick.Tick += (s, e) => { if (length <= 0) return; double at = m.Position.TotalSeconds; if (playing && held == 0 && at >= to - .02 && to < length) { m.Position = TimeSpan.FromSeconds(from); Play(false); } Mark(); }; m.Source = new Uri(reel.Path); tick.Start();
        }
        UIElement Grips()
        {
            // Un petit trait au milieu de chaque poignée, dans l'épaisseur du cadre.
            Border Line(HorizontalAlignment a) => new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), HorizontalAlignment = a, Margin = a == HorizontalAlignment.Left ? new Thickness(-(Grip + 3) / 2, 0, 0, 0) : new Thickness(0, 0, -(Grip + 3) / 2, 0) };
            return new Grid { Children = { Line(HorizontalAlignment.Left), Line(HorizontalAlignment.Right) } };
        }
        public void Stop() { gone = true; tick.Stop(); m.Close(); }
        public void Play(bool go)
        {
            if (gone) return; playing = go; glyph.Text = go ? "\uE769" : "\uE768"; if (go) { double at = m.Position.TotalSeconds; if (length > 0 && (at >= to - .05 || at < from - .05)) m.Position = TimeSpan.FromSeconds(from); m.Play(); } else m.Pause();
        }
        public bool Press(Key k)
        {
            double at = m.Position.TotalSeconds; if (k == Key.Space) { Play(!playing); return true; } if (k == Key.Delete) { home.Bin(Path); return true; }
            if (k == Key.Left || k == Key.Right) { if (length > 0) m.Position = TimeSpan.FromSeconds(Math.Max(0, Math.Min(length - .05, at + (k == Key.Left ? -1 : 1) * (Keyboard.Modifiers == ModifierKeys.Shift ? 5 : 1)))); return true; }
            if ((k == Key.I || k == Key.O) && length > 0) { if (k == Key.I) from = Math.Max(0, Math.Min(at, to - 1)); else to = Math.Min(length, Math.Max(at, from + 1)); Lay(); return true; } return false;
        }

        // ---- Son nom
        void Name_() { var t = Ui.Text(reel.Title, 15, true); AutomationProperties.SetAutomationId(t, "reels-name"); var n = Ui.Text(string.Join("  ·  ", new[] { reel.Game, reel.Note }.Where(x => !string.IsNullOrEmpty(x))), 12, false, "Fg2"); head.Children.Clear(); head.Children.Add(Ui.Stack(t, n).With(s => s.VerticalAlignment = VerticalAlignment.Center)); }
        void Rename()
        {
            var b = new TextBox { Text = System.IO.Path.GetFileNameWithoutExtension(Path), Style = (Style)Application.Current.Resources["Field"], MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 }; AutomationProperties.SetName(b, "Nouveau nom"); AutomationProperties.SetAutomationId(b, "reels-newname"); WindowChrome.SetIsHitTestVisibleInChrome(b, true); bool done = false;
            void End(bool keep)
            {
                if (done) return; done = true; Name_(); home.Focus(); if (!keep) return; var n = new string(b.Text.Where(c => !System.IO.Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim().TrimEnd('.'); var to_ = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path), n + ".mp4"); if (n == "" || to_ == Path) return;
                if (File.Exists(to_) && !string.Equals(to_, Path, StringComparison.OrdinalIgnoreCase)) { wait.Text = "Ce nom existe déjà"; return; }
                m.Close(); try { var was = Path; File.Move(was, to_); Shelf.Renamed(was, to_); home.Next(to_); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Renommer une vidéo", e); wait.Text = "Nom non changé"; m.Source = null; m.Source = new Uri(Path); Play(false); }
            }
            b.LostKeyboardFocus += (s, e) => End(true); b.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; End(e.Key == Key.Enter); } }; head.Children.Clear(); head.Children.Add(b); b.Focus(); b.SelectAll();
        }

        // ---- La pellicule
        double Wide => Math.Max(1, strip.ActualWidth - 2 * Grip); double X(double t) => length <= 0 ? 0 : t / length * Wide; double T(double x) => Math.Max(0, Math.Min(length, (x - Grip) / Wide * length));
        void Lay()
        {
            if (length <= 0) { frame.Width = strip.ActualWidth; return; } double a = X(from), b = X(to); frame.Margin = new Thickness(a, 0, 0, 0); frame.Width = Math.Max(2 * Grip, b - a + 2 * Grip);
            before.Margin = new Thickness(Grip, 3, 0, 3); before.Width = a; after.Margin = new Thickness(b + Grip, 3, 0, 3); after.Width = Math.Max(0, Wide - b); bool changed = from > .01 || to < length - .01; if (changed) frame.BorderBrush = yellow; else frame.SetResourceReference(Border.BorderBrushProperty, "Track");
            if (!working) { bool was = cut.Visibility == Visibility.Visible; cut.Visibility = changed ? Visibility.Visible : Visibility.Collapsed; if (changed && !was) Anim.Grow(cut); } Mark();
        }
        static readonly Brush yellow = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x0A))); static Brush Frozen(Brush b) { b.Freeze(); return b; }
        void Mark()
        {
            double at = held == 1 ? from : held == 2 ? to : m.Position.TotalSeconds; needle.Margin = new Thickness(Math.Max(Grip, Math.Min(Grip + Wide - 4, Grip + X(at) - 2)), -3, 0, -3); needle.Visibility = held == 1 || held == 2 ? Visibility.Collapsed : Visibility.Visible;
            string S(double t) => RecordBar.Length(TimeSpan.FromSeconds(Math.Floor(t + .001))); var say = from > .01 || to < length - .01 ? $"{S(Math.Max(0, at - from))} / {(to - from).ToString("0.0", Day.French)} s" : S(at) + " / " + S(Math.Round(length)); if (time.Text != say) time.Text = say;
        }
        int At(double x) { double a = X(from), b = X(to) + Grip; return x >= a - 5 && x <= a + Grip + 3 ? 1 : x >= b - 3 && x <= b + Grip + 5 ? 2 : 3; }
        void Down(object s, MouseButtonEventArgs e) { if (length <= 0) return; e.Handled = true; double x = e.GetPosition(strip).X; held = At(x); again = playing && held == 3; bool was = again; Play(false); again = was; strip.CaptureMouse(); if (held == 3) Move(x); }
        void Move(double x)
        {
            if (held == 1) from = Math.Max(0, Math.Min(to - 1, T(x + Grip / 2))); else if (held == 2) to = Math.Min(length, Math.Max(from + 1, T(x - Grip / 2))); if (held == 1 && from < length / 400) from = 0; if (held == 2 && to > length * 399 / 400) to = length;
            m.Position = TimeSpan.FromSeconds(held == 1 ? from : held == 2 ? Math.Max(0, to - .05) : Math.Min(T(x), length - .05)); Lay();
        }
        /// <summary>Quelques images de la vidéo, tout au long.</summary>
        async void Frames()
        {
            const int Most = 12; if (shots.Children.Count > 0) return;
            try
            {
                var all = new MediaComposition(); all.Clips.Add(await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(Path))); var times = Enumerable.Range(0, Most).Select(i => TimeSpan.FromSeconds(length * (i + .5) / Most)).ToList();
                foreach (var at in times)
                {
                    if (gone) return; using (var got = await all.GetThumbnailAsync(at, 160, 90, VideoFramePrecision.NearestKeyFrame))
                    {
                        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = got.AsStreamForRead(); b.EndInit(); b.Freeze(); if (gone) return; if (shots.Columns != Most) shots.Columns = Most;
                        var i = new Image { Source = b, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; shots.Children.Add(new Grid { ClipToBounds = true, Children = { i } }); Anim.Enter(i, 0, 0, 200);
                    }
                }
            }
            catch (Exception e) { Log.Write("Pellicule", e); }
        }

        // ---- Couper, alléger : toujours dans un nouveau fichier
        void Cut() => Make(System.IO.Path.GetFileNameWithoutExtension(Path) + " (coupe)", long.MaxValue, "Coupe");
        /// <summary>Une copie sous les 10 Mo que Discord accepte, prête à coller.</summary>
        public void Light() => Make(System.IO.Path.GetFileNameWithoutExtension(Path) + " (Discord)", Discord, "Allègement");
        async void Make(string name, long most, string say)
        {
            if (working) return; working = true; cut.IsEnabled = light.IsEnabled = false; wait.Text = say + "…"; var dir = System.IO.Path.GetDirectoryName(Path); var draft = System.IO.Path.Combine(dir, Draft + Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                for (int i = 0; length <= 0 && i < 50 && !gone; i++) await Task.Delay(100); // demandé avant que la vidéo soit ouverte
                double a = from, b = to < length - .01 ? to : 0, lasts = (b == 0 ? length : b) - a; if (lasts <= 0) throw new InvalidDataException("durée inconnue");
                var f = await StorageFile.GetFileFromPathAsync(Path); var v = await f.Properties.GetVideoPropertiesAsync(); var had = await MediaEncodingProfile.CreateFromFileAsync(f); File.WriteAllBytes(draft, new byte[0]); var into = await StorageFile.GetFileFromPathAsync(draft);
                var p = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p); double rate = reel.Bytes * 8.0 / length, room = most == long.MaxValue ? double.MaxValue : most * 8.0 * .93 / lasts - 128000; uint w = v.Width, h = v.Height, fps = had.Video?.FrameRate.Denominator > 0 ? (uint)Math.Round(had.Video.FrameRate.Numerator / (double)had.Video.FrameRate.Denominator) : 60; if (fps < 10 || fps > 240) fps = 60;
                // Peu de place par image : une image plus petite reste nette, là où une grande se remplirait de carrés.
                double bits = Math.Max(300000, Math.Min(Math.Max(rate * 1.15, 4e6), room)); double shrink = room == double.MaxValue ? 1 : Math.Min(1, bits < 1.6e6 ? 540.0 / h : bits < 5e6 ? 720.0 / h : 1080.0 / h); if (room < 5e6) fps = Math.Min(fps, bits < 1.6e6 ? 30u : 60u);
                p.Video.Width = (uint)(w * shrink) / 2 * 2; p.Video.Height = (uint)(h * shrink) / 2 * 2; p.Video.Bitrate = (uint)bits; p.Video.FrameRate.Numerator = fps; p.Video.FrameRate.Denominator = 1; if (had.Audio == null) p.Audio = null; else p.Audio = AudioEncodingProperties.CreateAac(48000, 2, 128000);
                var t = new MediaTranscoder { HardwareAccelerationEnabled = true, AlwaysReencode = true, TrimStartTime = TimeSpan.FromSeconds(a), TrimStopTime = TimeSpan.FromSeconds(b) }; var ready = await t.PrepareFileTranscodeAsync(f, into, p); if (!ready.CanTranscode) throw new InvalidOperationException("refusé par Windows : " + ready.FailureReason);
                await ready.TranscodeAsync().AsTask(new Progress<double>(x => { if (working && !gone) wait.Text = say + " " + Math.Round(x) + " %"; }));
                var path = System.IO.Path.Combine(dir, name + ".mp4"); for (int i = 2; File.Exists(path); i++) path = System.IO.Path.Combine(dir, $"{name} {i}.mp4"); File.Move(draft, path); if (most != long.MaxValue) Shots.CopyFile(path); if (!gone) home.Next(path);
            }
            catch (Exception e) { Log.Write(say + " d'une vidéo", e); if (!gone) wait.Text = say + " impossible"; }
            finally { working = false; cut.IsEnabled = light.IsEnabled = true; try { if (File.Exists(draft)) File.Delete(draft); } catch (IOException) { } if (!gone && wait.Text.EndsWith("%") || wait.Text.EndsWith("…")) wait.Text = ""; }
        }
    }
}
