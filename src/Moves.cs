using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>
    /// Tout ce qui fait bouger une fenêtre du dock : elle s'ouvre, se ferme, s'agrandit, rétrécit, descend dans sa case du dock et en remonte.
    /// Le contenu a tout de suite sa taille d'arrivée ; c'est son image qu'on étire, et le flou suit le même rectangle.
    /// </summary>
    sealed class Moves
    {
        struct Box
        {
            public double X, Y, W, H; public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
            public static implicit operator Box(RECT r) => new Box(r.Left, r.Top, r.Width, r.Height);
            public Box Small(double k) => new Box(X + W * (1 - k) / 2, Y + H * (1 - k) / 2, W * k, H * k);
            public static Box Between(Box a, Box b, double p) => new Box(a.X + (b.X - a.X) * p, a.Y + (b.Y - a.Y) * p, a.W + (b.W - a.W) * p, a.H + (b.H - a.H) * p);
        }
        enum Way { None, Open, Close, Grow, Shrink, Down, Up }

        static readonly List<Moves> all = new List<Moves>(); static readonly IEasingFunction Slide = new CubicEase { EasingMode = EasingMode.EaseInOut };
        /// <summary>Les fenêtres à montrer dans les docks du bas, comme des applications. Celles du Finder sont déjà dans Running.Windows.</summary>
        public static IEnumerable<IntPtr> Shown => all.Where(m => m.app && !Finder.Owns(m.hwnd) && Native.IsWindowVisible(m.hwnd)).Select(m => m.hwnd);
        /// <summary>Réduit une fenêtre, du dock ou d'une autre application.</summary>
        public static void Minimize(IntPtr h) { if (all.FirstOrDefault(m => m.hwnd == h) is Moves own) own.Down(); else if (!Assistant.Do(Assistant.Minimize, h)) Native.ShowWindowAsync(h, Native.SW_MINIMIZE); }
        /// <summary>L'image d'une fenêtre du dock réduite : Windows n'en garde qu'une vide. Null si elle n'est pas réduite, ou à une autre application.</summary>
        public static ImageSource Picture(IntPtr h) => all.FirstOrDefault(m => m.hwnd == h)?.picture;
        void Snap() { try { const double s = .4; var b = new RenderTargetBitmap(Math.Max(1, (int)(inner.ActualWidth * s)), Math.Max(1, (int)(inner.ActualHeight * s)), 96 * s, 96 * s, PixelFormats.Pbgra32); b.Render(inner); b.Freeze(); picture = b; } catch (Exception e) { Log.Write("Image d'une fenêtre réduite", e); } }

        readonly Window win; readonly Border outer, inner; readonly double round; readonly bool app; readonly MatrixTransform shift = new MatrixTransform(); readonly Stopwatch clock = new Stopwatch(); readonly DispatcherTimer late = new DispatcherTimer();
        Backdrop drop; IntPtr hwnd; bool placing, ready, gone; ImageSource picture; WindowState was; RECT normal;
        Way way; Box from, to, laid, home; int ms, frames, turn, still; bool travels; IEasingFunction ease; Func<double, double> fade; Action done;

        /// <param name="app">Une vraie fenêtre : visible dans les docks du bas, et qui cache les widgets qu'elle recouvre.</param>
        public Moves(Window win, Border outer, Border inner, double round, bool app = true)
        {
            this.win = win; this.outer = outer; this.inner = inner; this.round = round; this.app = app; outer.RenderTransform = shift; Corners(false); late.Tick += (s, e) => End(turn);
            win.StateChanged += (s, e) => Changed();
            win.Closed += (s, e) => { Stop(); all.Remove(this); if (app) Widgets.Cover(win, null); drop?.Show(false); drop?.Dispose(); drop = null; };
        }
        /// <summary>À appeler quand la fenêtre a son identifiant, avant de la montrer.</summary>
        public void Attach(IntPtr h, Backdrop glass)
        {
            hwnd = h; drop = glass; all.Add(this); if (Anim.On) outer.Opacity = 0; HwndSource.FromHwnd(h).AddHook(Hook);
            win.Closing += (s, e) => // après les autres : l'une d'elles peut demander quoi faire des modifications
            {
                if (e.Cancel || gone || !Anim.On || !ready || !win.IsVisible || win.WindowState == WindowState.Minimized) return;
                e.Cancel = true; if (way == Way.Close) return; Settle(); outer.IsHitTestVisible = false; var here = Here();
                Go(Way.Close, here, here.Small(.93), here, false, 170, Anim.In, p => 1 - p, () => { gone = true; win.Close(); });
            };
        }

        // ------------------------------------------------------------------ Les mouvements

        /// <summary>Vient de se montrer.</summary>
        public void Open(int time = 220)
        {
            ready = true; was = win.WindowState; Corners(was == WindowState.Maximized); if (!Anim.On) { outer.Opacity = 1; Under(); return; }
            var here = Here(); drop.Show(true); Go(Way.Open, here.Small(.93), here, here, false, time, Anim.Out, p => Math.Min(1, p * 1.6), null);
        }
        /// <summary>Le rond vert, ou un double-clic sur la barre : prend tout l'écran, ou retrouve sa taille.</summary>
        public void Toggle()
        {
            if (way == Way.Close || way == Way.Down) return; Settle();
            if (win.WindowState != WindowState.Maximized)
            {
                // Dessinée d'avance à sa place de départ : jamais une image en grand avant que ça commence.
                if (Anim.On) { var a = WinForms.Screen.FromHandle(hwnd).WorkingArea; Prepare(Way.Grow, normal, new Box(a.Left, a.Top, a.Width, a.Height)); }
                win.WindowState = WindowState.Maximized; return;
            }
            Box full = Here(), goal = normal; bool near = normal.Width > 0 && WinForms.Screen.FromRectangle(new System.Drawing.Rectangle(normal.Left, normal.Top, normal.Width, normal.Height)).DeviceName == WinForms.Screen.FromHandle(hwnd).DeviceName;
            if (!Anim.On || !near) { win.WindowState = WindowState.Normal; return; }
            double k = Scale; outer.HorizontalAlignment = HorizontalAlignment.Left; outer.VerticalAlignment = VerticalAlignment.Top; outer.Width = goal.W / k; outer.Height = goal.H / k; Corners(false);
            Go(Way.Shrink, full, goal, goal, false, 300, Anim.Out, p => 1, () => win.WindowState = WindowState.Normal);
        }
        /// <summary>Le rond jaune : descend dans sa case du dock.</summary>
        public void Down()
        {
            if (win.WindowState == WindowState.Minimized || way == Way.Close || way == Way.Down) return; Settle(); if (!Anim.On) { win.WindowState = WindowState.Minimized; return; }
            var here = Here(); Go(Way.Down, here, Spot(here), here, true, 340, Slide, p => p < .6 ? 1 : Math.Max(0, 1 - (p - .6) / .4), () => { Snap(); win.WindowState = WindowState.Minimized; });
        }
        /// <summary>La ramène devant, même si elle était en train de partir.</summary>
        public void Come()
        {
            if (way == Way.Close || way == Way.Down) Settle(); if (win.WindowState == WindowState.Minimized) Native.ShowWindow(hwnd, Native.SW_RESTORE); // agrandie si elle l'était
            Native.SetForegroundWindow(hwnd); win.Activate();
        }

        void Changed()
        {
            var before = was; was = win.WindowState; if (!ready) { Corners(was == WindowState.Maximized); return; }
            if (was == WindowState.Minimized) { Stop(); if (Anim.On) { if (picture == null) Snap(); outer.Opacity = 0; } Under(); return; } // remontera de sa case sans se montrer avant
            if (before == WindowState.Minimized)
            {
                picture = null; Settle(); Corners(was == WindowState.Maximized); if (!Anim.On) { Under(); return; }
                var here = Here(); drop.Show(true); Go(Way.Up, Spot(here), here, here, true, 340, Slide, p => Math.Min(1, p / .4), null); return;
            }
            if (was == WindowState.Maximized && Anim.On && normal.Width > 0) { if (way != Way.Grow) { var from = normal; Settle(); Corners(false); Prepare(Way.Grow, from, Here()); } Go(Way.Grow, normal, Here(), Here(), false, 320, Anim.Out, p => 1, null); return; }
            Settle(); Corners(was == WindowState.Maximized); Under();
        }

        /// <summary>La case de cette fenêtre dans un dock du bas, sinon le milieu du bas de l'écran.</summary>
        Box Spot(Box w)
        {
            var b = WinForms.Screen.FromHandle(hwnd).Bounds; double k = Scale, x = b.Left + b.Width / 2.0, y = b.Bottom - 30 * k, size = 44 * k;
            if (MainDocks.Spot(hwnd, b) is Rect t) { x = t.X + t.Width / 2; y = t.Y + t.Height / 2; size = t.Width; }
            double f = size / w.W; return new Box(x - size / 2, y - w.H * f / 2, size, w.H * f);
        }

        // ------------------------------------------------------------------ Le moteur

        double Scale => Native.GetDpiForWindow(hwnd) / 96.0;
        Box Here() { Native.GetWindowRect(hwnd, out var r); return r; }
        void Corners(bool square) { outer.CornerRadius = new CornerRadius(square ? 0 : round + 1); inner.CornerRadius = new CornerRadius(square ? 0 : round); }

        void Prepare(Way w, Box a, Box full) { way = w; from = a; laid = home = full; travels = false; Draw(a, 1); }
        void Go(Way w, Box a, Box b, Box size, bool moves, int time, IEasingFunction f, Func<double, double> see, Action after)
        {
            way = w; from = a; to = b; laid = size; home = Here(); travels = moves; ms = time; ease = f; fade = see; done = after; frames = still = 0; turn++; clock.Reset();
            // Une seule image du contenu, que la carte graphique étire : les textes ne sont pas redessinés à chaque pas.
            outer.CacheMode = new BitmapCache { SnapsToDevicePixels = false }; Draw(a, see(0)); CompositionTarget.Rendering -= Frame; CompositionTarget.Rendering += Frame;
            late.Interval = TimeSpan.FromMilliseconds(time + 600); late.Stop(); late.Start(); // écran éteint, rien n'est plus dessiné : on arrive quand même
        }
        void Frame(object s, EventArgs e)
        {
            if (++frames == 2) clock.Start(); double p = Math.Min(1, clock.Elapsed.TotalMilliseconds / ms); // la première image est la plus longue à faire : elle ne mange pas le mouvement
            if (p < 1) Draw(Box.Between(from, to, ease.Ease(p)), fade(p)); else if (done == null) End(turn); else { Draw(to, fade(1)); if (++still >= 3) End(turn); } // une fois la dernière image vraiment à l'écran : elle part sur un autre fil
        }
        void Draw(Box b, double see)
        {
            double k = Scale, x = home.X, y = home.Y;
            if (travels)
            {
                // La fenêtre suit son image sans quitter son écran : à cheval sur un autre, elle changerait d'échelle.
                var s = WinForms.Screen.FromRectangle(new System.Drawing.Rectangle((int)home.X, (int)home.Y, (int)home.W, (int)home.H)).Bounds;
                x = Math.Round(Math.Max(Math.Min(s.Left, home.X), Math.Min(Math.Max(s.Right, home.X + home.W) - home.W, b.X))); y = Math.Round(Math.Max(Math.Min(s.Top, home.Y), Math.Min(Math.Max(s.Bottom, home.Y + home.H) - home.H, b.Y)));
                Native.SetWindowPos(hwnd, IntPtr.Zero, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4 /*même rang*/);
            }
            double sx = b.W / laid.W, sy = b.H / laid.H; shift.Matrix = new Matrix(sx, 0, 0, sy, (b.X - x) / k, (b.Y - y) / k); outer.Opacity = see; if (drop == null) return;
            drop.Place(new RECT { Left = (int)x, Top = (int)y, Right = (int)(x + home.W), Bottom = (int)(y + home.H) }); drop.SetShape(b.X - x + sx * k, b.Y - y + sy * k, b.W - 2 * sx * k, b.H - 2 * sy * k, outer.CornerRadius.TopLeft == 0 ? 0 : round * k * Math.Min(sx, sy)); drop.SetOpacity(see);
        }
        /// <summary>Arrivée.</summary>
        void End(int which) { if (way == Way.None || which != turn) return; var after = done; Settle(way == Way.Down || way == Way.Close); after?.Invoke(); }
        void Stop() { late.Stop(); CompositionTarget.Rendering -= Frame; way = Way.None; done = null; }
        /// <summary>Arrête tout, et la fenêtre est à sa vraie place, entière ; ou invisible si elle s'en va.</summary>
        public void Settle(bool away = false)
        {
            var last = way; Stop(); if (last == Way.None) { if (win.WindowState != WindowState.Minimized) outer.Opacity = 1; return; }
            if (away) { outer.Opacity = 0; drop?.Show(false); placing = true; }
            if (travels) Native.SetWindowPos(hwnd, IntPtr.Zero, (int)home.X, (int)home.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); travels = false; placing = false;
            outer.ClearValue(FrameworkElement.WidthProperty); outer.ClearValue(FrameworkElement.HeightProperty); outer.ClearValue(FrameworkElement.HorizontalAlignmentProperty); outer.ClearValue(FrameworkElement.VerticalAlignmentProperty);
            outer.CacheMode = null; shift.Matrix = Matrix.Identity; outer.Opacity = away ? 0 : 1; outer.IsHitTestVisible = true; Corners(win.WindowState == WindowState.Maximized); if (away) return; drop?.SetOpacity(1); Under();
        }

        /// <summary>Garde le flou juste sous la fenêtre, quand elle bouge, change de taille ou passe devant une autre, et efface les widgets qu'elle recouvre.</summary>
        public void Under()
        {
            if (drop == null || placing || way != Way.None) return; placing = true;
            try
            {
                bool seen = win.IsVisible && win.WindowState != WindowState.Minimized; drop.Show(seen); if (!seen) { if (app) Widgets.Cover(win, null); return; }
                Native.GetWindowRect(hwnd, out var r); double k = Scale, edge = win.WindowState == WindowState.Maximized ? 0 : k;
                drop.Place(r); drop.SetShape(edge, edge, r.Width - 2 * edge, r.Height - 2 * edge, edge == 0 ? 0 : round * k); if (app) Widgets.Cover(win, new System.Drawing.Rectangle(r.Left, r.Top, r.Width, r.Height));
            }
            finally { placing = false; }
        }
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
        {
            if (m == 0x47 /*WM_WINDOWPOSCHANGED*/)
            {
                if (way == Way.None && !Native.IsIconic(h) && !IsZoomed(h)) Native.GetWindowRect(h, out normal); Under();
            }
            if (app && m == 0x24 /*WM_GETMINMAXINFO*/)
            {
                // Sans bordure de Windows, une fenêtre agrandie couvrirait la barre des tâches et le dock.
                var s = WinForms.Screen.FromHandle(h); int[] v = { s.WorkingArea.Width, s.WorkingArea.Height, s.WorkingArea.Left - s.Bounds.Left, s.WorkingArea.Top - s.Bounds.Top };
                for (int i = 0; i < 4; i++) Marshal.WriteInt32(l, 8 + 4 * i, v[i]);
            }
            if (app && ready && m == 0x112 /*WM_SYSCOMMAND*/)
                switch (w.ToInt64() & 0xFFF0)
                {
                    case 0xF020 /*réduire*/: handled = true; Down(); break;
                    case 0xF030 /*agrandir*/: if (win.WindowState == WindowState.Normal) { handled = true; Toggle(); } break;
                    case 0xF120 /*rétablir*/: if (win.WindowState == WindowState.Maximized) { handled = true; Toggle(); } break;
                }
            return IntPtr.Zero;
        }
        [DllImport("user32")] static extern bool IsZoomed(IntPtr h);
    }
}
