using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using RadioKind = global::Windows.Devices.Radios.RadioKind;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>
    /// La fenêtre du dock : une bande transparente sur toute la hauteur de l'écran, à droite.
    /// Windows laisse passer les clics là où rien n'est dessiné.
    /// </summary>
    class DockWindow : Window
    {
        const double Pad = 7, Gap = 5, Edge = 8, SepSize = 15, LabelRoom = 270, Radius = 20;

        /// <summary>Le dock : sa rangée de cases et son verre.</summary>
        class Bar
        {
            public readonly List<Tile> Tiles = new List<Tile>();
            public readonly Border Glass = new Lens { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1) };
            public readonly Border Outer = new Border { CornerRadius = new CornerRadius(Radius + 1), BorderThickness = new Thickness(1), IsHitTestVisible = false };
            public readonly Backdrop Drop;
            public double Zoom, ZoomGoal, MouseY;
            public Bar(Backdrop d)
            {
                Drop = d;
                Glass.SetResourceReference(Border.BackgroundProperty, "Tint"); Glass.SetResourceReference(Border.BorderBrushProperty, "Stroke");
                Outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter");
            }
        }

        readonly Canvas canvas = new Canvas();
        readonly Bar main;
        readonly Rectangle hotEdge = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        readonly Tip bubble = new Tip(System.Windows.Controls.Dock.Right);
        readonly TextBlock bubbleText = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = LabelRoom - 40 };
        List<Tile> tiles => main.Tiles;
        readonly DispatcherTimer second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Stopwatch clock = Stopwatch.StartNew();

        IntPtr hwnd;
        PanelWindow panel; Tile panelTile;
        double baseSize = 48, slide, slideGoal, lastFrame;   // slide : 0 visible, 1 rangé
        double pxScale = 1; bool rendering, hiddenForGame, placed;
        Tile hover, noticeTile; double noticeEnd;
        // glisser-déposer interne
        Tile pressed; Point pressAt; bool dragging, tearing, moved;

        static Settings S => Settings.Current;
        double ColumnWidth => baseSize + 2 * Pad;

        readonly bool updated;
        public static DockWindow Here { get; private set; }
        public DockWindow(bool updated)
        {
            Here = this;
            this.updated = updated;
            Title = "Docks"; WindowStyle = WindowStyle.None; Thin.Dress(this);
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; AllowDrop = true;
            SetResourceReference(FontFamilyProperty, "Font");
            main = new Bar(new Backdrop(tone: "Tint")); main.Drop.Wear(this);
            bubble.SetResourceReference(Border.BackgroundProperty, "Bubble"); bubble.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter");
            bubbleText.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); bubble.Child = bubbleText;
            canvas.Children.Add(hotEdge);
            canvas.Children.Add(main.Outer); canvas.Children.Add(main.Glass);
            canvas.Children.Add(bubble);
            Panel.SetZIndex(bubble, 10);
            Content = canvas;

            BuildTiles();
            new WindowInteropHelper(this).Owner = main.Drop.Hwnd;
            SourceInitialized += OnSource;
            Loaded += (s, e) => { Hotkey(true); Place(); main.Drop.Show(true); Wake(); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Rest)); };
            settle.Tick += (s, e) => { settle.Stop(); Settings.Save(); UpdateAppBar(Screen); };
            MouseMove += OnMove; MouseLeave += (s, e) => { if (!dragging) Leave(); };
            MouseLeftButtonDown += OnDown; MouseLeftButtonUp += OnUp; LostMouseCapture += (s, e) => CancelDrag();
            MouseRightButtonUp += (s, e) => { var t = Under(e.GetPosition(canvas)); ShowPanel(t, t?.Menu ?? (w => Panels.DockMenu(w, this))); };
            MouseDown += (s, e) => { var t = Under(e.GetPosition(canvas)); if (t?.Id == "music") Music.Press(track, e.ChangedButton); else if (e.ChangedButton == MouseButton.Middle) Middle(t); };
            MouseWheel += (s, e) => { var t = Under(e.GetPosition(canvas)); if (t?.Wheel != null) { t.Wheel(e.Delta > 0); Notice(t, 1.2); } };
            DragOver += OnDragOver; Drop += OnDrop; DragLeave += (s, e) => dragOut.Start();
            // Glisser d'une case à l'autre donne aussi un « départ » : le dock ne se range que si la souris l'a vraiment quitté.
            dragOut.Tick += (s, e) =>
            {
                Native.GetCursorPos(out var at); Native.GetWindowRect(hwnd, out var r); FadeBubble(0);
                if ((WinForms.Control.MouseButtons & WinForms.MouseButtons.Left) != 0 && at.X >= r.Right - (ColumnWidth + 2 * Edge) * pxScale && at.X <= r.Right && at.Y >= r.Top && at.Y <= r.Bottom) return;
                dragOut.Stop(); aim = null; if (!IsMouseOver) Leave();
            };
            MouseBattery.Changed += () => Dispatcher.BeginInvoke(new Action(UpdateMouse));
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => Dispatcher.BeginInvoke(new Action(() => { Arrange(); Rewind(); }));
            second.Tick += (s, e) => { Voicemeeter.Watch(); Tick(); }; peeking.Tick += (s, e) => WatchPeek();
        }

        /// <summary>Ce qui peut attendre que le dock soit à l'écran.</summary>
        void Rest()
        {
            Audio.Listen((v, cut, head, set) => { if (!InPlay && !Snip.Open) LoudBubble.Tell(v, cut, head, set); });
            Explorer.Watch(); MainDocks.Start(this); Shade.Start(); Captures(); Rewind(); KeepClips(); Widgets.Start(this); Loose.Start(this); second.Start(); Island.Start(); Phone.Start(); Tick();
            var kept = S.Tray.ToList(); Downloading.Start(Downloads); System.Threading.Tasks.Task.Run(() => { Drops.Clean(kept); if (updated) Updater.Clean(); Share.Watch(); LookForUpdate(false); });
            System.Threading.Tasks.Task.Delay(3000).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => _ = Folders(false))));
        }

        // ------------------------------------------------------------------ Fenêtre et écran

        void OnSource(object s, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) =>
            {
                if (m == AppBarMsg && w.ToInt32() == 1 /*ABN_POSCHANGED*/) Dispatcher.BeginInvoke(new Action(Place));
                if (m == AppBarMsg && w.ToInt32() == 2 /*ABN_FULLSCREENAPP*/) Dispatcher.BeginInvoke(new Action(FullScreen));
                if (m == Assistant.Key) { Assistant.Pressed(w.ToInt32() & 0xFFF, l != IntPtr.Zero); done = true; return IntPtr.Zero; }
                if (m == 0x312 /*WM_HOTKEY*/) { int id = w.ToInt32(); if (id == 8) { if (!hiddenForGame) Shortcuts.Snip?.Invoke(); } else if (id == 2) OpenClips(); else if (id == 3) Find(); else if (id == 4) MainDocks.StartKey(); else if (id == 5) ShowMission(); else if (id == 7) KeepLast(); else if (id == 6) { if (!hiddenForGame) Finder.Call(this); } else OpenSettings(); }
                if (m == 0x31E /*WM_DWMCOMPOSITIONCHANGED*/) Revive.Restart("affichage de Windows redémarré");
                if (m == 0x219 /*WM_DEVICECHANGE*/) MouseBattery.Refresh();
                if (m == 0x21 /*WM_MOUSEACTIVATE*/) { done = true; return new IntPtr(3 /*MA_NOACTIVATE*/); }
                return IntPtr.Zero;
            });
            steady = new Steady(this, hwnd, Place, Arrange);
        }

        public WinForms.Screen Screen => WinForms.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == S.Monitor) ?? WinForms.Screen.PrimaryScreen;

        Steady steady;
        /// <summary>Un écran a été branché, ou a changé de taille ou d'échelle : tout se remet à sa place.</summary>
        public void Arrange() { Place(); MainDocks.Sync(); Widgets.Place(); Loose.Place(); Concert.Place(); }
        public void Place()
        {
            if (hwnd == IntPtr.Zero) return;
            var scr = Screen; var wa = scr.WorkingArea;
            // Un premier déplacement pour que la fenêtre adopte la mise à l'échelle du bon écran.
            Native.SetWindowPos(hwnd, IntPtr.Zero, scr.Bounds.Right - 100, wa.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4);
            pxScale = Native.GetDpiForWindow(hwnd) / 96.0;
            Fit(wa.Height / pxScale);
            double w = ColumnWidth + Edge + baseSize * (S.Zoom - 1) + LabelRoom;
            int pw = (int)Math.Ceiling(w * pxScale);
            var r = new RECT { Left = scr.Bounds.Right - pw, Top = wa.Top, Right = scr.Bounds.Right, Bottom = wa.Bottom };
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE);
            main.Drop.Place(r); Backdrop.Follow(); steady.Set(r, pxScale);
            // Pendant qu'on fait glisser un curseur de réglage, on attend la fin pour déplacer les fenêtres agrandies.
            if (placed) { settle.Stop(); settle.Start(); } else settle.Start(); // au démarrage du PC, la barre de Windows met longtemps à répondre
            placed = true; Shelf.Arrange();
            Wake();
        }

        /// <summary>Comme sur Mac, les cases rétrécissent quand il y en a trop pour la hauteur de l'écran.</summary>
        void Fit(double height)
        {
            int n = tiles.Count(t => !t.IsSeparator && !t.Leaving), sep = tiles.Count(t => t.IsSeparator && !t.Leaving);
            double high = tiles.Where(t => !t.IsSeparator && !t.Leaving).Sum(t => t.Tall), room = height - 2 * Edge - 2 * Pad - sep * (SepSize + Gap) - n * Gap;
            baseSize = Math.Max(20, Math.Min(S.IconSize, Math.Floor(room / (high + 1.7 * (S.Zoom - 1)))));
        }

        // ---- Espace réservé : les fenêtres agrandies ne passent pas sous le dock
        const int AppBarMsg = 0x8001;
        bool appBar; string appBarKey;
        void UpdateAppBar(WinForms.Screen scr)
        {
            var d = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = hwnd, msg = AppBarMsg, edge = 2 };
            bool want = S.Reserve && !S.AutoHide;
            if (!want)
            {
                if (appBar) { Native.SHAppBarMessage(1, ref d); appBar = false; appBarKey = null; }
                return;
            }
            int width = (int)Math.Round((ColumnWidth + 2 * Edge) * pxScale);
            var key = scr.DeviceName + scr.Bounds + width;
            if (!appBar) { Native.SHAppBarMessage(0, ref d); appBar = true; }
            if (key == appBarKey) return;
            appBarKey = key;
            d.rc = new RECT { Left = scr.Bounds.Right - width, Top = scr.Bounds.Top, Right = scr.Bounds.Right, Bottom = scr.Bounds.Bottom };
            Native.SHAppBarMessage(2, ref d); // QUERYPOS
            d.rc.Left = d.rc.Right - width;
            Native.SHAppBarMessage(3, ref d); // SETPOS
        }

        protected override void OnClosed(EventArgs e)
        {
            if (appBar) { var d = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = hwnd }; Native.SHAppBarMessage(1, ref d); }
            main.Drop.Dispose();
            base.OnClosed(e);
        }

        public void Quit()
        {
            // Chaque étape à part : si l'une rate (affichage perdu), les autres remettent quand même Windows comme avant.
            foreach (var step in new Action[] { Explorer.Stop, Recorder.Finish, Recorder.Replay.Stop, Notes.Finish, ScreenTime.Finish, () => Shortcuts.Listen(false), () => peek?.Dismiss(false), Taskbar.Restore, MainDocks.Stop, Voicemeeter.Leave, Shelf.Clear, Toast.Clear, WindowsToasts.Restore, settle.Stop, () => Usage.Front(IntPtr.Zero), () => Settings.Save(), History.Finish, () => Awake.Set(false), Close })
                try { step(); } catch (Exception e) { Log.Write("Fermeture", e); }
            Application.Current.Shutdown();
        }
        public void ThemeChanged() { main.Drop.Show(!hiddenForGame); MainDocks.Glass(); Backdrop.Follow(); Widgets.Redraw(); }
        readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        public void IconsChanged() { MainDocks.IconsChanged(); foreach (var t in tiles) t.Repaint?.Invoke(); }
        /// <summary>Repasse les docks devant tout : Mission Control ne couvre qu'elle-même et les fenêtres.</summary>
        public void Raise() { if (!hiddenForGame) { EndPeek(); foreach (var h in new[] { main.Drop.Hwnd, hwnd }) Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE); } MainDocks.Raise(); }
        public void OpenFile(string path) { System.Threading.Tasks.Task.Run(() => Shell.Open(path)); }
        public void ShowMission() { if (hiddenForGame || Snip.Open || Scroller.On) return; panel?.Dismiss(); PanelWindow.Vanish(); Mission.Toggle(this); }

        /// <summary>Les icônes des dossiers de Windows suivent le réglage.</summary>
        /// <param name="chosen">On vient de le changer : l'accord de Windows est demandé tout de suite. Sinon une notification le propose, une seule fois.</param>
        public async System.Threading.Tasks.Task Folders(bool chosen)
        {
            bool on = S.MacFolders, ask = chosen && (on ? !FolderIcons.Everywhere : FolderIcons.Everywhere), done = false;
            if (await System.Threading.Tasks.Task.Run(() => FolderIcons.Sync() | (ask && (done = FolderIcons.Ask(on))))) { await System.Threading.Tasks.Task.Delay(1200); Icons.Forget(); IconsChanged(); } // le temps que Windows les relise
            if (done) Notify(FolderIcons.Picture, on ? "Dossiers façon Mac" : "Dossiers de Windows", "C'est fait. Ceux du bureau suivront au prochain démarrage.", keep: false);
            if (chosen || !on || S.FoldersAsked || FolderIcons.Everywhere || Environment.GetEnvironmentVariable("DOCKS_DOSSIERS") != null) return;
            S.FoldersAsked = true; Settings.Save(); Notify(FolderIcons.Picture, "Dossiers façon Mac", "Clique pour changer tous tes dossiers. Windows demandera ton accord.", () => _ = Folders(true));
        }

        public void SettingsChanged() { BuildTiles(); Place(); MainDocks.Sync(); if (S.AutoHide && !IsMouseOver && panel == null) Leave(); }
        public void TrayChanged() { Settings.Save(); TrayFaces(); Loose.Refresh(); }
        public void TrayFaces() { foreach (var id in new[] { "tools", "tray" }) Face(id)?.Active(S.Tray.Count > 0 ? "Accent" : null); }

        // ------------------------------------------------------------------ Contenu

        public static readonly string Downloads = GetDownloads();
        static string GetDownloads() { try { Native.SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p); return p; } catch { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"; } }

        /// <summary>Cases qu'on peut masquer dans les réglages.</summary>
        public static readonly (string id, string name)[] Optional =
        {
            ("apps", "Applications"), ("clock", "Heure et météo"), ("bell", "Notifications"), ("lyrics", "Paroles"), ("reels", "Clips"), ("time", "Temps d'écran"), ("mouse", "Batterie de la souris"), ("settings", "Paramètres"),
            ("tools", "Outils"), ("pick", "Pipette"), ("tray", "Étagère"), ("downloads", "Téléchargements"), ("trash", "Corbeille"),
        };

        UIElement Bell(PanelWindow w) => History.Panel(w, () => { w.Dismiss(); Prefs.Open(this, "notifs"); });
        CoverFace Cover => tiles.FirstOrDefault(t => t.Id == "music" && !t.Leaving)?.Child as CoverFace;
        BatteryRing Ring => tiles.FirstOrDefault(t => t.Id == "mouse" && !t.Leaving)?.Child as BatteryRing;
        readonly Dictionary<string, ControlFace> faces = new Dictionary<string, ControlFace>();
        long trashCount = -1;

        void BuildTiles()
        {
            var order = new List<Tile>();
            Tile Reuse(string id, Func<Tile> make) { var t = tiles.FirstOrDefault(x => x.Id == id && !x.Leaving) ?? make(); order.Add(t); return t; }
            bool Has(string id) => !S.Hidden.Contains(id);
            void Sep(string id) { Reuse(id, () => new Tile(id, TileKind.Separator, null)); }

            if (Has("apps")) Control("apps", "\uF0E2", () => "Applications", Panels.AllApps);
            foreach (var f in S.Favorites) Reuse("fav:" + f.Path, () => FavTile(f)).Fav = f;
            // Applis ouvertes mais non épinglées
            foreach (var g in loose) Reuse("run:" + g.Key, () => LooseTile(g.Key, g.Value));
            Sep("s1");
            if (Has("clock") && !MainDocks.Wanted) Reuse("clock", () => new Tile("clock", TileKind.Control, new ClockFace()) { LabelText = Day.Label, Tall = ClockFace.Tall }.With(t => t.Click = () => ShowPanel(t, Day.Panel)));
            if (Has("bell")) Control("bell", "\uEA8F", () => "Notifications" + (History.Unseen > 0 ? $" ({History.Unseen})" : ""), Bell);
            if (track != null && Music.Docked) Reuse("music", () => new Tile("music", TileKind.Control, new CoverFace()) { LabelText = () => track?.Label ?? "Musique" }.With(t =>
            {
                t.Click = () => ShowPanel(t, w => Music.Player(w, this)); t.Wheel = Music.Louder;
                t.Menu = w => Ui.Menu(w, (track?.Playing == true ? "Pause" : "Lecture", () => track?.Toggle()), ("Paroles", () => Lyrics.Open(this)), ("Titre suivant", () => track?.Next()), ("Titre précédent", () => track?.Previous()), ("Retirer du dock", () => { S.Music = Music.InSettings; Settings.Save(); MusicChanged(); }));
            }));
            if (Has("lyrics")) Reuse("lyrics", () => Tile.Icon("lyrics", TileKind.Folder, Lyrics.Mark).With(t => { Own(t, Lyrics.Mark); t.LabelText = () => "Paroles"; t.Click = () => Lyrics.Open(this); t.Menu = w => Ui.Menu(w, ("Ouvrir", () => Lyrics.Open(this)), (Concert.Word, () => Concert.Toggle(this))); }));
            if (Has("reels") && S.Replay) Reuse("reels", () => Tile.Icon("reels", TileKind.Folder, Reels.Mark).With(t => { Own(t, Reels.Mark); t.LabelText = () => "Clips"; t.Click = () => Reels.Open(this); }));
            if (Has("time") && S.Times) Reuse("time", () => Tile.Icon("time", TileKind.Folder, TimeApp.Mark).With(t => { Own(t, TimeApp.Mark); t.LabelText = () => "Temps d'écran"; t.Click = () => TimeApp.Open(this); }));
            if (Has("mouse")) Reuse("mouse", () => new Tile("mouse", TileKind.Control, new BatteryRing(52)) { LabelText = BatteryRing.Describe, Menu = null }.With(t => t.Click = () => { MouseBattery.Refresh(); ShowPanel(t, Panels.Mouse); }));
            if (Has("settings")) Control("settings", "\uE9E9", SettingsLabel, Center_).Wheel = up => { if (Glow.Wanted) { Glow.Step(up); return; } Audio.Muted = false; Audio.Volume += up ? .02f : -.02f; soundUntil = clock.Elapsed.TotalSeconds + 1.2; };
            Sep("s2");
            if (Has("tools")) Control("tools", "\uE90F", () => "Outils" + (S.Tray.Count > 0 ? $" ({S.Tray.Count})" : ""), w => Panels.Tools(w, this));
            if (Has("pick")) Reuse("pick", () => new Tile("pick", TileKind.Control, new ControlFace("\uEF3C")) { LabelText = () => "Pipette" }.With(t => { t.Click = () => PickColor(); t.Menu = w => Panels.Colors(w, this); }));
            if (Has("tray")) Control("tray", "\uE7B8", () => "Étagère" + (S.Tray.Count > 0 ? $" ({S.Tray.Count})" : ""), w => Panels.Tray(w, this)).With(t => t.Click = () => { if (S.TrayLoose) Loose.Toggle(); else ShowPanel(t, w => Panels.Tray(w, this)); });
            TrayFaces();
            if (Has("downloads")) Reuse("downloads", () => Tile.Icon("downloads", TileKind.Folder, null).With(t => LoadIcon(t, Downloads, plain: true))).With(t =>
            {
                t.LabelText = () => "Téléchargements"; t.Click = () => ShowPanel(t, w => Panels.Downloads(w, Downloads));
                t.Menu = w => Ui.Menu(w, ("Ouvrir le dossier", () => Shell.Open(Downloads)));
            });
            if (Has("trash")) Reuse("trash", () => Tile.Icon("trash", TileKind.Folder, null).With(t => LoadIcon(t, Trash.Path, plain: true))).With(t =>
            {
                t.LabelText = () => "Corbeille" + (trashCount > 0 ? $" ({trashCount})" : "");
                t.Click = () => Shell.Open("shell:RecycleBinFolder");
                t.Menu = w => Ui.Menu(w, ("Ouvrir", () => Shell.Open("shell:RecycleBinFolder")),
                    ("Vider la corbeille…", () => ShowPanel(t, p => Ui.Confirm(p, "Vider la corbeille ?", "Les éléments seront supprimés définitivement.", "Vider la corbeille", Trash.Empty))));
            });
            order = Arrange(order.Select(t => t.Id).ToList()).Select(id => order.First(t => t.Id == id)).ToList();
            for (int i = order.Count - 1; i >= 0; i--) if (order[i].IsSeparator && (i == 0 || i == order.Count - 1 || order[i + 1].IsSeparator)) order.RemoveAt(i);
            Reconcile(order);

            shapeKey = Key();
            UpdateState(); Ring?.Update(); Cover?.Set(track);
            Wake();

            Tile Control(string id, string glyph, Func<string> label, Func<PanelWindow, UIElement> open) => Reuse(id, () =>
            {
                var t = new Tile(id, TileKind.Control, faces[id] = new ControlFace(glyph));
                if (open != null) t.Click = () => ShowPanel(t, open);
                return t;
            }).With(t => t.LabelText = label);
        }

        /// <summary>Passe à la nouvelle liste de cases ; les partantes restent le temps de leur animation.</summary>
        void Reconcile(List<Tile> order)
        {
            foreach (var t in tiles.Where(t => !order.Contains(t))) { t.Leaving = true; if (t.Dot != null) t.Dot.Visibility = Visibility.Hidden; }
            foreach (var t in order.Where(t => !tiles.Contains(t)))
            {
                canvas.Children.Add(t); if (t.Dot != null) canvas.Children.Add(t.Dot);
            }
            var next = new List<Tile>(order);
            foreach (var t in tiles.Where(t => t.Leaving)) next.Insert(Math.Min(tiles.IndexOf(t), next.Count), t);
            tiles.Clear(); tiles.AddRange(next);
        }

        public IntPtr Handle => hwnd;
        double soundUntil; // l'étiquette de « Paramètres » montre le volume tant qu'on tourne la molette dessus
        string SettingsLabel()
        {
            if (clock.Elapsed.TotalSeconds < soundUntil) return Audio.Volume < 0 ? "Son : aucune sortie" : Audio.Muted ? "Son coupé" : $"Son : {Math.Round(Audio.Volume * 100)} %";
            var on = new List<string>();
            if (Modes.Active != null) on.Add("mode " + Modes.Active.Name); if (dndOn) on.Add("ne pas déranger"); if (Awake.Active) on.Add("écran gardé allumé" + (Awake.Until != null ? $" jusqu'à {Awake.Until:HH:mm}" : ""));
            return "Paramètres" + (on.Count > 0 ? " : " + string.Join(", ", on) : "");
        }

        string shapeKey;
        string Key() => string.Join("|", tiles.Where(t => !t.Leaving).Select(t => t.Id));

        Tile FavTile(Favorite f)
        {
            var t = Tile.Icon("fav:" + f.Path, TileKind.App, null); t.Fav = f;
            LoadIcon(t, f.Path);
            t.LabelText = () => f.Name;
            t.Click = () => ActivateApp(t);
            t.Menu = w => Panels.AppMenu(w, this, t);
            return t;
        }

        public static async void LoadIcon(Tile t, string path, string fallback = null, bool plain = false)
        {
            plain |= path == Explorer.App; // déjà sur son carré
            t.Repaint = () => LoadIcon(t, path, fallback, plain); if (t.Kind == TileKind.App) t.From = new[] { path, fallback }.Where(x => !string.IsNullOrEmpty(x)).ToArray();
            var (img, plate) = await System.Threading.Tasks.Task.Run(() => { var i = Icons.Get(path) ?? Icons.Get(fallback); return (i, (Tint.On || S.Plates && !plain) && i is System.Windows.Media.Imaging.BitmapSource b ? new Plate(b, Tint.On) : null); });
            t.Show(plate, img);
        }

        /// <summary>L'icône d'une application du dock lui-même.</summary>
        static void Own(Tile t, ImageSource mark) { t.Repaint = async () => t.Show(Tint.On && mark is System.Windows.Media.Imaging.BitmapSource b ? await System.Threading.Tasks.Task.Run(() => new Plate(b, true)) : null, mark); if (Tint.On) t.Repaint(); }

        Dictionary<string, List<AppWindow>> loose = new Dictionary<string, List<AppWindow>>();

        Tile LooseTile(string key, List<AppWindow> ws)
        {
            var w0 = ws[0];
            var t = Tile.Icon("run:" + key, TileKind.App, null);
            var shell = w0.Aumid != null ? Apps.AppsFolder + w0.Aumid : null;
            var name = (shell != null ? Icons.DisplayName(shell) : null) ?? (w0.Exe != null ? Apps.Describe(w0.Exe) : null) ?? w0.Title;
            LoadIcon(t, shell ?? w0.Exe, w0.Exe);
            t.LabelText = () => name;
            t.Click = () => ActivateApp(t);
            t.Menu = w => Panels.AppMenu(w, this, t);
            return t;
        }

        // ---- L'ordre choisi en glissant les cases. Vide : celui de départ.

        /// <summary>Remet les cases dans l'ordre choisi. Une nouvelle case vient après celle qu'elle suit au départ ; une appli qui s'ouvre, à la suite des autres.</summary>
        static List<string> Arrange(List<string> ids)
        {
            if (S.Order == null) return ids;
            var res = S.Order.Where(ids.Contains).Distinct().ToList();
            for (int i = 0; i < ids.Count; i++)
            {
                if (res.Contains(ids[i])) continue;
                int at = i == 0 ? 0 : res.IndexOf(ids[i - 1]) + 1;
                if (ids[i].StartsWith("run:"))
                {
                    int end = res.IndexOf("s1"); if (end < 0) end = res.Count;
                    at = res.FindLastIndex(Math.Max(0, end - 1), end, x => x.StartsWith("fav:") || x.StartsWith("run:")) + 1; if (at == 0) at = end;
                }
                res.Insert(at, ids[i]);
            }
            return res;
        }
        /// <summary>Retient l'ordre affiché ; les cases absentes en ce moment gardent leur place après celle qu'elles suivaient.</summary>
        void KeepOrder(Tile dragged)
        {
            var old = S.Order ?? new List<string>();
            var now = tiles.Where(t => !t.Leaving && (!t.Id.StartsWith("run:") || t == dragged || old.Contains(t.Id))).Select(t => t.Id).ToList();
            for (int i = 0; i < old.Count; i++) if (!now.Contains(old[i])) now.Insert(i == 0 ? 0 : now.IndexOf(old[i - 1]) + 1, old[i]);
            S.Order = now; S.Favorites = S.Favorites.OrderBy(f => now.IndexOf("fav:" + f.Path)).ToList();
            Settings.Save(); BuildTiles(); Place();
        }
        public void ResetOrder() { S.Order = null; Settings.Save(); BuildTiles(); Place(); }

        /// <summary>Épingle une appli ouverte.</summary>
        public void Pin(Tile t)
        {
            var w0 = t.Windows.FirstOrDefault(); if (w0 == null) return;
            var shell = w0.Aumid != null ? Apps.AppsFolder + w0.Aumid : null;
            bool useShell = shell != null && Icons.DisplayName(shell) != null;
            if (!useShell && w0.Exe == null) return;
            AddFavorite(new Favorite { Name = t.Label, Path = useShell ? shell : w0.Exe, Exe = w0.Exe, Aumid = w0.Aumid }, -1, t.Id, true);
        }
        /// <param name="by">Case devant laquelle la mettre, ou dont elle prend la place.</param>
        public void AddFavorite(Favorite f, int at = -1, string by = null, bool replace = false)
        {
            if (Has(f)) return;
            if (Single) S.MainPins.RemoveAll(x => Apps.Twin(x, f)); // il quitte le dock du bas
            S.Favorites.Insert(at < 0 ? S.Favorites.Count : Math.Min(at, S.Favorites.Count), f);
            S.HiddenApps.RemoveAll(x => Same(x, f));
            if (S.Order != null)
            {
                S.Order.Remove("fav:" + f.Path); int i = by == null ? -1 : S.Order.IndexOf(by);
                if (i >= 0) { S.Order.Insert(i, "fav:" + f.Path); if (replace) S.Order.Remove(by); }
            }
            Settings.Save(); ScanWindows(); BuildTiles(); Place();
        }
        static bool Same(Favorite a, Favorite b)
        {
            bool Eq(string x, string y) => x != null && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
            return Eq(a.Path, b.Path) || Eq(a.Aumid, b.Aumid) || Eq(a.Exe, b.Exe) && !a.Exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
        }
        /// <summary>Une application n'a son logo que dans un seul dock. Pendant un jeu, celui-ci n'est pas là : ceux du bas montrent tout.</summary>
        public bool Single => S.ClearTaskbar && MainDocks.On && !hiddenForGame;
        public bool Has(Favorite f) => S.Favorites.Any(x => Apps.Twin(x, f));
        /// <summary>Épinglée au dock du bas : elle quitte celui-ci.</summary>
        public void Yield(Favorite f)
        {
            foreach (var x in S.Favorites.Where(x => Apps.Twin(x, f)).ToList()) { S.Favorites.Remove(x); S.Order?.Remove("fav:" + x.Path); }
            Settings.Save(); Rescan();
        }
        /// <summary>Retire une case pour de bon : l'appli ne revient pas dans le dock quand elle est ouverte.</summary>
        public void Remove(Tile t)
        {
            var w0 = t.Windows.FirstOrDefault();
            var f = t.Fav ?? new Favorite { Name = t.Label, Path = w0?.Aumid ?? w0?.Exe, Exe = w0?.Exe, Aumid = w0?.Aumid };
            if (f.Path == null) return;
            Hide(f); RemoveFavorite(f.Path);
        }
        void Hide(Favorite f) { if ((f.Exe ?? f.Aumid) != null && !S.HiddenApps.Any(x => Same(x, f))) S.HiddenApps.Add(f); }
        public void Unhide(Favorite f) { S.HiddenApps.Remove(f); Settings.Save(); ScanWindows(); BuildTiles(); Place(); }
        public void Rescan() { ScanWindows(); BuildTiles(); Place(); }
        /// <summary>Retire toutes les cases de cette application, même ajoutée par un autre chemin.</summary>
        public void RemoveFavorite(Favorite f) { foreach (var x in S.Favorites.Where(x => Apps.Twin(x, f)).ToList()) RemoveFavorite(x.Path); }
        public void RemoveFavorite(string path)
        {
            foreach (var f in S.Favorites.Where(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)).ToList()) { Hide(f); S.Favorites.Remove(f); }
            Settings.Save(); ScanWindows(); BuildTiles(); Place();
        }

        void ActivateApp(Tile t)
        {
            var ws = t.Windows;
            if (ws.Count == 0 || Running.Another(t)) { Launch(t); return; }
            var fg = Native.GetForegroundWindow();
            if (!ws.Any(w => w.Hwnd == fg)) Running.Activate(ws[0].Hwnd);
            else if (ws.Count == 1) Moves.Minimize(fg);
            else Running.Activate(ws[ws.Count - 1].Hwnd); // fait défiler les fenêtres de l'appli
        }

        public void Launch(Tile t)
        {
            var path = Running.Again(t); if (path == null) return;
            t.BounceStart = clock.Elapsed.TotalSeconds; Wake();
            if (path == Explorer.App) Finder.Call(this, t.Windows.Count > 0); else OpenFile(path);
        }
        void Middle(Tile t) { if (t == null) return; if (t.Kind == TileKind.App) Launch(t); else if (t.Id == "settings") { Audio.Muted = !Audio.Muted; soundUntil = clock.Elapsed.TotalSeconds + 1.2; Notice(t, 1.2); } }

        // ------------------------------------------------------------------ Actualisation

        /// <summary>Pendant un jeu, la touche Windows fait venir les docks avec le menu Démarrer. Ils repartent avec lui, sauf si la souris est dessus.</summary>
        bool called, starting; public bool InPlay => hiddenForGame || called; public bool Called => called;
        int coming; // le menu s'ouvre : le jeu est encore devant pour un instant
        public void Call() { called = true; coming = Environment.TickCount + 4000; CheckGame(); MainDocks.Front(); }
        public bool Opened(Tile t) => panel != null && panelTile == t;
        static Native.WinEventProc onFront; // gardé ici pour ne pas être libéré
        Follow follow;
        /// <summary>Windows signale qu'une application passe en plein écran, ou en sort : les docks suivent aussitôt.</summary>
        public void FullScreen() { if (!placed) return; CheckGame(); MainDocks.Front(); }
        void CheckGame()
        {
            var fg = Native.GetForegroundWindow(); if (fg == IntPtr.Zero) return; Native.GetWindowThreadProcessId(fg, out var pid); bool mine = pid == System.Diagnostics.Process.GetCurrentProcess().Id;
            bool start = Running.InStart(fg); if (start != starting) { starting = start; if (start) Reveal(); else if (S.AutoHide && !IsMouseOver && panel == null) Leave(); }
            if (coming != 0 && (mine && panel != null || coming - Environment.TickCount < 0)) { coming = 0; Raise(); } // en se fermant, le menu de Windows a pu remettre le jeu devant les docks
            if (hiddenForGame && mine && panel != null) called = true; // le menu est là : les docks l'accompagnent
            // Un jeu lancé en administrateur garde ses touches pour lui, et c'est le menu de Windows qui s'ouvre : celui du dock prend sa place.
            if (hiddenForGame && start) { called = true; if (startKey) Shortcuts.AskStart(); }
            else if (called && coming == 0 && !Running.InStart(fg) && !mine && Native.Class(fg) != "Shell_TrayWnd" && !(Running.Fullscreen(fg) && (IsMouseOver || panel?.IsMouseOver == true))) { called = false; panel?.Dismiss(); Dispatcher.BeginInvoke(new Action(MainDocks.Front)); }
            bool full = !called && InGame(); (follow = follow ?? new Follow(FullScreen)).On(full ? fg : IntPtr.Zero); if (full == hiddenForGame) return;
            hiddenForGame = full; Shade.Playing(full); if (full) { EndPeek(); panel?.Dismiss(); Toast.Clear(); Snip.Cancel(); }
            Native.ShowWindow(hwnd, full ? Native.SW_HIDE : Native.SW_SHOWNOACTIVATE); main.Drop.Show(!full); Hotkey(!full); Listen(); ClearTaskbar(); Shelf.Shown(!InPlay); Island.Playing(InPlay);
            if (called) { slideGoal = 0; Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE); Wake(); } // au-dessus du jeu
            else if (S.AutoHide && !full && !IsMouseOver && panel == null) Leave();
        }

        /// <summary>Vrai pour ce qui est sur l'écran du jeu, donc caché derrière lui.</summary>
        public bool Covers(System.Drawing.Rectangle r) => hiddenForGame && WinForms.Screen.FromRectangle(r).DeviceName == Screen.DeviceName;
        bool half; int ticks, btRead; bool? btOn; static bool dndOn => Dnd.Now;
        int beats;
        void Tick()
        {
            if (placed)
            {
                CheckGame();
            }
            Awake.Tick(); Modes.Tick(); ScreenTime.Tick(); Playing.Tick(); Recorder.Replay.Fast = Playing.Screen; if (S.Replay && S.ReplayGames && Playing.Near != rewound) Rewind(); WindowsNotices(); half = !half;
            if (half && (!hiddenForGame && ControlCenter.Has("perf") || Widgets.Busy)) Perf.Sample();
            Widgets.Tick(); Concert.Tick();
            if (++beats % 4 == 0) Lean.Beat(panel == null && !rendering && !dragging && !Snip.Open && !Scroller.On && !Recorder.On && !Recorder.Replay.On);
            if (hiddenForGame) { MainDocks.Scan(null); return; }
            if (ticks % 21600 == 21599) System.Threading.Tasks.Task.Run(() => LookForUpdate(false)); // toutes les 6 heures
            CheckBatteries(); if (ticks > 3) Reminders.Tick(this); NextNotice();
            ScanWindows(); ReadMusic();
            if (Key() != ExpectedKey()) { BuildTiles(); Place(); }
            UpdateState();
            if (ticks++ % 4 == 0) Slow();
        }

        // ---- Musique : lue seulement si elle a sa place dans le dock.
        Track track;
        async void ReadMusic()
        {
            if (!Music.Docked) { track = null; return; }
            var t = await Music.Read(); if (t == track) return;
            track = t; if (Key() != ExpectedKey()) { BuildTiles(); Place(); } else Cover?.Set(t);
        }
        public void MusicChanged() { ReadMusic(); if (Key() != ExpectedKey()) { BuildTiles(); Place(); } }

        // ---- Raccourci clavier ; rendu aux autres programmes en jeu et pendant qu'on en choisit un nouveau.
        public bool HotkeyTaken { get; private set; }
        public bool SearchTaken { get; private set; }
        public bool ReplayTaken { get; private set; }
        public void Hotkey(bool on)
        {
            if (hwnd == IntPtr.Zero) return;
            Native.UnregisterHotKey(hwnd, 1); Native.UnregisterHotKey(hwnd, 3); Native.UnregisterHotKey(hwnd, 7);
            if ((on || hiddenForGame) && S.Replay && S.ReplayKey != 0) ReplayTaken = !Native.RegisterHotKey(hwnd, 7, (uint)S.ReplayMods | 0x4000, (uint)S.ReplayKey); // surtout utile en jeu
            if (on && S.SearchKey != 0) SearchTaken = !Native.RegisterHotKey(hwnd, 3, (uint)S.SearchMods | 0x4000, (uint)S.SearchKey);
            if (on && S.HotkeyKey != 0) HotkeyTaken = !Native.RegisterHotKey(hwnd, 1, (uint)S.HotkeyMods | 0x4000 /*sans répétition*/, (uint)S.HotkeyKey);
        }
        /// <summary>La recherche, sur l'écran où se trouve la souris.</summary>
        public void Find()
        {
            if (hiddenForGame || Snip.Open || Scroller.On) return; bool same = panel != null && panelTile == null && !panel.IsMenuOf((Func<PanelWindow, UIElement>)Seeker); panel?.Dismiss(); if (same) return;
            Remember(); HideBubble(); EndPeek(); Native.GetCursorPos(out var at); var area = WinForms.Screen.FromPoint(new System.Drawing.Point(at.X, at.Y)).WorkingArea; Show(null).Open(Seeker, area.Left + area.Width / 2, area.Top + area.Height / 5, area, 1, true);
        }
        /// <summary>Le partage avec le téléphone, avec ce qu'on vient de lui donner.</summary>
        public void ShowPhone() { if (hiddenForGame) return; panel?.Dismiss(); ShowPanel(null, Phone.Page, true); }
        /// <summary>La dictée de Windows, dans la fenêtre où l'on était : on parle, le texte s'écrit.</summary>
        public async void Dictate()
        {
            if (InPlay) return; var to = target; panel?.Dismiss(); if (to != IntPtr.Zero) Native.SetForegroundWindow(to); for (int i = 0; i < 20 && to != IntPtr.Zero && Native.GetForegroundWindow() != to; i++) await System.Threading.Tasks.Task.Delay(25);
            await Shortcuts.Dictate();
        }
        /// <summary>Une question au milieu de l'écran où est la souris.</summary>
        public void Ask(string title, string detail, string yes, Action run)
        {
            panel?.Dismiss(); Native.GetCursorPos(out var at); var area = WinForms.Screen.FromPoint(new System.Drawing.Point(at.X, at.Y)).WorkingArea; Show(null).Open(p => Ui.Confirm(p, title, detail, yes, run), area.Left + area.Width / 2, area.Top + area.Height / 5, area, 1, true);
        }
        UIElement Seeker(PanelWindow w) => Search.Panel(w, this);
        public void CopyNumber(string n) { bool ok = Shots.Copy(n.Replace(" ", "")); Notify(() => Toast.Badge("\uE8EF", ok ? "Accent" : "Red"), n, ok ? "Résultat copié." : "Non copié : un autre programme utilise le presse-papiers.", keep: false); }
        UIElement Center_(PanelWindow w) => ControlCenter.Build(w, this);
        /// <summary>Avec le raccourci. Sans sa case dans le dock, le panneau s'ouvre au milieu.</summary>
        void OpenSettings()
        {
            if (hiddenForGame) return; slideGoal = 0; Wake();
            if (tiles.FirstOrDefault(t => t.Id == "settings" && !t.Leaving) is Tile s) s.Click(); else ShowPanel(null, Center_, true);
        }

        int slows; bool renewing;
        /// <summary>Toutes les 30 secondes : les applications mises à jour, qui ont changé d'icône ou de dossier.</summary>
        async void RenewIcons()
        {
            if (renewing) return; renewing = true;
            try
            {
                var apps = tiles.Concat(MainDocks.Tiles).Where(t => t.Kind == TileKind.App && !t.Leaving).ToList(); var paths = apps.SelectMany(t => t.From).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); var live = new HashSet<string>(tiles.Concat(MainDocks.Tiles).SelectMany(t => t.Windows).Select(w => w.Exe).Where(x => x != null), StringComparer.OrdinalIgnoreCase); var known = S.Favorites.Concat(S.MainPins ?? new List<Favorite>()).Concat(S.HiddenApps).ToList();
                var (moved, changed) = await System.Threading.Tasks.Task.Run(() => (known.SelectMany(f => new[] { f.Path, f.Exe }).Where(p => p != null && !live.Contains(p)).Distinct().Select(p => (p, to: Apps.Moved(p))).Where(m => m.to != null).ToDictionary(m => m.p, m => m.to), new HashSet<string>(paths.Where(Icons.Renew), StringComparer.OrdinalIgnoreCase)));
                if (moved.Count > 0)
                {
                    foreach (var f in known) { if (f.Path != null && moved.TryGetValue(f.Path, out var to)) f.Path = to; if (f.Exe != null && moved.TryGetValue(f.Exe, out to)) f.Exe = to; }
                    if (S.Order != null) S.Order = S.Order.Select(o => o.StartsWith("fav:") && moved.TryGetValue(o.Substring(4), out var to) ? "fav:" + to : o).Distinct().ToList();
                    Settings.Save(); ScanWindows(); BuildTiles(); Place(); MainDocks.Sync();
                }
                foreach (var t in apps.Where(t => t.From.Any(changed.Contains))) t.Repaint?.Invoke(); if (changed.Count + moved.Count > 0) Widgets.Redraw();
            }
            catch (Exception e) { Log.Write("Icônes des applications", e); }
            finally { renewing = false; }
        }
        async void Slow()
        {
            CheckFiles(); if (slows > 0) Backup.Daily(); if (slows++ % 8 == 0) RenewIcons();
            var d = await System.Threading.Tasks.Task.Run(async () => { Net.Refresh(); Dnd.Get(); return (bt: await Radio.Get(RadioKind.Bluetooth), trash: Trash.Count()); });
            UpdateState();
            if (btOn != d.bt) { btOn = d.bt; if (btOn == true) await Docks.Bluetooth.Refresh(); }
            else if (btOn == true && ticks - btRead > 300) { btRead = ticks; await Docks.Bluetooth.Refresh(); }
            if (trashCount != d.trash)
            {
                bool flip = trashCount > 0 != d.trash > 0; trashCount = d.trash;
                if (flip) { var (img, plate) = await System.Threading.Tasks.Task.Run(() => { var i = Icons.Get(Trash.Path, fresh: true); return (i, Tint.On && i is System.Windows.Media.Imaging.BitmapSource b ? new Plate(b, true) : null); }); tiles.Where(t => t.Id == "trash").ToList().ForEach(t => { t.Show(plate, img); if (Anim.On) t.Push = 1.6; }); Wake(); }
            }
        }
        ControlFace Face(string id) => faces.TryGetValue(id, out var f) ? f : null;

        void UpdateState()
        {
            Face("settings")?.Active(dndOn ? "Indigo" : Awake.Active ? "Orange" : null);
            if (!S.Hidden.Contains("bell")) { int left = History.Unseen; Face("bell")?.Active(left > 0 ? "Red" : null); if (left > rung && rung >= 0) Anim.Swing(Face("bell")?.Sign); rung = left; }
            if (!S.Hidden.Contains("clock")) { if (tiles.FirstOrDefault(t => t.Id == "clock" && !t.Leaving) is Tile c) { ((ClockFace)c.Child).Update(); if (c.Tall != ClockFace.Tall) { c.Tall = ClockFace.Tall; Place(); } } _ = Weather.Refresh(); }
        }

        void UpdateMouse() => Ring?.Update();

        // ---- Notifications : jamais en jeu ; ce qui arrive pendant une partie s'affiche à la sortie.
        bool InGame() { var b = Screen.Bounds; return Running.InGame(b, new POINT { X = b.Right - (int)((Edge + ColumnWidth / 2) * pxScale), Y = b.Top + b.Height / 2 }, hiddenForGame); }

        readonly Queue<Action> notices = new Queue<Action>();
        /// <summary>Quatre notifications à la fois au plus ; les suivantes attendent leur tour.</summary>
        /// <param name="keep">Faux : simple réponse à un geste, qui n'a rien à faire dans l'historique.</param>
        public void Notify(Func<UIElement> icon, string title, string text, Action click = null, string from = null, string aumid = null, bool keep = true)
        {
            var past = keep ? History.Add(icon(), title, text, click, from, aumid) : null;
            notices.Enqueue(() => Toast.Show(icon(), title, text, Beside, Screen.WorkingArea.Top + (int)(12 * pxScale), click, from, () => History.See(past)));
            NextNotice();
        }
        /// <summary>Un rappel : il reste affiché jusqu'à ce qu'on s'en occupe.</summary>
        public void Remind(string what, string when, bool first, Action open, Action seen, Action later, Action lost)
        {
            UIElement Icon() => Toast.Badge("\uEA8F", "Orange"); var past = first ? History.Add(Icon(), what, when, open, "Rappel") : null;
            notices.Enqueue(() => Toast.Show(Icon(), what, when, Beside, Screen.WorkingArea.Top + (int)(12 * pxScale), open, "Rappel", () => { History.See(past); seen(); }, later, lost)); NextNotice();
        }
        /// <summary>Bord droit de ce qui se pose à côté du dock, sans jamais le couvrir.</summary>
        int Beside { get { int r = Screen.WorkingArea.Right; return (S.AutoHide ? r : Math.Min(r, Screen.Bounds.Right - (int)((ColumnWidth + Edge) * pxScale))) - (int)(12 * pxScale); } }

        // ---- Captures d'écran
        public void Captures()
        {
            Shelf.Corner = () => (Beside, Screen.WorkingArea.Bottom - (int)(12 * pxScale)); Shortcuts.Cancel = () => { if (Scroller.On) Scroller.Stop(false); else Snip.Cancel(); }; Shortcuts.Whole = () => { if (Scroller.On) Scroller.Stop(true); else Snip.Whole(); };
            Shelf.Read = ReadText; Shortcuts.Pasted = Shelf.Pasted; Shortcuts.Glance = Glance.Key; Shortcuts.Snip = () => { if (Recorder.On && !Snip.Open) Recorder.Stop(true); else if (Scroller.On) Scroller.Stop(true); else StartSnip(null); }; // le même raccourci arrête la vidéo ou le défilement
            Snip.Ended = () => { Shelf.Shown(!InPlay); Listen(); };
            if (onFront == null) { onFront = (h, ev, w, o, c, th, ti) => { Usage.Front(w); if (panel != null && !panel.Hold && Running.InShell(w)) Dispatcher.BeginInvoke(new Action(() => panel?.Dismiss())); Dispatcher.BeginInvoke(new Action(Widgets.Settle), DispatcherPriority.Background); Dispatcher.BeginInvoke(new Action(Mission.Front)); if (MainDocks.On) Dispatcher.BeginInvoke(new Action(MainDocks.Front)); if (placed && InPlay) Dispatcher.BeginInvoke(new Action(CheckGame)); }; Native.SetWinEventHook(3 /*premier plan*/, 3, IntPtr.Zero, onFront, 0, 0, 0); }
            Listen(); Shots.Watch(S.Captures ? p => Shelf.Add(p) : (Action<string>)null); if (!S.Captures) Shelf.Clear();
        }
        async void StartSnip(SnipMode? only)
        {
            if (Snip.Open || Scroller.On) return;
            panel?.Dismiss(); PanelWindow.Vanish(); if (Shelf.Any || Loose.On) { Shelf.Shown(false); await System.Threading.Tasks.Task.Delay(80); } // les captures déjà rangées n'ont rien à faire sur la nouvelle
            Snip.Begin(got =>
            {
                if (got.Mode == SnipMode.Text) { ReadText(got.Image); return; }
                if (got.Mode == SnipMode.Video) { Record(got); return; }
                if (got.Mode == SnipMode.Scroll) { Roll(got); return; }
                if (got.Mode == SnipMode.Color)
                {
                    var picked = Snip.Code(got.Color); S.Colors.Remove(picked); S.Colors.Insert(0, picked); if (S.Colors.Count > 12) S.Colors.RemoveRange(12, S.Colors.Count - 12); Settings.Save(); CopyColor(picked); return;
                }
                Keep(got.Image);
            }, only);
            Listen(); // Échap doit marcher même si les raccourcis sont coupés
        }
        async void Keep(System.Windows.Media.Imaging.BitmapSource img)
        {
            Shots.Copy(img); try { Shelf.Add(await Shots.Save(img)); } catch (Exception e) { Log.Write("Enregistrement de la capture", e); Notify(() => Toast.Badge("\uE783", "Red"), "Capture non enregistrée", "Elle est quand même copiée : colle-la avec Ctrl + V."); }
        }
        async void Roll(Taken zone)
        {
            RollBar bar = null; Shelf.Shown(false);
            try
            {
                await System.Threading.Tasks.Task.Delay(250); if (Scroller.On) return; // l'écran assombri a le temps de disparaître
                bar = new RollBar(zone.Area, zone.Screen); var job = Scroller.Start(zone.Area, h => Dispatcher.BeginInvoke(new Action(() => bar.Tall(h)))); Shortcuts.Snipping = true; Listen();
                var (img, how) = await job; if (img != null) Keep(img);
                if (how == Rolled.Stuck) Notify(() => Toast.Badge("\uEC8F", "Accent"), "Rien à faire défiler ici", "La zone visible est quand même capturée.", keep: false);
                if (how == Rolled.Lost) Notify(() => Toast.Badge("\uEC8F", "Accent"), "Capture arrêtée en route", "La page changeait trop pour continuer. Le début est gardé.", keep: false);
            }
            catch (Exception e) { Log.Write("Capture qui défile", e); Notify(() => Toast.Badge("\uE783", "Red"), "Capture impossible", "Le détail est dans le journal du dock.", keep: false); }
            finally { bar?.Dismiss(false); Shortcuts.Snipping = Snip.Open; Shelf.Shown(!InPlay); Listen(); Shots.Free(); }
        }
        public void CopyColor(string code)
        {
            bool ok = Shots.Copy(code); var c = (Color)ColorConverter.ConvertFromString(code);
            Notify(() => new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = new SolidColorBrush(c), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center }.With(b => b.SetResourceReference(Border.BorderBrushProperty, "Stroke")), code, ok ? "Couleur copiée." : "Non copiée : un autre programme utilise le presse-papiers.", keep: false);
        }
        /// <summary>La pipette seule, sans la barre de capture.</summary>
        int rung = -1; // notifications déjà annoncées par la cloche
        public async void PickColor() { HideBubble(); await System.Threading.Tasks.Task.Delay(150); StartSnip(SnipMode.Color); }
        /// <summary>Ouvre le choix de zone depuis le menu du dock, une fois celui-ci disparu de l'écran.</summary>
        public async void TakeShot() { await System.Threading.Tasks.Task.Delay(150); Shortcuts.Snip(); }
        /// <summary>Les dernières secondes des écrans, prêtes à être gardées : met tout en accord avec les réglages.</summary>
        bool rewound; // la dernière fois, un jeu était en cours
        public void Rewind()
        {
            Recorder.Replay.Failed = () => Dispatcher.BeginInvoke(new Action(() => Notify(() => Toast.Badge("\uE783", "Red"), "Un écran n'est pas enregistré", "Le détail est dans le journal du dock.")));
            Recorder.Replay.Mute = () => Dispatcher.BeginInvoke(new Action(() => Notify(() => Toast.Badge("\uF781", "Red"), "Micro non enregistré", "Autorise les applications de bureau dans Paramètres › Confidentialité › Microphone.")));
            rewound = Playing.Near; Recorder.Replay.Sync(S.Replay && (!S.ReplayGames || rewound), S.ReplaySeconds, S.ReplayMic); Hotkey(!hiddenForGame);
        }
        public async void KeepLast()
        {
            if (!Recorder.Replay.On) { if (S.Replay) Notify(() => Toast.Badge("\uE7FC", "Orange"), "Rien à garder", "L'enregistrement attend un jeu."); return; }
            if (Recorder.Replay.Busy) return; if (InPlay) System.Media.SystemSounds.Asterisk.Play(); // un jeu peut tout recouvrir : un son dit que c'est noté
            try
            {
                var at = DateTime.Now; var dir = Reels.Folder(Playing.Now(), at); var got = await Recorder.Replay.Keep(dir, at); if (got.Count == 0) { Reels.Tidy(dir); Notify(() => Toast.Badge("\uE783", "Red"), "Rien à garder pour l'instant", "L'enregistrement vient de commencer. Réessaie dans quelques secondes."); return; }
                foreach (var film in got) Shelf.Add(film.Path, film.Poster, $"{RecordBar.Length(film.Length)}  ·  {Math.Max(.1, new System.IO.FileInfo(film.Path).Length / 1e6):0.0} Mo", S.ReplayShow && hiddenForGame);
            }
            catch (Exception e) { Log.Write("Dernières secondes", e); }
        }
        async void Record(Taken zone)
        {
            RecordBar bar = null;
            try
            {
                await System.Threading.Tasks.Task.Delay(250); // l'écran assombri a le temps de disparaître
                if (Recorder.On) return; bar = new RecordBar(zone.Area, zone.Screen);
                var film = await Recorder.Start(zone.Area, e => Dispatcher.BeginInvoke(new Action(() => Notify(() => Toast.Badge("\uE783", "Red"), "Vidéo non enregistrée", "Windows n'a pas pu filmer cette zone. Le détail est dans le journal du dock."))));
                if (film != null) Shelf.Add(film.Path, film.Poster, $"{RecordBar.Length(film.Length)}  ·  {Math.Max(.1, new System.IO.FileInfo(film.Path).Length / 1e6):0.0} Mo");
            }
            catch (Exception e) { Log.Write("Vidéo de l'écran", e); }
            finally { bar?.Dismiss(false); }
        }
        async void ReadText(System.Windows.Media.Imaging.BitmapSource img)
        {
            string text; try { text = await Reader.Read(img); } catch (Exception e) { Log.Write("Lecture du texte", e); text = ""; }
            if (string.IsNullOrEmpty(text)) { Notify(() => Toast.Badge("\uE8D2", "Orange"), text == null ? "Lecture du texte indisponible" : "Aucun texte trouvé", text == null ? "Ajoute « Reconnaissance optique de caractères » à ta langue, dans les paramètres de langue de Windows." : "Essaie avec une zone plus grande ou un texte plus net."); return; }
            bool ok = Shots.Copy(text); Notify(() => Toast.Badge("\uE8D2", ok ? "Green" : "Red"), ok ? "Texte copié" : "Texte non copié", ok ? text.Replace("\r\n", " ") : "Un autre programme utilise le presse-papiers. Réessaie.", keep: false);
        }
        public void Listen()
        {
            bool start = MainDocks.On && S.AppleStart; if (start != startKey && hwnd != IntPtr.Zero) { Native.UnregisterHotKey(hwnd, 4); if (start && !Native.RegisterHotKey(hwnd, 4, 8 /*Win*/ | 0x4000, Shortcuts.Start)) Log.Write("Touche Windows indisponible"); startKey = start; }
            Keymap.Load(); Shortcuts.Game = hiddenForGame; Shortcuts.StartOn = start; Shortcuts.LoudOn = S.Loud && !InPlay; Shortcuts.LightOn = S.LightKeys && !InPlay; Shortcuts.SnipOn = S.Captures; Shortcuts.ClipsOn = S.Clips; Shortcuts.GlanceOn = S.Glance && !InPlay; Shortcuts.Listen((S.Captures || S.Clips || Snip.Open || Scroller.On || S.ClearTaskbar || S.Glance || S.Mission || S.MacFinder || S.Loud || S.LightKeys) && !hiddenForGame || start || Keymap.Any || Keymap.Waiting);
            if (S.Mission != missionKey && hwnd != IntPtr.Zero) { Native.UnregisterHotKey(hwnd, 5); missionKey = S.Mission && Native.RegisterHotKey(hwnd, 5, 8 /*Win*/ | 0x4000, Shortcuts.Spread); if (S.Mission && !missionKey) Log.Write("Win + Tab indisponible"); }
            if (S.MacFinder != filesKey && hwnd != IntPtr.Zero) { Native.UnregisterHotKey(hwnd, 6); filesKey = S.MacFinder && Native.RegisterHotKey(hwnd, 6, 8 /*Win*/ | 0x4000, Shortcuts.Folders); if (S.MacFinder && !filesKey) Log.Write("Win + E indisponible"); }
            Shortcuts.FilesOn = filesKey && !InPlay; Shortcuts.MissionOn = missionKey && !InPlay;
            if (S.Assistant != cutKey && hwnd != IntPtr.Zero) { Native.UnregisterHotKey(hwnd, 8); cutKey = S.Assistant && Native.RegisterHotKey(hwnd, 8, 8 | 4 /*Win + Maj*/ | 0x4000, Shortcuts.Cut); } Assistant.Tell();
        }
        bool startKey, missionKey, filesKey, cutKey;

        // ---- Presse-papiers
        public void KeepClips()
        {
            Native.UnregisterHotKey(hwnd, 2); if (S.Clips && !Native.RegisterHotKey(hwnd, 2, 8 /*Win*/ | 0x4000, Shortcuts.Relay)) Log.Write("Win + V indisponible");
            Docks.Clips.Listen(S.Clips); Listen();
        }
        void OpenClips() { if (hiddenForGame || !S.Clips || Snip.Open) return; slideGoal = 0; Wake(); ShowPanel(null, w => Panels.Clipboard(w, this), true); }
        /// <summary>Remet une copie dans le presse-papiers et la colle dans la fenêtre où l'on était.</summary>
        public async void Paste(Clip c)
        {
            var to = target; if (to != IntPtr.Zero) Native.SetForegroundWindow(to); panel?.Dismiss();
            if (!await Docks.Clips.Put(c)) { Notify(() => Toast.Badge("\uE783", "Red"), "Impossible de coller", c.Kind == 'f' ? "Ce fichier a été déplacé ou supprimé." : "Un autre programme utilise le presse-papiers. Réessaie."); return; }
            for (int i = 0; i < 20 && Native.GetForegroundWindow() != to; i++) await System.Threading.Tasks.Task.Delay(25);
            if (to != IntPtr.Zero && Native.GetForegroundWindow() == to) await Shortcuts.Paste(); // sinon, la copie est prête pour Ctrl + V
        }
        void NextNotice() { while (placed && !InPlay && !Scroller.On && !Toast.Full && notices.Count > 0) notices.Dequeue()(); }

        bool asked, reading;
        async void WindowsNotices()
        {
            if (!placed) return;
            if (S.WindowsToasts == WindowsToasts.Leave) WindowsToasts.Restore(); else WindowsToasts.Follow(BannerPlace);
            if (S.WindowsToasts != WindowsToasts.Restyle && !S.Badges || reading) return;
            reading = true;
            try
            {
                if (!WindowsToasts.Allowed && ticks % 60 == 59) asked = false; // l'autorisation a pu être donnée entre-temps
                if (!asked) { asked = true; await WindowsToasts.Ask(); }
                foreach (var n in await WindowsToasts.New())
                {
                    Badges.Arrived(n.Aumid, n.App); if (S.WindowsToasts != WindowsToasts.Restyle) continue;
                    UIElement Icon() => n.Icon != null ? new Image { Source = n.Icon, Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Center } : Toast.Badge("\uEA8F", "Accent");
                    Action open = () => { WindowsToasts.Remove(n.Id); if (n.Aumid != null) Shell.Open("shell:AppsFolder\\" + n.Aumid); }; var from = n.App == n.Title ? null : n.App;
                    if (InPlay || dndOn) { History.Add(Icon(), n.Title, n.Text, open, from, n.Aumid); continue; } // pas montrée, mais à retrouver dans l'historique
                    WindowsToasts.CheckBanner(); Notify(Icon, n.Title, n.Text, open, from, n.Aumid);
                }
            }
            catch (Exception e) { Log.Write("Notifications de Windows", e); }
            finally { reading = false; }
        }
        /// <summary>Où mettre la bannière de Windows : hors de l'écran si le dock la remplace ou en jeu, sinon en haut à droite.</summary>
        POINT? BannerPlace(RECT b)
        {
            if (InPlay || S.WindowsToasts == WindowsToasts.Restyle && WindowsToasts.Reading) return new POINT { X = WinForms.SystemInformation.VirtualScreen.Right + 100, Y = b.Top };
            var wa = Screen.WorkingArea; int right = S.AutoHide ? wa.Right : Math.Min(wa.Right, Screen.Bounds.Right - (int)((ColumnWidth + Edge) * pxScale));
            return new POINT { X = right - b.Width, Y = wa.Top };
        }
        public void WindowsToastsChanged() { asked = false; WindowsNotices(); }

        /// <summary>Notifications qu'on peut couper dans les réglages.</summary>
        public static readonly (string id, string name)[] Notices = { ("mouse", "Batterie de la souris"), ("bt", "Batterie des appareils Bluetooth"), ("downloads", "Téléchargement terminé"), ("disk", "Disque presque plein"), ("notes", "Rappels des notes") };
        static bool Wants(string id) => !S.Muted.Contains(id);

        readonly BatteryAlert mouse = new BatteryAlert(); readonly Dictionary<string, BatteryAlert> devices = new Dictionary<string, BatteryAlert>();
        void CheckBatteries()
        {
            if (MouseBattery.Online && MouseBattery.Percent >= 0)
            {
                int l = mouse.Next(MouseBattery.Percent, MouseBattery.Charging);
                if (l != 0 && Wants("mouse")) Notify(() => new BatteryRing(46).With(x => x.Update()),
                    l == 100 ? "Souris chargée" : l == 10 ? "Souris presque vide" : "Batterie de la souris faible",
                    l == 100 ? "La batterie est à 100 %. Tu peux la débrancher." : $"Il reste {MouseBattery.Percent} %. Pense à la brancher.");
            }
            foreach (var d in Docks.Bluetooth.Devices.Where(d => d.Connected && d.Battery >= 0))
            {
                if (!devices.TryGetValue(d.Id, out var a)) devices[d.Id] = a = new BatteryAlert();
                if (a.Next(d.Battery, false) != 0 && Wants("bt")) Notify(() => Toast.Badge("\uE702", "Accent"), "Batterie faible : " + d.Name, $"Il reste {d.Battery} %. Pense à le recharger.");
            }
        }

        int diskTick = -1000; bool checking;
        async void CheckFiles()
        {
            if (checking) return; checking = true;
            try
            {
                bool disk = ticks - diskTick > 60; if (disk) diskTick = ticks;
                var d = await System.Threading.Tasks.Task.Run(() => { Thumbs.Warm(Downloads); return (files: Downloading.Finished(), disks: disk ? Disks.Read() : null); });
                if (d.files.Any(Updater.Concerns)) { await System.Threading.Tasks.Task.Run(() => LookForUpdate(false)); d.files.RemoveAll(Updater.Concerns); }
                if (d.files.Count > 0 && Wants("downloads"))
                {
                    var last = d.files[d.files.Count - 1]; var img = await System.Threading.Tasks.Task.Run(() => Icons.Get(last, 96));
                    Notify(() => new Image { Source = img, Width = 42, Height = 42 }, d.files.Count > 1 ? d.files.Count + " téléchargements terminés" : "Téléchargement terminé",
                        d.files.Count > 1 ? string.Join(", ", d.files.Select(System.IO.Path.GetFileName)) : System.IO.Path.GetFileName(last), () => Explorer.Show(last));
                }
                if (d.disks == null) return;
                var before = string.Join("|", S.LowDisks);
                foreach (var (name, free, total) in d.disks)
                    if (Disks.Low(name, free, total, S.LowDisks) && Wants("disk"))
                        Notify(() => Toast.Badge("\uEDA2", "Orange"), $"Disque {name} presque plein", $"Il reste {Disks.Size(free)} sur {Disks.Size(total)}. Clique pour faire de la place.", () => Shell.Open("ms-settings:storagesense"));
                if (before != string.Join("|", S.LowDisks)) Settings.Save();
            }
            catch (Exception e) { Log.Write("Téléchargements et disques", e); }
            finally { checking = false; }
        }

        Version told;
        /// <summary>Cherche une nouvelle version (Téléchargements, puis GitHub) et propose de l'installer. À appeler hors du fil d'affichage.</summary>
        public void LookForUpdate(bool answer)
        {
            Updater.Find(Downloads); bool found = Updater.FindOnline();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (found && (answer || told != Updater.Ready))
                {
                    told = Updater.Ready;
                    Notify(() => Toast.Badge("\uE896", "Green"), "Nouvelle version de Docks", $"La version {Updater.Say(told)} est " + (Updater.Online ? "disponible" : "dans tes téléchargements") + ". Clique pour l'installer.", InstallUpdate);
                }
                else if (!found && answer) Notify(() => Toast.Badge("\uE73E", "Green"), "Docks est à jour", $"Version {Updater.Say(Updater.Current)}. Aucune version plus récente trouvée.", keep: false);
            }));
        }
        /// <summary>Passe de la version normale à celle d'essai, ou l'inverse : le dock se relance.</summary>
        public async System.Threading.Tasks.Task<bool> Switch(bool trial)
        {
            Settings.Save(); bool none = false; if (await System.Threading.Tasks.Task.Run(() => trial ? Updater.ToTrial(out none) : Updater.ToNormal())) { Quit(); return true; }
            if (none) Notify(() => Toast.Badge("\uE73E", "Green"), "Pas de version d'essai", "Aucune n'est disponible pour l'instant.", keep: false);
            else Notify(() => Toast.Badge("\uE783", "Red"), "Changement impossible", "Vérifie la connexion internet, puis réessaie.", keep: false);
            return false;
        }
        async void InstallUpdate()
        {
            Settings.Save();
            if (await System.Threading.Tasks.Task.Run(Updater.Fetch) && Updater.Install()) Quit();
            else { told = null; Notify(() => Toast.Badge("\uE783", "Red"), "Mise à jour impossible", "Réessaie dans Réglages, ou remplace Docks.exe à la main."); }
        }

        /// <summary>Rattache les fenêtres ouvertes aux favoris ; le reste forme les applis « ouvertes ».</summary>
        void ScanWindows()
        {
            var all = Running.Windows(); var map = S.Favorites.ToDictionary(f => f, f => new List<AppWindow>());
            var others = new Dictionary<string, List<AppWindow>>(StringComparer.OrdinalIgnoreCase);
            foreach (var w in all)
            {
                var f = S.Favorites.FirstOrDefault(x => Running.SameId(x, w)) ?? S.Favorites.FirstOrDefault(x => Running.SameExe(x, w));
                if (f != null) { map[f].Add(w); continue; }
                if (S.HiddenApps.Any(x => Running.SameId(x, w) || Running.SameExe(x, w))) continue;
                if (Single && Screen.Primary && MainDocks.Pinned(w)) continue; // sa case est en bas du même écran
                var key = w.Aumid ?? w.Exe; if (key == null) continue;
                if (!others.TryGetValue(key, out var l)) others[key] = l = new List<AppWindow>();
                l.Add(w);
            }
            if (Single) foreach (var k in others.Where(o => !o.Value.Any(OnScreen)).Select(o => o.Key).ToList()) others.Remove(k); // ouverte seulement sur un autre écran : dans le dock de cet écran
            // Garder l'ordre d'apparition : sinon les cases sauteraient à chaque changement de fenêtre active.
            var ordered = new Dictionary<string, List<AppWindow>>(StringComparer.OrdinalIgnoreCase);
            if (S.ShowRunning)
            {
                foreach (var k in loose.Keys) if (others.TryGetValue(k, out var l)) ordered[k] = l;
                foreach (var k in others.Keys) if (!ordered.ContainsKey(k)) ordered[k] = others[k];
            }
            loose = ordered; mine = new HashSet<IntPtr>(map.Values.Concat(loose.Values).SelectMany(l => l).Select(w => w.Hwnd));
            foreach (var t in tiles.Where(t => t.Kind == TileKind.App && !t.Leaving))
            {
                t.Windows = t.Fav != null ? (map.TryGetValue(t.Fav, out var l) ? l : new List<AppWindow>()) : t.Id.StartsWith("run:") && loose.TryGetValue(t.Id.Substring(4), out l) ? l : new List<AppWindow>();
                if (t.Dot != null) t.Dot.Visibility = t.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            }
            Badges.Show(tiles); if (!MainDocks.On) { ClearTaskbar(); if (!InPlay) Running.Bars(all); } else { Taskbar.Restore(); MainDocks.Scan(all); }
        }
        public void ClearTaskbar() => Taskbar.Without(!MainDocks.On && S.ClearTaskbar && !InPlay && Shortcuts.Listening && !Taskbar.Blind() ? tiles.Where(t => t.Kind == TileKind.App && !t.Leaving).SelectMany(t => t.Windows).Select(w => w.Hwnd).Where(h => WinForms.Screen.FromHandle(h).DeviceName == Screen.DeviceName) : new IntPtr[0]); // sur un autre écran, le bouton de la barre reste utile

        bool OnScreen(AppWindow w) => OnScreen(WinForms.Screen.FromHandle(w.Hwnd).DeviceName);
        /// <summary>Ce dock est sur cet écran (la variable sert aux essais : le dock du bas y est alors celui d'un autre écran).</summary>
        public bool OnScreen(string device) => Environment.GetEnvironmentVariable("DOCKS_ECRAN2") == null && device == Screen.DeviceName;
        HashSet<IntPtr> mine = new HashSet<IntPtr>();
        /// <summary>Les fenêtres que ce dock montre déjà : ceux du bas ne les répètent pas.</summary>
        public HashSet<IntPtr> Mine() => Single ? mine : new HashSet<IntPtr>();

        // ---- Aperçu des fenêtres
        Peek peek; Tile resting; double restSince, awaySince; readonly DispatcherTimer peeking = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        void EndPeek() { if (peek == null) return; peek.Dismiss(false); peek = null; if (!IsMouseOver) Leave(); }
        /// <summary>Une fois la souris posée un instant sur une appli ouverte, ses fenêtres s'affichent ; elles restent tant qu'on est dessus.</summary>
        void WatchPeek()
        {
            double now = clock.Elapsed.TotalSeconds; var t = IsMouseOver ? hover : null; bool can = S.Peek && t != null && t.Kind == TileKind.App && t.Windows.Count > 0 && panel == null && pressed == null && !hiddenForGame && !Snip.Open;
            if (t != resting) { resting = t; restSince = now; }
            if (peek != null)
            {
                Native.GetCursorPos(out var p);
                if (panel != null || Snip.Open || t != null && !can) { EndPeek(); return; }
                if (peek.Stale) { var of = peek.Tile; ScanWindows(); peek.Dismiss(false); peek = null; if (of.Windows.Count > 0 && !of.Leaving) ShowPeek(of); else Leave(); return; }
                if (peek.Under(p) || t == peek.Tile) awaySince = now;
                else if (can) ShowPeek(t);
                else if (now - awaySince > .35) EndPeek(); // le temps de passer du dock à l'aperçu
            }
            else if (can && now - restSince > .45) ShowPeek(t);
            else if (t == null) peeking.Stop();
        }
        void ShowPeek(Tile t)
        {
            peek?.Dismiss(false); peek = null; HideBubble(); awaySince = clock.Elapsed.TotalSeconds; Native.GetWindowRect(hwnd, out var r);
            // À gauche de l'icône agrandie.
            int right = r.Right - (int)((Edge + Pad + baseSize * S.Zoom + 14) * pxScale);
            var open = t.Windows.Where(w => Native.IsWindowVisible(w.Hwnd)).ToList(); if (open.Count == 0) return;
            try { peek = new Peek(t, open, right, r.Top + (int)((t.Top + t.High / 2) * pxScale), Screen.WorkingArea, h => { EndPeek(); if (Running.Another(t)) Launch(t); else Running.Activate(h); }); }
            catch (Exception e) { restSince = double.MaxValue; Log.Write("Aperçu des fenêtres", e); }
        }
        string ExpectedKey()
        {
            var run = loose.Keys.Select(k => "run:" + k).ToList();
            var cur = tiles.Where(t => !t.Leaving && t.Id.StartsWith("run:")).Select(t => t.Id).ToList();
            return run.OrderBy(x => x).SequenceEqual(cur.OrderBy(x => x)) && Cover != null == (track != null && Music.Docked) ? shapeKey : null;
        }

        // ------------------------------------------------------------------ Panneaux

        /// <summary>Le programme de cette fenêtre.</summary>
        public string Front { get { Native.GetWindowThreadProcessId(target, out var pid); return Running.ExeOf(pid); } }
        void Remember() { var front = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(front, out var pid); if (pid != System.Diagnostics.Process.GetCurrentProcess().Id) target = front; }
        IntPtr target; // la dernière fenêtre d'une autre application, celle où l'on veut coller
        /// <summary>Le menu Démarrer resterait ouvert avec le panneau, l'un sur l'autre.</summary>
        static async System.Threading.Tasks.Task CloseStart() { for (int i = 0; i < 4 && Running.InShell(Native.GetForegroundWindow()); i++) { Native.Press(0x1B); await System.Threading.Tasks.Task.Delay(120); } }
        async void ShowPanel(Tile t, Func<PanelWindow, UIElement> build, bool middle = false)
        {
            await CloseStart(); Remember();
            bool same = panel != null && panelTile == t && !panel.IsMenuOf(build);
            panel?.Dismiss();
            if (same) return;
            HideBubble();
            var p = Show(t);
            GetCursor(out var cy);
            double y = t != null ? t.Top + t.High / 2 : cy;
            Native.GetWindowRect(hwnd, out var r); if (middle) y = (r.Bottom - r.Top) / pxScale / 2;
            p.Open(build, r.Right - (int)((ColumnWidth + Edge + 10) * pxScale), r.Top + (int)(y * pxScale), Screen.WorkingArea, pxScale);
        }
        /// <summary>L'écran du dock, où commence le dock, et son échelle.</summary>
        public (System.Drawing.Rectangle area, int right, double k) Desk { get { Native.GetWindowRect(hwnd, out var r); return (Screen.WorkingArea, Math.Min(Screen.WorkingArea.Right, r.Right - (int)((ColumnWidth + Edge) * pxScale)), pxScale); } }
        /// <summary>Ouvre un panneau à côté de quelque chose à l'écran : à gauche, ou à droite s'il n'y a pas la place.</summary>
        public async void OpenBeside(Func<PanelWindow, UIElement> page, System.Drawing.Rectangle at, double k)
        {
            await CloseStart(); panel?.Dismiss(); var a = WinForms.Screen.FromRectangle(at).WorkingArea; var p = Show(null); p.Open(page, at.Left - (int)(8 * k), at.Top + at.Height / 2, a, k); p.Turn(at.Right + (int)(8 * k));
        }
        public bool PanelOn => panel != null;
        /// <summary>Masqué, il se montre avec le menu Démarrer ; il repart quand le menu se ferme.</summary>
        public void Reveal() { if (hiddenForGame) return; slideGoal = 0; Wake(); }
        public void ClosePanel() => panel?.Dismiss();
        /// <summary>Ouvre un panneau au-dessus d'une case d'un dock du bas ; un second clic le referme.</summary>
        public async void OpenAbove(Tile t, Func<PanelWindow, UIElement> page, int x, int bottom, System.Drawing.Rectangle area, double k)
        {
            await CloseStart(); Remember();
            bool same = panel != null && panelTile == t && !panel.IsMenuOf(page); panel?.Dismiss(); if (same) return;
            HideBubble(); if (!S.AutoHide && !hiddenForGame && Screen.Bounds == area) area.Width -= (int)((ColumnWidth + Edge) * pxScale); var p = Show(t); p.Over(x, bottom); p.Open(page, x, bottom, area, k);
        }
        PanelWindow Show(Tile t)
        {
            var p = new PanelWindow(); panel = p; panelTile = t;
            p.Leaves += () => { if (panel == p) { panel = null; panelTile = null; MainDocks.Rest(); Hotkey(!hiddenForGame); UpdateState(); Slow(); if (!IsMouseOver) Leave(); } }; return p;
        }
        void GetCursor(out double y) { Native.GetCursorPos(out var p); Native.GetWindowRect(hwnd, out var r); y = (p.Y - r.Top) / pxScale; }

        // ------------------------------------------------------------------ Souris

        Tile Under(Point p) => tiles.FirstOrDefault(t => !t.IsSeparator && !t.Leaving && p.Y >= t.Top - Gap / 2 && p.Y < t.Top + t.High + Gap / 2);

        void OnMove(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(canvas);
            main.MouseY = p.Y; slideGoal = 0;
            if (pressed != null && !dragging && !S.Locked && (p - pressAt).Length > 8) { dragging = true; HideBubble(); Panel.SetZIndex(pressed, 5); }
            if (dragging) { Drag(p); return; }
            main.ZoomGoal = 1;
            var t = Under(p);
            if (t != hover) { hover = t; if (t == null || panel != null) HideBubble(); else if (peek == null || t.Kind != TileKind.App || t.Windows.Count == 0) ShowBubble(t); peeking.Start(); }
            Wake();
        }

        void Leave()
        {
            main.ZoomGoal = 0; hover = null; if (noticeTile == null) HideBubble();
            if (S.AutoHide && panel == null && peek == null) slideGoal = 1;
            Wake();
        }

        void OnDown(object s, MouseButtonEventArgs e)
        {
            pressAt = e.GetPosition(canvas); pressed = Under(pressAt); Wake();
            if (pressed == null) { panel?.Dismiss(); return; }
            EndPeek(); restSince = double.MaxValue; pressed.Opacity = .7; CaptureMouse();
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            var t = pressed; bool wasDrag = dragging, tear = tearing;
            var at = e.GetPosition(canvas); var over = at.X > ActualWidth - ColumnWidth - Edge - baseSize * (S.Zoom - 1) - 8 ? Under(at) : null; // relâché hors du dock : ce n'est plus un clic
            bool change = moved; CancelDrag(); ReleaseMouseCapture();
            if (t == null) return;
            if (wasDrag) { if (change) KeepOrder(t); if (tear) Remove(t); }
            else if (over == t) { if (panel != null && panelTile != t) panel.Dismiss(); t.Click?.Invoke(); }
            if (!IsMouseOver) Leave();
        }

        void CancelDrag()
        {
            if (pressed != null) { pressed.Opacity = 1; Panel.SetZIndex(pressed, 0); }
            pressed = null; dragging = tearing = moved = false; Wake();
        }

        /// <summary>Glisser verticalement réordonne ; glisser une appli loin vers la gauche la retire du dock.</summary>
        void Drag(Point p)
        {
            main.ZoomGoal = 0;
            tearing = pressed.Kind == TileKind.App && p.X < ActualWidth - ColumnWidth - Edge - 60;
            pressed.Opacity = tearing ? .45 : .9;
            if (tearing) { bubbleText.Text = "Retirer du dock"; PlaceBubble(p.Y, p.X - 40); FadeBubble(1); }
            else
            {
                HideBubble();
                // Sa place : après toutes les cases dont elle a dépassé la moitié, comme si elle n'était pas là.
                int from = tiles.IndexOf(pressed), to = 0; double room = Slot(pressed, pressed.Size);
                for (int i = 0; i < tiles.Count; i++)
                    if (i != from && p.Y > tiles[i].Top - tiles[i].Offset + tiles[i].High / 2 - (i > from ? room / 2 : -room / 2)) to = i < from ? i + 1 : i;
                if (to != from)
                {
                    // Les voisines glissent vers leur nouvelle place au lieu d'y sauter.
                    foreach (var t in tiles.GetRange(Math.Min(from, to), Math.Abs(from - to) + 1)) if (t != pressed) t.Offset += from < to ? room : -room;
                    tiles.RemoveAt(from); tiles.Insert(to, pressed); shapeKey = Key(); moved = true;
                }
            }
            dragPoint = p; Wake();
        }
        Point dragPoint;
        readonly DispatcherTimer dragOut = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };

        // ---- Déposer des fichiers, applis ou dossiers depuis l'Explorateur
        Tile aim; double aimSince;
        void OnDragOver(object s, DragEventArgs e)
        {
            e.Handled = true; var p = e.GetPosition(canvas); slideGoal = 0; main.ZoomGoal = 0; dragOut.Stop(); Wake();
            var t = Under(p);
            // Tenu sur une application ouverte : sa fenêtre passe devant, pour l'y déposer.
            double now = clock.Elapsed.TotalSeconds; if (t != aim) { aim = t; aimSince = now; } else if (t != null && now - aimSince > .6 && t.Windows.Count > 0) { aimSince = double.MaxValue; Running.Activate(t.Windows[0].Hwnd); }
            // Une image sans fichier (navigateur, discussion) ne peut aller que sur l'étagère.
            if (!e.Data.GetDataPresent(DataFormats.FileDrop) && !(Drops.Any(e.Data) && (t?.Id == "tray" || t?.Id == "tools"))) { e.Effects = DragDropEffects.None; FadeBubble(0); return; }
            bool trash = t?.Id == "trash", tray = t?.Id == "tray" || t?.Id == "tools";
            if (tray) e.Effects = Offer(e); else e.Effects = trash && e.AllowedEffects.HasFlag(DragDropEffects.Move) ? DragDropEffects.Move : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
            bubbleText.Text = trash ? "Mettre à la corbeille" : tray ? "Poser sur l'étagère" : "Ajouter au dock"; PlaceBubble(p.Y, ActualWidth - ColumnWidth - Edge - 10); FadeBubble(1);
            Wake();
        }
        /// <summary>L'étagère ne déplace rien : elle garde un lien, ou une copie.</summary>
        public static DragDropEffects Offer(DragEventArgs e) => !Drops.Any(e.Data) ? DragDropEffects.None : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : e.AllowedEffects & DragDropEffects.Link;
        /// <summary>Pose sur l'étagère ce qu'on vient de lâcher. Faux si rien n'est nouveau.</summary>
        public bool Shelve(DragEventArgs e)
        {
            var files = Drops.Files(e.Data).Where(f => !S.Tray.Contains(f, StringComparer.OrdinalIgnoreCase)).ToArray();
            e.Effects = files.Length > 0 ? Offer(e) : DragDropEffects.None; if (files.Length == 0) return false; // « None » : ce qui vient de l'étagère y reste
            S.Tray.AddRange(files); TrayChanged(); return true;
        }
        void OnDrop(object s, DragEventArgs e)
        {
            e.Handled = true; dragOut.Stop(); aim = null; var t = Under(e.GetPosition(canvas));
            if (t?.Id == "tray" || t?.Id == "tools") { if (Shelve(e)) { Notice(t, 1.6); if (S.TrayLoose) Loose.Open(); } Leave(); return; }
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] files)) { e.Effects = DragDropEffects.None; Leave(); return; }
            // L'effet « None » empêche l'Explorateur de supprimer l'original lui-même.
            e.Effects = DragDropEffects.None;
            if (t?.Id == "trash") Trash.Put(files);
            else
            {
                int at = t?.Fav != null ? S.Favorites.IndexOf(t.Fav) : -1;
                foreach (var f in files) AddFavorite(Apps.FromFile(f), at < 0 ? -1 : at++, t?.Id);
            }
            Leave();
        }

        // ------------------------------------------------------------------ Étiquette

        void ShowBubble(Tile t) { bubbleText.Text = t.Label; if (bubbleText.Text == "") { HideBubble(); return; } bubble.Tag = t; FadeBubble(1); }
        void HideBubble() { bubble.Tag = null; FadeBubble(0); }
        /// <summary>Affiche brièvement l'étiquette d'une case (volume qui change, batterie faible…).</summary>
        void Notice(Tile t, double seconds) { noticeTile = t; noticeEnd = clock.Elapsed.TotalSeconds + seconds; if (S.AutoHide) slideGoal = 0; ShowBubble(t); Wake(); }
        void FadeBubble(double to) => bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 90 : 130)));
        void PlaceBubble(double y, double right)
        {
            bubble.Measure(new Size(LabelRoom, 100));
            Canvas.SetLeft(bubble, Math.Max(0, right + 6 - bubble.DesiredSize.Width));
            double top = Math.Max(0, Math.Min(ActualHeight - bubble.DesiredSize.Height, y - bubble.DesiredSize.Height / 2)); Canvas.SetTop(bubble, top); bubble.Aim = y - top;
        }

        // ------------------------------------------------------------------ Animation : agrandissement façon macOS

        void Wake()
        {
            if (rendering) return;
            rendering = true; lastFrame = clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += Frame;
        }

        void Frame(object s, EventArgs e)
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(.05, now - lastFrame); if (dt < Anim.Pace) return; lastFrame = now;
            bool busy = false;
            double Ease(double v, double goal, double speed)
            {
                if (!Theme.Motion || Math.Abs(goal - v) < .002) return goal;
                busy = true; return v + (goal - v) * (1 - Math.Exp(-speed * dt));
            }
            main.Zoom = Ease(main.Zoom, S.Zoom > 1.01 && Theme.Motion ? main.ZoomGoal : 0, 22);
            slide = Ease(slide, S.AutoHide ? slideGoal : 0, 14);
            foreach (var t in tiles.ToList())
            {
                t.Appear = Ease(t.Appear, t.Leaving ? 0 : 1, 14);
                t.Offset = Math.Abs(t.Offset) < .3 ? 0 : Ease(t.Offset, 0, 18); t.Push = Ease(t.Push, t == pressed && !dragging ? 1 : 0, 26);
                if (t.Leaving && t.Appear <= 0) { tiles.Remove(t); canvas.Children.Remove(t); if (t.Dot != null) canvas.Children.Remove(t.Dot); }
            }
            if (noticeTile != null) { busy = true; if (now > noticeEnd) { if (hover != noticeTile) HideBubble(); noticeTile = null; if (S.AutoHide && !IsMouseOver && panel == null) slideGoal = 1; } else bubbleText.Text = noticeTile.Label; }

            ApplyLayout(now, ref busy);
            if (bubble.Tag is Tile bt) PlaceBubble(bt.Top + bt.High / 2, ActualWidth - Edge - Pad - bt.Size - 12);
            Cut(busy);
            if (!busy) { rendering = false; CompositionTarget.Rendering -= Frame; }
        }

        string cut;
        /// <summary>Version d'essai : la fenêtre se limite au dock, à ses cases agrandies et à l'étiquette.</summary>
        void Cut(bool busy)
        {
            if (!Thin.On || ActualHeight < 10) return; if (dragging || dragOut.IsEnabled || pressed != null) { Thin.Cut(hwnd, ref cut, Thin.Px(0, 0, ActualWidth, ActualHeight, pxScale)); return; }
            double gy = Canvas.GetTop(main.Glass) - 2, gh = main.Glass.Height + 4, more = busy ? baseSize : 0, grown = busy || main.Zoom > 0 ? baseSize * Math.Max(S.Zoom - 1, .45) : 0, wide = Math.Max(2, ColumnWidth + Edge + 2 - (busy ? 0 : slide * (ColumnWidth + Edge + 4))) + grown;
            var dock = Thin.Px(ActualWidth - wide, Math.Max(0, gy - more), wide, gh + 2 * more, pxScale);
            if (bubble.Tag == null && noticeTile == null && !busy) Thin.Cut(hwnd, ref cut, dock); else Thin.Cut(hwnd, ref cut, dock, Thin.Px(0, Math.Max(0, Canvas.GetTop(bubble) - 4), ActualWidth, bubble.DesiredSize.Height + 8, pxScale));
        }
        void ApplyLayout(double now, ref bool busy)
        {
            int n = tiles.Count; if (n == 0 || ActualHeight < 10) return;

            // 1. Disposition au repos : le dock est centré
            var rest = new double[n]; double total = 0;
            for (int i = 0; i < n; i++) { rest[i] = total; total += Slot(tiles[i], tiles[i].IsSeparator ? SepSize : baseSize); }
            double start = (ActualHeight - (total - Gap)) / 2, reach = 2.7 * (baseSize + Gap);
            double my = Math.Max(start, Math.Min(start + total - Gap, main.MouseY));

            // 2. Tailles agrandies selon la distance à la souris ; le point sous la souris reste immobile
            var size = new double[n]; double cum = 0, anchor = start; bool found = false;
            var top = new double[n];
            for (int i = 0; i < n; i++)
            {
                var t = tiles[i]; double r0 = start + rest[i], b = t.IsSeparator ? SepSize : baseSize, slot = Slot(t, b);
                double d = Math.Abs(my - (r0 + b * t.Tall / 2)), f = t.IsSeparator || d >= reach ? 0 : (Math.Cos(Math.PI * d / reach) + 1) / 2;
                size[i] = b * (1 + (S.Zoom - 1) * main.Zoom * f);
                double newSlot = Slot(t, size[i]);
                if (!found && (my < r0 + slot || i == n - 1)) { found = true; double k = slot > 0 ? Math.Max(0, Math.Min(1, (my - r0) / slot)) : 0; anchor = my - (cum + k * newSlot); }
                top[i] = cum; cum += newSlot;
            }

            // 3. Placement
            double hide = slide * (ColumnWidth + Edge + 4), right = ActualWidth - Edge - Pad + hide;
            for (int i = 0; i < n; i++)
            {
                var t = tiles[i]; double a = t.Appear, full = size[i] * (t.IsSeparator ? 1 : a), sz = full * (1 - .12 * t.Push), y = anchor + top[i] + t.Offset;
                t.Top = y; t.Size = size[i];
                if (t.IsSeparator)
                {
                    t.Scale.ScaleX = (baseSize - 8) / Tile.Design; t.Opacity = a;
                    Canvas.SetLeft(t, right - baseSize + 4); Canvas.SetTop(t, y + SepSize / 2);
                    continue;
                }
                double x = right - size[i] / 2 - sz / 2, bounce = 0;
                if (t.BounceStart >= 0)
                {
                    double el = now - t.BounceStart; bool done = el > 6 || el > .6 && t.Windows.Count > 0 && el % .6 < .05;
                    if (done || !Theme.Motion) t.BounceStart = -1;
                    else { bounce = Math.Abs(Math.Sin(el / .6 * Math.PI)) * baseSize * .42 * (el > 3 ? .5 : 1) * (1 - slide); busy = true; } // rien ne dépasse quand le dock est rangé
                }
                if (t == pressed && dragging) { x = Math.Min(x, dragPoint.X - sz / 2); y = dragPoint.Y - sz * t.Tall / 2; }
                t.Scale.ScaleX = t.Scale.ScaleY = Math.Max(.001, sz / Tile.Design);
                Canvas.SetLeft(t, x - bounce); Canvas.SetTop(t, y + (full - sz) * t.Tall / 2); if (t.Leaving) t.Opacity = Math.Min(t.Opacity, a);
                if (t.Dot != null) { Canvas.SetLeft(t.Dot, right + Pad / 2 - 2); Canvas.SetTop(t.Dot, anchor + top[i] + t.Offset + size[i] / 2 - 2); }
            }

            double gx = right + Pad - ColumnWidth, gy = anchor - Pad, gh = cum - Gap + 2 * Pad;
            Put(main.Glass, gx, gy, ColumnWidth, gh); Put(main.Outer, gx - 1, gy - 1, ColumnWidth + 2, gh + 2);
            main.Drop.SetShape(gx * pxScale, gy * pxScale, ColumnWidth * pxScale, gh * pxScale, Radius * pxScale);
            // Jusqu'au bord de l'écran : on peut viser une case en poussant la souris à fond à droite.
            double edgeW = slide > .5 ? 2 : Edge; Put(hotEdge, ActualWidth - edgeW, gy, edgeW, gh);
        }

        double Slot(Tile t, double size) => (size * t.Tall + Gap) * t.Appear;
        static void Put(FrameworkElement e, double x, double y, double w, double h) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); e.Width = Math.Max(0, w); e.Height = Math.Max(0, h); }
    }

    static class Fluent { public static T With<T>(this T o, Action<T> f) { f(o); return o; } }
}
