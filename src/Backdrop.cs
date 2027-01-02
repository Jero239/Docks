using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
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
        DesktopWindowTarget target; ContainerVisual visual; CompositionRoundedRectangleGeometry shape; Liquid liquid; bool wet, shown;
        /// <summary>Le vrai Liquid Glass, qui courbe ce qui est derrière. Si Windows le refuse, le flou ordinaire le remplace.</summary>
        public static bool Live => Theme.Liquid && Theme.Transparency && !refused && Queue() && Liquid.Compositor != null; static bool refused;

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
        double Strength => wet || Settings.Current == null ? 1 : Theme.Liquid ? Math.Min(1, 2 * Theme.Blur) : Theme.Blur;
        public static void Follow() { foreach (var b in live.ToArray()) { if (b.wet != Live) { b.Build(); b.Show(b.asked, b.forced); /*sans flou ordinaire, il était resté caché*/ } if (b.wet) b.liquid.Blur(Theme.Blur); b.SetOpacity(b.level); } }

        /// <param name="tone">Sa teinte, une de celles de <see cref="Theme.Tone"/>.</param>
        /// <param name="under">Fenêtre ordinaire sous laquelle le verre reste ; sinon il est au premier plan, comme le dock.</param>
        public Backdrop(IntPtr under = default, string tone = "PanelTint") : this(Current)
        {
            this.under = under; this.tone = tone; live.Add(this); if (Live) Build(); SetOpacity(1);
            if (under != IntPtr.Zero) Native.SetWindowPos(Hwnd, new IntPtr(-2) /*HWND_NOTOPMOST*/, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 2 /*NOMOVE*/);
        }
        readonly IntPtr under; readonly string tone;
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
            Build();
        }

        /// <summary>De quoi dessiner dans une fenêtre à nous, par-dessus son propre contenu.</summary>
        internal static (Compositor, DesktopWindowTarget) Under(IntPtr h)
        {
            if (!Queue()) return default; if (compositor == null) compositor = new Compositor(); ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(h, false, out var at); var t = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(at); Marshal.Release(at); return (compositor, t);
        }

        static bool Queue()
        {
            if (queue != null) return true; var o = new DispatcherQueueOptions { size = Marshal.SizeOf<DispatcherQueueOptions>(), threadType = 2, apartmentType = 0 }; int r = CreateDispatcherQueueController(o, out queue); if (r < 0) Log.Write($"Flou indisponible : {r:X8}"); return r >= 0;
        }

        /// <summary>Peint le verre dans sa fenêtre : à la création, et quand on change de style.</summary>
        void Build()
        {
            liquid?.Dispose(); target?.Dispose(); /*dans cet ordre : la fenêtre emporte ses images*/ target = null; liquid = null; visual = null; var was = laid; laid = null; wet = Settings.Current != null && live.Contains(this) && Live;
            if (wet)
                try
                {
                    var c = Liquid.Compositor; Native.SetWindowLong(Hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(Hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_LAYERED); Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
                    ((ICompositorDesktopInterop)(object)c).CreateDesktopWindowTarget(Hwnd, false, out var at); target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(at); Marshal.Release(at);
                    shape = c.CreateRoundedRectangleGeometry(); liquid = new Liquid(Hwnd, tone, shape, Toned); if (liquid.Adapts) { liquid.Begin(Night ?? Theme.Dark); if (shown) Toned(Night ?? Theme.Dark); } else Toned(null); liquid.Blur(Theme.Blur); visual = c.CreateContainerVisual(); visual.Children.InsertAtTop(liquid.Root); target.Root = visual; if (area.Width > 0) Bring(); if (was is var (x, y, w, h, r)) SetShape(x, y, w, h, r); if (shown) liquid.Run(true); return;
                }
                catch (Exception e) { Log.Write("Liquid Glass indisponible", e); refused = true; target?.Dispose(); target = null; liquid = null; visual = null; wet = false; Application.Current?.Dispatcher.BeginInvoke(new Action(Theme.Glass)); }
            Toned(null); if (mode == Mode.None) { laid = was; return; } // la fenêtre reste cachée, elle sert seulement de propriétaire
            if (mode == Mode.Tight) Native.SetWindowLong(Hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(Hwnd, Native.GWL_EXSTYLE) & ~Native.WS_EX_LAYERED);
            try
            {
                if (!Queue()) return; if (compositor == null) compositor = new Compositor();
                int on = 1;
                Native.DwmSetWindowAttribute(Hwnd, 17 /*USE_HOSTBACKDROPBRUSH*/, ref on, 4);

                ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(Hwnd, false, out var raw);
                target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw);
                Marshal.Release(raw);

                shape = compositor.CreateRoundedRectangleGeometry();
                var blur = compositor.CreateSpriteVisual(); visual = blur; blur.Brush = compositor.CreateHostBackdropBrush();
                visual.Clip = compositor.CreateGeometricClip(shape);
                target.Root = visual; if (was is var (x, y, w, h, r)) SetShape(x, y, w, h, r);
            }
            catch (Exception e) { Log.Write("Flou indisponible", e); }
        }

        // ---- Sombre ou clair, d'après ce qui est derrière
        /// <summary>Le ton de ce verre : vrai s'il est sombre ; nul s'il suit le mode de Windows.</summary>
        public bool? Night { get; private set; }
        Action<bool?> worn; void Toned(bool? n) { if (n == Night) return; Night = n; worn?.Invoke(n); }
        /// <summary>Ce qui est posé dessus prend toujours les couleurs de ce verre.</summary>
        public void Wear(FrameworkElement on) => Wear(n => Theme.Wear(on, n));
        public void Wear(Action<bool?> how) { worn = how; how(Night); }
        /// <summary>La clarté moyenne de l'écran là où il va paraître, de 0 à 1 ; nul si elle ne se lit pas.</summary>
        double? Glance()
        {
            var r = new System.Drawing.Rectangle(area.Left, area.Top, area.Width, area.Height); if (laid is var (x, y, w, h, _)) r = new System.Drawing.Rectangle(area.Left + (int)x, area.Top + (int)y, (int)w, (int)h); r.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen); if (r.Width < 4 || r.Height < 4) return null;
            const int n = 24; var from = Native.GetDC(IntPtr.Zero);
            try
            {
                using (var b = new System.Drawing.Bitmap(n, n))
                {
                    using (var g = System.Drawing.Graphics.FromImage(b)) { var to = g.GetHdc(); SetStretchBltMode(to, 3); bool ok = StretchBlt(to, 0, 0, n, n, from, r.Left, r.Top, r.Width, r.Height, 0x00CC0020 /*SRCCOPY*/); g.ReleaseHdc(to); if (!ok) return null; }
                    double sum = 0; for (int i = 0; i < n * n; i++) { var c = b.GetPixel(i % n, i / n); sum += .213 * c.R + .715 * c.G + .072 * c.B; } return sum / (255 * n * n);
                }
            }
            catch (Exception) { return null; } finally { Native.ReleaseDC(IntPtr.Zero, from); }
        }
        [DllImport("gdi32")] static extern int SetStretchBltMode(IntPtr dc, int mode); [DllImport("gdi32")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, uint how);

        (double, double, double, double, double)? laid; // Windows refait le flou à chaque changement, même pour rien
        /// <summary>Position du verre, en pixels physiques relatifs à la fenêtre.</summary>
        public void SetShape(double x, double y, double w, double h, double radius)
        {
            if (laid == (x, y, w, h, radius)) return; laid = (x, y, w, h, radius); if (visual == null) return; // retenue même sans verre : il peut arriver plus tard
            if (wet) { var box = new Vector2((float)Math.Max(0, w), (float)Math.Max(0, h)); visual.Size = new Vector2(area.Width, area.Height); shape.Offset = new Vector2((float)x, (float)y); shape.Size = box; shape.CornerRadius = new Vector2((float)radius); liquid.Shape(x, y, box.X, box.Y, radius); return; }
            if (mode == Mode.Tight)
                Native.SetWindowPos(Hwnd, under, area.Left + (int)Math.Round(x), area.Top + (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h), Native.SWP_NOACTIVATE | (under == IntPtr.Zero ? 4u /*NOZORDER*/ : 0));
            else visual.Offset = new Vector3((float)x, (float)y, 0);
            var size = new Vector2((float)Math.Max(0, w), (float)Math.Max(0, h));
            visual.Size = size; shape.Size = size;
            shape.CornerRadius = new Vector2((float)radius);
        }

        /// <summary>Le verre en plusieurs morceaux séparés, en pixels de la fenêtre ; rien pour un seul.</summary>
        public void Split(Pebble[] l) { if (wet) liquid.Split(l); }
        /// <summary>Vrai si ce verre sait se séparer.</summary>
        public bool Splits => wet && liquid.Splits;
        public void SetOpacity(double o) { level = o; if (visual != null) visual.Opacity = (float)(o * Strength); }

        public void FadeIn(int ms)
        {
            if (visual == null) return;
            var a = visual.Compositor.CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(0, 0); a.InsertKeyFrame(1, (float)Strength); a.Duration = TimeSpan.FromMilliseconds(ms);
            visual.StartAnimation("Opacity", a);
        }

        public void Place(RECT r)
        {
            area = r; laid = null;
            if (wet || mode != Mode.Tight) Native.SetWindowPos(Hwnd, under == IntPtr.Zero ? Native.HWND_TOPMOST : under, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE); if (wet) Bring();
        }
        /// <summary>Lui donne l'image de cet endroit de l'écran.</summary>
        void Bring() { if (liquid.Place(area, GetDpiForWindow(Hwnd) / 96.0) || Liquid.Worked /*refusé un instant : il redemandera*/) return; Log.Write("Liquid Glass refusé par Windows"); refused = true; Application.Current?.Dispatcher.BeginInvoke(new Action(() => { Theme.Glass(); Follow(); })); }
        [DllImport("user32")] static extern int GetDpiForWindow(IntPtr h);

        bool asked, forced;
        public void Show(bool on, bool force = false)
        {
            asked = on; forced = force; if (on && wet && area.Width > 0) Bring(); // son contenu peut être apparu depuis
            bool visible = on && visual != null && (force || Theme.Transparency);
            if (visible && !shown && wet && liquid.Adapts) { bool dark = Glance() is double light ? Prism.Darkens(Theme.Dark, light) : Night ?? Theme.Dark; liquid.Begin(dark); Toned(dark); }
            if (wet) liquid.Run(visible); shown = visible;
            Native.ShowWindow(Hwnd, visible ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);
        }

        public void Dispose()
        {
            live.Remove(this); liquid?.Dispose(); target?.Dispose(); target = null; liquid = null; visual = null; wet = false; // une animation de sa fenêtre peut encore le placer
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
