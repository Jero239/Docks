using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Un dock en bas de chaque écran, à la place des barres des tâches de Windows.</summary>
    static class MainDocks
    {
        static Settings S => Settings.Current;
        static readonly List<MainDock> open = new List<MainDock>(); static DockWindow dock; static List<AppWindow> last = new List<AppWindow>();
        public static bool On { get; private set; }
        public static bool Wanted => S.MainDocks ?? Environment.GetEnvironmentVariable("DOCKS_BARRE") == null; // la variable sert aux essais

        public static void Start(DockWindow d) { dock = d; if (!Wanted) WindowsBar.Mend(); Sync(); }
        /// <summary>Met les docks en accord avec les réglages et les écrans branchés.</summary>
        public static void Sync()
        {
            if (dock == null) return;
            if (!Wanted) { Stop(); return; }
            if (S.MainPins == null) { S.MainPins = Apps.Defaults(); Settings.Save(); }
            if (!On) { On = true; WindowsBar.Hide(); HiddenApps.Warm(12000); }
            var screens = WinForms.Screen.AllScreens.Select(s => s.DeviceName).ToList();
            foreach (var m in open.Where(m => !screens.Contains(m.Device)).ToList()) { open.Remove(m); m.Close(); }
            foreach (var s in screens.Where(s => open.All(m => m.Device != s))) { var m = new MainDock(dock, s); open.Add(m); m.Show(); }
            Scan(null); foreach (var m in open) m.Place(); dock.Listen(); _ = Apps.All(); // le menu Démarrer s'ouvrira tout prêt
        }
        public static void Stop()
        {
            if (!On) return; On = false;
            foreach (var m in open) m.Close(); open.Clear(); WindowsBar.Show(); dock.Listen();
        }
        public static void Set(bool on) { S.MainDocks = on; Settings.Save(); dock.SettingsChanged(); Prefs.Again("main"); }

        /// <summary>Chaque seconde : les fenêtres ouvertes, l'heure, le réseau et le son.</summary>
        public static void Scan(List<AppWindow> windows)
        {
            if (!On) return; last = windows ?? Running.Windows(); WindowsBar.Keep(); foreach (var p in Moves.Shown) { last = new List<AppWindow>(last); last.Insert(0, new AppWindow { Hwnd = p, Exe = typeof(App).Assembly.Location }); } var mine = dock.Mine();
            foreach (var m in open) m.Scan(last, mine);
        }
        /// <summary>La touche Windows : le menu s'ouvre sur l'écran où est la souris.</summary>
        public static void StartKey() { Native.GetCursorPos(out var p); var at = WinForms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).DeviceName; (open.FirstOrDefault(m => m.Device == at) ?? open.FirstOrDefault())?.StartMenu(); }
        public static void Front() { if (On) foreach (var m in open) m.CheckGame(); }
        public static void Rest() { foreach (var m in open) m.Rest(); }
        /// <summary>Les repasse devant tout.</summary>
        public static void Raise() { foreach (var m in open) m.Raise(); }
        /// <summary>L'Explorateur a redémarré : il a oublié la place réservée.</summary>
        public static void Reserve() { foreach (var m in open) m.Forgotten(); }
        /// <summary>Où est la case de cette fenêtre sur cet écran ; null si aucun dock du bas ne la montre.</summary>
        public static Rect? Spot(IntPtr h, System.Drawing.Rectangle screen)
        {
            foreach (var t in Tiles.Where(t => t.IsVisible && t.Windows.Any(w => w.Hwnd == h)))
            {
                Point a = t.PointToScreen(new Point(0, 0)), b = t.PointToScreen(new Point(Tile.Design, Tile.Design)); if (b.X > a.X && a.X >= screen.Left && a.X < screen.Right && a.Y >= screen.Top) return new Rect(a, b);
            }
            return null;
        }
        public static IEnumerable<Tile> Tiles => open.SelectMany(m => m.tiles);
        public static void IconsChanged() { foreach (var m in open) m.IconsChanged(); }
        public static void Glass() { foreach (var m in open) m.Glass(); }

        /// <summary>Les applications épinglées que ces docks montrent : pas celles qui sont déjà dans celui de droite.</summary>
        public static List<Favorite> Pins => S.MainPins == null ? new List<Favorite>() : dock != null && dock.Single ? S.MainPins.Where(f => !dock.Has(f)).ToList() : S.MainPins;
        public static Favorite Pin(AppWindow w, List<Favorite> pins) => pins.FirstOrDefault(x => Running.SameId(x, w)) ?? pins.FirstOrDefault(x => Running.SameExe(x, w));
        /// <summary>Cette fenêtre a une case épinglée en bas de l'écran principal.</summary>
        public static bool Pinned(AppWindow w) => open.Any(m => m.Chief) && Pin(w, Pins) != null;
        public static void Pin(Favorite f, int at = -1)
        {
            if (dock.Single && dock.Has(f)) dock.Yield(f); // elle change de dock
            if (S.MainPins.Any(x => Apps.Twin(x, f))) return;
            S.MainPins.Insert(at < 0 ? S.MainPins.Count : Math.Min(at, S.MainPins.Count), f); Settings.Save(); Again();
        }
        /// <summary>La place choisie à la main d'une application ouverte ; int.MaxValue : jamais rangée.</summary>
        public static int Rank(string key) { int i = S.MainOrder?.FindIndex(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) ?? -1; return i < 0 ? int.MaxValue : i; }
        /// <summary>Retient l'ordre des applications ouvertes d'un écran, sans déranger la place de celles qui n'y sont pas.</summary>
        public static void Arrange(List<string> keys)
        {
            var l = S.MainOrder ?? new List<string>(); var next = new Queue<string>(keys); bool Mine(string k) => keys.Contains(k, StringComparer.OrdinalIgnoreCase);
            S.MainOrder = l.Select(k => Mine(k) ? next.Dequeue() : k).ToList(); S.MainOrder.AddRange(next); if (S.MainOrder.Count > 200) S.MainOrder.RemoveRange(0, S.MainOrder.Count - 200); Settings.Save(); Scan(null);
        }
        public static void Unpin(Favorite f) { S.MainPins.Remove(f); Settings.Save(); Again(); }
        /// <summary>Une application a changé de dock : tous se mettent d'accord aussitôt.</summary>
        static void Again() { if (dock.Single) dock.Rescan(); else Scan(last); }
    }

    /// <summary>La barre des tâches de Windows : cachée tant que les docks la remplacent, et toujours rendue.</summary>
    static class WindowsBar
    {
        static Settings S => Settings.Current; static Process guard; static IntPtr hook; static uint thread; static readonly Native.WinEventProc shown = (k, ev, h, obj, c, t, time) =>
        {
            if (obj != 0 || ev == 0x8001) return; bool icons = Native.Class(h) == "TopLevelWindowForOverflowXamlIsland";
            if (ev == 0x8000) { if (icons) Ghost(h, true); return; } // à peine créée, avant d'être montrée
            if (icons) { if (!popping && unchecked(Environment.TickCount - popped) > 3000) Unveil(h); } // ouverte sans nous (Win + B) : elle garde son aspect
            else if (seeking) { if (classes.Contains(Native.Class(h))) Ghost(h, true); } else if (!Lent) Cover(h);
        };
        static volatile bool seeking; static int popped = Environment.TickCount - 10000;
        static readonly string[] classes = { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };
        /// <summary>Montrée un instant, pour les icônes que seul Windows sait afficher.</summary>
        public static bool Lent { get; private set; }

        static IEnumerable<IntPtr> All() { foreach (var c in classes) for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, c, null)) != IntPtr.Zero;) yield return h; }
        static void Cover(IntPtr h) { if (Native.IsWindowVisible(h) && classes.Contains(Native.Class(h))) { Ghost(h, true); Native.ShowWindowAsync(h, Native.SW_HIDE); } }
        /// <summary>Transparente et traversée par la souris : si Windows la remontre (plein écran, écran rebranché), on ne la voit pas pour autant.</summary>
        static void Ghost(IntPtr h, bool on)
        {
            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE); bool layered = (ex & Native.WS_EX_LAYERED) != 0;
            if (on) { if (Ghostly(h)) return; if (!layered) Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED); Native.SetLayeredWindowAttributes(h, 0, 0, 2); }
            else if (layered) { Native.SetLayeredWindowAttributes(h, 0, 255, 2); Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex & ~Native.WS_EX_LAYERED); }
        }

        static bool Ghostly(IntPtr h) => (Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_LAYERED) != 0 && GetLayeredWindowAttributes(h, out _, out byte a, out uint f) && a == 0 && (f & 2) != 0;
        [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);

        static int State { get { var d = Data(); return (int)Native.SHAppBarMessage(4, ref d); } set { var d = Data(); d.lParam = new IntPtr(value); Native.SHAppBarMessage(10, ref d); } }
        static Native.APPBARDATA Data() => new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = Native.FindWindow("Shell_TrayWnd", null) };

        public static void Hide()
        {
            if (S.BarState == null) { S.BarState = State; Settings.Save(); }
            int was = S.BarState.Value;
            // Si Docks s'arrête brutalement, ce petit gardien rend la barre à sa place.
            try { using (var me = Process.GetCurrentProcess()) guard = Process.Start(new ProcessStartInfo(typeof(App).Assembly.Location, $"--garde {me.Id} {was}") { UseShellExecute = false }); } catch (Exception e) { Log.Write("Gardien de la barre des tâches", e); }
            // Réglée pour se masquer, elle rend la place qu'elle réservait. Windows peut mettre longtemps à répondre au démarrage du PC.
            Seek(was);
        }
        /// <summary>
        /// Pendant qu'elle est encore affichée, mais déjà transparente, retient sa flèche des icônes : ensuite elle ne se trouve plus. Puis la cache.
        /// </summary>
        static void Seek(int was)
        {
            if (seeking) return; seeking = true; foreach (var h in All()) Ghost(h, true);
            System.Threading.Tasks.Task.Run(() =>
            {
                try { Tuck(); arrow = null; var tray = Native.FindWindow("Shell_TrayWnd", null); if (tray != IntPtr.Zero && Native.IsWindowVisible(tray)) Find(tray); } catch (Exception e) { Log.Write("Flèche des icônes", e); }
                if (MainDocks.On) State = was | 1; seeking = false; Application.Current?.Dispatcher.BeginInvoke(new Action(Keep));
            });
        }
        /// <summary>Windows la fait parfois revenir de lui-même (menu Démarrer, Explorateur relancé).</summary>
        public static void Keep()
        {
            if (!MainDocks.On) return; var tray = Native.FindWindow("Shell_TrayWnd", null); if (tray == IntPtr.Zero) return;
            uint now = Native.GetWindowThreadProcessId(tray, out var pid);
            if (now != thread)
            {
                if (hook != IntPtr.Zero) { Native.UnhookWinEvent(hook); Seek(S.BarState ?? 0); MainDocks.Reserve(); }
                thread = now; hook = Native.SetWinEventHook(0x8000 /*fenêtre créée*/, 0x8002 /*montrée*/, IntPtr.Zero, shown, pid, 0, 0); // toutes celles de l'Explorateur : la barre d'un autre écran peut avoir son propre fil
            }
            if (!Lent) foreach (var h in All()) { Ghost(h, true); if (!seeking) Cover(h); }
        }
        public static void Show()
        {
            if (hook != IntPtr.Zero) { Native.UnhookWinEvent(hook); hook = IntPtr.Zero; thread = 0; }
            try { guard?.Kill(); guard?.Dispose(); } catch (Exception) { /* déjà parti */ } guard = null;
            GiveBack(S.BarState ?? 0); S.BarState = null; Settings.Save();
        }
        /// <summary>Au lancement : rend la barre si la dernière fois s'est mal finie.</summary>
        public static void Mend() { if (S.BarState != null) Show(); }
        static void GiveBack(int state) { Untuck(); Unveil(Flyout); State = state; foreach (var h in All()) { Ghost(h, false); Native.ShowWindowAsync(h, Native.SW_SHOWNOACTIVATE); } }

        /// <summary>Docks.exe --garde : attend la fin de Docks, puis rend la barre.</summary>
        public static void Guard(string[] a)
        {
            if (a.Length < 3 || !int.TryParse(a[1], out int pid) || !int.TryParse(a[2], out int state)) return;
            try { using (var p = Process.GetProcessById(pid)) { using (var me = Process.GetCurrentProcess()) SetProcessWorkingSetSize(me.Handle, new IntPtr(-1), new IntPtr(-1)); p.WaitForExit(); } } catch (ArgumentException) { /* déjà fini */ }
            GiveBack(state);
        }
        [DllImport("kernel32")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);

        // ---- Les icônes de la zone de notification, dans leur petite fenêtre, sans montrer la barre
        static AutomationElement arrow; static bool popping; public static bool IconsOn => popping || Overflow != IntPtr.Zero;
        static IntPtr Flyout => Native.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
        static IntPtr Overflow => Flyout is var o && Native.IsWindowVisible(o) ? o : IntPtr.Zero;
        /// <summary>Ouvre la fenêtre des icônes au-dessus d'une case, ou la referme.</summary>
        public static async void Icons(int x, int bottom)
        {
            if (popping || Lent || seeking) return; bool ours = HiddenApps.Shut(); var last = Overflow; void Away() { if (Native.GetForegroundWindow() != last) Native.SetForegroundWindow(last); Native.Press(0x1B); }
            if (last != IntPtr.Zero && (ours || !Ghostly(last))) { Away(); return; } if (ours) return;
            popping = true; bool ok = false;
            try
            {
                // Celle de Windows met un moment à se refermer, sans qu'on la voie : on attend qu'elle ait fini pour la rouvrir.
                for (int i = 0; i < 40 && Overflow != IntPtr.Zero; i++) { if (i == 18) Away(); await System.Threading.Tasks.Task.Delay(20); }
                ok = await System.Threading.Tasks.Task.Run(() => { if (Tuck()) System.Threading.Thread.Sleep(400); return arrow != null && Pop(x, bottom); });
                // La flèche de Windows ne se trouve que sur une barre affichée : la première fois, elle l'est un instant, toujours transparente.
                if (!ok && Native.FindWindow("Shell_TrayWnd", null) is var tray && tray != IntPtr.Zero)
                {
                    Lent = true; int was = S.BarState ?? 0;
                    try { ok = await System.Threading.Tasks.Task.Run(() => { try { State = was & ~1; Native.ShowWindow(tray, Native.SW_SHOWNOACTIVATE); return Find(tray) && Pop(x, bottom); } finally { Native.ShowWindow(tray, Native.SW_HIDE); if (MainDocks.On) State = was | 1; } }); }
                    finally { Lent = false; Keep(); }
                }
            }
            catch (Exception e) { Log.Write("Icônes de Windows", e); }
            finally { popping = false; }
            if (ok) Dress(x, bottom); else { Unveil(Flyout); if (MainDocks.On) Lend(); }
        }
        /// <summary>Ouverte mais encore invisible : la nôtre se dessine dessous. Sans aucune icône reconnue, on montre celle de Windows.</summary>
        static async void Dress(int x, int bottom)
        {
            var o = Overflow; if (o == IntPtr.Zero) return; bool known = HiddenApps.Again(o); if (known) Native.SetLayeredWindowAttributes(o, 0, 1, 2); // comme la dernière fois, en attendant de vérifier
            var found = new List<object>(); try { found = await System.Threading.Tasks.Task.Run(() => HiddenApps.Read(o, () => Place(o, x, bottom))); } catch (Exception e) { Log.Write("Applis en arrière-plan", e); }
            if (found.Count > 0) { if (!known) Native.SetLayeredWindowAttributes(o, 0, 1, 2); HiddenApps.Show(o, found); } else if (!known) Unveil(o); // 1 sur 255 : on ne la voit pas, mais elle reçoit les clics
        }
        /// <summary>Juste au-dessus de sa case.</summary>
        static void Place(IntPtr o, int x, int bottom)
        {
            Native.GetWindowRect(o, out var r); var a = WinForms.Screen.FromPoint(new System.Drawing.Point(x, bottom)).Bounds; int left = Math.Max(a.Left + 8, Math.Min(a.Right - 8 - r.Width, x - r.Width / 2)), top = bottom - r.Height;
            if (r.Left != left || r.Top != top) Native.SetWindowPos(o, IntPtr.Zero, left, top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4);
        }
        /// <summary>La nôtre s'en va : celle de Windows reste invisible pour la prochaine fois.</summary>
        public static void Veil(IntPtr h) { if (MainDocks.On) Ghost(h, true); else Unveil(h); }
        /// <summary>Rend à la fenêtre des icônes son aspect normal.</summary>
        public static void Unveil(IntPtr h) { if (h != IntPtr.Zero) Ghost(h, false); }
        static bool Find(IntPtr tray)
        {
            var which = new AndCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"), new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton"));
            for (int i = 0; i < 20; i++, System.Threading.Thread.Sleep(75)) if (AutomationElement.FromHandle(tray).FindFirst(TreeScope.Descendants, which) is AutomationElement e) { arrow = e; return true; }
            return false;
        }
        static bool Pop(int x, int bottom)
        {
            popped = Environment.TickCount; Ghost(Flyout, true); // elle s'ouvre là où serait la barre, et sans que la nôtre soit prête
            {
                try { ((InvokePattern)arrow.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); } catch (Exception) { arrow = null; return false; /* l'Explorateur a redémarré */ }
                for (int i = 0; i < 100; i++, System.Threading.Thread.Sleep(8))
                {
                    var o = Overflow; if (o == IntPtr.Zero) continue; Ghost(o, true);
                    Place(o, x, bottom); Native.SetForegroundWindow(o); return true;
                }
                arrow = null; return false;
            }
        }

        const string Tray = @"Control Panel\NotifyIconSettings", Mark = "DocksPromoted";
        /// <summary>Les icônes gardées sur la barre rejoignent les autres, sinon on ne pourrait plus les atteindre. Une marque dit lesquelles rendre.</summary>
        static bool Tuck() => Icons((k, up) => { if (up != 1) return false; k.SetValue(Mark, 1); k.SetValue("IsPromoted", 0); return true; });
        static void Untuck() => Icons((k, up) => { if (k.GetValue(Mark) == null) return false; k.SetValue("IsPromoted", 1); k.DeleteValue(Mark, false); return true; });
        static bool Icons(Func<Microsoft.Win32.RegistryKey, int, bool> each)
        {
            bool any = false;
            try { using (var all = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Tray)) foreach (var n in all?.GetSubKeyNames() ?? new string[0]) using (var k = all.OpenSubKey(n, true)) if (k != null) any |= each(k, k.GetValue("IsPromoted") as int? ?? 0); }
            catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException) { /* les icônes restent où elles sont */ }
            return any;
        }

        /// <summary>À défaut, montre la barre le temps de s'en servir : elle repart quand la souris et le clavier l'ont quittée.</summary>
        public static async void Lend()
        {
            if (Lent) return; var tray = Native.FindWindow("Shell_TrayWnd", null); if (tray == IntPtr.Zero) return;
            Lent = true; MainDocks.Rest();
            try
            {
                // Réglée pour se masquer, elle resterait glissée sous le bord de l'écran.
                int was = S.BarState ?? 0; await System.Threading.Tasks.Task.Run(() => State = was & ~1); Ghost(tray, false); Native.ShowWindow(tray, Native.SW_SHOWNOACTIVATE); Native.SetForegroundWindow(tray);
                for (int idle = -10; idle < 5 && MainDocks.On;)
                {
                    await System.Threading.Tasks.Task.Delay(200); Native.GetCursorPos(out var p); Native.GetWindowRect(tray, out var r);
                    var c = Native.Class(Native.GetForegroundWindow()); bool used = p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom || idle >= 0 && new[] { "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow", "XamlExplorerHostIslandWindow", "#32768" }.Contains(c);
                    idle = used ? 0 : idle + 1;
                }
            }
            finally { if (MainDocks.On) { foreach (var h in All()) { Ghost(h, true); Cover(h); } int was = S.BarState ?? 0; await System.Threading.Tasks.Task.Run(() => State = was | 1); } Lent = false; Keep(); MainDocks.Rest(); }
        }
    }

    static class Program
    {
        /// <summary>Le gardien ne charge rien de l'affichage : il ne pèse presque rien.</summary>
        [STAThread] static void Main(string[] a) { if (a.Length > 0 && a[0] == "--garde") WindowsBar.Guard(a); else Run(); }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Run() => App.Main();
    }

    class MainDock : Window
    {
        const double Gap = 5, Above = 46;
        /// <summary>L'espace entre les cases et le bord du dock suit leur taille ; celui entre le dock et l'écran se règle.</summary>
        static double Margin_(double size) => Math.Round(size / 6);
        /// <summary>L'épaisseur du dock pour cette taille de cases.</summary>
        public static double High(double size) => size + 2 * Margin_(size);
        double Pad => Margin_(size); static double Edge => S.MainGap; double Radius => Math.Min(20, Math.Round(Thick * .36));
        static Settings S => Settings.Current;
        public readonly string Device; readonly DockWindow dock;
        readonly Canvas canvas = new Canvas(); readonly Backdrop drop = new Backdrop(tone: "Tint"), side = new Backdrop(tone: "Tint"); public readonly List<Tile> tiles = new List<Tile>();
        /// <summary>Un verre du dock : celui des applications au milieu, celui de l'heure dans le coin.</summary>
        class Plate { public readonly Border Glass = new Lens { BorderThickness = new Thickness(1) }, Rim = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false }; public readonly Rectangle Low = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) }; public Backdrop Blur; public double X, W; }
        readonly Plate middle, corner;
        readonly Tip bubble = new Tip(System.Windows.Controls.Dock.Bottom);
        readonly TextBlock bubbleText = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        IntPtr hwnd; double px = 1, size = 42, zoom, zoomGoal, slide, slideGoal, mouseX, lastFrame; bool rendering, placed, hidden, dragging, tearing; Tile hover, pressed, notice; double noticeEnd; Point pressAt, dragAt;
        List<AppWindow> all = new List<AppWindow>(); readonly HashSet<IntPtr> calling = new HashSet<IntPtr>(); static readonly int ShellMsg = RegisterWindowMessage("SHELLHOOK");
        double Thick => High(size);

        public MainDock(DockWindow dock, string device)
        {
            this.dock = dock; Device = device; Title = "Dock principal"; WindowStyle = WindowStyle.None; Thin.Dress(this);
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; AllowDrop = true; AutomationProperties.SetAutomationId(this, "main");
            SetResourceReference(FontFamilyProperty, "Font");
            middle = new Plate { Blur = drop }; corner = new Plate { Blur = side }; drop.Over(side);
            foreach (var p in new[] { middle, corner }) { p.Glass.SetResourceReference(Border.BackgroundProperty, "Tint"); p.Glass.SetResourceReference(Border.BorderBrushProperty, "Stroke"); p.Rim.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); canvas.Children.Add(p.Low); canvas.Children.Add(p.Rim); canvas.Children.Add(p.Glass); }
            bubble.SetResourceReference(Border.BackgroundProperty, "Bubble"); bubble.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); bubbleText.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); bubble.Child = bubbleText; Panel.SetZIndex(bubble, 10);
            canvas.Children.Add(bubble); Content = canvas; foreach (var p in new[] { middle, corner }) p.Blur.Wear(n => Dress(p));
            new WindowInteropHelper(this).Owner = drop.Hwnd;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle; Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW); RegisterShellHookWindow(hwnd);
                HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) =>
                {
                    if (m == AppBarMsg && w.ToInt32() == 1 /*ABN_POSCHANGED*/) Dispatcher.BeginInvoke(new Action(() => { if (!WindowsBar.Lent) Place(); }));
                    if (m == AppBarMsg && w.ToInt32() == 2 /*ABN_FULLSCREENAPP*/) Dispatcher.BeginInvoke(new Action(dock.FullScreen));
                    if (m == ShellMsg && w.ToInt32() == 0x8006 /*HSHELL_FLASH*/ && calling.Add(l)) Dispatcher.BeginInvoke(new Action(() => Call(l)));
                    if (m == 0x21 /*WM_MOUSEACTIVATE*/) { done = true; return new IntPtr(3 /*MA_NOACTIVATE*/); }
                    return IntPtr.Zero;
                });
                steady = new Steady(this, hwnd, Place, dock.Arrange);
            };
            Loaded += (s, e) => { Place(); Glass(); };
            settle.Tick += (s, e) => { settle.Stop(); Reserve(); }; peeking.Tick += (s, e) => WatchPeek();
            MouseMove += (s, e) => Move(e.GetPosition(canvas)); MouseLeave += (s, e) => { if (!dragging) Leave(); };
            MouseLeftButtonDown += (s, e) => { pressAt = e.GetPosition(canvas); pressed = Under(pressAt); Wake(); if (pressed == null) { dock.ClosePanel(); return; } EndPeek(); restSince = double.MaxValue; startWas = Running.InStart(Native.GetForegroundWindow()); pressed.Opacity = .7; CaptureMouse(); };
            MouseLeftButtonUp += (s, e) => Up(e.GetPosition(canvas)); LostMouseCapture += (s, e) => EndDrag();
            MouseRightButtonUp += (s, e) => { EndPeek(); var t = Under(e.GetPosition(canvas)); if (t?.Id == "main-start") { Combo(0x58 /*X*/); return; } Open(t, t?.Menu ?? DockMenu); };
            MouseDown += (s, e) => { if (e.ChangedButton != MouseButton.Middle) return; var t = Under(e.GetPosition(canvas)); if (t?.Kind == TileKind.App) Launch(t); else if (t?.Id == "main-state") { Audio.Muted = !Audio.Muted; Volume(t); } };
            MouseWheel += (s, e) => { var t = Under(e.GetPosition(canvas)); if (t?.Wheel != null) t.Wheel(e.Delta > 0); };
            DragOver += Over; DragLeave += (s, e) => { aim = null; if (!IsMouseOver) Leave(); }; Drop += Dropped;
        }

        // ------------------------------------------------------------------ Place

        const int AppBarMsg = 0x8002; bool bar; string barKey; readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }, peeking = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        Steady steady; WinForms.Screen Screen => WinForms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Device) ?? WinForms.Screen.PrimaryScreen;
        public void Place()
        {
            if (hwnd == IntPtr.Zero) return; var b = Screen.Bounds;
            Native.SetWindowPos(hwnd, IntPtr.Zero, b.Left + b.Width / 2, b.Bottom - 60, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); px = Native.GetDpiForWindow(hwnd) / 96.0;
            Fit(b.Width / px); int high = (int)Math.Ceiling((Edge + Thick + S.MainSize * (S.Zoom - 1) + Above) * px);
            var r = new RECT { Left = b.Left, Top = b.Bottom - high, Right = b.Right, Bottom = b.Bottom };
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE); side.Place(r); drop.Place(r); Backdrop.Follow(); steady.Set(r, px);
            placed = true; settle.Stop(); settle.Start(); Wake();
        }
        /// <summary>Les cases rétrécissent quand il y en a trop pour la largeur de l'écran.</summary>
        void Fit(double width)
        {
            var on = tiles.Where(t => !t.Leaving).ToList(); double room = width - 60 - 4 * Pad - on.Count * Gap; size = Math.Max(20, Math.Min(S.MainSize, Math.Floor(room / Math.Max(1, on.Sum(t => t.Long) + 1.7 * (S.Zoom - 1)))));
        }
        public void Forgotten() { bar = false; barKey = null; settle.Stop(); settle.Start(); }
        void Reserve()
        {
            var d = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = hwnd, msg = AppBarMsg, edge = 3 };
            if (S.MainHide) { if (bar) { Native.SHAppBarMessage(1, ref d); bar = false; barKey = null; } return; }
            var b = Screen.Bounds; int high = (int)Math.Round((High(S.MainSize) + 2 * Edge) * px); if (!bar) { Native.SHAppBarMessage(0, ref d); bar = true; }
            d.rc = new RECT { Left = b.Left, Top = b.Bottom - high, Right = b.Right, Bottom = b.Bottom }; Native.SHAppBarMessage(2, ref d);
            // Windows garde parfois la place de sa barre, même cachée, et pousse celle du dock au-dessus : la hauteur se compte depuis le bas de l'écran.
            d.rc.Top = Math.Min(b.Bottom - high, d.rc.Bottom - 1);
            var key = $"{Device} {b} {d.rc.Left} {d.rc.Top} {d.rc.Right} {d.rc.Bottom}"; if (key == barKey) return; barKey = key; Native.SHAppBarMessage(3, ref d); Widgets.Place();
        }
        protected override void OnClosed(EventArgs e)
        {
            settle.Stop(); peeking.Stop(); peek?.Dismiss(false); DeregisterShellHookWindow(hwnd); if (rendering) CompositionTarget.Rendering -= Frame;
            if (bar) { var d = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = hwnd }; Native.SHAppBarMessage(1, ref d); }
            follow?.On(IntPtr.Zero); drop.Dispose(); side.Dispose(); base.OnClosed(e);
        }

        /// <summary>Il s'efface devant un jeu ou une vidéo en plein écran sur son écran, et revient avec le menu Démarrer.</summary>
        public void CheckGame()
        {
            if (!placed) return; var fg = Native.GetForegroundWindow(); if (calling.Remove(fg)) Dots(); var b = Screen.Bounds;
            var by = Running.InStart(fg) || dock.Called ? IntPtr.Zero : Running.Covers(fg, b) ? fg : hidden && Native.GetAncestor(Native.WindowFromPoint(new POINT { X = b.Left + b.Width / 2, Y = b.Bottom - (int)(30 * px) }), 2) is IntPtr under && Running.Covers(under, b) ? under : IntPtr.Zero; bool full = by != IntPtr.Zero;
            bool start = Running.InStart(fg); if (start != starting) { starting = start; Rest(); } // masqué, il vient avec le menu Démarrer de Windows
            (follow = follow ?? new Follow(dock.FullScreen)).On(by); if (full == hidden) return;
            hidden = full; if (full) EndPeek(); Native.ShowWindow(hwnd, full ? Native.SW_HIDE : Native.SW_SHOWNOACTIVATE); Glass();
            if (!full) { Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE); Rest(); }
        }
        Follow follow; bool starting;
        public void Glass() { side.Show(!hidden); drop.Show(!hidden); }
        public void Raise() { if (hidden) return; EndPeek(); foreach (var h in new[] { side.Hwnd, drop.Hwnd, hwnd }) Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE); }
        public void IconsChanged() { foreach (var t in tiles) t.Repaint?.Invoke(); }

        // ------------------------------------------------------------------ Cases

        /// <summary>Le dock de l'écran principal a les applications épinglées ; les autres écrans, seulement celles qui y sont ouvertes.</summary>
        public bool Chief => Screen.Primary && Environment.GetEnvironmentVariable("DOCKS_ECRAN2") == null; // la variable sert aux essais
        List<Favorite> Pins => Chief ? MainDocks.Pins : new List<Favorite>();
        List<(string key, List<AppWindow> windows)> loose = new List<(string, List<AppWindow>)>(); string shape;
        public void Scan(List<AppWindow> windows, HashSet<IntPtr> aside)
        {
            all = windows; calling.RemoveWhere(h => !Native.IsWindowVisible(h));
            bool single = dock.Single, chief = Chief; bool Here(AppWindow w) => WinForms.Screen.FromHandle(w.Hwnd).DeviceName == Device; bool beside = dock.OnScreen(Device); var pins = Pins; var map = pins.ToDictionary(f => f, f => new List<AppWindow>()); var others = new List<(string key, List<AppWindow> windows)>();
            foreach (var w in windows)
            {
                bool at = Here(w); var f = single || at ? MainDocks.Pin(w, pins) : null; if (f != null) { map[f].Add(w); continue; }
                if (!at) continue; // dans le dock de son écran, même si elle est épinglée ici
                var key = w.Aumid ?? w.Exe; if (key == null || beside && aside.Contains(w.Hwnd)) continue; // déjà dans le dock de droite de cet écran
                int i = others.FindIndex(o => string.Equals(o.key, key, StringComparison.OrdinalIgnoreCase)); if (i < 0) others.Add((key, new List<AppWindow> { w })); else others[i].windows.Add(w);
            }
            // L'ordre d'apparition est gardé : sinon les cases sauteraient quand on change de fenêtre. Une application déjà rangée à la main retrouve sa place.
            var kept = loose.Where(l => others.Any(o => o.key == l.key)).Select(l => others.First(o => o.key == l.key)).ToList();
            foreach (var o in others.Where(o => loose.All(l => l.key != o.key)).Reverse().OrderBy(o => MainDocks.Rank(o.key)).ToList()) { int rank = MainDocks.Rank(o.key), at = kept.FindIndex(l => rank < int.MaxValue && MainDocks.Rank(l.key) > rank); kept.Insert(at < 0 ? kept.Count : at, o); }
            loose = kept;
            var now = string.Join("|", pins.Select(f => f.Path).Concat(loose.Select(l => l.key))) + Screen.Primary + chief; if (now != shape) { shape = now; Build(); if (placed) { double was = size; Fit(ActualWidth); if (was != size) Wake(); } }
            foreach (var t in tiles.Where(t => t.Kind == TileKind.App && !t.Leaving)) t.Windows = t.Fav != null ? map.TryGetValue(t.Fav, out var l) ? l : new List<AppWindow>() : loose.FirstOrDefault(o => "win:" + o.key == t.Id).windows ?? new List<AppWindow>();
            Dots(); Badges.Show(tiles); time.Update(); if (tiles.FirstOrDefault(t => t.Id == "main-time") is Tile day && day.Long != TimeFace.Wide) { day.Long = TimeFace.Wide; Wake(); } state.Update(); CheckGame();
        }
        void Dots()
        {
            foreach (var t in tiles.Where(t => t.Dot != null && !t.Leaving)) { t.Dot.Visibility = t.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden; bool call = t.Windows.Any(w => calling.Contains(w.Hwnd)); t.Dot.Width = t.Dot.Height = call ? 7 : 4; t.Dot.SetResourceReference(Shape.FillProperty, call ? "Orange" : "Fg"); }
            Wake();
        }
        /// <summary>Une application demande l'attention (un message, par exemple) : son point devient orange, et elle saute une fois.</summary>
        void Call(IntPtr h) { if (h == Native.GetForegroundWindow()) { calling.Remove(h); return; } Dots(); var t = tiles.FirstOrDefault(x => x.Windows.Any(w => w.Hwnd == h)); if (t != null && t.BounceStart < 0) { t.BounceStart = clock.Elapsed.TotalSeconds; Wake(); } }

        readonly TimeFace time = new TimeFace(); readonly StateFace state = new StateFace();
        void Build()
        {
            var order = new List<Tile>(); Tile Reuse(string id, Func<Tile> make) { var t = tiles.FirstOrDefault(x => x.Id == id && !x.Leaving) ?? make(); order.Add(t); return t; }
            Reuse("main-start", () => new Tile("main-start", TileKind.Control, new StartFace()) { LabelText = () => "Démarrer" }.With(t => t.Click = StartMenu));
            Reuse("main-find", () => new Tile("main-find", TileKind.Control, new ControlFace("\uE721")) { LabelText = () => "Rechercher" }.With(t => t.Click = dock.Find));
            foreach (var f in Pins) Reuse("pin:" + f.Path, () => App("pin:" + f.Path, () => f.Name, f.Path, null)).Fav = f;
            foreach (var (key, ws) in loose) Reuse("win:" + key, () => { var w = ws[0]; var shell = w.Aumid != null ? Apps.AppsFolder + w.Aumid : null; var name = (shell != null ? Icons.DisplayName(shell) : null) ?? (w.Exe != null ? Apps.Describe(w.Exe) : null) ?? w.Title; return App("win:" + key, () => name, shell ?? w.Exe, w.Exe); });
            // Le coin de l'écran, comme sur la barre de Windows.
            if (Screen.Primary) Reuse("main-more", () => new Tile("main-more", TileKind.Control, new ControlFace("\uE70E")) { LabelText = () => "Applis en arrière-plan" }.With(t => t.Click = () => { dock.ClosePanel(); Hush(); var (x, y) = Over(t); WindowsBar.Icons(x, y); }));
            Reuse("main-state", () => new Tile("main-state", TileKind.Control, state) { Long = 1.5, LabelText = () => clock.Elapsed.TotalSeconds < soundUntil ? Sound() : "Paramètres" }.With(t => { t.Click = () => Open(t, w => ControlCenter.Build(w, dock)); t.Wheel = up => { if (Glow.Wanted) { Glow.Step(up); return; } Audio.Muted = false; Audio.Volume += up ? .02f : -.02f; Volume(t); }; }));
            Reuse("main-time", () => new Tile("main-time", TileKind.Control, time) { Long = TimeFace.Wide, LabelText = Day.Label }.With(t => t.Click = () => Open(t, Day.Panel)));

            foreach (var t in tiles.Where(t => !order.Contains(t))) { t.Leaving = true; if (t.Dot != null) t.Dot.Visibility = Visibility.Hidden; }
            foreach (var t in order.Where(t => !tiles.Contains(t))) { canvas.Children.Add(t); if (t.Dot != null) canvas.Children.Add(t.Dot); }
            var next = new List<Tile>(order); foreach (var t in tiles.Where(t => t.Leaving)) next.Insert(Math.Min(tiles.IndexOf(t), next.Count), t); tiles.Clear(); tiles.AddRange(next); Dress(middle); Dress(corner); Wake();
        }
        /// <summary>Un verre peut être clair et l'autre sombre : chacun habille ses cases.</summary>
        void Dress(Plate p)
        {
            foreach (var e in new FrameworkElement[] { p.Glass, p.Rim }.Concat(p == middle ? new[] { bubble } : new FrameworkElement[0]).Concat(tiles.Where(t => Aside(t) == (p == corner)).SelectMany(t => t.Dot == null ? new FrameworkElement[] { t } : new FrameworkElement[] { t, t.Dot }))) Theme.Wear(e, p.Blur.Night);
        }
        Tile App(string id, Func<string> name, string path, string fallback)
        {
            var t = Tile.Icon(id, TileKind.App, null); DockWindow.LoadIcon(t, path, fallback); t.LabelText = name; t.Click = () => Go(t); t.Menu = w => AppMenu(w, t); return t;
        }
        double soundUntil; static string Sound() => Audio.Volume < 0 ? "Aucune sortie audio" : Audio.Muted ? "Son coupé" : $"Son : {Math.Round(Audio.Volume * 100)} %";
        void Volume(Tile t) { soundUntil = clock.Elapsed.TotalSeconds + 1.2; notice = t; noticeEnd = soundUntil; state.Update(); Bubble(t); Wake(); }

        /// <summary>Va à la fenêtre de cet écran, sinon à celle d'un autre, sinon ouvre l'application.</summary>
        void Go(Tile t)
        {
            var ws = t.Windows.Count > 0 || t.Fav == null ? t.Windows : all.Where(w => MainDocks.Pin(w, MainDocks.Pins) == t.Fav).ToList(); if (ws.Count == 0 || Running.Another(t)) { Launch(t); return; }
            var fg = Native.GetForegroundWindow(); if (!ws.Any(w => w.Hwnd == fg)) Running.Activate(ws[0].Hwnd); else if (ws.Count == 1) Moves.Minimize(fg); else Running.Activate(ws[ws.Count - 1].Hwnd);
        }
        void Launch(Tile t)
        {
            var path = Running.Again(t); if (path == null) return; t.BounceStart = clock.Elapsed.TotalSeconds; Wake(); if (path == Explorer.App) Finder.Call(dock, t.Windows.Count > 0); else System.Threading.Tasks.Task.Run(() => Shell.Open(path));
        }
        bool startWas;
        UIElement Start(PanelWindow w) => Launcher.Panel(w, dock);
        public void StartMenu()
        {
            bool startWas = this.startWas; this.startWas = false; // ne vaut que pour le clic en cours, pas pour la touche Windows qui suivra
            if (S.AppleStart && !startWas) { if (Snip.Open || Scroller.On) return; var t = tiles.First(x => x.Id == "main-start"); if ((dock.InPlay || hidden) && !dock.Opened(t)) dock.Call(); EndPeek(); Hush(); slideGoal = 0; Wake(); dock.Reveal(); var b = Screen.Bounds; dock.OpenAbove(t, Start, b.Left + b.Width / 2, Over(t).y, b, px); return; }
            dock.ClosePanel(); if (!startWas) Native.Press(0x5B); else if (Running.InStart(Native.GetForegroundWindow())) Native.Press(0x1B);
        }
        static void Combo(byte key) { keybd_event(0x5B, 0, 0, IntPtr.Zero); Native.Press(key); keybd_event(0x5B, 0, 2, IntPtr.Zero); }

        UIElement AppMenu(PanelWindow w, Tile t)
        {
            var items = new List<(string, Action)>(); foreach (var win in t.Windows.Take(10)) { var h = win.Hwnd; items.Add((win.Title, () => Running.Activate(h))); }
            if (items.Count > 0) items.Add((null, null)); items.Add((t.Windows.Count > 0 ? "Nouvelle fenêtre" : "Ouvrir", () => Launch(t)));
            if (t.Fav is Favorite f) items.Add(("Retirer du dock", () => MainDocks.Unpin(f)));
            else if (t.Windows.FirstOrDefault() is AppWindow o) { var shell = o.Aumid != null ? Apps.AppsFolder + o.Aumid : null; if (shell != null && Icons.DisplayName(shell) == null) shell = null; if ((shell != null || o.Exe != null) && MainDocks.Pin(o, MainDocks.Pins) == null) items.Add((Chief ? "Garder dans le dock" : "Garder dans le dock principal", () => MainDocks.Pin(new Favorite { Name = t.Label, Path = shell ?? o.Exe, Exe = o.Exe, Aumid = o.Aumid }))); }
            items.Add((Settings.LockText, Settings.Lock));
            if (t.Windows.Count > 0) items.Add(Front.Item(t));
            if (t.Windows.Count > 0) { items.Add((null, null)); items.Add((t.Windows.Count > 1 ? "Fermer toutes les fenêtres" : "Quitter", () => { foreach (var x in t.Windows) Assistant.Close(x.Hwnd); })); }
            return Ui.Menu(w, items.ToArray());
        }
        UIElement DockMenu(PanelWindow w) => Ui.Menu(w, ("Réglages du dock…", () => Prefs.Open(dock, "main")), ("Gestionnaire des tâches", () => Shell.Open("taskmgr.exe")), ("Afficher le bureau", () => Combo(0x44)), (Settings.LockText, Settings.Lock), (null, null), ("Remettre la barre de Windows", () => MainDocks.Set(false)));
        void Open(Tile t, Func<PanelWindow, UIElement> page)
        {
            Hush(); var (x, y) = Over(t); dock.OpenAbove(t, page, x, y, Screen.Bounds, px);
        }
        /// <summary>Le point juste au-dessus d'une case, en pixels de l'écran.</summary>
        (int x, int y) Over(Tile t) { double x = t != null ? t.Top + t.Size * t.Long / 2 : mouseX; Native.GetWindowRect(hwnd, out var r); return (r.Left + (int)(x * px), r.Bottom - (int)((Edge + Thick + 10) * px)); }

        // ------------------------------------------------------------------ Souris

        /// <summary>Rangée dans le coin de l'écran, et non avec les applications.</summary>
        static bool Aside(Tile t) => t.Id == "main-more" || t.Id == "main-state" || t.Id == "main-time";
        Tile Under(Point p) => p.Y < ActualHeight - Edge - Thick - size * (S.Zoom - 1) ? null : tiles.FirstOrDefault(t => !t.Leaving && p.X >= t.Top - Gap / 2 && p.X < t.Top + t.Size * t.Long + Gap / 2);
        void Move(Point p)
        {
            mouseX = p.X; if (!WindowsBar.Lent) slideGoal = 0;
            if (pressed != null && !dragging && !S.Locked && (p - pressAt).Length > 8 && pressed.Kind == TileKind.App) { dragging = true; Hush(); Panel.SetZIndex(pressed, 5); }
            if (dragging) { Drag(p); return; }
            zoomGoal = 1; var t = Under(p); if (t != hover) { hover = t; if (t == null || dock.PanelOn || WindowsBar.IconsOn) Hush(); else if (peek == null || t.Windows.Count == 0) Bubble(t); peeking.Start(); }
            Wake();
        }
        void Leave() { zoomGoal = 0; hover = null; if (notice == null) Hush(); Rest(); }
        /// <summary>Rangé en bas s'il doit se masquer et que rien ne le retient.</summary>
        public void Rest() { slideGoal = WindowsBar.Lent && Screen.Primary || S.MainHide && !IsMouseOver && !dock.PanelOn && !starting && peek == null ? 1 : 0; Wake(); }
        void Up(Point p)
        {
            var t = pressed; bool drag = dragging, tear = tearing; EndDrag(); ReleaseMouseCapture(); if (t == null) return;
            if (drag && t.Fav == null) { loose = loose.OrderBy(l => tiles.FindIndex(x => x.Id == "win:" + l.key)).ToList(); MainDocks.Arrange(loose.Select(l => l.key).ToList()); }
            else if (drag) { if (tear) MainDocks.Unpin(t.Fav); else { var seen = tiles.Where(x => x.Fav != null && !x.Leaving).Select(x => x.Fav).ToList(); var next = new Queue<Favorite>(seen); S.MainPins = S.MainPins.Select(f => seen.Contains(f) ? next.Dequeue() : f).ToList(); Settings.Save(); MainDocks.Scan(null); } }
            else if (Under(p) == t) t.Click?.Invoke();
            if (!IsMouseOver) Leave();
        }
        void EndDrag() { if (pressed != null) { pressed.Opacity = 1; Panel.SetZIndex(pressed, 0); } pressed = null; dragging = tearing = false; Hush(); Wake(); }
        /// <summary>Glisser une application la range ailleurs, parmi les épinglées ou parmi les ouvertes ; loin vers le haut, une épinglée quitte le dock.</summary>
        void Drag(Point p)
        {
            zoomGoal = 0; dragAt = p; tearing = pressed.Fav != null && p.Y < ActualHeight - Edge - Thick - 50; pressed.Opacity = tearing ? .45 : .9;
            if (tearing) { bubbleText.Text = "Retirer du dock"; PlaceBubble(p.X, p.Y - 40); Fade(1); }
            else
            {
                Hush(); int from = tiles.IndexOf(pressed); double room = size + Gap; var pins = tiles.Where(t => t.Kind == TileKind.App && t.Fav != null == (pressed.Fav != null) && !t.Leaving).ToList(); if (pins.Count == 0) return; int first = tiles.IndexOf(pins[0]), to = first;
                foreach (var t in pins) { int i = tiles.IndexOf(t); if (i != from && p.X > t.Top - t.Offset + t.Size / 2 - (i > from ? room / 2 : -room / 2)) to = i < from ? i + 1 : i; }
                if (to != from) { foreach (var t in tiles.GetRange(Math.Min(from, to), Math.Abs(from - to) + 1)) if (t != pressed) t.Offset += from < to ? room : -room; tiles.RemoveAt(from); tiles.Insert(to, pressed); }
            }
            Wake();
        }

        // ---- Fichiers glissés : posé un instant sur une application, elle passe devant ; un programme ou un raccourci s'épingle.
        Tile aim; double aimSince;
        void Over(object s, DragEventArgs e)
        {
            e.Handled = true; var p = e.GetPosition(canvas); slideGoal = 0; zoomGoal = 0; Wake(); var t = Under(p); double now = clock.Elapsed.TotalSeconds; if (t != aim) { aim = t; aimSince = now; }
            else if (t != null && now - aimSince > .6 && t.Windows.Count > 0) { aimSince = double.MaxValue; Running.Activate(t.Windows[0].Hwnd); }
            bool app = Programs(e.Data).Length > 0; e.Effects = !app ? DragDropEffects.None : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
            if (app) { bubbleText.Text = Chief ? "Ajouter au dock" : "Ajouter au dock principal"; PlaceBubble(p.X, ActualHeight - Edge - Thick - 12); Fade(1); }
        }
        static string[] Programs(IDataObject d) => (d.GetDataPresent(DataFormats.FileDrop) ? d.GetData(DataFormats.FileDrop) as string[] ?? new string[0] : new string[0]).Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)).ToArray();
        void Dropped(object s, DragEventArgs e)
        {
            e.Handled = true; int at = Under(e.GetPosition(canvas))?.Fav is Favorite f ? S.MainPins.IndexOf(f) : -1; var files = Programs(e.Data); e.Effects = DragDropEffects.None; aim = null;
            foreach (var x in files) MainDocks.Pin(Apps.FromFile(x), at < 0 ? -1 : at++); Leave();
        }

        // ------------------------------------------------------------------ Aperçus et étiquette

        Peek peek; Tile resting; double restSince, awaySince;
        void EndPeek() { if (peek == null) return; peek.Dismiss(false); peek = null; if (!IsMouseOver) Leave(); }
        void WatchPeek()
        {
            double now = clock.Elapsed.TotalSeconds; var t = IsMouseOver ? hover : null; bool can = S.Peek && t != null && t.Windows.Count > 0 && !dock.PanelOn && pressed == null && !hidden && !Snip.Open;
            if (t != resting) { resting = t; restSince = now; }
            if (peek != null)
            {
                Native.GetCursorPos(out var p); if (dock.PanelOn || Snip.Open || t != null && !can) { EndPeek(); return; }
                if (peek.Stale) { var of = peek.Tile; MainDocks.Scan(null); peek.Dismiss(false); peek = null; if (of.Windows.Count > 0 && !of.Leaving) Peep(of); else Leave(); return; }
                if (peek.Under(p) || t == peek.Tile) awaySince = now; else if (can) Peep(t); else if (now - awaySince > .35) EndPeek();
            }
            else if (can && now - restSince > .45) Peep(t); else if (t == null) peeking.Stop();
        }
        void Peep(Tile t)
        {
            peek?.Dismiss(false); peek = null; Hush(); awaySince = clock.Elapsed.TotalSeconds; Native.GetWindowRect(hwnd, out var r); var ws = t.Windows.Where(w => Native.IsWindowVisible(w.Hwnd)).ToList(); if (ws.Count == 0) return;
            try { peek = new Peek(t, ws, r.Left + (int)((t.Top + t.Size / 2) * px), r.Bottom - (int)((Edge + Pad + size * S.Zoom + 14) * px), Screen.Bounds, h => { EndPeek(); if (Running.Another(t)) Launch(t); else Running.Activate(h); }, true); }
            catch (Exception e) { restSince = double.MaxValue; Log.Write("Aperçu des fenêtres", e); }
        }

        void Bubble(Tile t) { bubbleText.Text = t.Label; if (bubbleText.Text == "") { Hush(); return; } bubble.Tag = t; Fade(1); }
        void Hush() { bubble.Tag = null; Fade(0); }
        void Fade(double to) => bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 90 : 130)));
        void PlaceBubble(double x, double bottom) { bubble.Measure(new Size(300, 100)); double left = Math.Max(4, Math.Min(ActualWidth - bubble.DesiredSize.Width - 4, x - bubble.DesiredSize.Width / 2)); Canvas.SetLeft(bubble, left); bubble.Aim = x - left; Canvas.SetTop(bubble, Math.Max(0, bottom + 6 - bubble.DesiredSize.Height)); }

        // ------------------------------------------------------------------ Animation

        void Wake() { if (rendering || !placed) return; rendering = true; lastFrame = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Frame; }
        void Frame(object s, EventArgs e)
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(.05, now - lastFrame); if (dt < Anim.Pace) return; lastFrame = now; bool busy = false;
            double Ease(double v, double goal, double speed) { if (!Theme.Motion || Math.Abs(goal - v) < .002) return goal; busy = true; return v + (goal - v) * (1 - Math.Exp(-speed * dt)); }
            zoom = Ease(zoom, S.Zoom > 1.01 && Theme.Motion ? zoomGoal : 0, 22); slide = Ease(slide, slideGoal, 14);
            foreach (var t in tiles.ToList())
            {
                t.Appear = Ease(t.Appear, t.Leaving ? 0 : 1, 14); t.Offset = Math.Abs(t.Offset) < .3 ? 0 : Ease(t.Offset, 0, 18); t.Push = Ease(t.Push, t == pressed && !dragging ? 1 : 0, 26);
                if (t.Leaving && t.Appear <= 0) { tiles.Remove(t); canvas.Children.Remove(t); if (t.Dot != null) canvas.Children.Remove(t.Dot); }
            }
            if (notice != null) { busy = true; if (now > noticeEnd) { if (hover != notice) Hush(); else Bubble(notice); notice = null; } else bubbleText.Text = notice.Label; }
            Arrange(now, ref busy);
            if (bubble.Tag is Tile b) PlaceBubble(b.Top + b.Size * b.Long / 2, ActualHeight - Edge - Pad - b.Size - 10);
            Cut(busy);
            if (!busy) { rendering = false; CompositionTarget.Rendering -= Frame; }
        }
        string cut;
        /// <summary>Version d'essai : la fenêtre se limite au dock, à ses cases agrandies et à l'étiquette.</summary>
        void Cut(bool busy)
        {
            if (!Thin.On || ActualHeight < 10) return; if (pressed != null || aim != null) { Thin.Cut(hwnd, ref cut, Thin.Px(0, 0, ActualWidth, ActualHeight, px)); return; }
            double gx = middle.X - 2, gw = middle.W + 4, more = busy ? size : 0, grown = busy || zoom > 0 ? size * Math.Max(S.Zoom - 1, .45) : 0, high = Math.Max(2, Thick + Edge + 2 - (busy ? 0 : slide * (Thick + Edge + 4))) + grown;
            Int32Rect strip = Thin.Px(Math.Max(0, gx - more), ActualHeight - high, gw + 2 * more, high, px), end = Thin.Px(corner.X - 2 - more, ActualHeight - high, ActualWidth - corner.X + 2 + more, high, px);
            if (bubble.Tag == null && notice == null && !busy) Thin.Cut(hwnd, ref cut, strip, end); else Thin.Cut(hwnd, ref cut, strip, end, Thin.Px(Canvas.GetLeft(bubble) - 60, Canvas.GetTop(bubble) - 2, bubble.DesiredSize.Width + 120, bubble.DesiredSize.Height + 4, px));
        }
        double Slot(Tile t, double s) => (s * t.Long + Gap) * t.Appear;
        void Arrange(double now, ref bool busy)
        {
            if (tiles.Count == 0 || ActualWidth < 10) return; var apps = tiles.Where(t => !Aside(t)).ToList(); var aside = tiles.Where(Aside).ToList(); double Long(List<Tile> l) => l.Sum(t => Slot(t, size)) - Gap;
            // Au milieu de l'écran, ou un peu plus à gauche si le coin prend la place.
            double end = ActualWidth - Edge - Pad - Long(aside), wide = Long(apps), start = Math.Max(Edge + Pad, Math.Min((ActualWidth - wide) / 2, end - 2 * Pad - 12 - wide));
            Lay(aside, end, false, corner, now, ref busy); Lay(apps, start, true, middle, now, ref busy);
        }
        /// <summary>Pose des cases sur leur verre. Au repos, elles partent de « start » ; survolées, les voisines de la souris grandissent sans que celle-ci change de case.</summary>
        void Lay(List<Tile> row, double start, bool grow, Plate plate, double now, ref bool busy)
        {
            int n = row.Count; if (n == 0) return; var rest = new double[n]; double total = 0; for (int i = 0; i < n; i++) { rest[i] = total; total += Slot(row[i], size); }
            double reach = 2.7 * (size + Gap), mx = Math.Max(start, Math.Min(start + total - Gap, mouseX)), sum = 0, anchor = start; bool found = false; var big = new double[n]; var left = new double[n];
            for (int i = 0; i < n; i++)
            {
                var t = row[i]; double r0 = start + rest[i], slot = Slot(t, size), d = Math.Abs(mouseX - (r0 + size * t.Long / 2)), f = !grow || d >= reach ? 0 : (Math.Cos(Math.PI * d / reach) + 1) / 2;
                big[i] = size * (1 + (S.Zoom - 1) * zoom * f); double wide = Slot(t, big[i]);
                if (!found && (mx < r0 + slot || i == n - 1)) { found = true; double k = slot > 0 ? Math.Max(0, Math.Min(1, (mx - r0) / slot)) : 0; anchor = mx - (sum + k * wide); }
                left[i] = sum; sum += wide;
            }
            double bottom = ActualHeight - Edge - Pad + slide * (Thick + Edge + 4);
            for (int i = 0; i < n; i++)
            {
                var t = row[i]; double a = t.Appear, x = anchor + left[i] + t.Offset, full = big[i] * a, sz = full * (1 - .12 * t.Push), jump = 0; t.Top = x; t.Size = big[i];
                if (t.BounceStart >= 0)
                {
                    double el = now - t.BounceStart; bool done = el > (t.Windows.Count > 0 ? .55 : 6) || !Theme.Motion; if (done) t.BounceStart = -1; else { jump = Math.Abs(Math.Sin(el / .6 * Math.PI)) * size * .42 * (el > 3 ? .5 : 1) * (1 - slide); busy = true; }
                }
                double y = bottom - big[i] / 2 - sz / 2 - jump; if (t == pressed && dragging) { x = dragAt.X - sz / 2; y = Math.Max(bubble.DesiredSize.Height + 6, Math.Min(y, dragAt.Y - sz / 2)); }
                t.Scale.ScaleX = t.Scale.ScaleY = Math.Max(.001, sz / Tile.Design); Canvas.SetLeft(t, x + (full - sz) * t.Long / 2); Canvas.SetTop(t, y); if (t.Leaving) t.Opacity = Math.Min(t.Opacity, a);
                if (t.Dot != null) { Canvas.SetLeft(t.Dot, anchor + left[i] + t.Offset + big[i] / 2 - t.Dot.Width / 2); Canvas.SetTop(t.Dot, bottom + Pad / 2 - t.Dot.Height / 2); }
            }
            if (plate.Glass.CornerRadius.TopLeft != Radius) { plate.Glass.CornerRadius = new CornerRadius(Radius); plate.Rim.CornerRadius = new CornerRadius(Radius + 1); }
            double gx = plate.X = anchor - Pad, gy = bottom + Pad - Thick, gw = plate.W = sum - Gap + 2 * Pad; Put(plate.Glass, gx, gy, gw, Thick); Put(plate.Rim, gx - 1, gy - 1, gw + 2, Thick + 2); plate.Blur.SetShape(gx * px, gy * px, gw * px, Thick * px, Radius * px);
            // Jusqu'au bord de l'écran : on vise une case en poussant la souris à fond vers le bas.
            double e = slide > .5 ? 2 : Edge; Put(plate.Low, gx, ActualHeight - e, gw + (grow ? 0 : Edge), e); plate.Low.Visibility = WindowsBar.Lent ? Visibility.Hidden : Visibility.Visible;
        }
        static void Put(FrameworkElement e, double x, double y, double w, double h) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); e.Width = Math.Max(0, w); e.Height = Math.Max(0, h); }

        [DllImport("user32")] static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32")] static extern bool DeregisterShellHookWindow(IntPtr h);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [DllImport("user32")] static extern void keybd_event(byte k, byte scan, uint flags, IntPtr extra);
    }

    /// <summary>Les quatre carrés du menu Démarrer.</summary>
    class StartFace : Border
    {
        public StartFace()
        {
            var g = new UniformGrid { Rows = 2, Columns = 2, Width = 28, Height = 28 }; for (int i = 0; i < 4; i++) { var r = new Border { CornerRadius = new CornerRadius(2.5), Margin = new Thickness(1.2) }; r.SetResourceReference(BackgroundProperty, "Accent"); g.Children.Add(r); }
            Child = g;
        }
    }

    /// <summary>L'heure sur une ligne, la date dessous ; la météo à côté si une ville est choisie.</summary>
    class TimeFace : StackPanel
    {
        /// <summary>Dans un dock fin, tout tient sur une ligne, écrit plus gros : sinon la date serait illisible.</summary>
        static bool Slim => Settings.Current.MainSize < 36;
        public static double Wide => Slim ? Weather.Now == null ? 4.2 : 5.8 : Weather.Now == null ? 1.85 : 2.75;
        readonly StackPanel sky = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Visibility = Visibility.Collapsed }; string seen;
        readonly TextBlock hour = Ui.Text("", 26, true), date = Ui.Text("", 17);
        public TimeFace() { Orientation = Orientation.Horizontal; HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center; hour.HorizontalAlignment = date.HorizontalAlignment = HorizontalAlignment.Center; hour.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"); Children.Add(sky); Children.Add(both); both.Children.Add(hour); both.Children.Add(date); Update(); }
        readonly StackPanel both = new StackPanel(); bool? thin;
        public void Update()
        {
            if (thin != Slim) { thin = Slim; both.Orientation = sky.Orientation = Slim ? Orientation.Horizontal : Orientation.Vertical; hour.FontSize = Slim ? 33 : 25; date.FontSize = Slim ? 28 : 17; date.Margin = new Thickness(Slim ? 14 : 0, 0, 0, 0); seen = ""; }
            var n = DateTime.Now; Anim.Say(hour, n.ToString("HH:mm")); date.Text = n.ToString("ddd d MMM", Day.French);
            _ = Weather.Refresh(); var w = Weather.Now; var k = w == null ? null : Slim + "|" + w.Code + "|" + w.IsDay + "|" + Math.Round(w.Temp); if (k == seen) return; seen = k;
            sky.Children.Clear(); sky.Visibility = w == null ? Visibility.Collapsed : Visibility.Visible; if (w == null) return;
            sky.Children.Add(Weather.Icon(w.Code, w.IsDay == 0, Slim ? 32 : 24)); sky.Children.Add(Ui.Text(Weather.Degrees(w.Temp), Slim ? 28 : 17, true).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = Slim ? new Thickness(8, 0, 0, 0) : new Thickness(0, 2, 0, 0); }));
        }
    }

    /// <summary>Le réseau et le son, d'un coup d'oeil.</summary>
    class StateFace : Border
    {
        readonly TextBlock net = Ui.Glyph("", 25), vol = Ui.Glyph("", 25); static int reads;
        public StateFace()
        {
            net.Margin = new Thickness(0, 0, 11, 0); Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { net, vol } }; Update();
        }
        public async void Update()
        {
            float v = Audio.Volume; vol.Text = v < 0 || Audio.Muted ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995";
            if (reads++ % 5 == 0) await System.Threading.Tasks.Task.Run(() => { try { Net.Refresh(); } catch (Exception e) { Log.Write("Réseau", e); } }); net.Text = Net.Glyph;
        }
    }
}
