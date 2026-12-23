using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Docks
{
    /// <summary>Une annotation. Tout est en pixels de l'image, donc net à l'enregistrement quel que soit le zoom.</summary>
    abstract class Mark
    {
        public abstract void Draw(DrawingContext dc);
        protected static Pen Line(Color c, double w) { var p = new Pen(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
    }
    class Stroke : Mark
    {
        public readonly List<Point> Points = new List<Point>(); public Color Color; public double Width;
        public override void Draw(DrawingContext dc)
        {
            // Une seule forme : le surligneur ne s'assombrit pas là où il repasse sur lui-même. Courbes par les milieux, pour lisser la main.
            var g = new StreamGeometry(); var p = Points;
            using (var x = g.Open())
            {
                x.BeginFigure(p[0], false, false);
                for (int i = 1; i < p.Count - 1; i++) x.QuadraticBezierTo(p[i], new Point((p[i].X + p[i + 1].X) / 2, (p[i].Y + p[i + 1].Y) / 2), true, true);
                x.LineTo(p.Count == 1 ? p[0] + new Vector(.01, 0) : p[p.Count - 1], true, true);
            }
            dc.DrawGeometry(null, Line(Color, Width), g);
        }
    }
    class Arrow : Mark
    {
        public Point From, To; public Color Color; public double Width;
        public override void Draw(DrawingContext dc)
        {
            var v = To - From; if (v.Length < 1) return;
            v.Normalize(); double head = Math.Min(Width * 4.5, (To - From).Length); var n = new Vector(-v.Y, v.X); var neck = To - v * head;
            dc.DrawLine(Line(Color, Width), From, To - v * head * .8);
            var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(To, true, true); x.LineTo(neck + n * head * .55, true, true); x.LineTo(neck - n * head * .55, true, true); }
            dc.DrawGeometry(new SolidColorBrush(Color), Line(Color, Width * .5), g);
        }
    }
    class Frame : Mark
    {
        public Rect Area; public Color Color; public double Width;
        public override void Draw(DrawingContext dc) => dc.DrawRoundedRectangle(null, Line(Color, Width), Area, Width, Width);
    }
    class Words : Mark
    {
        public Point At; public string Text; public Color Color; public double Size;
        public static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        public override void Draw(DrawingContext dc) => dc.DrawText(new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, Size, new SolidColorBrush(Color), 1), At);
    }
    class Crop : Mark { public Rect Area; public override void Draw(DrawingContext dc) { } }
    class Blurred : Mark
    {
        readonly Rect area; readonly BitmapSource small;
        /// <summary>Moyenne de gros carrés, agrandie en douceur : les détails sont vraiment perdus, on ne peut pas les retrouver.</summary>
        public Blurred(BitmapSource image, Rect r)
        {
            area = r; int x0 = (int)r.X, y0 = (int)r.Y, w = (int)r.Width, h = (int)r.Height, n = Math.Max(12, Math.Min(w, h) / 9), cw = Math.Max(1, (int)Math.Round(w / (double)n)), ch = Math.Max(1, (int)Math.Round(h / (double)n));
            var src = new FormatConvertedBitmap(new CroppedBitmap(image, new Int32Rect(x0, y0, w, h)), PixelFormats.Bgr32, null, 0); var p = new byte[w * h * 4]; src.CopyPixels(p, w * 4, 0); var o = new byte[cw * ch * 4];
            for (int j = 0; j < ch; j++)
                for (int i = 0; i < cw; i++)
                {
                    int xa = i * w / cw, xb = Math.Max(xa + 1, (i + 1) * w / cw), ya = j * h / ch, yb = Math.Max(ya + 1, (j + 1) * h / ch); long b = 0, g = 0, d = 0, c = 0;
                    for (int y = ya; y < yb; y++) for (int x = xa; x < xb; x++) { int q = (y * w + x) * 4; b += p[q]; g += p[q + 1]; d += p[q + 2]; c++; }
                    int t = (j * cw + i) * 4; o[t] = (byte)(b / c); o[t + 1] = (byte)(g / c); o[t + 2] = (byte)(d / c);
                }
            small = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgr32, null, o, cw * 4); small.Freeze();
        }
        public override void Draw(DrawingContext dc) => dc.DrawImage(small, area);
    }

    /// <summary>L'image et ses annotations, à l'écran comme à l'enregistrement.</summary>
    class Paper : FrameworkElement
    {
        public readonly BitmapSource Image; public readonly List<Mark> Marks = new List<Mark>(), Undone = new List<Mark>(); public Mark Draft; public Rect? Select; public double Zoom = 1;
        public Paper(BitmapSource image) { Image = image; ClipToBounds = true; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
        public Rect View => Marks.OfType<Crop>().LastOrDefault()?.Area ?? new Rect(0, 0, Image.PixelWidth, Image.PixelHeight);

        protected override Size MeasureOverride(Size a) { var v = View; return new Size(v.Width * Zoom, v.Height * Zoom); }
        protected override void OnRender(DrawingContext dc)
        {
            var v = View; dc.PushTransform(new ScaleTransform(Zoom, Zoom)); dc.PushTransform(new TranslateTransform(-v.X, -v.Y)); Paint(dc); Draft?.Draw(dc);
            if (Select is Rect s) { dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(50, 10, 132, 255)), new Pen(Brushes.White, 3 / Zoom), s); dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(10, 132, 255)), 1.5 / Zoom), s); }
            dc.Pop(); dc.Pop();
        }
        void Paint(DrawingContext dc) { dc.DrawImage(Image, new Rect(0, 0, Image.PixelWidth, Image.PixelHeight)); foreach (var m in Marks) m.Draw(dc); }
        public Point Pixel(Point p) { var v = View; return new Point(Math.Max(v.Left, Math.Min(v.Right, v.X + p.X / Zoom)), Math.Max(v.Top, Math.Min(v.Bottom, v.Y + p.Y / Zoom))); }

        public BitmapSource Export()
        {
            var v = View; var d = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(d, BitmapScalingMode.HighQuality);
            using (var dc = d.RenderOpen()) { dc.PushTransform(new TranslateTransform(-v.X, -v.Y)); Paint(dc); }
            var b = new RenderTargetBitmap((int)v.Width, (int)v.Height, 96, 96, PixelFormats.Pbgra32); b.Render(d);
            var f = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0); f.Freeze(); return f;
        }
    }

    /// <summary>Fenêtre pour annoter une capture : dessiner, surligner, flécher, encadrer, écrire, flouter, recadrer.</summary>
    class Editor : Window
    {
        static readonly List<Editor> open = new List<Editor>();
        public static void Open(string path)
        {
            var e = open.FirstOrDefault(x => x.path == path); if (e != null) { if (e.WindowState == WindowState.Minimized) e.WindowState = WindowState.Normal; e.Activate(); return; }
            try { e = new Editor(path); } catch (Exception x) { Log.Write("Ouverture de " + path, x); return; }
            open.Add(e); e.Closed += (s, a) => { open.Remove(e); Shots.Free(); }; e.Start();
        }

        const string Suffix = " (modifié)";
        static readonly (string id, string glyph, string name)[] Tools =
        {
            ("pen", "\uE76D", "Dessiner"), ("marker", "\uE7E6", "Surligner"), ("arrow", "\uE72A", "Flèche"), ("box", "\uE739", "Encadrer"), ("text", "\uE8D2", "Écrire"), ("blur", "\uEB42", "Flouter"), ("crop", "\uE7A8", "Recadrer"),
        };
        static readonly (string hex, string name)[] Colors = { ("#FF3B30", "Rouge"), ("#FF9500", "Orange"), ("#FFCC00", "Jaune"), ("#34C759", "Vert"), ("#0A84FF", "Bleu"), ("#FFFFFF", "Blanc"), ("#000000", "Noir") };
        // Gardés d'une capture à l'autre.
        static string tool = "pen"; static Color color = Parse(Colors[0].hex); static double thick = 5;
        static Color Parse(string h) => (Color)ColorConverter.ConvertFromString(h);

        string path; bool dirty, force; Point start; readonly Paper paper; readonly Canvas over = new Canvas(); readonly Grid stage = new Grid(); readonly Border ask;
        readonly System.Windows.Controls.Primitives.ScrollBar roll = new System.Windows.Controls.Primitives.ScrollBar { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 4, 8), Visibility = Visibility.Collapsed, Cursor = Cursors.Arrow, Focusable = false };
        TextBox box; Button undo, redo, save, copy; readonly Dictionary<string, Button> tools = new Dictionary<string, Button>(); readonly Dictionary<Color, Border> dots = new Dictionary<Color, Border>();

        Editor(string file)
        {
            path = file; paper = new Paper(Shots.Load(file)); Rename();
            Title = "Docks"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; MinWidth = 860; MinHeight = 440; ShowActivated = true; UseLayoutRounding = true; FontSize = 13; AutomationProperties.SetAutomationId(this, "editor");
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg");

            var bar = new Border { Padding = new Thickness(12, 2, 12, 8), BorderThickness = new Thickness(0, 0, 0, 1) }; bar.SetResourceReference(Border.BorderBrushProperty, "Sep");
            var line = new DockPanel { LastChildFill = true }; bar.Child = line;
            Button Act(string glyph, string name, Action a) => Ui.Icon(glyph, name, a).With(b => b.Focusable = false);

            var left = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, glyph, name) in Tools) { var b = Act(glyph, name, () => Pick(id)); b.Width = 40; b.Height = 34; b.Margin = new Thickness(0, 0, 2, 0); AutomationProperties.SetAutomationId(b, "tool-" + id); if (id == "arrow") { var g = (TextBlock)b.Content; g.RenderTransformOrigin = new Point(.5, .5); g.RenderTransform = new RotateTransform(-45); } tools[id] = b; left.Children.Add(b); }
            DockPanel.SetDock(left, Dock.Left); line.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal };
            undo = Act("\uE7A7", "Annuler (Ctrl + Z)", Undo); redo = Act("\uE7A6", "Rétablir (Ctrl + Y)", Redo); right.Children.Add(undo); right.Children.Add(redo);
            copy = Ui.Pill("Copier", Copy); copy.Margin = new Thickness(8, 0, 8, 0); copy.Focusable = false; copy.MinWidth = 74; right.Children.Add(copy);
            save = Ui.Pill("Enregistrer", () => _ = Save(), "Accent"); save.Focusable = false; save.MinWidth = 104; right.Children.Add(save);
            DockPanel.SetDock(right, Dock.Right); line.Children.Add(right);

            var mid = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var (hex, name) in Colors)
            {
                var c = Parse(hex); var ring = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2), Child = new Ellipse { Width = 16, Height = 16, Fill = new SolidColorBrush(c), StrokeThickness = 1 }.With(e => e.SetResourceReference(Shape.StrokeProperty, "Sep")) };
                var b = new Button { Content = ring, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(1), MinHeight = 28, Focusable = false }; AutomationProperties.SetName(b, name); b.Click += (s, e) => { color = c; if (box != null) box.Foreground = new SolidColorBrush(c); Marked(); }; dots[c] = ring; mid.Children.Add(b);
            }
            var width = Ui.Slider("Épaisseur", 2, 16, thick, v => { thick = v; if (box != null) box.FontSize = TextSize; }); width.Width = 110; width.Focusable = false; width.VerticalAlignment = VerticalAlignment.Center; width.Margin = new Thickness(12, 0, 12, 0); mid.Children.Add(width);
            line.Children.Add(mid);

            // Demandé en fermant s'il reste des modifications.
            ask = new Border { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24), Padding = new Thickness(18, 12, 12, 12), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
            ask.SetResourceReference(Border.BackgroundProperty, "Page"); ask.SetResourceReference(Border.BorderBrushProperty, "Sep");
            var q = new StackPanel { Orientation = Orientation.Horizontal }; ask.Child = q; q.Children.Add(Ui.Text("Enregistrer les modifications ?", 13, true).With(t => t.Margin = new Thickness(0, 0, 18, 0)));
            foreach (var b in new[] { Ui.Pill("Ne pas enregistrer", () => { force = true; Close(); }), Ui.Pill("Annuler", () => ask.Visibility = Visibility.Collapsed), Ui.Pill("Enregistrer et fermer", async () => { if (await Save()) { force = true; Close(); } }, "Accent") }) { b.Margin = new Thickness(0, 0, 6, 0); q.Children.Add(b); }

            stage.Background = Brushes.Transparent; paper.HorizontalAlignment = HorizontalAlignment.Center; paper.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(paper, "paper");
            stage.Children.Add(paper); stage.Children.Add(over); stage.Children.Add(roll); stage.Children.Add(ask); AutomationProperties.SetAutomationId(roll, "roll");
            roll.ValueChanged += (s, e) => { Commit(); Place(); }; stage.MouseWheel += (s, e) => { if (roll.IsVisible && !stage.IsMouseCaptured) roll.Value -= e.Delta; }; stage.SizeChanged += (s, e) => { Commit(); Fit(); }; stage.ClipToBounds = true;
            var root = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar); root.Children.Add(stage); 
            // Barre de titre et bord : le même verre que le dock.
            var top = new Grid { Height = Head }; name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(150, 0, 150, 0); top.Children.Add(name);
            var win = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }; top.Children.Add(win);
            foreach (var (glyph, what, act) in new (string, string, Action)[] { ("\uE921", "Réduire", () => WindowState = WindowState.Minimized), ("\uE922", "Agrandir", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), ("\uE8BB", "Fermer", Close) })
            { var b = Ui.Icon(glyph, what, act, 10); b.Focusable = false; b.MinHeight = 26; b.Width = 38; WindowChrome.SetIsHitTestVisibleInChrome(b, true); win.Children.Add(b); }
            DockPanel.SetDock(top, Dock.Top); root.Children.Insert(0, top);
            inner.Child = root; inner.SetResourceReference(Border.BackgroundProperty, "PanelTint"); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke"); outer.Child = inner; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = Head, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
            StateChanged += (s, e) => { bool full = WindowState == WindowState.Maximized; outer.CornerRadius = new CornerRadius(full ? 0 : Round + 1); inner.CornerRadius = new CornerRadius(full ? 0 : Round); Under(); };
            Closed += (s, e) => { drop?.Show(false); drop?.Dispose(); drop = null; };


            // On peut commencer un trait un peu en dehors de l'image : il s'arrête au bord.
            stage.MouseLeftButtonDown += Down; stage.MouseMove += Moving; stage.MouseLeftButtonUp += Up; stage.LostMouseCapture += (s, e) => { paper.Draft = null; paper.Select = null; paper.InvalidateVisual(); };
            // En revenant d'une autre fenêtre par la barre de titre, rien n'aurait le clavier : ni Échap ni Ctrl + Z.
            Activated += (s, e) => Dispatcher.BeginInvoke(new Action(() => { if (!IsKeyboardFocusWithin) Keyboard.Focus(box ?? (IInputElement)this); }), DispatcherPriority.Input);
            PreviewKeyDown += Keys; Closing += (s, e) => { Commit(); if (dirty && !force) { e.Cancel = true; ask.Visibility = Visibility.Visible; } };
            Marked();
        }

        const double Head = 34, Round = 14;
        readonly TextBlock name = Ui.Text("", 12, true, "Fg2"); readonly Border outer = new Border { CornerRadius = new CornerRadius(Round + 1), BorderThickness = new Thickness(1) }, inner = new Border { CornerRadius = new CornerRadius(Round), BorderThickness = new Thickness(1) };
        Backdrop drop; IntPtr hwnd; bool moving;

        void Rename() => name.Text = Title = Path.GetFileNameWithoutExtension(path);

        /// <summary>Garde le flou juste sous la fenêtre, quand elle bouge, change de taille ou passe devant une autre.</summary>
        void Under()
        {
            if (drop == null || moving) return;
            moving = true;
            try
            {
                bool seen = IsVisible && WindowState != WindowState.Minimized; drop.Show(seen); if (!seen) return;
                Native.GetWindowRect(hwnd, out var r); double k = Native.GetDpiForWindow(hwnd) / 96.0, edge = WindowState == WindowState.Maximized ? 0 : k;
                drop.Place(r); drop.SetShape(edge, edge, r.Width - 2 * edge, r.Height - 2 * edge, edge == 0 ? 0 : Round * k);
            }
            finally { moving = false; }
        }
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m == 0x47 /*WM_WINDOWPOSCHANGED*/) Under();
            if (m == 0x24 /*WM_GETMINMAXINFO*/)
            {
                // Sans bordure de Windows, une fenêtre agrandie couvrirait la barre des tâches et le dock.
                var s = System.Windows.Forms.Screen.FromHandle(h); int[] v = { s.WorkingArea.Width, s.WorkingArea.Height, s.WorkingArea.Left - s.Bounds.Left, s.WorkingArea.Top - s.Bounds.Top };
                for (int i = 0; i < 4; i++) Marshal.WriteInt32(l, 8 + 4 * i, v[i]);
            }
            return IntPtr.Zero;
        }

        void Start()
        {
            var h = hwnd = new WindowInteropHelper(this).EnsureHandle(); int square = 1; Native.DwmSetWindowAttribute(h, 33 /*coins : les nôtres*/, ref square, 4); HwndSource.FromHwnd(h).AddHook(Hook);
            drop = new Backdrop(h); new WindowInteropHelper(this).Owner = drop.Hwnd;
            Native.GetCursorPos(out var p); var wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).WorkingArea;
            Native.SetWindowPos(h, IntPtr.Zero, wa.Left + 60, wa.Top + 60, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); double k = Native.GetDpiForWindow(h) / 96.0;
            int w = (int)Math.Min(wa.Width * .86, Math.Max(980 * k, paper.Image.PixelWidth + 80 * k)), hh = (int)Math.Min(wa.Height * .88, Math.Max(560 * k, paper.Image.PixelHeight + 150 * k));
            Native.SetWindowPos(h, IntPtr.Zero, wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - hh) / 2, w, hh, Native.SWP_NOACTIVATE | 4); Show(); Under(); Native.SetForegroundWindow(h); Activate(); Focus();
        }

        void Fit()
        {
            var v = paper.View; double dpi = PresentationSource.FromVisual(this) == null ? 1 : VisualTreeHelper.GetDpi(this).DpiScaleX;
            // Jamais plus grand que nature, sauf les toutes petites captures.
            double max = (v.Width < 600 && v.Height < 400 ? 2 : 1) / dpi; paper.Zoom = Math.Max(.02, Math.Min(max, Math.Min((stage.ActualWidth - 40) / v.Width, (stage.ActualHeight - 40) / v.Height)));
            // Une page entière serait minuscule : elle prend la largeur, et se fait défiler.
            double wide = Math.Min(max, (stage.ActualWidth - 60) / v.Width); bool tall = v.Height > v.Width * 1.5 && paper.Zoom < wide * .6; if (tall) paper.Zoom = Math.Max(.02, wide);
            roll.Visibility = tall ? Visibility.Visible : Visibility.Collapsed; roll.Maximum = tall ? Math.Max(0, v.Height * paper.Zoom + 40 - stage.ActualHeight) : 0; roll.ViewportSize = stage.ActualHeight; roll.LargeChange = stage.ActualHeight * .8; roll.SmallChange = 60; Place();
            paper.InvalidateMeasure(); paper.InvalidateVisual();
        }

        void Place() { bool tall = roll.Visibility == Visibility.Visible; paper.VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center; paper.Margin = tall ? new Thickness(0, 20 - roll.Value, 0, 0) : new Thickness(); }

        void Pick(string id) { Commit(); tool = id; Marked(); }
        void Marked()
        {
            foreach (var t in tools) { bool on = t.Key == tool; if (on) t.Value.SetResourceReference(BackgroundProperty, "Accent"); else t.Value.ClearValue(BackgroundProperty); var g = (TextBlock)t.Value.Content; if (on) g.Foreground = Brushes.White; else g.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); AutomationProperties.SetItemStatus(t.Value, on ? "choisi" : ""); }
            foreach (var d in dots) if (d.Key == color) d.Value.SetResourceReference(Border.BorderBrushProperty, "Accent"); else d.Value.BorderBrush = Brushes.Transparent;
            undo.IsEnabled = paper.Marks.Count > 0; redo.IsEnabled = paper.Undone.Count > 0; stage.Cursor = tool == "text" ? Cursors.IBeam : Cursors.Cross;
        }

        // ------------------------------------------------------------------ Dessin

        double Width_ => thick / paper.Zoom;
        double TextSize => 12 + thick * 3;

        void Down(object s, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject o && (ask.IsAncestorOf(o) || box != null && (o == box || box.IsAncestorOf(o)) || roll.IsAncestorOf(o))) return;
            bool writing = box != null; Commit(); var at = paper.Pixel(e.GetPosition(paper));
            if (tool == "text") { if (!writing) Write(e.GetPosition(stage), at); e.Handled = true; return; }
            start = at; stage.CaptureMouse();
            if (tool == "pen" || tool == "marker") { var k = new Stroke { Color = tool == "pen" ? color : Color.FromArgb(110, color.R, color.G, color.B), Width = Width_ * (tool == "pen" ? 1 : 4) }; k.Points.Add(at); paper.Draft = k; }
            paper.InvalidateVisual();
        }
        void Moving(object s, MouseEventArgs e)
        {
            if (!stage.IsMouseCaptured) return;
            var at = paper.Pixel(e.GetPosition(paper));
            if (paper.Draft is Stroke k) { if ((at - k.Points[k.Points.Count - 1]).Length * paper.Zoom >= 1.5) k.Points.Add(at); }
            else if (tool == "arrow") paper.Draft = new Arrow { From = start, To = at, Color = color, Width = Width_ };
            else if (tool == "box") paper.Draft = new Frame { Area = new Rect(start, at), Color = color, Width = Width_ };
            else paper.Select = Whole(new Rect(start, at));
            paper.InvalidateVisual();
        }
        void Up(object s, MouseButtonEventArgs e)
        {
            if (!stage.IsMouseCaptured) return;
            var d = paper.Draft; var r = paper.Select; stage.ReleaseMouseCapture();
            if (d != null) Add(d);
            else if (r is Rect a && a.Width >= 4 && a.Height >= 4) Add(tool == "blur" ? new Blurred(paper.Image, a) : (Mark)new Crop { Area = a });
        }
        static Rect Whole(Rect r) => new Rect(new Point(Math.Floor(r.Left), Math.Floor(r.Top)), new Point(Math.Floor(r.Right), Math.Floor(r.Bottom)));

        void Add(Mark m) { paper.Marks.Add(m); paper.Undone.Clear(); Changed(); }
        void Undo() { Commit(); Shift(paper.Marks, paper.Undone); }
        void Redo() { Commit(); Shift(paper.Undone, paper.Marks); }
        void Shift(List<Mark> a, List<Mark> b) { if (a.Count == 0) return; b.Add(a[a.Count - 1]); a.RemoveAt(a.Count - 1); Changed(); }
        void Changed() { dirty = paper.Marks.Count > 0; Fit(); Marked(); }

        void Write(Point screen, Point at)
        {
            box = new TextBox { AcceptsReturn = true, Background = Brushes.Transparent, Foreground = new SolidColorBrush(color), CaretBrush = new SolidColorBrush(color), FontFamily = Words.Face.FontFamily, FontWeight = FontWeights.SemiBold, FontSize = TextSize, Padding = new Thickness(0), BorderThickness = new Thickness(1), MinWidth = 40, Tag = at };
            box.SetResourceReference(Control.BorderBrushProperty, "Accent"); AutomationProperties.SetName(box, "Texte à écrire");
            // Le texte tombera là où il est écrit : la bordure et la marge interne du champ sont compensées.
            Canvas.SetLeft(box, screen.X - 3); Canvas.SetTop(box, screen.Y - 1); over.Children.Add(box); Dispatcher.BeginInvoke(new Action(() => box?.Focus()), DispatcherPriority.Input);
        }
        /// <summary>Pose le texte en cours sur l'image.</summary>
        void Commit()
        {
            if (box == null) return;
            var b = box; box = null; over.Children.Remove(b); Focus();
            if (b.Text.Trim() != "") Add(new Words { At = (Point)b.Tag, Text = b.Text.TrimEnd(), Color = ((SolidColorBrush)b.Foreground).Color, Size = b.FontSize / paper.Zoom });
        }

        // ------------------------------------------------------------------ Clavier, copie, enregistrement

        void Keys(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Key == Key.Escape) { if (box != null) { over.Children.Remove(box); box = null; Focus(); } else if (ask.IsVisible) ask.Visibility = Visibility.Collapsed; else Close(); }
            else if (e.Key == Key.Return && box != null && !shift) Commit();
            else if (ctrl && e.Key == Key.S) _ = Save();
            else if (ctrl && box != null) return; // le champ de texte garde ses propres raccourcis
            else if (ctrl && e.Key == Key.C) Copy();
            else if (ctrl && (e.Key == Key.Y || e.Key == Key.Z && shift)) Redo();
            else if (ctrl && e.Key == Key.Z) Undo();
            else return;
            e.Handled = true;
        }

        async void Said(Button b, string done) { var was = b.Tag as string ?? (string)b.Content; b.Tag = was; b.Content = done; await Task.Delay(1500); b.Content = was; }
        void Copy() { Commit(); Said(copy, Shots.Copy(paper.Export()) ? "Copié" : "Réessaie"); }
        async Task<bool> Save()
        {
            Commit();
            try
            {
                var n = Path.GetFileNameWithoutExtension(path); var to = Path.Combine(Path.GetDirectoryName(path), (n.EndsWith(Suffix) ? n : n + Suffix) + ".png"); var old = path;
                await Shots.Save(paper.Export(), to); path = to; Rename(); dirty = false; if (Settings.Current.Captures) Shelf.Replace(old, to); Said(save, "Enregistré"); return true;
            }
            catch (Exception e) { Log.Write("Enregistrement de " + path, e); Said(save, "Échec"); return false; }
        }
    }
}
