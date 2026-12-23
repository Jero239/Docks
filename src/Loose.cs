using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>L'étagère détachée du dock : une petite fenêtre au-dessus des autres, qu'on pose où on veut et qui reste ouverte.</summary>
    class Loose : Window
    {
        static Loose open; static DockWindow dock; static bool seen = true;
        static Settings S => Settings.Current;
        public static bool On => open != null;

        public static void Start(DockWindow d) { dock = d; if (S.TrayLoose && S.TrayShown) Open(); }
        /// <summary>Montre l'étagère là où elle était, ou à côté du dock la première fois.</summary>
        public static void Open()
        {
            S.TrayLoose = S.TrayShown = true; Settings.Save(); if (open != null) return;
            if (S.TrayAt == null) { var (a, right, k) = dock.Desk; S.TrayAt = new Spot { Kind = "tray", X = right - (int)(260 * k), Y = a.Top + a.Height / 3 }; }
            open = new Loose(); open.Appear();
        }
        public static void Toggle() { if (open == null) Open(); else Shut(); }
        static void Shut() { S.TrayShown = false; Settings.Save(); var o = open; open = null; o?.Leave(); }
        /// <summary>De retour dans le dock.</summary>
        static void Dock() { S.TrayLoose = false; Shut(); }
        /// <summary>Tirée hors du panneau : elle suit la souris jusqu'à ce qu'on la lâche.</summary>
        public static void Pull()
        {
            Native.GetCursorPos(out var p); var (_, _, k) = dock.Desk; S.TrayAt = new Spot { Kind = "tray", X = p.X - (int)(60 * k), Y = p.Y - (int)(24 * k) }; Open(); open?.Tow(p);
        }
        public static void Refresh() => open?.fill();
        /// <summary>Cachée pendant un jeu ou une capture.</summary>
        public static void Reveal(bool on) { seen = on; if (open == null) return; if (on) open.Show(); else open.Hide(); open.backdrop.Show(on); if (on) open.Put(); else Widgets.Cover(open, null); }

        readonly Backdrop backdrop = new Backdrop(); readonly Action fill; IntPtr hwnd; double k = 1; bool gone;

        Loose()
        {
            Title = "Étagère"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; FontSize = 13; AllowDrop = true;
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg"); AutomationProperties.SetAutomationId(this, "loose-tray"); AutomationProperties.SetName(this, "Étagère"); new WindowInteropHelper(this).Owner = backdrop.Hwnd;

            Button Small(string glyph, string name, string id, Action run) { var b = Ui.Icon(glyph, name, run, 12); b.Width = 28; b.MinHeight = 28; AutomationProperties.SetAutomationId(b, id); DockPanel.SetDock(b, System.Windows.Controls.Dock.Right); return b; }
            var head = new DockPanel { Margin = new Thickness(0, -4, -4, 6), Background = Brushes.Transparent, Cursor = Cursors.SizeAll }; head.Children.Add(Small("\uE711", "Fermer", "loose-close", Shut)); head.Children.Add(Small("\uE90D", "Remettre dans le dock", "loose-dock", Dock));
            head.Children.Add(Ui.Text("Étagère", 14, true).With(t => { t.Margin = new Thickness(8, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(t, "loose-head"); }));
            var (body, update) = Panels.Shelved(null, dock, 2); fill = update;
            var card = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Padding = new Thickness(12), Child = Ui.Stack(head, body) }; card.SetResourceReference(Border.BackgroundProperty, "PanelTint"); card.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var outer = new Border { CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1), Child = card }; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;

            void Lit(bool on) => card.SetResourceReference(Border.BorderBrushProperty, on ? "Accent" : "Stroke");
            DragOver += (s, e) => { e.Handled = true; e.Effects = DockWindow.Offer(e); Lit(e.Effects != DragDropEffects.None); }; DragLeave += (s, e) => Lit(false);
            Drop += (s, e) => { e.Handled = true; Lit(false); dock.Shelve(e); };
            MouseLeftButtonDown += (s, e) => Grab(); MouseMove += (s, e) => Follow(); MouseLeftButtonUp += (s, e) => { Follow(); Release(); }; LostMouseCapture += (s, e) => Release(); SizeChanged += (s, e) => Put();
        }

        void Appear()
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            // Placée d'emblée sur le bon écran, pour prendre sa mise à l'échelle.
            Native.SetWindowPos(hwnd, IntPtr.Zero, S.TrayAt.X, S.TrayAt.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4);
            bool fade = Theme.Motion && seen; Opacity = fade ? 0 : 1; if (!seen) return; Show(); Put(); backdrop.Show(true); if (fade) { backdrop.FadeIn(150); BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150))); }
        }
        void Leave()
        {
            if (gone) return; gone = true; IsHitTestVisible = false; Widgets.Cover(this, null); void End() { backdrop.Show(false); Close(); backdrop.Dispose(); } if (!Theme.Motion || !IsVisible) { End(); return; }
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)); a.CurrentTimeInvalidated += (s, e) => backdrop.SetOpacity(Opacity); a.Completed += (s, e) => End(); BeginAnimation(OpacityProperty, a);
        }

        System.Drawing.Rectangle at;
        public static void Place() => open?.Put();
        void Put() => Put(S.TrayAt.X, S.TrayAt.Y);
        /// <summary>Toujours entière à l'écran, même quand elle s'allonge.</summary>
        void Put(int x, int y)
        {
            if (gone || hwnd == IntPtr.Zero || ActualWidth < 1) return; k = Native.GetDpiForWindow(hwnd) / 96.0; int w = (int)Math.Ceiling(ActualWidth * k), h = (int)Math.Ceiling(ActualHeight * k);
            var a = WinForms.Screen.FromPoint(new System.Drawing.Point(x + w / 2, y + (int)(20 * k))).WorkingArea; x = Math.Max(a.Left, Math.Min(a.Right - w, x)); y = Math.Max(a.Top, Math.Min(a.Bottom - h, y));
            at = new System.Drawing.Rectangle(x, y, w, h); Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            backdrop.Place(new RECT { Left = x, Top = y, Right = x + w, Bottom = y + h }); backdrop.SetShape(k, k, w - 2 * k, h - 2 * k, 18 * k); if (IsVisible) Widgets.Cover(this, at);
        }

        POINT? grip; POINT from;
        void Grab() { Native.GetCursorPos(out var p); grip = p; from = new POINT { X = at.X, Y = at.Y }; CaptureMouse(); }
        /// <summary>Le panneau d'où on la tire se ferme et fait perdre la capture de la souris : on suit donc le curseur tant que le bouton reste enfoncé.</summary>
        /// <param name="p">Où était la souris au départ : elle a pu avancer pendant que la fenêtre s'ouvrait.</param>
        void Tow(POINT p)
        {
            grip = p; from = new POINT { X = S.TrayAt.X, Y = S.TrayAt.Y };
            void Step(object s, EventArgs e) { if (!gone && grip != null && (Native.GetAsyncKeyState(1) < 0 || Native.GetAsyncKeyState(2) < 0)) { Follow(); return; } CompositionTarget.Rendering -= Step; Follow(); Release(); }
            CompositionTarget.Rendering += Step;
        }
        void Follow() { if (grip == null) return; Native.GetCursorPos(out var p); Put(from.X + p.X - grip.Value.X, from.Y + p.Y - grip.Value.Y); }
        void Release() { if (grip == null) return; grip = null; ReleaseMouseCapture(); S.TrayAt.X = at.X; S.TrayAt.Y = at.Y; Settings.Save(); }
    }
}
