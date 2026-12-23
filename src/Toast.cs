using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Notification de verre, en haut à droite. Ne prend jamais le focus ; reste affichée tant que la souris est dessus.</summary>
    class Toast : Window
    {
        static Toast current;
        public static bool Showing => current != null;
        readonly Backdrop backdrop = new Backdrop();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        bool closing;

        /// <param name="right">Bord droit, en pixels de l'écran.</param>
        public static void Show(UIElement icon, string title, string text, int right, int top, Action click = null)
        {
            Clear(); current = new Toast(icon, title, text, click); current.Open(right, top);
        }
        /// <summary>Pastille ronde de couleur avec un symbole.</summary>
        public static UIElement Badge(string glyph, string color)
        {
            var g = Ui.Glyph(glyph, 19); g.Foreground = System.Windows.Media.Brushes.White;
            var b = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Child = g, VerticalAlignment = VerticalAlignment.Center }; b.SetResourceReference(Border.BackgroundProperty, color); return b;
        }

        public static void Clear() { current?.Dismiss(false); current = null; }

        Toast(UIElement icon, string title, string text, Action click)
        {
            Title = "Docks, notification"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true;
            ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            SetResourceReference(FontFamilyProperty, "Font");
            AutomationProperties.SetAutomationId(this, "notif"); AutomationProperties.SetName(this, title + ". " + text);

            var close = Ui.Icon("\uE711", "Fermer la notification", () => Dismiss(true), 10); close.Width = 26; close.MinHeight = 26; close.VerticalAlignment = VerticalAlignment.Top;
            var t = Ui.Text(title, 13, true); var d = Ui.Wrap(text, "Fg2"); d.Margin = new Thickness(0, 2, 0, 0);
            var texts = Ui.Stack(t, d); texts.VerticalAlignment = VerticalAlignment.Center; texts.Margin = new Thickness(12, 0, 6, 0);
            var row = new DockPanel { Width = 320 }; DockPanel.SetDock(close, Dock.Right); row.Children.Add(close); row.Children.Add(icon); row.Children.Add(texts);
            var card = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 8, 10), Child = row };
            card.SetResourceReference(Border.BackgroundProperty, "PanelTint"); card.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var outer = new Border { CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1), Child = card };
            outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;

            new WindowInteropHelper(this).Owner = backdrop.Hwnd;
            MouseEnter += (s, e) => timer.Stop(); MouseLeave += (s, e) => { if (!closing) timer.Start(); };
            MouseLeftButtonUp += (s, e) => { Dismiss(true); click?.Invoke(); };
            timer.Tick += (s, e) => Dismiss(true);
        }

        void Open(int right, int top)
        {
            var h = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            // Placée d'emblée sur le bon écran, pour prendre sa mise à l'échelle.
            Native.SetWindowPos(h, IntPtr.Zero, right - 340, top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4);
            Opacity = Theme.Motion ? 0 : 1; Show(); UpdateLayout();
            double k = Native.GetDpiForWindow(h) / 96.0; int w = (int)Math.Ceiling(ActualWidth * k), high = (int)Math.Ceiling(ActualHeight * k);
            var r = new RECT { Left = right - w, Top = top, Right = right, Bottom = top + high };
            Native.SetWindowPos(h, Native.HWND_TOPMOST, r.Left, r.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            backdrop.Place(r); backdrop.SetShape(k, k, w - 2 * k, high - 2 * k, 18 * k); backdrop.Show(true);
            if (Theme.Motion) { backdrop.FadeIn(200); BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200))); }
            timer.Start();
        }

        void Dismiss(bool fade)
        {
            if (closing) return;
            closing = true; timer.Stop(); if (current == this) current = null;
            if (!fade || !Theme.Motion) { End(); return; }
            backdrop.Show(false);
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)); a.Completed += (s, e) => End(); BeginAnimation(OpacityProperty, a);
        }
        void End() { backdrop.Show(false); Close(); backdrop.Dispose(); }
    }

    /// <summary>Décide quand prévenir : une fois à 20 %, une fois à 10 %, et quand une charge se termine.</summary>
    class BatteryAlert
    {
        int warned = 100; bool filling;

        /// <summary>Le palier à signaler maintenant (20, 10, ou 100 pour « chargée »), ou 0.</summary>
        public int Next(int percent, bool charging)
        {
            if (charging)
            {
                warned = 100; bool done = filling && percent >= 100; filling = percent < 100; // déjà pleine au démarrage : rien à dire
                return done ? 100 : 0;
            }
            filling = false; if (percent > 25) warned = 100; // la mesure oscille : on ne réarme pas dès 21 %
            int level = percent <= 10 ? 10 : percent <= 20 ? 20 : 100;
            if (level >= warned) return 0;
            return warned = level;
        }
    }
}
