using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Docks
{
    /// <summary>Les fenêtres d'une application en petit et en direct, à côté de sa case. Un clic y va, la croix la ferme.</summary>
    class Peek : Card
    {
        const double Wide = 210, Tall = 132; const int Most = 8;
        readonly List<(IntPtr source, Border place, IntPtr thumb)> shown = new List<(IntPtr, Border, IntPtr)>();
        public readonly Tile Tile;
        protected override bool Slides => false;

        /// <param name="middle">Hauteur de la case, en pixels de l'écran.</param>
        public Peek(Tile tile, List<AppWindow> windows, int right, int middle, System.Drawing.Rectangle area, Action<IntPtr> open, bool above = false) : base("peek", "Fenêtres ouvertes", new Thickness(6))
        {
            Tile = tile; var h = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
            var list = windows.Take(Most).ToList(); int columns = list.Count > 3 ? 2 : 1; var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns };
            foreach (var w in list)
            {
                // Réduite depuis toujours, une fenêtre n'a pas d'image : on montre son icône.
                IntPtr thumb = IntPtr.Zero; if (DwmRegisterThumbnail(h, w.Hwnd, out thumb) != 0) thumb = IntPtr.Zero;
                var size = new SIZE(); if (thumb != IntPtr.Zero && (DwmQueryThumbnailSourceSize(thumb, out size) != 0 || size.cx < 40 || size.cy < 60)) { DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; }
                double k = thumb == IntPtr.Zero ? 0 : Math.Min(1, Math.Min(Wide / size.cx, Tall / size.cy));
                var place = new Border { Width = thumb == IntPtr.Zero ? Wide : Math.Max(1, size.cx * k), Height = thumb == IntPtr.Zero ? 72 : Math.Max(1, size.cy * k), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (thumb == IntPtr.Zero) { var i = new Image { Width = 40, Height = 40 }; place.Child = i; Face(i, w); }
                else if (Moves.Picture(w.Hwnd) is ImageSource still) place.Child = new Image { Source = still, Stretch = Stretch.Fill };
                shown.Add((w.Hwnd, place, thumb));

                var close = Ui.Cross("Fermer la fenêtre", () => Assistant.Close(w.Hwnd)); DockPanel.SetDock(close, Dock.Right);
                var top = new DockPanel { Width = Wide, Margin = new Thickness(0, 0, 0, 4) }; top.Children.Add(close); top.Children.Add(Ui.Text(w.Title, 12));
                var b = new Button { Content = Ui.Stack(top, place), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 8, 8), Focusable = false, VerticalAlignment = VerticalAlignment.Top };
                AutomationProperties.SetName(b, w.Title); AutomationProperties.SetAutomationId(b, "peek-window"); b.Click += (s, e) => open(w.Hwnd); grid.Children.Add(b);
            }
            Body = grid;
            if (above) Appear(right, middle - 160, () => MoveTo(Math.Max(area.Left + 8 + Across, Math.Min(area.Right - 8, right + Across / 2)), Math.Max(area.Top + 8, middle - High))); // au-dessus d'une case du bas : « right » est son milieu, « middle » où s'arrêter
            else Appear(right, middle, () => MoveTo(right, Math.Max(area.Top + 8, Math.Min(area.Bottom - High - 8, middle - High / 2))));
            foreach (var (_, place, thumb) in shown.Where(x => x.thumb != IntPtr.Zero))
            {
                var r = place.TransformToAncestor(this).TransformBounds(new Rect(place.RenderSize)); r.Scale(k, k);
                var p = new Props { flags = 1 | 4 | 8, dest = new RECT { Left = (int)Math.Round(r.Left), Top = (int)Math.Round(r.Top), Right = (int)Math.Round(r.Right), Bottom = (int)Math.Round(r.Bottom) }, opacity = 255, visible = true };
                DwmUpdateThumbnailProperties(thumb, ref p);
            }
        }
        async void Face(Image i, AppWindow w) => i.Source = await Tint.Of(Task.Run(() => (w.Aumid != null ? Icons.Get(Apps.AppsFolder + w.Aumid) : null) ?? Icons.Get(w.Exe)), 64);

        /// <summary>Une des fenêtres montrées a été fermée.</summary>
        public bool Stale => shown.Any(x => !Native.IsWindowVisible(x.source));
        public bool Under(POINT p) { Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out var r); return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom; }
        protected override void Gone() { foreach (var x in shown) if (x.thumb != IntPtr.Zero) DwmUnregisterThumbnail(x.thumb); shown.Clear(); }

        [StructLayout(LayoutKind.Sequential)] internal struct Props { public int flags; public RECT dest, source; public byte opacity; [MarshalAs(UnmanagedType.Bool)] public bool visible, client; }
        [DllImport("dwmapi")] internal static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr thumb);
        [DllImport("dwmapi")] internal static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi")] internal static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
        [DllImport("dwmapi")] internal static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref Props p);
    }

    /// <summary>
    /// Retire de la barre de Windows les fenêtres déjà montrées par le dock, et les y remet quand elles le quittent ou qu'il se ferme.
    /// Windows retire du même coup ces fenêtres d'Alt + Tab : on les remet donc juste avant qu'il s'ouvre, le temps qu'il reste ouvert.
    /// Une application épinglée à la barre y garde son icône : Windows ne laisse pas un programme la désépingler.
    /// </summary>
    static class Taskbar
    {
        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList { void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h); }
        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarList { }

        static ITaskbarList bar; static readonly HashSet<IntPtr> gone = new HashSet<IntPtr>(); static bool failed;
        static volatile bool some, switching, unknown; static volatile int last; static readonly System.Threading.ManualResetEventSlim back = new System.Threading.ManualResetEventSlim();

        /// <summary>Appelé à chaque relevé des fenêtres : Windows remet parfois un bouton de lui-même, on le retire donc à nouveau.</summary>
        public static void Without(IEnumerable<IntPtr> windows)
        {
            var want = new HashSet<IntPtr>(windows); if (failed || want.Count == 0 && gone.Count == 0) return;
            if (switching) { if (Choosing()) last = Environment.TickCount; if (Environment.TickCount - last < 600) return; switching = false; } // Windows note la fenêtre choisie un peu après : ses boutons restent jusque-là
            try
            {
                if (bar == null)
                {
                    bar = (ITaskbarList)new TaskbarList(); bar.HrInit();
                    // Windows ne retient pas qu'une fenêtre retirée est passée devant : Alt + Tab partirait alors de la mauvaise.
                    Native.SetWinEventHook(3 /*premier plan*/, 3, IntPtr.Zero, front, 0, 0, 0);
                }
                foreach (var h in gone.Where(h => !want.Contains(h)).ToList()) { gone.Remove(h); if (Native.IsWindowVisible(h)) bar.AddTab(h); }
                foreach (var h in want) { bar.DeleteTab(h); gone.Add(h); }
                some = gone.Count > 0;
            }
            catch (Exception e) { failed = true; some = false; Log.Write("Barre des tâches", e); }
        }
        public static void Restore() { switching = false; Without(new IntPtr[0]); }

        static readonly Native.WinEventProc front = (hk, ev, h, obj, child, thread, time) => { last = Environment.TickCount; unknown = !switching && gone.Contains(h); }; // gardé ici pour ne pas être libéré
        /// <summary>Alt + Tab ou Win + Tab vient d'être pressé, et Windows ne le sait pas encore. Appelé sur le fil du clavier, qui attend un court instant.</summary>
        /// <returns>Vrai si Windows va choisir la fenêtre de devant au lieu de la précédente : il faut un Tab de plus.</returns>
        public static bool BeforeSwitch()
        {
            last = Environment.TickCount; if (!some || switching) return false; switching = true; back.Reset();
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send, new Action(() =>
            {
                try { foreach (var h in gone) if (Native.IsWindowVisible(h)) bar.AddTab(h); } catch (Exception e) { Log.Write("Alt + Tab", e); }
                back.Set();
            }));
            return back.Wait(120) && unknown;
        }
        static bool Choosing() => new[] { 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0) || Switcher;
        /// <summary>Le choix des fenêtres est à l'écran.</summary>
        public static bool Switcher => new[] { "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "TaskSwitcherWnd", "ForegroundStaging" }.Contains(Native.Class(Native.GetForegroundWindow()));

        /// <summary>Devant une application lancée en administrateur, Windows ne nous dit rien du clavier : mieux vaut alors ne rien retirer de la barre.</summary>
        public static bool Blind()
        {
            return High(Native.GetForegroundWindow());
        }
        /// <summary>Cette fenêtre est à une application lancée en administrateur, et nous non.</summary>
        public static bool High(IntPtr w)
        {
            if (w == IntPtr.Zero) return false; Native.GetWindowThreadProcessId(w, out var pid);
            var p = Native.OpenProcess(0x400 /*QUERY_INFORMATION, refusé pour un programme plus élevé que nous*/, false, pid); if (p == IntPtr.Zero) return Marshal.GetLastWin32Error() == 5; Native.CloseHandle(p); return false;
        }
        [DllImport("user32")] static extern short GetAsyncKeyState(int k);
    }
}
