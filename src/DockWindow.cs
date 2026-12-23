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

        readonly Canvas canvas = new Canvas();
        readonly Border glass = new Border { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1) };
        readonly Border outer = new Border { CornerRadius = new CornerRadius(Radius + 1), BorderThickness = new Thickness(1), IsHitTestVisible = false };
        readonly Rectangle hotEdge = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        readonly Border bubble = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(11, 5, 11, 6), IsHitTestVisible = false, Opacity = 0, BorderThickness = new Thickness(1) };
        readonly TextBlock bubbleText = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = LabelRoom - 40 };
        readonly Backdrop backdrop = new Backdrop();
        readonly List<Tile> tiles = new List<Tile>();
        readonly DispatcherTimer second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Stopwatch clock = Stopwatch.StartNew();

        IntPtr hwnd;
        PanelWindow panel; Tile panelTile;
        double baseSize = 48, zoomT, zoomGoal, mouseY, slide, slideGoal, lastFrame;   // slide : 0 visible, 1 rangé
        double pxScale = 1; bool rendering, hiddenForGame, placed;
        Tile hover, noticeTile; double noticeEnd;
        // glisser-déposer interne
        Tile pressed; Point pressAt; bool dragging, tearing;

        static Settings S => Settings.Current;
        double ColumnWidth => baseSize + 2 * Pad;

        public DockWindow()
        {
            Title = "Docks"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; AllowDrop = true;
            SetResourceReference(FontFamilyProperty, "Font");
            glass.SetResourceReference(Border.BackgroundProperty, "Tint"); glass.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter");
            bubble.SetResourceReference(Border.BackgroundProperty, "Bubble"); bubble.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter");
            bubbleText.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); bubble.Child = bubbleText;
            canvas.Children.Add(hotEdge); canvas.Children.Add(outer); canvas.Children.Add(glass); canvas.Children.Add(bubble);
            Panel.SetZIndex(bubble, 10);
            Content = canvas;

            BuildTiles();
            new WindowInteropHelper(this).Owner = backdrop.Hwnd;
            SourceInitialized += OnSource;
            Loaded += (s, e) => { Place(); backdrop.Show(true); Wake(); };
            MouseMove += OnMove; MouseLeave += (s, e) => { if (!dragging) Leave(); };
            MouseLeftButtonDown += OnDown; MouseLeftButtonUp += OnUp; LostMouseCapture += (s, e) => CancelDrag();
            MouseRightButtonUp += (s, e) => { var t = Under(e.GetPosition(canvas)); ShowPanel(t, t?.Menu ?? (w => Panels.DockMenu(w, this))); };
            MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) Middle(Under(e.GetPosition(canvas))); };
            MouseWheel += (s, e) => { var t = Under(e.GetPosition(canvas)); if (t?.Wheel != null) { t.Wheel(e.Delta > 0); Notice(t, 1.2); } };
            DragOver += OnDragOver; Drop += OnDrop; DragLeave += (s, e) => Leave();
            MouseBattery.Changed += () => Dispatcher.BeginInvoke(new Action(UpdateMouse));
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Place));
            second.Tick += (s, e) => Tick();
            second.Start(); Tick();
        }

        // ------------------------------------------------------------------ Fenêtre et écran

        void OnSource(object s, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) =>
            {
                if (m == AppBarMsg && w.ToInt32() == 1 /*ABN_POSCHANGED*/) Dispatcher.BeginInvoke(new Action(Place));
                if (m == 0x219 /*WM_DEVICECHANGE*/) MouseBattery.Refresh();
                if (m == 0x21 /*WM_MOUSEACTIVATE*/) { done = true; return new IntPtr(3 /*MA_NOACTIVATE*/); }
                return IntPtr.Zero;
            });
        }

        public WinForms.Screen Screen => WinForms.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == S.Monitor) ?? WinForms.Screen.PrimaryScreen;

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
            backdrop.Place(r);
            placed = true;
            UpdateAppBar(scr);
            Wake();
        }

        /// <summary>Comme sur Mac, les cases rétrécissent quand il y en a trop pour la hauteur de l'écran.</summary>
        void Fit(double height)
        {
            int n = tiles.Count(t => !t.IsSeparator && !t.Leaving), sep = tiles.Count(t => t.IsSeparator && !t.Leaving);
            double room = height - 2 * Edge - 2 * Pad - sep * (SepSize + Gap) - n * Gap;
            baseSize = Math.Max(20, Math.Min(S.IconSize, Math.Floor(room / (n + 1.7 * (S.Zoom - 1)))));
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
            backdrop.Dispose();
            base.OnClosed(e);
        }

        public void Quit() { Awake.Set(false); Close(); Application.Current.Shutdown(); }
        public void ThemeChanged() { backdrop.Show(!hiddenForGame); }
        public void SettingsChanged() { Settings.Save(); BuildTiles(); Place(); }

        // ------------------------------------------------------------------ Contenu

        static readonly string Downloads = GetDownloads();
        static string GetDownloads() { try { Native.SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p); return p; } catch { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"; } }

        /// <summary>Cases qu'on peut masquer dans les réglages.</summary>
        public static readonly (string id, string name)[] Optional =
        {
            ("apps", "Applications"), ("mouse", "Batterie de la souris"), ("sound", "Son"), ("net", "Internet"), ("bt", "Bluetooth"),
            ("screen", "Écran"), ("dnd", "Ne pas déranger"), ("awake", "Garder l'écran allumé"), ("power", "Veille et arrêt"),
            ("downloads", "Téléchargements"), ("trash", "Corbeille"),
        };

        readonly BatteryRing ring = new BatteryRing(52);
        readonly Dictionary<string, ControlFace> faces = new Dictionary<string, ControlFace>();
        long trashCount = -1;

        void BuildTiles()
        {
            var order = new List<Tile>();
            Tile Reuse(string id, Func<Tile> make) { var t = tiles.FirstOrDefault(x => x.Id == id && !x.Leaving) ?? make(); order.Add(t); return t; }
            bool Has(string id) => !S.Hidden.Contains(id);
            void Sep(string id) { if (order.Count > 0 && !order[order.Count - 1].IsSeparator) Reuse(id, () => new Tile(id, TileKind.Separator, null)); }

            if (Has("apps")) Control("apps", "\uF0E2", () => "Applications", Panels.AllApps);
            foreach (var f in S.Favorites) Reuse("fav:" + f.Path, () => FavTile(f)).Fav = f;
            // Applis ouvertes mais non épinglées
            foreach (var g in loose) Reuse("run:" + g.Key, () => LooseTile(g.Key, g.Value));
            Sep("s1");
            if (Has("mouse")) Reuse("mouse", () => new Tile("mouse", TileKind.Control, ring) { LabelText = BatteryRing.Describe, Menu = null }.With(t => t.Click = () => { MouseBattery.Refresh(); ShowPanel(t, Panels.Mouse); }));
            if (Has("sound")) Control("sound", "\uE995", () => Audio.Volume < 0 ? "Son : aucune sortie" : Audio.Muted ? "Son coupé" : $"Son : {Math.Round(Audio.Volume * 100)} %", Panels.Sound).Wheel = up => { Audio.Muted = false; Audio.Volume += up ? .02f : -.02f; UpdateSound(); };
            if (Has("net")) Control("net", "\uE774", () => Net.Label, Panels.Network);
            if (Has("bt")) Control("bt", "\uE702", () => btOn == null ? "Bluetooth : absent" : btOn == true ? "Bluetooth : activé" : "Bluetooth : désactivé", Panels.Bluetooth);
            if (Has("screen")) Control("screen", "\uE706", () => "Écran", Panels.Screen);
            if (Has("dnd")) Control("dnd", "\uE708", () => "Ne pas déranger : " + (Dnd.Get() ? "activé" : "désactivé"), null).With(t =>
            {
                t.Click = () => { if (!Dnd.Set(!Dnd.Get())) Shell.Open("ms-settings:notifications"); Slow(); Notice(t, 1.6); };
                t.Menu = w => Ui.Menu(w, ("Réglages des notifications…", () => Shell.Open("ms-settings:notifications")));
            });
            if (Has("awake")) Control("awake", "\uEC32", () => !Awake.Active ? "Garder l'écran allumé" : Awake.Until == null ? "Écran gardé allumé" : $"Écran allumé jusqu'à {Awake.Until:HH:mm}", null).With(t =>
            {
                t.Click = () => { Awake.Set(!Awake.Active); UpdateAwake(); Notice(t, 1.6); };
                void For(double h) { Awake.Set(true, TimeSpan.FromHours(h)); UpdateAwake(); }
                t.Menu = w => Ui.Menu(w, ("Pendant 30 minutes", () => For(.5)), ("Pendant 1 heure", () => For(1)), ("Pendant 2 heures", () => For(2)), ("Pendant 5 heures", () => For(5)),
                    ("Sans limite", () => { Awake.Set(true); UpdateAwake(); }), ("Désactiver", () => { Awake.Set(false); UpdateAwake(); }));
            });
            if (Has("power")) Control("power", "\uE7E8", () => "Veille et arrêt", w => Panels.PowerMenu(w, hwnd));
            Sep("s2");
            if (Has("downloads")) Reuse("downloads", () => Tile.Icon("downloads", TileKind.Folder, Icons.Get(Downloads))).With(t =>
            {
                t.LabelText = () => "Téléchargements"; t.Click = () => ShowPanel(t, w => Panels.Downloads(w, Downloads));
                t.Menu = w => Ui.Menu(w, ("Ouvrir le dossier", () => Shell.Open(Downloads)));
            });
            if (Has("trash")) Reuse("trash", () => Tile.Icon("trash", TileKind.Folder, Icons.Get(Trash.Path))).With(t =>
            {
                t.LabelText = () => "Corbeille" + (trashCount > 0 ? $" ({trashCount})" : "");
                t.Click = () => Shell.Open("shell:RecycleBinFolder");
                t.Menu = w => Ui.Menu(w, ("Ouvrir", () => Shell.Open("shell:RecycleBinFolder")),
                    ("Vider la corbeille…", () => ShowPanel(t, p => Ui.Confirm(p, "Vider la corbeille ?", "Les éléments seront supprimés définitivement.", "Vider la corbeille", Trash.Empty))));
            });
            if (order.Count > 0 && order[order.Count - 1].IsSeparator) order.RemoveAt(order.Count - 1);

            foreach (var t in tiles.Where(t => !order.Contains(t)).ToList()) { t.Leaving = true; if (t.Dot != null) t.Dot.Visibility = Visibility.Hidden; }
            foreach (var t in order.Where(t => !tiles.Contains(t)))
            {
                canvas.Children.Add(t); if (t.Dot != null) { canvas.Children.Add(t.Dot); }
            }
            // Les cases qui s'en vont restent à leur place le temps de l'animation.
            var next = new List<Tile>(order);
            foreach (var t in tiles.Where(t => t.Leaving)) next.Insert(Math.Min(tiles.IndexOf(t), next.Count), t);
            tiles.Clear(); tiles.AddRange(next);
            shapeKey = Key();
            UpdateSound(); UpdateAwake(); ring.Update();
            Wake();

            Tile Control(string id, string glyph, Func<string> label, Func<PanelWindow, UIElement> open) => Reuse(id, () =>
            {
                var t = new Tile(id, TileKind.Control, faces[id] = new ControlFace(glyph));
                if (open != null) t.Click = () => ShowPanel(t, open);
                return t;
            }).With(t => t.LabelText = label);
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

        async void LoadIcon(Tile t, string path, string fallback = null)
        {
            var img = await System.Threading.Tasks.Task.Run(() => Icons.Get(path) ?? Icons.Get(fallback));
            t.Image = img;
        }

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

        /// <summary>Épingle une appli ouverte.</summary>
        public void Pin(Tile t)
        {
            var w0 = t.Windows.FirstOrDefault(); if (w0 == null) return;
            var shell = w0.Aumid != null ? Apps.AppsFolder + w0.Aumid : null;
            bool useShell = shell != null && Icons.DisplayName(shell) != null;
            if (!useShell && w0.Exe == null) return;
            AddFavorite(new Favorite { Name = t.Label, Path = useShell ? shell : w0.Exe, Exe = w0.Exe, Aumid = w0.Aumid });
        }
        public void AddFavorite(Favorite f, int at = -1)
        {
            if (S.Favorites.Any(x => string.Equals(x.Path, f.Path, StringComparison.OrdinalIgnoreCase))) return;
            S.Favorites.Insert(at < 0 ? S.Favorites.Count : Math.Min(at, S.Favorites.Count), f);
            Settings.Save(); ScanWindows(); BuildTiles(); Place();
        }
        public void RemoveFavorite(string path)
        {
            S.Favorites.RemoveAll(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            Settings.Save(); ScanWindows(); BuildTiles(); Place();
        }

        void ActivateApp(Tile t)
        {
            var ws = t.Windows;
            if (ws.Count == 0) { Launch(t); return; }
            var fg = Native.GetForegroundWindow();
            if (!ws.Any(w => w.Hwnd == fg)) Running.Activate(ws[0].Hwnd);
            else if (ws.Count == 1) Native.ShowWindowAsync(fg, Native.SW_MINIMIZE);
            else Running.Activate(ws[ws.Count - 1].Hwnd); // fait défiler les fenêtres de l'appli
        }

        public void Launch(Tile t)
        {
            var path = t.Fav?.Path ?? t.Windows.FirstOrDefault()?.Exe; if (path == null) return;
            t.BounceStart = clock.Elapsed.TotalSeconds; Wake();
            System.Threading.Tasks.Task.Run(() => Shell.Open(path));
        }
        void Middle(Tile t) { if (t == null) return; if (t.Kind == TileKind.App) Launch(t); else if (t.Id == "sound") { Audio.Muted = !Audio.Muted; UpdateSound(); Notice(t, 1.2); } }

        // ------------------------------------------------------------------ Actualisation

        int ticks; bool? btOn; bool lowWarned;
        void Tick()
        {
            if (placed)
            {
                bool full = Running.FullScreenOn(Screen.Bounds);
                if (full != hiddenForGame)
                {
                    hiddenForGame = full;
                    Native.ShowWindow(hwnd, full ? Native.SW_HIDE : Native.SW_SHOWNOACTIVATE); backdrop.Show(!full);
                }
            }
            Awake.Tick();
            if (hiddenForGame) return;
            ScanWindows();
            if (Key() != ExpectedKey()) { BuildTiles(); Place(); }
            UpdateSound(); UpdateAwake();
            if (ticks++ % 4 == 0) Slow();
        }

        async void Slow()
        {
            var d = await System.Threading.Tasks.Task.Run(async () => { Net.Refresh(); return (dnd: Dnd.Get(), bt: await Radio.Get(RadioKind.Bluetooth), trash: Trash.Count()); });
            Face("net")?.With(f => { f.Glyph = Net.Glyph; f.Active(Net.Type == Net.Kind.None ? null : "Accent"); });
            Face("dnd")?.Active(d.dnd ? "Indigo" : null);
            if (btOn != d.bt) { btOn = d.bt; if (btOn == true) await Docks.Bluetooth.Refresh(); }
            Face("bt")?.Active(btOn == true ? "Accent" : null);
            if (trashCount != d.trash)
            {
                bool flip = trashCount > 0 != d.trash > 0; trashCount = d.trash;
                if (flip) { var img = await System.Threading.Tasks.Task.Run(() => Icons.Get(Trash.Path, fresh: true)); tiles.Where(t => t.Id == "trash").ToList().ForEach(t => t.Image = img); }
            }
        }
        ControlFace Face(string id) => faces.TryGetValue(id, out var f) ? f : null;

        public void UpdateSound() => Face("sound")?.With(f =>
        {
            float v = Audio.Volume;
            f.Glyph = v < 0 || Audio.Muted ? "\uE74F" : v < .01 ? "\uE992" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995";
        });
        void UpdateAwake() => Face("awake")?.Active(Awake.Active ? "Orange" : null);

        void UpdateMouse()
        {
            ring.Update();
            bool low = MouseBattery.Online && !MouseBattery.Charging && MouseBattery.Percent >= 0 && MouseBattery.Percent <= 15;
            if (low && !lowWarned) { var t = tiles.FirstOrDefault(x => x.Id == "mouse"); if (t != null) Notice(t, 8); }
            if (low || MouseBattery.Percent > 20) lowWarned = low;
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
                var key = w.Aumid ?? w.Exe; if (key == null) continue;
                if (!others.TryGetValue(key, out var l)) others[key] = l = new List<AppWindow>();
                l.Add(w);
            }
            // Garder l'ordre d'apparition : sinon les cases sauteraient à chaque changement de fenêtre active.
            var ordered = new Dictionary<string, List<AppWindow>>(StringComparer.OrdinalIgnoreCase);
            if (S.ShowRunning)
            {
                foreach (var k in loose.Keys) if (others.TryGetValue(k, out var l)) ordered[k] = l;
                foreach (var k in others.Keys) if (!ordered.ContainsKey(k)) ordered[k] = others[k];
            }
            loose = ordered;
            foreach (var t in tiles.Where(t => t.Kind == TileKind.App && !t.Leaving))
            {
                t.Windows = t.Fav != null ? (map.TryGetValue(t.Fav, out var l) ? l : new List<AppWindow>()) : t.Id.StartsWith("run:") && loose.TryGetValue(t.Id.Substring(4), out l) ? l : new List<AppWindow>();
                if (t.Dot != null) t.Dot.Visibility = t.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            }
        }
        string ExpectedKey()
        {
            var run = loose.Keys.Select(k => "run:" + k).ToList();
            var cur = tiles.Where(t => !t.Leaving && t.Id.StartsWith("run:")).Select(t => t.Id).ToList();
            return run.SequenceEqual(cur) ? shapeKey : null;
        }

        // ------------------------------------------------------------------ Panneaux

        void ShowPanel(Tile t, Func<PanelWindow, UIElement> build)
        {
            bool same = panel != null && panelTile == t && !panel.IsMenuOf(build);
            panel?.Dismiss();
            if (same) return;
            HideBubble();
            var p = new PanelWindow(); panel = p; panelTile = t;
            p.Closed += (s, e) => { if (panel == p) { panel = null; panelTile = null; UpdateSound(); Slow(); if (!IsMouseOver) Leave(); } };
            GetCursor(out var cy);
            double y = t != null ? t.Top + t.Size / 2 : cy;
            Native.GetWindowRect(hwnd, out var r);
            p.Open(build, r.Right - (int)((ColumnWidth + Edge + 10) * pxScale), r.Top + (int)(y * pxScale), Screen.WorkingArea, pxScale);
        }
        void GetCursor(out double y) { Native.GetCursorPos(out var p); Native.GetWindowRect(hwnd, out var r); y = (p.Y - r.Top) / pxScale; }

        // ------------------------------------------------------------------ Souris

        Tile Under(Point p) => tiles.FirstOrDefault(t => !t.IsSeparator && !t.Leaving && p.Y >= t.Top - Gap / 2 && p.Y < t.Top + t.Size + Gap / 2);

        void OnMove(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(canvas);
            mouseY = p.Y; slideGoal = 0;
            if (pressed != null && !dragging && pressed.Fav != null && (p - pressAt).Length > 8) { dragging = true; HideBubble(); Panel.SetZIndex(pressed, 5); }
            if (dragging) { Drag(p); return; }
            zoomGoal = 1;
            var t = Under(p);
            if (t != hover) { hover = t; if (t == null || panel != null) HideBubble(); else ShowBubble(t); }
            Wake();
        }

        void Leave()
        {
            zoomGoal = 0; hover = null; if (noticeTile == null) HideBubble();
            if (S.AutoHide && panel == null) slideGoal = 1;
            Wake();
        }

        void OnDown(object s, MouseButtonEventArgs e)
        {
            pressAt = e.GetPosition(canvas); pressed = Under(pressAt);
            if (pressed == null) { panel?.Dismiss(); return; }
            pressed.Opacity = .7; CaptureMouse();
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            var t = pressed; bool wasDrag = dragging, tear = tearing;
            var over = Under(e.GetPosition(canvas));
            CancelDrag(); ReleaseMouseCapture();
            if (t == null) return;
            if (wasDrag) { if (tear) RemoveFavorite(t.Fav.Path); else Settings.Save(); }
            else if (over == t) { if (panel != null && panelTile != t) panel.Dismiss(); t.Click?.Invoke(); }
            if (!IsMouseOver) Leave();
        }

        void CancelDrag()
        {
            if (pressed != null) { pressed.Opacity = 1; Panel.SetZIndex(pressed, 0); }
            pressed = null; dragging = tearing = false; Wake();
        }

        /// <summary>Glisser verticalement réordonne ; glisser loin vers la gauche retire du dock.</summary>
        void Drag(Point p)
        {
            zoomGoal = 0;
            tearing = p.X < ActualWidth - ColumnWidth - Edge - 60;
            pressed.Opacity = tearing ? .45 : .9;
            if (tearing) { bubbleText.Text = "Retirer du dock"; PlaceBubble(p.Y, p.X - 40); FadeBubble(1); }
            else
            {
                HideBubble();
                var over = tiles.FirstOrDefault(t => t.Fav != null && t != pressed && !t.Leaving && p.Y > t.Top && p.Y < t.Top + t.Size);
                if (over != null)
                {
                    int a = S.Favorites.IndexOf(pressed.Fav), b = S.Favorites.IndexOf(over.Fav);
                    double mid = over.Top + over.Size / 2;
                    if (a < b && p.Y > mid - over.Size / 4 || a > b && p.Y < mid + over.Size / 4)
                    {
                        S.Favorites.RemoveAt(a); S.Favorites.Insert(b, pressed.Fav);
                        int ia = tiles.IndexOf(pressed), ib = tiles.IndexOf(over);
                        // Les voisines glissent vers leur nouvelle place au lieu d'y sauter.
                        double step = (pressed.Size + Gap) * (ia < ib ? 1 : -1);
                        foreach (var t in tiles.GetRange(Math.Min(ia, ib), Math.Abs(ia - ib) + 1)) if (t != pressed) t.Offset += step;
                        tiles.RemoveAt(ia); tiles.Insert(ib, pressed); shapeKey = Key();
                    }
                }
            }
            dragPoint = p; Wake();
        }
        Point dragPoint;

        // ---- Déposer des fichiers, applis ou dossiers depuis l'Explorateur
        void OnDragOver(object s, DragEventArgs e)
        {
            e.Handled = true; var p = e.GetPosition(canvas); mouseY = p.Y; slideGoal = 0; zoomGoal = 0;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; return; }
            var t = Under(p);
            bool trash = t?.Id == "trash";
            e.Effects = trash && e.AllowedEffects.HasFlag(DragDropEffects.Move) ? DragDropEffects.Move : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
            bubbleText.Text = trash ? "Mettre à la corbeille" : "Ajouter au dock"; PlaceBubble(p.Y, ActualWidth - ColumnWidth - Edge - 10); FadeBubble(1);
            Wake();
        }
        void OnDrop(object s, DragEventArgs e)
        {
            e.Handled = true;
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] files)) return;
            var t = Under(e.GetPosition(canvas));
            // L'effet « None » empêche l'Explorateur de supprimer l'original lui-même.
            e.Effects = DragDropEffects.None;
            if (t?.Id == "trash") Trash.Put(files);
            else
            {
                int at = t?.Fav != null ? S.Favorites.IndexOf(t.Fav) : -1;
                foreach (var f in files) AddFavorite(Apps.FromFile(f), at < 0 ? -1 : at++);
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
            Canvas.SetLeft(bubble, Math.Max(0, right - bubble.DesiredSize.Width));
            Canvas.SetTop(bubble, Math.Max(0, Math.Min(ActualHeight - bubble.DesiredSize.Height, y - bubble.DesiredSize.Height / 2)));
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
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(.05, now - lastFrame); lastFrame = now;
            bool busy = false;
            double Ease(double v, double goal, double speed)
            {
                if (!Theme.Motion || Math.Abs(goal - v) < .002) return goal;
                busy = true; return v + (goal - v) * (1 - Math.Exp(-speed * dt));
            }
            zoomT = Ease(zoomT, S.Zoom > 1.01 && Theme.Motion ? zoomGoal : 0, 22);
            slide = Ease(slide, S.AutoHide ? slideGoal : 0, 14);
            foreach (var t in tiles.ToList())
            {
                t.Appear = Ease(t.Appear, t.Leaving ? 0 : 1, 14);
                t.Offset = Math.Abs(t.Offset) < .3 ? 0 : Ease(t.Offset, 0, 18);
                if (t.Leaving && t.Appear <= 0) { tiles.Remove(t); canvas.Children.Remove(t); if (t.Dot != null) canvas.Children.Remove(t.Dot); }
            }
            if (noticeTile != null) { busy = true; if (now > noticeEnd) { if (hover != noticeTile) HideBubble(); noticeTile = null; if (S.AutoHide && !IsMouseOver && panel == null) slideGoal = 1; } else bubbleText.Text = noticeTile.Label; }

            ApplyLayout(now, ref busy);
            if (!busy) { rendering = false; CompositionTarget.Rendering -= Frame; }
        }

        void ApplyLayout(double now, ref bool busy)
        {
            int n = tiles.Count; if (n == 0 || ActualHeight < 10) return;
            // 1. Disposition au repos, centrée
            var rest = new double[n]; double total = 0;
            for (int i = 0; i < n; i++) { rest[i] = total; total += Slot(tiles[i], tiles[i].IsSeparator ? SepSize : baseSize); }
            double start = (ActualHeight - (total - Gap)) / 2, reach = 2.7 * (baseSize + Gap);
            double my = Math.Max(start, Math.Min(start + total - Gap, mouseY));

            // 2. Tailles agrandies selon la distance à la souris ; le point sous la souris reste immobile
            var size = new double[n]; double cum = 0, anchor = start; bool found = false;
            var top = new double[n];
            for (int i = 0; i < n; i++)
            {
                var t = tiles[i]; double r0 = start + rest[i], b = t.IsSeparator ? SepSize : baseSize, slot = Slot(t, b);
                double d = Math.Abs(my - (r0 + b / 2)), f = t.IsSeparator || d >= reach ? 0 : (Math.Cos(Math.PI * d / reach) + 1) / 2;
                size[i] = b * (1 + (S.Zoom - 1) * zoomT * f);
                double newSlot = Slot(t, size[i]);
                if (!found && (my < r0 + slot || i == n - 1)) { found = true; double k = slot > 0 ? Math.Max(0, Math.Min(1, (my - r0) / slot)) : 0; anchor = my - (cum + k * newSlot); }
                top[i] = cum; cum += newSlot;
            }

            // 3. Placement
            double hide = slide * (ColumnWidth + Edge + 4), right = ActualWidth - Edge - Pad + hide;
            for (int i = 0; i < n; i++)
            {
                var t = tiles[i]; double a = t.Appear, sz = size[i] * (t.IsSeparator ? 1 : a), y = anchor + top[i] + t.Offset;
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
                    else { bounce = Math.Abs(Math.Sin(el / .6 * Math.PI)) * baseSize * .42 * (el > 3 ? .5 : 1); busy = true; }
                }
                if (t == pressed && dragging) { x = Math.Min(x, dragPoint.X - sz / 2); y = dragPoint.Y - sz / 2; }
                t.Scale.ScaleX = t.Scale.ScaleY = Math.Max(.001, sz / Tile.Design);
                Canvas.SetLeft(t, x - bounce); Canvas.SetTop(t, y);
                if (t.Dot != null) { Canvas.SetLeft(t.Dot, right + Pad / 2 - 2); Canvas.SetTop(t.Dot, anchor + top[i] + t.Offset + size[i] / 2 - 2); }
            }

            double gx = ActualWidth - Edge - ColumnWidth + hide, gy = anchor - Pad, gh = cum - Gap + 2 * Pad;
            Put(glass, gx, gy, ColumnWidth, gh); Put(outer, gx - 1, gy - 1, ColumnWidth + 2, gh + 2);
            // Jusqu'au bord de l'écran : on peut viser une case en poussant la souris à fond à droite.
            double edgeW = slide > .5 ? 2 : Edge; Put(hotEdge, ActualWidth - edgeW, gy, edgeW, gh);
            backdrop.SetShape(gx * pxScale, gy * pxScale, ColumnWidth * pxScale, gh * pxScale, Radius * pxScale);

            var bt = bubble.Tag as Tile;
            if (bt != null) PlaceBubble(bt.Top + bt.Size / 2, right - bt.Size - 12);
        }

        double Slot(Tile t, double size) => (size + Gap) * t.Appear;
        static void Put(FrameworkElement e, double x, double y, double w, double h) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); e.Width = Math.Max(0, w); e.Height = Math.Max(0, h); }
    }

    static class Fluent { public static T With<T>(this T o, Action<T> f) { f(o); return o; } }
}
