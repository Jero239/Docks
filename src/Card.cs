using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;

namespace Docks
{
    /// <summary>Petite fenêtre de verre posée au bord de l'écran. Elle arrive et repart en glissant par la droite, et ne prend jamais le focus.</summary>
    abstract class Card : Window
    {
        protected readonly Backdrop backdrop = new Backdrop();
        protected bool closing; protected double k = 1;
        IntPtr hwnd; int edge, w; bool placed; protected int Across => w;
        public int High { get; private set; }

        // En pixels : hauteur à l'écran, et décalage vers la droite pendant qu'elle glisse.
        static readonly DependencyProperty Y = DependencyProperty.Register("Y", typeof(double), typeof(Card), new PropertyMetadata(0.0, Moved));
        static readonly DependencyProperty Shift = DependencyProperty.Register("Shift", typeof(double), typeof(Card), new PropertyMetadata(0.0, Moved));
        static void Moved(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((Card)d).Put();

        protected Card(string id, string name, Thickness padding)
        {
            Title = name; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true;
            ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            SetResourceReference(FontFamilyProperty, "Font");
            AutomationProperties.SetAutomationId(this, id); AutomationProperties.SetName(this, name);
            Border outer; (outer, inner) = Metric.Glass("PanelTint", Metric.Panel, padding); base.Content = outer;
            new WindowInteropHelper(this).Owner = backdrop.Hwnd;
            PreviewMouseLeftButtonDown += (s, e) => { if (!Swipes || closing) return; Native.GetCursorPos(out var p); grip = last = p; pulling = false; };
            PreviewMouseMove += (s, e) => Pull(e);
            PreviewMouseLeftButtonUp += (s, e) => { if (pulling) { e.Handled = true; Release(); } grip = null; };
            LostMouseCapture += (s, e) => { if (pulling && e.OriginalSource == this) Release(); };
        }

        // ---- La tenir et la pousser vers la droite pour la renvoyer
        POINT? grip; POINT last; bool pulling; double speed; int moved;
        /// <summary>Vrai : on peut la faire partir en la glissant vers la droite.</summary>
        protected virtual bool Swipes => false;
        /// <summary>Renvoyée à la main.</summary>
        protected virtual void Pushed() { }
        /// <summary>Le geste part finalement ailleurs que vers la droite.</summary>
        protected virtual void Turned() { }

        void Pull(System.Windows.Input.MouseEventArgs e)
        {
            if (grip == null || closing) return;
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) { if (pulling) Release(); grip = null; return; }
            Native.GetCursorPos(out var p); double x = p.X - grip.Value.X, y = p.Y - grip.Value.Y;
            if (!pulling)
            {
                if (Math.Sqrt(x * x + y * y) < 6 * k) return;
                if (x < Math.Abs(y) * 1.2) { grip = null; return; } // une autre direction : le geste habituel, s'il y en a un
                pulling = true; speed = 0; moved = Environment.TickCount; CaptureMouse(); // un bouton tenu lâche prise, sans clic
            }
            e.Handled = true;
            if (x < -6 * k || Math.Abs(y) > 70 * k && Math.Abs(y) > x) { pulling = false; grip = null; ReleaseMouseCapture(); Slide(0, 1, 160, EasingMode.EaseOut, null); Turned(); return; }
            int now = Environment.TickCount, dt = now - moved; if (dt > 0) { speed = .5 * speed + .5 * (p.X - last.X) * 1000.0 / dt; last = p; moved = now; }
            // Elle suit la souris, et pâlit en approchant du bord.
            double away = Math.Max(1, Away), to = Math.Max(0, Math.Min(away, x)); BeginAnimation(Shift, null); BeginAnimation(OpacityProperty, null); Opacity = 1 - .6 * to / away; backdrop.SetOpacity(Opacity); SetValue(Shift, to); Put();
        }
        /// <summary>Lâchée assez loin, ou lancée d'un geste vif, elle continue sa route ; sinon elle revient.</summary>
        void Release()
        {
            Native.GetCursorPos(out var p); double x = p.X - (grip ?? p).X;
            pulling = false; grip = null; ReleaseMouseCapture(); if (closing) return; // lâcher la souris renvoie aussitôt un mouvement : la distance est mesurée avant
            if (Environment.TickCount - moved > 120) speed = 0;
            if (x > w * .3 || x > 20 * k && speed > 700 * k) { Pushed(); Dismiss(true); } else Slide(0, 1, 220, EasingMode.EaseOut, null);
        }
        readonly Border inner;
        protected UIElement Body { set => inner.Child = value; }

        /// <summary>Crée la fenêtre et mesure sa taille ; « arrange » lui donne ensuite sa place parmi les autres.</summary>
        protected void Appear(int right, int near, Action arrange)
        {
            edge = right; hwnd = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            // Placée d'emblée sur le bon écran, pour prendre sa mise à l'échelle.
            Native.SetWindowPos(hwnd, IntPtr.Zero, edge - 340, near, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4);
            Opacity = Theme.Motion ? 0 : 1; Show(); UpdateLayout();
            k = Native.GetDpiForWindow(hwnd) / 96.0; w = (int)Math.Ceiling(ActualWidth * k); High = (int)Math.Ceiling(ActualHeight * k);
            arrange(); placed = true; Put(); backdrop.Show(true);
            if (!Theme.Motion) return;
            SetValue(Shift, Slides ? Away : 0); Slide(0, 1, Slides ? 280 : 130, EasingMode.EaseOut, null);
        }

        public void MoveTo(int right, int top)
        {
            if (closing) return;
            edge = right;
            if (!placed || !Theme.Motion) { BeginAnimation(Y, null); SetValue(Y, (double)top); Put(); return; }
            BeginAnimation(Y, new DoubleAnimation(top, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() });
        }

        void Put()
        {
            if (hwnd == IntPtr.Zero || w == 0) return;
            int x = edge - w + (int)Math.Round((double)GetValue(Shift)), y = (int)Math.Round((double)GetValue(Y));
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            backdrop.Place(new RECT { Left = x, Top = y, Right = x + w, Bottom = y + High }); backdrop.SetShape(k, k, w - 2 * k, High - 2 * k, Metric.Panel * k);
        }

        /// <summary>Jusqu'au bord de l'écran ; un simple élan s'il y a un autre écran à droite, pour ne pas y passer.</summary>
        double Away
        {
            get
            {
                var s = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(edge - 1, (int)(double)GetValue(Y) + 1)).Bounds;
                bool neighbour = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(s.Right + 10, s.Top + s.Height / 2)).Bounds.Left >= s.Right;
                return neighbour ? Math.Max(40 * k, s.Right - edge) : s.Right - edge + w;
            }
        }
        /// <summary>De là où elle est jusqu'à ce décalage et cette opacité.</summary>
        void Slide(double to, double opacity, int ms, EasingMode mode, Action done)
        {
            if (!Theme.Motion) ms = 1;
            var time = TimeSpan.FromMilliseconds(ms); var ease = new CubicEase { EasingMode = mode };
            var o = new DoubleAnimation(Opacity, opacity, time) { EasingFunction = new QuadraticEase { EasingMode = mode } };
            o.CurrentTimeInvalidated += (s, e) => backdrop.SetOpacity(Opacity); if (done != null) o.Completed += (s, e) => done();
            BeginAnimation(OpacityProperty, o); BeginAnimation(Shift, new DoubleAnimation((double)GetValue(Shift), to, time) { EasingFunction = ease });
        }

        /// <summary>Vrai : elle repart sur place, en fondu.</summary>
        protected virtual bool Fades => false;
        /// <summary>Faux : elle apparaît sur place, en fondu.</summary>
        protected virtual bool Slides => true;
        protected virtual void Gone() { }
        public void Dismiss(bool slide)
        {
            if (closing) return;
            closing = true; IsHitTestVisible = false; Gone();
            if (!slide || !Theme.Motion || !IsVisible) { End(); return; }
            // Déjà lancée par la souris, elle ne ralentit pas avant de repartir.
            bool thrown = (double)GetValue(Shift) > 1; Slide(Fades ? 0 : Away, 0, thrown ? 180 : 260, thrown ? EasingMode.EaseOut : EasingMode.EaseIn, End);
        }
        void End() { backdrop.Show(false); Close(); backdrop.Dispose(); }

        /// <summary>Cachée pendant un jeu, puis remise à sa place.</summary>
        public void Reveal(bool on)
        {
            if (closing) return; if (!on) { Hide(); backdrop.Show(false); } // cachée d'abord : sa remise en place ne se voit pas
            if (visit != null) { visit.Stop(); visit = null; Unseen(false); BeginAnimation(Shift, null); BeginAnimation(OpacityProperty, null); SetValue(Shift, 0.0); Opacity = 1; backdrop.SetOpacity(1); }
            if (on) { Show(); backdrop.Show(true); Put(); }
        }
        System.Windows.Threading.DispatcherTimer visit;
        /// <summary>Montrée quelques secondes par-dessus le jeu, puis cachée jusqu'à ce qu'il se termine. La souris dessus la retient.</summary>
        protected void Visit(double seconds)
        {
            Unseen(true); visit = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) }; var mine = visit;
            visit.Tick += (s, e) => { if (closing || visit != mine) { mine.Stop(); return; } if (IsMouseOver) { mine.Interval = TimeSpan.FromSeconds(1); return; } mine.Stop(); Slide(Away, 0, 260, EasingMode.EaseIn, () => { if (visit == mine) Reveal(false); }); };
            visit.Start();
        }
        /// <summary>Absente des images de l'écran : la prochaine vidéo du jeu ne la montrera pas.</summary>
        protected void Unseen(bool on) { if (Environment.GetEnvironmentVariable("DOCKS_SHOW_BAR") != null) return; /* la variable sert aux essais, pour la voir */ foreach (var h in new[] { hwnd, backdrop.Hwnd }) SetWindowDisplayAffinity(h, on ? 0x11u : 0); }
        [System.Runtime.InteropServices.DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
    }
}
