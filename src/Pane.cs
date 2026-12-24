using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Une vraie grande fenêtre en verre : une colonne à gauche, la page à droite. Elle reste ouverte quand on clique ailleurs.</summary>
    abstract class Pane : PanelWindow
    {
        const double Head = 44, Round = 14;
        protected readonly DockWindow dock; readonly string ids; Backdrop drop; IntPtr hwnd; bool moving;
        readonly Border outer = new Border { CornerRadius = new CornerRadius(Round + 1), BorderThickness = new Thickness(1) }, inner = new Border { CornerRadius = new CornerRadius(Round), BorderThickness = new Thickness(1) }, side = new Border { BorderThickness = new Thickness(0, 0, 1, 0), CornerRadius = new CornerRadius(Round, 0, 0, Round) };
        /// <summary>Agrandie ou non, retenu d'une fois sur l'autre.</summary>
        protected abstract bool Full { get; set; }
        public IntPtr Handle => hwnd;

        protected Pane(DockWindow dock, string title, string id, string ids, double wide) : base(true)
        {
            this.dock = dock; this.ids = ids; side.Width = wide; Title = title; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; UseLayoutRounding = true; FontSize = 14; AutomationProperties.SetAutomationId(this, id);
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg"); side.SetResourceReference(Border.BackgroundProperty, "Card"); side.SetResourceReference(Border.BorderBrushProperty, "Sep");
        }
        protected void Frame(UIElement column, UIElement page)
        {
            side.Child = column;
            var win = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0) };
            foreach (var (glyph, what, id, act) in new (string, string, string, Action)[] { ("\uE921", "Réduire", ids + "min", () => WindowState = WindowState.Minimized), ("\uE922", "Agrandir", ids + "max", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), ("\uE8BB", "Fermer", ids + "close", Close) })
            { var b = Ui.Icon(glyph, what, act, 10); b.Focusable = false; b.MinHeight = 28; b.Width = 38; AutomationProperties.SetAutomationId(b, id); WindowChrome.SetIsHitTestVisibleInChrome(b, true); win.Children.Add(b); }

            var root = new DockPanel(); root.Children.Add(side); var right = new Grid(); right.Children.Add(page); right.Children.Add(win); root.Children.Add(right);
            inner.Child = root; inner.SetResourceReference(Border.BackgroundProperty, "PageTint"); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke"); outer.Child = inner; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = Head, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
            StateChanged += (s, e) =>
            {
                bool full = WindowState == WindowState.Maximized; outer.CornerRadius = new CornerRadius(full ? 0 : Round + 1); inner.CornerRadius = new CornerRadius(full ? 0 : Round); side.CornerRadius = new CornerRadius(full ? 0 : Round, 0, 0, full ? 0 : Round);
                if (WindowState != WindowState.Minimized && Full != full) { Full = full; Settings.Save(); } Beat(WindowState != WindowState.Minimized); Under();
            };
            Closed += (s, e) => { Beat(false); Widgets.Cover(this, null); drop?.Show(false); drop?.Dispose(); drop = null; };
        }
        /// <summary>La ramène devant.</summary>
        protected void Come() { if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Native.SetForegroundWindow(hwnd); Activate(); }
        // Les pages partagées avec les panneaux ne la ferment pas.
        public override void Dismiss() { }

        /// <param name="shift">Décalée d'autant, pour ne pas couvrir la précédente.</param>
        protected void Appear(double wide, double high, double shift = 0)
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); int square = 1; Native.DwmSetWindowAttribute(hwnd, 33 /*coins : les nôtres*/, ref square, 4); HwndSource.FromHwnd(hwnd).AddHook(Hook);
            drop = new Backdrop(hwnd); new WindowInteropHelper(this).Owner = drop.Hwnd;
            var a = dock.Screen.WorkingArea; Native.SetWindowPos(hwnd, IntPtr.Zero, a.Left + 60, a.Top + 60, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); double k = Native.GetDpiForWindow(hwnd) / 96.0; // d'abord sur le bon écran, pour prendre sa mise à l'échelle
            int w = (int)Math.Min(a.Width * .92, wide * k), h = (int)Math.Min(a.Height * .92, high * k); Native.SetWindowPos(hwnd, IntPtr.Zero, Math.Min(a.Right - w, a.Left + (a.Width - w) / 2 + (int)(shift * k)), Math.Min(a.Bottom - h, a.Top + (a.Height - h) / 2 + (int)(shift * k)), w, h, Native.SWP_NOACTIVATE | 4);
            if (Full) WindowState = WindowState.Maximized; Opacity = Anim.On ? 0 : 1; Show(); Under(); Native.SetForegroundWindow(hwnd); Activate(); Beat(true);
            if (Anim.On) { drop.FadeIn(180); BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(180))); }
        }
        /// <summary>Garde le flou juste sous la fenêtre, et efface les widgets qu'elle recouvre.</summary>
        void Under()
        {
            if (drop == null || moving) return; moving = true;
            try
            {
                bool seen = IsVisible && WindowState != WindowState.Minimized; drop.Show(seen); if (!seen) { Widgets.Cover(this, null); return; }
                Native.GetWindowRect(hwnd, out var r); double k = Native.GetDpiForWindow(hwnd) / 96.0, edge = WindowState == WindowState.Maximized ? 0 : k;
                drop.Place(r); drop.SetShape(edge, edge, r.Width - 2 * edge, r.Height - 2 * edge, edge == 0 ? 0 : Round * k); Widgets.Cover(this, new System.Drawing.Rectangle(r.Left, r.Top, r.Width, r.Height));
            }
            finally { moving = false; }
        }
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m == 0x47 /*WM_WINDOWPOSCHANGED*/) Under();
            if (m == 0x24 /*WM_GETMINMAXINFO*/)
            {
                // Sans bordure de Windows, une fenêtre agrandie couvrirait la barre des tâches et le dock.
                var s = WinForms.Screen.FromHandle(h); int[] v = { s.WorkingArea.Width, s.WorkingArea.Height, s.WorkingArea.Left - s.Bounds.Left, s.WorkingArea.Top - s.Bounds.Top };
                for (int i = 0; i < 4; i++) Marshal.WriteInt32(l, 8 + 4 * i, v[i]);
            }
            return IntPtr.Zero;
        }
    }
}
