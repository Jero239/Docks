using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Docks
{
    /// <summary>Une vraie grande fenêtre en verre : une colonne à gauche, la page à droite. Elle reste ouverte quand on clique ailleurs.</summary>
    abstract class Pane : PanelWindow
    {
        const double Head = 48;
        protected readonly DockWindow dock; readonly string ids; IntPtr hwnd; Moves moves;
        readonly Border outer = new Border { BorderThickness = new Thickness(1) }, inner = new Lens { BorderThickness = new Thickness(1) }, side = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Metric.Side), Margin = new Thickness(Metric.Edge, Metric.Edge, 0, Metric.Edge) };
        /// <summary>Agrandie ou non, retenu d'une fois sur l'autre.</summary>
        protected abstract bool Full { get; set; }
        public IntPtr Handle => hwnd;

        protected Pane(DockWindow dock, string title, string id, string ids, double wide) : base(true)
        {
            this.dock = dock; this.ids = ids; side.Width = wide - Metric.Edge; Title = title; WindowStyle = WindowStyle.None; Thin.Dress(this); UseLayoutRounding = true; FontSize = 13; AutomationProperties.SetAutomationId(this, id);
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg"); side.SetResourceReference(Border.BackgroundProperty, "Card"); side.SetResourceReference(Border.BorderBrushProperty, "StrokeIn");
        }
        /// <param name="behind">Un décor, entre le verre et le contenu.</param>
        protected void Frame(UIElement column, UIElement page, UIElement behind = null)
        {
            side.Child = column;
            // Les trois ronds sont posés sur la colonne, qui commence en dessous.
            var root = new Grid(); var both = new DockPanel(); both.Children.Add(side); both.Children.Add(page); if (behind != null) root.Children.Add(behind); root.Children.Add(both); root.Children.Add(new Lights(this, ids) { Margin = new Thickness(Metric.Edge + 10, Metric.Edge + 8, 0, 0) });
            inner.Child = root; inner.SetResourceReference(Border.BackgroundProperty, "PageTint"); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke"); outer.Child = inner; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = Head, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
            StateChanged += (s, e) => { bool full = WindowState == WindowState.Maximized; if (WindowState != WindowState.Minimized && Full != full) { Full = full; Settings.Save(); } Beat(WindowState != WindowState.Minimized); };
            Closed += (s, e) => Beat(false); moves = new Moves(this, outer, inner, Metric.Window);
        }
        /// <summary>Sans panneau à gauche : tout est posé sur le décor. « Left » : la largeur de cette moitié.</summary>
        protected void Bare() { side.Background = side.BorderBrush = null; side.BorderThickness = side.Margin = new Thickness(0); }
        protected double Left_ { set { if (side.Width != value) side.Width = value; } }
        /// <summary>Les coins de ce fond suivent ceux de la fenêtre, carrés quand elle prend tout l'écran.</summary>
        protected void Round(Border b) => b.SetBinding(Border.CornerRadiusProperty, new System.Windows.Data.Binding("CornerRadius") { Source = inner });
        /// <summary>La ramène devant.</summary>
        protected void Come() => moves.Come();
        // Les pages partagées avec les panneaux ne la ferment pas.
        public override void Dismiss() { }

        /// <param name="shift">Décalée d'autant, pour ne pas couvrir la précédente.</param>
        protected void Appear(double wide, double high, double shift = 0, System.Windows.Forms.Screen on = null)
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); int square = 1; Native.DwmSetWindowAttribute(hwnd, 33 /*coins : les nôtres*/, ref square, 4);
            var drop = new Backdrop(hwnd, "PageTint"); drop.Wear(this); new WindowInteropHelper(this).Owner = drop.Hwnd; moves.Attach(hwnd, drop);
            var a = (on ?? dock.Screen).WorkingArea; Native.SetWindowPos(hwnd, IntPtr.Zero, a.Left + 60, a.Top + 60, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); double k = Native.GetDpiForWindow(hwnd) / 96.0; // d'abord sur le bon écran, pour prendre sa mise à l'échelle
            int w = (int)Math.Min(a.Width * .92, wide * k), h = (int)Math.Min(a.Height * .92, high * k); Native.SetWindowPos(hwnd, IntPtr.Zero, Math.Min(a.Right - w, a.Left + (a.Width - w) / 2 + (int)(shift * k)), Math.Min(a.Bottom - h, a.Top + (a.Height - h) / 2 + (int)(shift * k)), w, h, Native.SWP_NOACTIVATE | 4);
            if (Full) WindowState = WindowState.Maximized; Show(); Native.SetForegroundWindow(hwnd); Activate(); Beat(true); moves.Open();
        }
    }
}
