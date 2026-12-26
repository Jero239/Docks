using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WColor = Windows.UI.Color;

namespace Docks
{
    /// <summary>
    /// Le « verre » : une fenêtre transparente aux clics, placée juste sous la fenêtre WPF, dans laquelle
    /// Windows peint le flou de ce qui se trouve derrière, découpé en rectangle arrondi (lissé, rayon libre).
    /// </summary>
    sealed class Backdrop : IDisposable
    {
        /// <summary>Column : une fenêtre fixe, seule la forme bouge. Tight : la fenêtre épouse la forme. None : pas de flou.</summary>
        public enum Mode { Column, Tight, None }
        public static Mode Current { get; private set; } = Mode.None;

        static Compositor compositor;
        static object queue;
        readonly Mode mode;
        RECT area;

        public readonly IntPtr Hwnd;
        readonly DesktopWindowTarget target;
        readonly SpriteVisual visual;
        readonly CompositionRoundedRectangleGeometry shape;

        /// <summary>
        /// Le flou dépend de la carte graphique et de la version de Windows ; en cas d'échec, Windows peint du noir.
        /// On l'essaie donc au démarrage sur un petit carré blanc, et on ne garde que ce qui marche vraiment.
        /// </summary>
        public static async Task Probe()
        {
            // L'essai prend du temps et montre un carré : une fois réussi, il n'est refait que si Windows ou la carte graphique change.
            var pc = Machine(); using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Docks"))
                if ((k?.GetValue("Glass") as string)?.Split('|') is string[] was && was.Length == 2 && was[1] == pc && Enum.TryParse(was[0], out Mode known) && known != Mode.None) { Current = known; return; }
            foreach (var m in new[] { Mode.Column, Mode.Tight })
            {
                var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; const int n = 48;
                var r = new RECT { Left = wa.Right - n, Top = wa.Top + wa.Height / 2, Right = wa.Right, Bottom = wa.Top + wa.Height / 2 + n };
                var white = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST, "Static", "",
                    0x80000006 /*WS_POPUP | SS_WHITERECT*/, r.Left, r.Top, n, n, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Native.ShowWindow(white, Native.SW_SHOWNOACTIVATE);
                var glass = new Backdrop(m);
                glass.Place(r); glass.SetShape(0, 0, n, n, 0);
                glass.Show(true, true);
                await Task.Delay(150);
                var dc = Native.GetDC(IntPtr.Zero);
                uint c = Native.GetPixel(dc, r.Left + n / 2, r.Top + n / 2);
                Native.ReleaseDC(IntPtr.Zero, dc);
                bool ok = glass.visual != null && c != 0xFFFFFFFF && (c & 255) + (c >> 8 & 255) + (c >> 16 & 255) > 60;
                glass.Dispose(); Native.DestroyWindow(white);
                if (ok) { Current = m; using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Docks")) k.SetValue("Glass", m + "|" + pc); return; }
            }
            Current = Mode.None;
            Log.Write("Flou non disponible sur ce PC : fond translucide simple");
        }

        static string Machine()
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            using (var g = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000"))
                return $"{k?.GetValue("CurrentBuild")}.{k?.GetValue("UBR")} {g?.GetValue("DriverDesc")} {g?.GetValue("DriverVersion")}".Replace('|', ' ');
        }

        // Tous les verres suivent le réglage « Flou » ; « level » est leur propre fondu, par-dessus.
        static readonly System.Collections.Generic.List<Backdrop> live = new System.Collections.Generic.List<Backdrop>(); double level = 1;
        static double Strength => Settings.Current == null ? 1 : Theme.Blur;
        public static void Follow() { foreach (var b in live) b.SetOpacity(b.level); }

        /// <param name="under">Fenêtre ordinaire sous laquelle le verre reste ; sinon il est au premier plan, comme le dock.</param>
        public Backdrop(IntPtr under = default) : this(Current)
        {
            this.under = under; live.Add(this); SetOpacity(1);
            if (under != IntPtr.Zero) Native.SetWindowPos(Hwnd, new IntPtr(-2) /*HWND_NOTOPMOST*/, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 2 /*NOMOVE*/);
        }
        readonly IntPtr under;
        /// <summary>Reste toujours au-dessus de cet autre verre, qui suit donc le même premier plan.</summary>
        public void Over(Backdrop other) => Native.SetWindowLongPtr(Hwnd, -8 /*GWLP_HWNDPARENT*/, other.Hwnd);

        Backdrop(Mode m)
        {
            mode = m;
            Hwnd = Native.CreateWindowEx(
                (m == Mode.Column ? Native.WS_EX_LAYERED : 0) | Native.WS_EX_NOREDIRECTIONBITMAP | Native.WS_EX_TRANSPARENT |
                Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST,
                "Static", "", 0x80000000 /*WS_POPUP*/, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (m == Mode.Column) Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
            if (m == Mode.None) return; // la fenêtre reste cachée, elle sert seulement de propriétaire
            try
            {
                if (compositor == null)
                {
                    var o = new DispatcherQueueOptions { size = Marshal.SizeOf<DispatcherQueueOptions>(), threadType = 2, apartmentType = 0 };
                    Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(o, out queue));
                    compositor = new Compositor();
                }
                int on = 1;
                Native.DwmSetWindowAttribute(Hwnd, 17 /*USE_HOSTBACKDROPBRUSH*/, ref on, 4);

                ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(Hwnd, false, out var raw);
                target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw);
                Marshal.Release(raw);

                shape = compositor.CreateRoundedRectangleGeometry();
                visual = compositor.CreateSpriteVisual();
                visual.Brush = compositor.CreateHostBackdropBrush();
                visual.Clip = compositor.CreateGeometricClip(shape);
                target.Root = visual;
            }
            catch (Exception e) { Log.Write("Flou indisponible", e); }
        }

        (double, double, double, double, double)? laid; // Windows refait le flou à chaque changement, même pour rien
        /// <summary>Position du verre, en pixels physiques relatifs à la fenêtre.</summary>
        public void SetShape(double x, double y, double w, double h, double radius)
        {
            if (visual == null || laid == (x, y, w, h, radius)) return; laid = (x, y, w, h, radius);
            if (mode == Mode.Tight)
                Native.SetWindowPos(Hwnd, under, area.Left + (int)Math.Round(x), area.Top + (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h), Native.SWP_NOACTIVATE | (under == IntPtr.Zero ? 4u /*NOZORDER*/ : 0));
            else visual.Offset = new Vector3((float)x, (float)y, 0);
            var size = new Vector2((float)Math.Max(0, w), (float)Math.Max(0, h));
            visual.Size = size; shape.Size = size;
            shape.CornerRadius = new Vector2((float)radius);
        }

        public void SetOpacity(double o) { level = o; if (visual != null) visual.Opacity = (float)(o * Strength); }

        public void FadeIn(int ms)
        {
            if (visual == null) return;
            var a = compositor.CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(0, 0); a.InsertKeyFrame(1, (float)Strength); a.Duration = TimeSpan.FromMilliseconds(ms);
            visual.StartAnimation("Opacity", a);
        }

        public void Place(RECT r)
        {
            area = r; laid = null;
            if (mode != Mode.Tight) Native.SetWindowPos(Hwnd, under == IntPtr.Zero ? Native.HWND_TOPMOST : under, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE);
        }

        public void Show(bool on, bool force = false)
        {
            bool visible = on && visual != null && (force || Theme.Transparency);
            Native.ShowWindow(Hwnd, visible ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);
        }

        public void Dispose()
        {
            live.Remove(this); target?.Dispose();
            Native.DestroyWindow(Hwnd);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DispatcherQueueOptions { public int size, threadType, apartmentType; }

        [DllImport("CoreMessaging.dll")]
        static extern int CreateDispatcherQueueController(DispatcherQueueOptions o, [MarshalAs(UnmanagedType.IUnknown)] out object c);

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorDesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
            void EnsureOnThread(uint id);
        }
    }
}
