using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>
    /// Garde une fenêtre là où le dock l'a posée. Quand deux écrans n'ont pas la même échelle, ou qu'un écran s'éteint et revient, Windows déplace la fenêtre lui-même
    /// et change sa taille d'après l'échelle (1920 devient 1536 en passant de 125 % à 100 %), sans que rien d'autre ne l'annonce.
    /// </summary>
    class Steady
    {
        readonly Window window; readonly IntPtr hwnd; readonly Action place, rescaled; RECT want; double px; bool set; int tries, first;
        readonly DispatcherTimer look = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };

        /// <param name="place">Repose la fenêtre.</param>
        /// <param name="rescaled">L'écran a changé d'échelle : tout est à reposer.</param>
        public Steady(Window w, IntPtr hwnd, Action place, Action rescaled)
        {
            window = w; this.hwnd = hwnd; this.place = place; this.rescaled = rescaled; look.Tick += (s, e) => { look.Stop(); Look(); }; w.Closed += (s, e) => look.Stop();
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr a, IntPtr b, ref bool done) => { if (m == 0x47 /*WM_WINDOWPOSCHANGED*/ || m == 0x2E0 /*WM_DPICHANGED*/ || m == 0x7E /*WM_DISPLAYCHANGE*/) look.Start(); return IntPtr.Zero; });
        }
        /// <summary>Elle vient d'être posée là, à cette échelle.</summary>
        public void Set(RECT r, double scale) { want = r; px = scale; set = true; look.Start(); }

        void Look()
        {
            if (!set || !Native.GetWindowRect(hwnd, out var r)) return; double now = Native.GetDpiForWindow(hwnd) / 96.0; bool scale = Math.Abs(now - px) > .001;
            bool moved = r.Left != want.Left || r.Top != want.Top || r.Right != want.Right || r.Bottom != want.Bottom, stale = Math.Abs(window.ActualWidth * now - r.Width) > 2 || Math.Abs(window.ActualHeight * now - r.Height) > 2; if (!scale && !moved && !stale) return;
            int t = Environment.TickCount; if (t - first > 10000) { first = t; tries = 0; } if (++tries > 5) return; // Windows insiste : on ne se bat pas avec lui
            Log.Write($"{window.Title} remis en place : {r.Left} {r.Top} {r.Width}×{r.Height} à {now * 100:0} %, au lieu de {want.Left} {want.Top} {want.Width}×{want.Height} à {px * 100:0} %, dessiné sur {window.ActualWidth:0}×{window.ActualHeight:0}");
            if (scale) { px = now; rescaled(); } else if (moved) place();
            else { Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, r.Width, r.Height - 1, 2 /*sans bouger*/ | 4 | Native.SWP_NOACTIVATE); Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, r.Width, r.Height, 2 | 4 | Native.SWP_NOACTIVATE); } // même taille à l'écran, mais dessinée pour l'ancienne échelle
        }
    }
}
