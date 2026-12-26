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
        /// <summary>L'écran du jeu en cours ; null sans jeu.</summary>
        public static string Screen => Near ? where : null; static string where;
        public static bool Near => (DateTime.UtcNow - last).TotalSeconds < Lasts;

        /// <summary>Appelé chaque seconde.</summary>
        public static void Tick()
        {
            var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) { Watch(h, false); return; } if (h != seen) { seen = h; known = Known(h); show = Show(h); films = !show && (known || Kinds.Game(Exe(h))); }
            bool full = Running.Fullscreen(h); if (films || full && !show) { last = DateTime.UtcNow; where = System.Windows.Forms.Screen.FromHandle(h).DeviceName; } Watch(h, full);
        }

        // ---- Le jeu ouvert, même quand on passe à une autre fenêtre : c'est lui qui fait venir le mode Jeu
        static IntPtr game, maybe; static DateTime since; static DateTime? gone; static bool sure, show, films /*un jeu, même en fenêtre*/;
        /// <summary>Le programme du jeu ouvert, ou 0.</summary>
        public static uint Game { get; private set; }
        static void Watch(IntPtr h, bool full)
        {
            var now = DateTime.UtcNow;
            if (h == IntPtr.Zero || show || !known && !full) maybe = IntPtr.Zero;
            else if (h != maybe) { maybe = h; since = now; }
            else if ((now - since).TotalSeconds >= 2.5) { Native.GetWindowThreadProcessId(h, out var pid); game = h; Game = pid; sure = known; gone = null; }
            if (Game == 0) return;
            Native.GetWindowThreadProcessId(game, out var still);
            if (still == Game) { gone = null; if (!sure && h == game && !full) End(); return; } // plus en plein écran, et inconnu de Windows : ce n'en était pas un
            // Sa fenêtre a disparu : fermé, ou en train d'en ouvrir une autre.
            gone = gone ?? now; if ((now - gone.Value).TotalSeconds > 20 || !Runs(Game)) End();
        }
        static void End() { Game = 0; game = maybe = IntPtr.Zero; gone = null; }
        static bool Runs(uint pid) { try { using (System.Diagnostics.Process.GetProcessById((int)pid)) return true; } catch (ArgumentException) { return false; } }

        // Ce qui se met en plein écran sans être un jeu : navigateurs, vidéos, présentations, bureaux à distance…
        static readonly HashSet<string> shows = new HashSet<string>(("chrome msedge msedgewebview2 firefox opera brave vivaldi arc zen librewolf waterfox thorium iexplore vlc mpc-hc mpc-hc64 mpc-be mpc-be64 mpv potplayer potplayermini potplayermini64 wmplayer microsoft.media.player video.ui kodi plex stremio applicationframehost "
            + "spotify powerpnt soffice.bin photos microsoft.photos acrobat acrord32 obs64 discord ms-teams teams zoom mstsc msrdc vmconnect vmware virtualboxvm code devenv windowsterminal explorer searchhost startmenuexperiencehost shellexperiencehost lockapp systemsettings taskmgr claude docks").Split(' '), StringComparer.OrdinalIgnoreCase);
        static string Exe(IntPtr h) { Native.GetWindowThreadProcessId(h, out var pid); return pid == 0 ? null : Running.ExeOf(pid); }
        static bool Show(IntPtr h) { var exe = Exe(h); return exe != null && shows.Contains(Path.GetFileNameWithoutExtension(exe)); }

        /// <summary>Le nom et le programme du jeu devant ; null si ce n'en est pas un.</summary>
        public static Spent Now()
        {
            var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero || Show(h) || !Running.Fullscreen(h) && !Known(h) && !Kinds.Game(Exe(h))) return null;
            Native.GetWindowThreadProcessId(h, out var pid); return ScreenTime.Look(h, pid);
        }
        static bool Known(IntPtr h)
        {
            var exe = Exe(h); if (exe == null) return false;
            if (games == null || (DateTime.UtcNow - read).TotalMinutes > 1) { read = DateTime.UtcNow; games = Read(); } return games.Contains(exe);
        }
        /// <summary>Les jeux que Windows a déjà reconnus, pour sa propre barre de jeu.</summary>
        public static HashSet<string> Read()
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
        public string Path, Stamp, Game /*null : hors d'un jeu*/, Title, Note; public DateTime When /*gardée à*/; public long Bytes; public TimeSpan Length; public BitmapSource Image;
        /// <summary>La capture dont elle fait partie : celles d'une même capture ont la même, une par écran, avec leurs coupes.</summary>
        public string Set; public string Named /*le dossier a été renommé à la main*/, Short, Weight; public bool Plain /*comme elle a été filmée*/; public DateTime Taken; public readonly DateTime Written;
        const string Clock = "yyyy-MM-dd HH.mm.ss"; static readonly CultureInfo Any = CultureInfo.InvariantCulture;
        static readonly Regex Ours = new Regex(@"^(?:(?<what>Écran \d+), |(?<what>Dernières secondes|Enregistrement|Vidéo) )?(?<day>\d{4}-\d\d-\d\d) à (?<time>\d\d\.\d\d\.\d\d)(?: \((?<copy>coupe|Discord)\))?(?: \(?\d+\)?)?", RegexOptions.Compiled);
        static readonly Regex Moment = new Regex(@"^(?<time>\d\d\.\d\d\.\d\d)(?: (?<game>.+))?$", RegexOptions.Compiled);
        public static bool IsDay(string folder) => DateTime.TryParseExact(folder, "yyyy-MM-dd", Any, DateTimeStyles.None, out _); public static bool IsMoment(string folder) => Moment.IsMatch(folder);
        /// <summary>Le dossier d'une capture : la date, puis l'heure et le jeu.</summary>
        public static string Place(DateTime at, string game) => System.IO.Path.Combine(at.ToString("yyyy-MM-dd", Any), (at.ToString(@"HH\.mm\.ss", Any) + " " + game).Trim());

        public Reel(FileInfo f, string root)
        {
            Path = f.FullName; Bytes = f.Length; Written = f.LastWriteTime; Stamp = f.LastWriteTimeUtc.Ticks + "|" + f.Length;
            var name = System.IO.Path.GetFileNameWithoutExtension(f.Name); var m = Ours.Match(name); var at = Written; bool dated = m.Success && DateTime.TryParseExact(m.Groups["day"].Value + " " + m.Groups["time"].Value, Clock, Any, DateTimeStyles.None, out at); if (!dated) at = Written;
            var dir = f.Directory; bool top = string.Equals(dir.FullName, root, StringComparison.OrdinalIgnoreCase);
            if (!top && IsDay(dir.Parent.Name))
            {
                Set = dir.FullName; var k = Moment.Match(dir.Name); if (k.Success && DateTime.TryParseExact(dir.Parent.Name + " " + k.Groups["time"].Value, Clock, Any, DateTimeStyles.None, out var t)) { Taken = t; Game = k.Groups["game"].Success ? k.Groups["game"].Value : null; } else { Named = dir.Name; Taken = DateTime.ParseExact(dir.Parent.Name, "yyyy-MM-dd", Any) + at.TimeOfDay; }
            }
            else { Set = dir.FullName + "|" + (dated ? at.ToString(Clock, Any) : f.Name); Taken = at; Game = top || IsDay(dir.Name) ? null : dir.Name; } // rangée comme avant
            bool auto = dated && m.Length == name.Length; var copy = auto ? m.Groups["copy"].Value : ""; Plain = auto && copy == ""; When = Plain ? Taken : Written; Weight = $"{Math.Max(.1, Bytes / 1e6):0.0} Mo"; var what = m.Groups["what"].Value;
            Title = copy == "coupe" ? "Coupe" : copy != "" ? "Pour " + copy : Plain ? Say(When) : name; Short = Plain && what != "" ? what : Title; Note = (Plain ? what.StartsWith("Écran") ? what + "  ·  " : "" : Say(When) + "  ·  ") + Weight;
        }
        public static string Day_(DateTime t) { int d = (DateTime.Today - t.Date).Days; return d == 0 ? "Aujourd'hui" : d == 1 ? "Hier" : t.ToString(t.Year == DateTime.Today.Year ? "d MMMM" : "d MMMM yyyy", Day.French); }
        public static string Hour(DateTime t) => t.ToString("HH:mm", Day.French); static string Say(DateTime t) => Day_(t) + " à " + Hour(t);
    }

    /// <summary>Une capture : ses vidéos, une par écran, puis ce qu'on en a fait.</summary>
    class Take
    {
        public readonly List<Reel> Reels; public Reel First => Reels[0]; public string Id => First.Set; public DateTime When => First.Taken; public bool Many => Reels.Count > 1;
        public Take(IEnumerable<Reel> of) { Reels = of.OrderBy(r => r.Plain ? 0 : 1).ThenBy(r => r.Plain ? r.Short : "", StringComparer.Ordinal).ThenBy(r => r.Written).ToList(); }
        public string Title => First.Named ?? (Many || First.Plain ? Reel.Hour(When) : First.Title); public string Full => First.Named ?? Reel.Day_(When) + " à " + Reel.Hour(When);
        /// <summary>Le vrai dossier, si elle a le sien.</summary>
        public string Folder => Path.GetDirectoryName(First.Path);
    }

    /// <summary>L'application Clips : toutes les vidéos gardées, rangées par date puis par capture ; on les regarde, on les coupe et on les partage.</summary>
    class Reels : Pane
    {
        static Settings S => Settings.Current; static Reels open; const double Pad = 22, Between = 16, Least = 224;
        /// <summary>Où vont les vidéos : un dossier par date, et dedans un par capture.</summary>
        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Enregistrements");
        /// <summary>Le dossier d'une nouvelle capture.</summary>
        public static string Folder(Spent game, DateTime at)
        {
            var n = game == null ? "" : new string(game.Name.Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim().TrimEnd('.'); if (n.Length > 60) n = n.Substring(0, 60).Trim();
            if (n != "" && game.Path != null) { S.Games = S.Games ?? new Dictionary<string, string>(); if (!S.Games.TryGetValue(n, out var had) || had != game.Path) { S.Games[n] = game.Path; Settings.Save(); } }
            return Directory.CreateDirectory(Path.Combine(Root, Reel.Place(at, n))).FullName;
        }
        /// <summary>Retire le dossier d'une capture, puis celui de sa date, s'ils sont vides ; jamais un autre.</summary>
        public static void Tidy(string dir)
        {
            try
            {
                for (int i = 0; i < 2 && dir.StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase) && Directory.Exists(dir) && (Reel.IsDay(Path.GetFileName(dir)) || Reel.IsMoment(Path.GetFileName(dir))) && !Directory.EnumerateFileSystemEntries(dir).Any(); i++) { Directory.Delete(dir); dir = Path.GetDirectoryName(dir); }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Dossier de vidéos vide", e); }
        }
        /// <summary>Met ces fichiers à la corbeille, et retire leur dossier s'il ne reste rien dedans.</summary>
        public static async void Toss(params string[] paths) { await Trash.Put(paths.Where(File.Exists).ToArray()); foreach (var d in paths.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase)) Tidy(d); }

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

        List<Reel> all = new List<Reel>(); string game /*"" : tout ; null : hors d'un jeu*/ = ""; DateTime? day /*une seule date*/; string into /*la capture ouverte*/, wish; bool loaded; int turn;
        readonly StackPanel games = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }; readonly TextBlock title = Ui.Text("", 22, true), none = Ui.Text("Aucune vidéo", 15, false, "Fg2"); readonly Grid page = new Grid();
        readonly DockPanel shelf = new DockPanel(); readonly StackPanel wall = new StackPanel { Margin = new Thickness(Pad, 0, Pad - Between, Pad), VerticalAlignment = VerticalAlignment.Top }; readonly ScrollViewer view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        readonly List<Button> cards = new List<Button>(); WrapPanel row; DateTime rowDay; readonly FrameworkElement up; FileSystemWatcher watch; readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; Cinema film; double wide;

        Reels(DockWindow dock) : base(dock, "Clips", "reels", "reels-", 214)
        {
            MinWidth = 760; MinHeight = 520; Icon = Mark;
            var side = new Border { Padding = new Thickness(0, 44, 0, 0), Child = new ScrollViewer { Content = games, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };
            title.Margin = new Thickness(Pad, 0, 14, 0); AutomationProperties.SetAutomationId(title, "reels-title");
            var bar = new DockPanel { Height = 60 }; var tools = Ui.Bunch(Tool("\uE8B7", "Ouvrir le dossier", "folder", OpenFolder), Tool("\uE713", "Réglages", "settings", () => Prefs.Open(dock, "keys")));
            tools.Margin = new Thickness(0, 0, Pad, 0); DockPanel.SetDock(tools, Dock.Right); bar.Children.Add(tools); up = Ui.Bunch(Tool("\uE76B", "Retour", "up", Up)); up.Margin = new Thickness(16, 0, 0, 0); bar.Children.Add(up); bar.Children.Add(title); DockPanel.SetDock(bar, Dock.Top); shelf.Children.Add(bar);
            view.Content = wall; none.HorizontalAlignment = HorizontalAlignment.Center; none.IsHitTestVisible = false; var middle = new Grid(); middle.Children.Add(view); middle.Children.Add(none); shelf.Children.Add(middle); page.Children.Add(shelf); Frame(side, page);
            view.SizeChanged += (s, e) => Fit(); view.ScrollChanged += (s, e) => { if (e.ViewportWidthChange != 0) Fit(); /* la barre de défilement vient de prendre sa place */ if (view.VerticalOffset > view.ScrollableHeight - 400) More(); }; soon.Tick += (s, e) => { soon.Stop(); Load(); };
            PreviewKeyDown += (s, e) =>
            {
                if (Keyboard.FocusedElement is TextBox) return;
                if (e.Key == Key.Escape || e.Key == Key.BrowserBack) { e.Handled = true; if (film != null) Back(); else if (into != null) Up(); else if (e.Key == Key.Escape) Close(); } else if (e.Key == Key.F5) Load(); else if (film != null) e.Handled = film.Press(e.Key);
            };
            PreviewMouseDown += (s, e) => { if (e.ChangedButton != MouseButton.XButton1 || film == null && into == null) return; e.Handled = true; if (film != null) Back(); else Up(); };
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
                    foreach (var f in new[] { root }.Concat(Directory.GetDirectories(root).SelectMany(d => Reel.IsDay(Path.GetFileName(d)) ? new[] { d }.Concat(Directory.GetDirectories(d)) : new[] { d })).SelectMany(d => new DirectoryInfo(d).GetFiles("*.mp4")))
                    {
                        if (f.Name.StartsWith(Cinema.Draft)) continue; try { using (f.Open(FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) { } } catch (IOException) { busy = true; continue; } // encore en train de s'écrire
                        var r = new Reel(f, root); got.Add(had.TryGetValue(r.Path, out var old) && old.Stamp == r.Stamp ? old : r);
                    }
                }
                catch (Exception e) { Log.Write("Lecture des vidéos", e); }
                return got.OrderByDescending(r => r.Taken).ThenBy(r => r.Path, StringComparer.Ordinal).ToList();
            });
            if (me != turn) return; if (busy) { soon.Stop(); soon.Start(); }
            bool same = l.SequenceEqual(all) && cards.Count > 0; all = l; if (!Chosen.Any()) { game = ""; day = null; } if (!all.Any(r => r.Set == into)) into = null;
            if (!same) { Games_(); Wall(); }
            if (wish != null && all.FirstOrDefault(r => Same(r.Path, wish)) is Reel want) { wish = null; Watch_(want); }
            else if (film != null && !all.Any(r => Same(r.Path, film.Path)) && !busy) Back();
        }
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>La colonne : tout, puis chaque jeu, puis chaque date.</summary>
        void Games_()
        {
            games.Children.Clear(); Add("", null, "Tous les clips", () => Ui.Glyph("\uE8B2", 15)); var by = all.Where(r => r.Game != null).GroupBy(r => r.Game).OrderByDescending(g => g.Max(r => r.Taken)).ToList();
            if (by.Count > 0)
            {
                if (all.Any(r => r.Game == null)) Add(null, null, "Bureau", () => Ui.Glyph("\uE7F4", 15)); Head("Jeux");
                foreach (var g in by) Add(g.Key, null, g.Key, () => S.Games != null && S.Games.TryGetValue(g.Key, out var p) ? (FrameworkElement)ScreenTime.Face(new Spent { Path = p }, 20) : Ui.Glyph("\uE7FC", 15));
            }
            if (all.Count > 0) Head("Dates"); foreach (var d in all.Select(r => r.Taken.Date).Distinct().OrderByDescending(d => d)) Add("", d, Reel.Day_(d), () => Ui.Glyph("\uE787", 15));

            void Head(string text) => games.Children.Add(Ui.Text(text, 11, true, "Fg2").With(t => t.Margin = new Thickness(8, 12, 8, 4)));
            void Add(string id, DateTime? date, string name, Func<FrameworkElement> face)
            {
                bool on = id == game && date == day; var d = new DockPanel(); var sign = face(); sign.VerticalAlignment = VerticalAlignment.Center; var box = new Border { Width = 22, Child = sign, Margin = new Thickness(0, 0, 9, 0) }; d.Children.Add(box);
                var n = Ui.Text(Of(id, date).Select(r => r.Set).Distinct().Count().ToString(), 12, false, "Fg2"); n.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); d.Children.Add(Ui.Text(name, 13, on));
                var b = new Button { Content = d, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 10, 5), MinHeight = 34, Margin = new Thickness(0, 0, 0, 2), ToolTip = name.Length > 18 ? name : null }; if (on) b.SetResourceReference(BackgroundProperty, "FillHover");
                AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, date == null ? "reels-game" : "reels-day"); AutomationProperties.SetItemStatus(b, on ? "affiché" : "");
                b.Click += (s, e) => { bool other = !on || film != null || into != null; game = id; day = date; into = null; if (film != null) Back(); else { Games_(); Wall(); } if (other) { view.ScrollToTop(); Anim.Cascade(wall, 0, 14); } }; games.Children.Add(b);
            }
        }
        IEnumerable<Reel> Of(string game, DateTime? day) => all.Where(r => (game == "" || r.Game == game) && (day == null || r.Taken.Date == day));
        IEnumerable<Reel> Chosen => Of(game, day);
        List<Take> Takes => Chosen.GroupBy(r => r.Set).Select(g => new Take(g)).OrderByDescending(t => t.When).ToList();
        Take Opened => into == null ? null : new Take(all.Where(r => r.Set == into));
        void OpenFolder() { var dir = into != null ? Opened.Folder : day != null ? Path.Combine(Root, Path.GetDirectoryName(Reel.Place(day.Value, ""))) : Root; dock.OpenFile(Directory.Exists(dir) ? dir : Directory.CreateDirectory(Root).FullName); }

        // ------------------------------------------------------------------ La grille : les captures de chaque date, ou les vidéos de l'une d'elles

        void Wall()
        {
            var o = Opened; title.Text = o != null ? o.Full : day != null ? Reel.Day_(day.Value) : game == "" ? "Tous les clips" : game ?? "Bureau"; up.Visibility = o != null ? Visibility.Visible : Visibility.Collapsed; title.Margin = new Thickness(o != null ? 14 : Pad, 0, 14, 0);
            wall.Children.Clear(); cards.Clear(); row = null; none.Visibility = all.Count > 0 ? Visibility.Collapsed : Visibility.Visible; if (o == null) { More(); return; }
            wall.Children.Add(row = new WrapPanel()); foreach (var r in o.Reels) Put(Card(r)); Fit();
        }
        void Put(Button b) { cards.Add(b); row.Children.Add(b); }
        /// <summary>Les captures suivantes : seulement quand on arrive près du bas.</summary>
        void More()
        {
            if (into != null) return;
            foreach (var t in Takes.Skip(cards.Count).Take(24))
            {
                if (row == null || rowDay != t.When.Date)
                {
                    rowDay = t.When.Date; if (day == null) { var h = Ui.Text(Reel.Day_(rowDay), 15, true); h.Margin = new Thickness(2, row == null ? 0 : 10, 0, 10); AutomationProperties.SetAutomationId(h, "reels-date"); wall.Children.Add(h); } wall.Children.Add(row = new WrapPanel());
                }
                Put(t.Many ? Card(t) : Card(t.First, t));
            }
            Fit();
        }
        void Fit()
        {
            double w = view.ViewportWidth - 2 * Pad + Between; if (w < Least) return; wide = Math.Floor(w / Math.Max(1, Math.Floor(w / (Least + Between)))) - Between;
            foreach (var c in cards) { c.Width = wide; ((FrameworkElement)((Panel)c.Content).Children[0]).Height = Math.Round(wide * 9 / 16); }
        }
        /// <summary>Entre dans une capture.</summary>
        void Into(string set) { into = set; Wall(); view.ScrollToTop(); Anim.Cascade(wall, 0, 14); }
        void Up() { into = null; Wall(); Anim.Enter(wall, 0, -8, 240); }

        /// <summary>Une capture de plusieurs vidéos : une pile, comme un dossier.</summary>
        Button Card(Take t)
        {
            Border Sheet(double side, double top, string fill) { var x = new Border { Height = 30, CornerRadius = new CornerRadius(Metric.Card), Margin = new Thickness(side, top, side, 0), VerticalAlignment = VerticalAlignment.Top }; x.SetResourceReference(Border.BackgroundProperty, fill); return x; }
            var b = Card(t.First, t); var pile = (Grid)((Panel)b.Content).Children[0]; var front = new Grid { Margin = new Thickness(0, 10, 0, 0) }; foreach (var e in pile.Children.Cast<UIElement>().ToList()) { pile.Children.Remove(e); front.Children.Add(e); }
            pile.Children.Add(new Border { Child = Sheet(20, 0, "Fill"), ClipToBounds = true, Height = 4, VerticalAlignment = VerticalAlignment.Top }); pile.Children.Add(new Border { Child = Sheet(10, 0, "FillHover"), ClipToBounds = true, Height = 4, Margin = new Thickness(0, 5, 0, 0), VerticalAlignment = VerticalAlignment.Top }); pile.Children.Add(front);
            AutomationProperties.SetAutomationId(b, "reels-set"); AutomationProperties.SetHelpText(b, t.Folder); return b;
        }
        /// <param name="t">La capture qu'elle représente dans la grille ; null dans la capture ouverte.</param>
        Button Card(Reel r, Take t = null)
        {
            bool many = t?.Many == true; var files = many ? t.Reels.Select(x => x.Path).ToArray() : new[] { r.Path };
            var pic = new Rectangle { RadiusX = Metric.Card, RadiusY = Metric.Card }; pic.SetResourceReference(Shape.FillProperty, "Fill"); var edge = new Rectangle { RadiusX = Metric.Card, RadiusY = Metric.Card, StrokeThickness = 1 }; edge.SetResourceReference(Shape.StrokeProperty, "Track");
            var time = Ui.Text("", 11, true); time.Foreground = Brushes.White; var tag = new Border { Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(8), Child = time, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
            var go = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), Child = Ui.Glyph("\uE768", 17).With(g => g.Foreground = Brushes.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
            var top = new Grid(); foreach (var e in new UIElement[] { pic, edge, go, tag }) top.Children.Add(e);
            var call = t?.Title ?? r.Short; var name = Ui.Text(call, 13, true); name.Margin = new Thickness(2, 8, 2, 0); var note = Ui.Text(string.Join("  ·  ", new[] { t != null && game == "" ? r.Game : null, many ? t.Reels.Count + " vidéos" : null, many ? $"{Math.Max(.1, t.Reels.Sum(x => x.Bytes) / 1e6):0.0} Mo" : r.Plain ? r.Weight : r.Note }.Where(x => !string.IsNullOrEmpty(x))), 12, false, "Fg2"); note.Margin = new Thickness(2, 2, 2, 0);
            var b = new Button { Content = Ui.Stack(top, name, note), Style = (Style)Application.Current.Resources["Bare"], Margin = new Thickness(0, 0, Between, Between + 4), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetName(b, call); AutomationProperties.SetAutomationId(b, "reels-clip"); AutomationProperties.SetHelpText(b, r.Path);
            if (many) go.Visibility = Visibility.Collapsed; b.MouseEnter += (s, e) => Anim.Glide(go, OpacityProperty, 1, 140); b.MouseLeave += (s, e) => Anim.Glide(go, OpacityProperty, 0, 200); b.Click += (s, e) => { if (many) Into(t.Id); else Watch_(r); };
            Point? press = null; b.PreviewMouseLeftButtonDown += (s, e) => press = e.GetPosition(this);
            b.PreviewMouseMove += (s, e) => { if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press.Value).Length < 6) return; press = null; b.ReleaseMouseCapture(); Dragging.Files(this, files, r.Image, DragDropEffects.Copy); };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; if (many) Menu(t, files); else Menu(r); }; Paint(); return b;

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
        void Menu(Take t, string[] files) => PanelWindow.AtMouse(w => Ui.Menu(w, ("Ouvrir", () => Into(t.Id)), (null, null), ("Copier les vidéos", () => Shots.CopyFile(files)), ("Montrer dans le dossier", () => Where(files[0])), (null, null), ("Mettre à la corbeille", () => Bin(files))));
        public void Where(string path) { if (S.Files) Finder.Open(dock, Path.GetDirectoryName(path), path); else Shell.Open("explorer.exe", "/select,\"" + path + "\""); }
        public void Bin(params string[] paths) { if (film != null) Back(); Toss(paths); }

        // ------------------------------------------------------------------ Une vidéo

        void Watch_(Reel r)
        {
            if (!Chosen.Contains(r)) { game = ""; day = null; } if (into != r.Set) into = all.Count(x => x.Set == r.Set) > 1 ? r.Set : null; else if (all.Count(x => x.Set == r.Set) < 2) into = null;
            film?.Stop(); if (film != null) page.Children.Remove(film); film = new Cinema(this, r); shelf.Visibility = Visibility.Hidden; page.Children.Add(film); Games_(); Anim.Enter(film, 0, 14); Focus(); film.Play(true);
        }
        public void Back()
        {
            if (film == null) return; film.Stop(); page.Children.Remove(film); film = null; shelf.Visibility = Visibility.Visible; Games_(); Wall(); Anim.Enter(shelf, 0, -8, 240);
        }
        /// <summary>Le nouveau fichier prend la place de celui qu'on regarde.</summary>
        public void Next(string path) { wish = path; Load(); }

        public static ImageSource Mark => AppIcon.Of("clips");
    }

    /// <summary>Une vidéo en grand, avec sa pellicule : les deux poignées choisissent ce qu'on garde.</summary>
    class Cinema : DockPanel
    {
        /// <summary>Le début du nom d'un fichier pas encore fini.</summary>
        public const string Draft = "~clip ";
        const double High = 52, Grip = 14; const long Discord = 9_600_000; // il refuse au-delà de 10 Mo
        readonly Reels home; readonly Reel reel; public string Path => reel.Path;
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
