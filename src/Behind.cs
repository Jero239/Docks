using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Docks
{
    /// <summary>
    /// Ce qui bouge derrière les verres. Windows leur montre en direct le contenu des fenêtres, mais pas une fenêtre qui se déplace, s'ouvre ou passe devant :
    /// il faut alors lui redemander l'image. Un fil à part s'en charge, et ne le fait que pour les verres concernés. Aucun verre à l'écran : il dort.
    /// </summary>
    static class Behind
    {
        static readonly List<Liquid> all = new List<Liquid>(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static Thread thread; static Native.WinEventProc seen; static volatile bool moving; static long soon;

        public static void Add(Liquid l)
        {
            lock (all) if (!all.Contains(l)) all.Add(l); if (thread == null) { thread = new Thread(Run) { IsBackground = true, Name = "Derrière les verres" }; thread.Start(); } wake.Set();
        }
        public static void Remove(Liquid l) { lock (all) all.Remove(l); }

        static void Run()
        {
            seen = (k, ev, h, obj, c, th, t) => { if (ev == 0x000A) moving = true; else if (ev == 0x000B) moving = false; else if (ev >= 0x8000 && (obj != 0 || c != 0)) return; soon = clock.ElapsedMilliseconds + 300; };
            Native.SetWinEventHook(0x0003 /*devant*/, 0x0003, IntPtr.Zero, seen, 0, 0, 0); Native.SetWinEventHook(0x000A /*début et fin d'un déplacement*/, 0x000B, IntPtr.Zero, seen, 0, 0, 0);
            Native.SetWinEventHook(0x0016 /*réduite, rendue*/, 0x0017, IntPtr.Zero, seen, 0, 0, 0); Native.SetWinEventHook(0x8002 /*montrée, cachée*/, 0x8003, IntPtr.Zero, seen, 0, 0, 0);
            var handles = new[] { wake.SafeWaitHandle.DangerousGetHandle() }; long last = -1000, change = -1000;
            while (true)
            {
                Liquid[] now; lock (all) now = all.ToArray(); long t = clock.ElapsedMilliseconds; bool quick = moving || t - change < 400;
                if (now.Length > 0 && quick) DwmFlush(); // au rythme de l'écran
                else MsgWaitForMultipleObjects(1, handles, false, now.Length == 0 ? uint.MaxValue : t < soon ? 60u : 250u, 0x4FF);
                while (PeekMessage(out var m, IntPtr.Zero, 0, 0, 1)) DispatchMessage(ref m);
                t = clock.ElapsedMilliseconds; if (now.Length == 0 || t - last < 15) continue; last = t;
                try { var w = Windows(); foreach (var l in now) if (l.Refresh(w)) change = t; } catch (Exception e) { Log.Write("Derrière les verres", e); Thread.Sleep(1000); }
            }
        }
        static readonly Stopwatch clock = Stopwatch.StartNew();

        /// <summary>Les fenêtres à l'écran, de la première à la dernière.</summary>
        public static List<(IntPtr h, RECT r)> Windows()
        {
            var l = new List<(IntPtr, RECT)>();
            EnumWindows((h, _) => { if (IsWindowVisible(h) && !IsIconic(h) && GetWindowRect(h, out var r) && r.Right > r.Left && r.Bottom > r.Top && (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int off, 4) != 0 || off == 0)) l.Add((h, r)); return true; }, IntPtr.Zero); return l;
        }

        delegate bool Each(IntPtr h, IntPtr l); [DllImport("user32")] static extern bool EnumWindows(Each f, IntPtr l); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32")] static extern bool IsIconic(IntPtr h); [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int v, int size); [DllImport("dwmapi")] static extern int DwmFlush();
        [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }
        [DllImport("user32")] static extern uint MsgWaitForMultipleObjects(uint n, IntPtr[] h, bool all, uint ms, uint mask); [DllImport("user32")] static extern bool PeekMessage(out Msg m, IntPtr h, uint a, uint b, uint remove); [DllImport("user32")] static extern IntPtr DispatchMessage(ref Msg m);
    }
}
