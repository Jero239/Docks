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
        IntPtr hwnd; int edge, w; bool placed;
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
            inner = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Padding = padding };
            inner.SetResourceReference(Border.BackgroundProperty, "PanelTint"); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var outer = new Border { CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1), Child = inner };
            outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); base.Content = outer;
            new WindowInteropHelper(this).Owner = backdrop.Hwnd;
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
            Slide(Slides ? Away : 0, 0, Slides ? 280 : 130, EasingMode.EaseOut, null);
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
            backdrop.Place(new RECT { Left = x, Top = y, Right = x + w, Bottom = y + High }); backdrop.SetShape(k, k, w - 2 * k, High - 2 * k, 18 * k);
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
        void Slide(double from, double to, int ms, EasingMode mode, Action done)
        {
            var time = TimeSpan.FromMilliseconds(ms); var ease = new CubicEase { EasingMode = mode }; bool leave = to > from;
            var o = new DoubleAnimation(leave ? 1 : 0, leave ? 0 : 1, time) { EasingFunction = new QuadraticEase { EasingMode = mode } };
            o.CurrentTimeInvalidated += (s, e) => backdrop.SetOpacity(Opacity); if (done != null) o.Completed += (s, e) => done();
            BeginAnimation(OpacityProperty, o); BeginAnimation(Shift, new DoubleAnimation(from, to, time) { EasingFunction = ease });
        }

        /// <summary>Faux : elle apparaît sur place, en fondu.</summary>
        protected virtual bool Slides => true;
        protected virtual void Gone() { }
        public void Dismiss(bool slide)
        {
            if (closing) return;
            closing = true; IsHitTestVisible = false; Gone();
            if (!slide || !Theme.Motion || !IsVisible) { End(); return; }
            Slide(0, Away, 260, EasingMode.EaseIn, End);
        }
        void End() { backdrop.Show(false); Close(); backdrop.Dispose(); }

        /// <summary>Cachée pendant un jeu, puis remise à sa place.</summary>
        public void Reveal(bool on) { if (closing) return; if (on) Show(); else Hide(); backdrop.Show(on); if (on) Put(); }
    }
}
