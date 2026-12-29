using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Panneau de verre qui s'ouvre à gauche du dock. Se ferme par Échap ou en cliquant ailleurs.</summary>
    class PanelWindow : Window
    {
        readonly Backdrop backdrop;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly Border card, rim; double round = Metric.Panel;
        Delegate built; Func<PanelWindow, UIElement> built_ /*la page affichée*/; bool closing;
        int right, centerY; bool alone; System.Drawing.Rectangle area; double scale = 1;
        IntPtr hwnd;

        bool hold;
        /// <summary>Garde le panneau ouvert pendant qu'on en fait glisser un fichier vers une autre fenêtre.</summary>
        public bool Hold { get => hold; set { hold = value; if (value) return; if (closing) End(); else if (!IsActive) Dismiss(); } }

        /// <summary>On vient de déposer quelque chose dans le panneau : il reste ouvert.</summary>
        public bool Caught;
        [System.Runtime.InteropServices.DllImport("user32")] static extern short GetAsyncKeyState(int k);
        /// <summary>Un clic ailleurs ferme le panneau, mais au relâchement : on peut être en train de lui apporter un fichier.</summary>
        async void Leaving()
        {
            bool Down() => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0; bool Front() => Native.GetForegroundWindow() == hwnd;
            do
            {
                Caught = false; while (!closing && Down()) await System.Threading.Tasks.Task.Delay(30);
                await System.Threading.Tasks.Task.Delay(60); if (closing || Hold || Front()) return; // le temps que le dépôt arrive
                if (!Caught) { Dismiss(); return; }
                // Windows refuse parfois de rendre le premier plan au panneau : il ne saurait alors rien du clic suivant, qu'on guette donc ici.
                Native.SetForegroundWindow(hwnd); Activate(); while (!closing && !Front() && !Down()) await System.Threading.Tasks.Task.Delay(30);
            } while (!closing && !Front());
        }

        /// <summary>Un menu là où se trouve la souris.</summary>
        public static void AtMouse(Func<PanelWindow, UIElement> build)
        {
            Native.GetCursorPos(out var p); var a = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).WorkingArea; var w = new PanelWindow { corner = p };
            var h = new WindowInteropHelper(w).EnsureHandle(); Native.SetWindowPos(h, IntPtr.Zero, p.X, p.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); w.Open(build, p.X, p.Y, a, Native.GetDpiForWindow(h) / 96.0);
        }
        POINT? corner;

        /// <summary>Appelé deux fois par seconde tant que le panneau est ouvert.</summary>
        public event Action Refresh;

        /// <summary>Pour une fenêtre qui reçoit les mêmes pages, avec sa propre allure.</summary>
        protected PanelWindow(bool free) { timer.Tick += (s, e) => Refresh?.Invoke(); }
        protected void Beat(bool on) { if (on) timer.Start(); else timer.Stop(); }
        protected void Forget() => Refresh = null;

        public PanelWindow() : this(false)
        {
            backdrop = new Backdrop();
            Title = "Docks"; WindowStyle = WindowStyle.None; Thin.Dress(this); Topmost = true;
            ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; FontSize = 13;
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg");
            (rim, card) = Metric.Glass("PanelTint", Metric.Panel, new Thickness(Metric.Gap)); Content = rim;
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(card, KeyboardNavigationMode.Cycle);
            new WindowInteropHelper(this).Owner = backdrop.Hwnd; backdrop.Wear(this);
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
            };
            SizeChanged += (s, e) => Place();
            Deactivated += (s, e) => { if (Hold) return; if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) Leaving(); else Dismiss(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); } };
        }

        /// <summary>Au-dessus d'une case d'un dock du bas, au lieu d'à gauche de celui de droite.</summary>
        public void Over(int x, int bottom) => over = (x, bottom);
        (int x, int bottom)? over;

        public bool IsMenuOf(Delegate b) => built != null && built.Method != b.Method;

        /// <param name="alone">Au milieu de l'écran au lieu d'à côté du dock.</param>
        public void Open(Func<PanelWindow, UIElement> build, int right, int centerY, System.Drawing.Rectangle area, double scale, bool alone = false)
        {
            built = built_ = build; this.right = right; this.centerY = centerY; this.area = area; this.scale = scale; this.alone = alone;
            MaxHeight = area.Height / scale - 16;
            // Placée d'emblée sur le bon écran, pour prendre sa mise à l'échelle.
            var h = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowPos(h, IntPtr.Zero, right - 340, centerY, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4);
            if (over is (_, int low)) MaxHeight = (low - area.Top) / scale - 8;
            if (alone) { this.scale = scale = Native.GetDpiForWindow(h) / 96.0; MaxHeight = area.Height * .75 / scale; }
            card.Child = build(this); Shape(); LayoutUpdated += (s, e) => Scatter(); Stir(900);
            Opacity = Anim.On ? 0 : 1; if (Anim.On) SetValue(Shift, 16.0);
            Show(); Place(); backdrop.Show(true);
            if (Anim.On)
            {
                backdrop.FadeIn(140); BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140))); BeginAnimation(Shift, new DoubleAnimation(0, TimeSpan.FromMilliseconds(320)) { EasingFunction = Anim.Out });
                Anim.Cascade(card.Child, over == null && !alone && corner == null ? 12 : 0, over != null ? 12 : alone ? -8 : 0);
            }
            Native.SetForegroundWindow(hwnd); Activate();
            timer.Start();
        }

        /// <summary>Un menu a des marges et des coins plus petits qu'un panneau.</summary>
        void Shape()
        {
            var tag = (card.Child as FrameworkElement)?.Tag as string; bool menu = tag == Metric.IsMenu; round = menu ? Metric.Menu : tag == Metric.IsBoard ? Metric.Board : Metric.Panel;
            card.CornerRadius = new CornerRadius(round); rim.CornerRadius = new CornerRadius(round + 1); card.Padding = new Thickness(menu ? Metric.MenuGap : Metric.Gap);
        }
        public virtual void Replace(UIElement content) { Stones = null; Whole(); card.Child = content; Shape(); Anim.Grow(content as FrameworkElement, .95, 260); }
        /// <summary>Change de page ; l'ancienne cesse d'être actualisée.</summary>
        public virtual void Navigate(Func<PanelWindow, UIElement> build) 
        {
            built_ = build; bool from = IsPage(card.Child); Refresh = null; Stones = null; card.Child = build(this); Shape(); if (Stones == null) Whole(); else Stir(700); bool to = IsPage(card.Child); Anim.Enter(card.Child as FrameworkElement, to ? 26 : from ? -26 : 0, to || from ? 0 : 8);
        }
        /// <summary>Marque une page où l'on entre : elle arrive de la droite, et celle d'avant revient de la gauche.</summary>
        public const string Deep = "page"; static bool IsPage(UIElement e) => (e as FrameworkElement)?.Tag as string == Deep;

        /// <summary>Les morceaux de verre séparés de cette page, dans la fenêtre. Elle seule sait où ils sont ; rien pour un panneau d'une pièce.</summary>
        public Func<List<(Rect at, double round)>> Stones; Pebble[] laid; DateTime until; bool stirring;
        /// <summary>Le verre suit ses blocs image par image pendant ce temps, puis seulement quand la page change.</summary>
        void Stir(int ms)
        {
            if (Stones == null) return; until = DateTime.UtcNow.AddMilliseconds(ms); if (stirring) return; stirring = true; EventHandler step = null;
            step = (s, e) => { Scatter(); if (DateTime.UtcNow > until || closing) { stirring = false; CompositionTarget.Rendering -= step; } }; CompositionTarget.Rendering += step;
        }
        void Scatter()
        {
            if (Stones == null || closing || hwnd == IntPtr.Zero || !IsVisible) return; if (!backdrop.Splits) { if (laid != null) { Whole(); Navigate(built_); } return; }
            var l = Stones().Take(Prism.Most).Select(x => new Pebble { X = (float)(x.at.X * scale), Y = (float)(x.at.Y * scale), W = (float)(x.at.Width * scale), H = (float)(x.at.Height * scale), R = (float)(Math.Min(x.round, Math.Min(x.at.Width, x.at.Height) / 2) * scale) }).ToArray();
            if (laid != null && laid.SequenceEqual(l)) return; backdrop.Split(l);
            if (laid == null) { rim.BorderBrush = card.BorderBrush = Brushes.Transparent; card.Resources["Card"] = Brushes.Transparent; } laid = l;
        }
        void Whole() { if (laid == null) return; laid = null; backdrop.Split(null); rim.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); card.SetResourceReference(Border.BorderBrushProperty, "Stroke"); card.Resources.Remove("Card"); }

        // De combien le panneau est encore décalé vers ce qui l'a ouvert, quand il arrive ou s'en va.
        static readonly DependencyProperty Shift = DependencyProperty.Register("Shift", typeof(double), typeof(PanelWindow), new PropertyMetadata(0.0, (o, e) => ((PanelWindow)o).Place()));


        /// <summary>Où commencer à droite si le panneau ne tient pas à gauche.</summary>
        public void Turn(int left) { other = left; Place(); }
        int? other;

        /// <summary>Le haut reste où il est quand le contenu grandit : pendant qu'on modifie les blocs, rien ne doit bouger sous la souris.</summary>
        public bool Steady; int top;
        void Place()
        {
            if (hwnd == IntPtr.Zero || ActualWidth < 1) return;
            int w = (int)Math.Ceiling(ActualWidth * scale), h = (int)Math.Ceiling(ActualHeight * scale), m = (int)(8 * scale);
            var r = new RECT { Left = right - w, Top = Math.Max(area.Top + m, Math.Min(area.Bottom - m - h, Steady ? top : centerY - h / 2)) }; top = r.Top;
            if (alone) { r.Left = area.Left + (area.Width - w) / 2; r.Top = area.Top + area.Height / 5; } // au milieu, et sans bouger quand la liste s'allonge
            if (over is (int x, int bottom)) { r.Left = Math.Max(area.Left + m, Math.Min(area.Right - m - w, x - w / 2)); r.Top = Math.Max(area.Top + m, bottom - h); }
            if (corner is POINT c) { r.Left = c.X + w > area.Right - m ? Math.Max(area.Left + m, c.X - w) : c.X; r.Top = Math.Max(area.Top + m, Math.Min(area.Bottom - m - h, c.Y)); }
            if (other is int o && r.Left < area.Left + m) r.Left = Math.Min(o, area.Right - m - w);
            int off = (int)Math.Round((double)GetValue(Shift) * scale); if (over != null) r.Top += off; else if (alone || corner != null) r.Top -= off; else r.Left += other != null && r.Left >= other ? -off : off;
            r.Right = r.Left + w; r.Bottom = r.Top + h;
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, r.Left, r.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            backdrop.Place(r); if (!closing) Widgets.Cover(this, new System.Drawing.Rectangle(r.Left, r.Top, w, h));
            backdrop.SetShape(scale, scale, w - 2 * scale, h - 2 * scale, round * scale);
        }

        public virtual void Dismiss()
        {
            if (closing) return;
            closing = true; timer.Stop(); Widgets.Cover(this, null); Leaves?.Invoke(); if (!Anim.On || !IsVisible) { End(); return; }
            // Il ne compte déjà plus : il ne reste que son image, qui s'efface.
            leaving.Add(this); IsHitTestVisible = false; Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE);
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)); a.CurrentTimeInvalidated += (s, e) => { if (!ended) backdrop.SetOpacity(Opacity); }; a.Completed += (s, e) => End(); BeginAnimation(OpacityProperty, a); BeginAnimation(Shift, new DoubleAnimation(10, TimeSpan.FromMilliseconds(130)) { EasingFunction = Anim.In });
        }
        /// <summary>Le panneau vient d'être fermé ; il finit peut-être de s'effacer.</summary>
        public event Action Leaves; bool ended; static readonly System.Collections.Generic.List<PanelWindow> leaving = new System.Collections.Generic.List<PanelWindow>();
        void End()
        {
            if (ended) return;
            // On glisse encore quelque chose qui en vient : fermée pour de bon, elle ne dirait plus quand le déposer. Elle reste, invisible.
            if (hold) { BeginAnimation(OpacityProperty, null); Opacity = 0; string none = null; Thin.Cut(hwnd, ref none); backdrop.Show(false); Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TRANSPARENT); return; }
            ended = true; leaving.Remove(this); backdrop.Show(false); Close(); backdrop.Dispose(); }
        /// <summary>Avant une capture : rien ne doit être encore en train de s'effacer.</summary>
        public static void Vanish() { foreach (var p in leaving.ToArray()) p.End(); }
    }

    /// <summary>Petites briques communes à tous les panneaux.</summary>
    static class Ui
    {
        public const double Wide = 300;

        public static StackPanel Stack(params UIElement[] c) { var s = new StackPanel(); foreach (var e in c) if (e != null) s.Children.Add(e); return s; }

        public static TextBlock Text(string t, double size = 13, bool bold = false, string color = "Fg")
        {
            var b = new TextBlock { Text = t, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            if (bold) b.FontWeight = FontWeights.SemiBold;
            b.SetResourceReference(TextBlock.ForegroundProperty, color); return b;
        }
        public static TextBlock Wrap(string t, string color = "Fg2") => Text(t, 12, false, color).With(b => { b.TextWrapping = TextWrapping.Wrap; b.TextTrimming = TextTrimming.None; b.Margin = new Thickness(8, 2, 8, 6); });
        public static TextBlock Head(string t) => Text(t, 12, true, "Fg2").With(b => b.Margin = new Thickness(8, 10, 8, 4));
        /// <summary>Le titre d'un panneau. Dans une page où l'on est entré, il se met à droite du bouton de retour.</summary>
        public static TextBlock Title(string t, double less = 0) => Text(t, 15, true).With(b =>
        {
            b.Margin = new Thickness(8 - less, 2, 8, 8 - less);
            b.Loaded += (s, e) => { for (DependencyObject o = b; o != null; o = VisualTreeHelper.GetParent(o)) if (o is FrameworkElement f && f.Tag as string == PanelWindow.Deep) { b.Margin = new Thickness(38 - less, 0, 8, 8 - less); b.Padding = new Thickness(0, 4, 0, 4); return; } };
        });

        public static TextBlock Glyph(string g, double size = 15, string color = "Fg")
        {
            var b = new TextBlock { Text = g, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            b.SetResourceReference(TextBlock.FontFamilyProperty, "Glyphs"); b.SetResourceReference(TextBlock.ForegroundProperty, color); return b;
        }
        public static Border Line() { var b = new Border { Height = 1, Margin = new Thickness(8, 6, 8, 6) }; b.SetResourceReference(Border.BackgroundProperty, "Sep"); return b; }

        /// <summary>Ligne : symbole, texte, et élément facultatif à droite.</summary>
        public static Button Row(string glyph, string text, Action click, UIElement tail = null, string glyphColor = "Fg")
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (glyph != null) g.Children.Add(Glyph(glyph, 15, glyphColor).With(x => x.Margin = new Thickness(0, 0, 10, 0)));
            var t = Text(text); Grid.SetColumn(t, 1); g.Children.Add(t);
            if (tail != null) { Grid.SetColumn(tail, 2); g.Children.Add(tail); }
            var b = new Button { Content = g, Style = (Style)Application.Current.Resources["Row"] };
            AutomationProperties.SetName(b, text);
            b.Click += (s, e) => click(); return b;
        }

        public static Button Pill(string text, Action click, string color = null)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.Resources["Pill"] };
            if (color != null) { b.SetResourceReference(Control.BackgroundProperty, color); b.Foreground = Brushes.White; }
            b.Click += (s, e) => click(); return b;
        }
        public static Button Icon(string glyph, string name, Action click, double size = 15)
        {
            var b = new Button { Content = Glyph(glyph, size), Style = (Style)Application.Current.Resources["Icon"] };
            AutomationProperties.SetName(b, name); b.Click += (s, e) => click(); return b;
        }
        /// <summary>Un grand bloc : le symbole en haut à gauche, les mots en bas.</summary>
        public static Grid Corners(FrameworkElement sign, FrameworkElement texts)
        {
            sign.Width = sign.Height = 52; if (sign is Border b) b.CornerRadius = new CornerRadius(26); sign.HorizontalAlignment = HorizontalAlignment.Left; sign.VerticalAlignment = VerticalAlignment.Top; sign.Margin = new Thickness(0); texts.VerticalAlignment = VerticalAlignment.Bottom; texts.Margin = new Thickness(0);
            return new Grid { Margin = new Thickness(14), Children = { sign, texts } };
        }
        /// <summary>La petite croix grise qui ferme ou retire un élément.</summary>
        public static Button Cross(string name, Action click)
        {
            var b = new Button { Content = Glyph("\uE711", 8, "Fg2"), Style = (Style)Application.Current.Resources["Icon"], Width = 20, Height = 20, MinHeight = 20, VerticalAlignment = VerticalAlignment.Center }; b.SetResourceReference(Control.BackgroundProperty, "Fill");
            AutomationProperties.SetName(b, name); b.Click += (s, e) => click(); return b;
        }
        /// <summary>Les boutons d'une barre d'outils qui vont ensemble, dans une seule gélule.</summary>
        public static FrameworkElement Bunch(params Button[] all)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var b in all) { b.Margin = new Thickness(0); s.Children.Add(b); }
            var c = new Capsule { Child = s, Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center }; c.SetResourceReference(Border.BackgroundProperty, "Fill"); return c;
        }

        public static CheckBox Switch(string text, bool on, Action<bool> set, bool strong = false)
        {
            var c = new CheckBox { Content = strong ? Title(text, 8) : Text(text), IsChecked = on };
            AutomationProperties.SetName(c, text);
            c.Click += (s, e) => set(c.IsChecked == true); return c;
        }

        public static Slider Slider(string name, double min, double max, double v, Action<double> set)
        {
            var s = new Slider { Minimum = min, Maximum = max, Value = v, Margin = new Thickness(8, 4, 8, 8), SmallChange = (max - min) / 50, LargeChange = (max - min) / 10 };
            AutomationProperties.SetName(s, name);
            s.ValueChanged += (o, e) => set(e.NewValue);
            s.MouseWheel += (o, e) => { s.Value += Math.Sign(e.Delta) * s.SmallChange; e.Handled = true; };
            return s;
        }

        /// <summary>Le même curseur, sans marge, avec si besoin un symbole ou un bouton devant.</summary>
        public static Slider Level(string name, double min, double max, double v, Action<double> set) => Slider(name, min, max, v, set).With(s => s.Margin = new Thickness(0));
        public static UIElement Before(FrameworkElement sign, Slider s) { sign.Width = 26; sign.Margin = new Thickness(-5, 0, 5, 0); return new DockPanel { Children = { sign, s } }; }

        public static UIElement Menu(PanelWindow w, params (string text, Action run)[] items)
        {
            var s = new StackPanel { MinWidth = 200, MaxWidth = 320 };
            // Un groupe vide ne laisse pas deux traits de suite, ni un trait au bord.
            var l = items.Where((x, i) => x.text != null || i > 0 && items[i - 1].text != null && items.Skip(i).Any(y => y.text != null) && items.Take(i).Any(y => y.text != null));
            foreach (var (text, run) in l)
                s.Children.Add(text == null ? (UIElement)Line() : Row(null, text, () => { w.Dismiss(); run(); }));
            return AsMenu(s);
        }
        /// <summary>La coche de ce qui est choisi, à droite de sa ligne.</summary>
        public static UIElement Tick(bool on) => on ? Glyph("\uE73E", 13, "Link") : null;
        /// <summary>Donne à des lignes l'allure d'un menu : la ligne survolée est bleue, son texte et son symbole blancs.</summary>
        public static StackPanel AsMenu(StackPanel s)
        {
            s.Tag = Metric.IsMenu;
            foreach (var c in s.Children)
            {
                if (c is Border line) { line.Margin = new Thickness(10, 5, 10, 5); continue; } if (!(c is Button b)) continue;
                b.Style = (Style)Application.Current.Resources["Item"]; void Lit() { foreach (var k in new[] { "Fg", "Fg2" }) if (b.IsMouseOver || b.IsKeyboardFocused) b.Resources[k] = Brushes.White; else b.Resources.Remove(k); }
                b.MouseEnter += (o, e) => { b.Focus(); Lit(); }; b.MouseLeave += (o, e) => { Keyboard.Focus(Window.GetWindow(b)); Lit(); }; b.IsKeyboardFocusedChanged += (o, e) => Lit();
            }
            return s;
        }

        public static UIElement Confirm(PanelWindow w, string title, string detail, string yes, Action run)
        {
            var g = new Grid { Margin = new Thickness(8, 8, 8, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var no = Pill("Annuler", w.Dismiss); var ok = Pill(yes, () => { w.Dismiss(); run(); }, "Red"); Grid.SetColumn(ok, 2);
            no.Loaded += async (s, e) => { no.Focus(); await System.Threading.Tasks.Task.Delay(450); System.Windows.Documents.AdornerLayer.GetAdornerLayer(no)?.Update(); }; // l'anneau, posé pendant l'arrivée du panneau, se remet sur le bouton
            g.Children.Add(no); g.Children.Add(ok);
            return Stack(Title(title), Wrap(detail), g).With(s => s.Width = Wide);
        }
    }
}
