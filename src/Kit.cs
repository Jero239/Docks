using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace Docks
{
    /// <summary>Les mesures du style, les mêmes partout. Les règles sont dans docs/STYLE.md.</summary>
    static class Metric
    {
        // Rayons concentriques : celui du dedans est celui du dehors moins la marge.
        public const double Window = 20, Side = 14, Edge = 6;
        public const double Panel = 22, Gap = 10, Card = 12;
        /// <summary>Le panneau Paramètres et ses blocs, plus ronds.</summary>
        public const double Board = 28, Tile = 18; public const string IsBoard = "board";
        public const double Menu = 13, MenuGap = 5, Row = 8;
        /// <summary>Marque un contenu qui est un menu : marges et coins plus petits.</summary>
        public const string IsMenu = "menu";

        /// <summary>Le verre d'une fenêtre : un trait clair dedans, un trait sombre dehors.</summary>
        public static (Border outer, Border inner) Glass(string tint, double round, Thickness pad)
        {
            var inner = new Lens { CornerRadius = new CornerRadius(round), BorderThickness = new Thickness(1), Padding = pad }; inner.SetResourceReference(Border.BackgroundProperty, tint); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var outer = new Border { CornerRadius = new CornerRadius(round + 1), BorderThickness = new Thickness(1), Child = inner }; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); return (outer, inner);
        }
    }

    /// <summary>Un fond en gélule : ses coins suivent sa hauteur, sans dépasser « Most » pour les grandes cases.</summary>
    class Capsule : Border
    {
        public double Most { get; set; } = 16;
        protected override Size ArrangeOverride(Size s)
        {
            double r = Math.Min(Most, Math.Min(s.Width, s.Height) / 2); if (Math.Abs(CornerRadius.TopLeft - r) > .1) CornerRadius = new CornerRadius(r);
            return base.ArrangeOverride(s);
        }
    }

    /// <summary>Les trois boutons d'une fenêtre, en haut à gauche : fermer, réduire, agrandir. Les signes viennent au survol ; tout gris quand elle n'est pas devant.</summary>
    class Lights : StackPanel
    {
        readonly List<(Ellipse dot, TextBlock sign, string color)> all = new List<(Ellipse, TextBlock, string)>(); readonly Window win;
        public Lights(Window w, string ids)
        {
            win = w; Orientation = Orientation.Horizontal; HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top; Background = Brushes.Transparent; WindowChrome.SetIsHitTestVisibleInChrome(this, true);
            Add("\uE711", "Fermer", "close", "#FF5F57", w.Close); Add("\uE738", "Réduire", "min", "#FEBC2E", () => SystemCommands.MinimizeWindow(w)); Add("\uE710", "Agrandir", "max", "#28C840", () => { if (w.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(w); else SystemCommands.MaximizeWindow(w); });
            MouseEnter += (s, e) => Show(); MouseLeave += (s, e) => Show(); w.Activated += (s, e) => Show(); w.Deactivated += (s, e) => Show(); Show();
            void Add(string glyph, string name, string id, string color, Action run)
            {
                var dot = new Ellipse { Width = 14, Height = 14, StrokeThickness = .5, Stroke = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)) }; var sign = Ui.Glyph(glyph, 8); sign.Foreground = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)); sign.FontWeight = FontWeights.Bold;
                var g = new Grid { Width = 23, Height = 24, Background = Brushes.Transparent }; g.Children.Add(dot); g.Children.Add(sign);
                var b = new Button { Content = g, Style = (Style)Application.Current.Resources["Bare"], Focusable = false }; AutomationProperties.SetName(b, name); if (ids != null) AutomationProperties.SetAutomationId(b, ids + id); b.Click += (s, e) => run(); all.Add((dot, sign, color)); Children.Add(b);
            }
        }
        void Show()
        {
            bool over = IsMouseOver, lit = over || win.IsActive || !win.IsLoaded;
            foreach (var (dot, sign, color) in all) { if (lit) dot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); else dot.SetResourceReference(Shape.FillProperty, "Track"); sign.Opacity = over ? 1 : 0; }
        }
    }

    /// <summary>Un choix parmi quelques mots, dans une seule gélule : la plaque claire glisse sous celui qu'on prend.</summary>
    class Segments : Grid
    {
        readonly Capsule plate = new Capsule { HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = new TranslateTransform() }; readonly List<Button> all = new List<Button>(); int at = -1;
        /// <param name="say">Le nom lu pour chaque choix, et son identifiant.</param>
        public Segments(IEnumerable<string> names, int now, Action<int> pick, Func<string, (string name, string id)> say, double pad = 14, bool even = false)
        {
            var back = new Capsule(); back.SetResourceReference(Border.BackgroundProperty, "Fill"); plate.SetResourceReference(Border.BackgroundProperty, "Plate"); plate.Margin = new Thickness(2); HorizontalAlignment = even ? HorizontalAlignment.Stretch : HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center; Height = 30;
            Panel row = even ? new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 } : (Panel)new StackPanel { Orientation = Orientation.Horizontal }; row.Margin = new Thickness(2); Children.Add(back); Children.Add(plate); Children.Add(row);
            foreach (var n in names)
            {
                int me = all.Count; var t = Ui.Text(n); t.HorizontalAlignment = HorizontalAlignment.Center; var b = new Button { Content = t, Style = (Style)Application.Current.Resources["Bare"], Padding = new Thickness(pad, 0, pad, 1), MinWidth = 46 };
                var (name, id) = say(n); AutomationProperties.SetName(b, name); if (id != null) AutomationProperties.SetAutomationId(b, id); b.Click += (s, e) => { if (at == me) return; Mark(me); Slide(true); pick(me); }; all.Add(b); row.Children.Add(b);
            }
            Mark(now); SizeChanged += (s, e) => Slide(false); Loaded += (s, e) => Slide(false);
        }
        /// <summary>Le choix qui se trouve sous un point, ou -1.</summary>
        public int Under(Point p) => all.FindIndex(b => new Rect(b.TranslatePoint(new Point(), this), b.RenderSize).Contains(p));
        /// <summary>Entoure un choix sur lequel on peut déposer ; -1 : aucun.</summary>
        public void Offer(int i) { for (int n = 0; n < all.Count; n++) if (n == i) all[n].SetResourceReference(BackgroundProperty, "FillHover"); else all[n].ClearValue(BackgroundProperty); }
        void Mark(int i)
        {
            at = i; for (int n = 0; n < all.Count; n++) { AutomationProperties.SetItemStatus(all[n], n == i ? "activé" : "désactivé"); ((TextBlock)all[n].Content).FontWeight = n == i ? FontWeights.SemiBold : FontWeights.Normal; }
        }
        void Slide(bool smooth)
        {
            if (at < 0 || at >= all.Count) { plate.Visibility = Visibility.Hidden; return; } plate.Visibility = Visibility.Visible; if (!IsLoaded) return; UpdateLayout();
            var b = all[at]; double x = b.TranslatePoint(new Point(), this).X - 2, w = b.ActualWidth; var to = (TranslateTransform)plate.RenderTransform; if (w < 1) return;
            if (!smooth || !Anim.On || double.IsNaN(plate.Width)) { to.BeginAnimation(TranslateTransform.XProperty, null); plate.BeginAnimation(WidthProperty, null); to.X = x; plate.Width = w; return; }
            to.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(280)) { EasingFunction = Anim.Out }); plate.BeginAnimation(WidthProperty, new DoubleAnimation(w, TimeSpan.FromMilliseconds(280)) { EasingFunction = Anim.Out });
        }
    }

    /// <summary>Un bouton du panneau Paramètres : tout le bloc est coloré quand il est actif. En large, le rond est coloré, avec le titre et l'état à droite ; en grand, ils sont en bas.</summary>
    class Slab : Button
    {
        readonly TextBlock glyph, label, state; readonly bool wide; string was;
        public Slab(string sign, string name, string text, string id, Action click, bool wide = false, double round = Metric.Tile, bool big = false)
        {
            this.wide = wide; Style = (Style)Application.Current.Resources["Slab"]; Tag = new CornerRadius(round); glyph = Ui.Glyph(sign, big ? 22 : wide ? 16 : 20); label = Ui.Text(text, big ? 15 : wide ? 13 : 11, wide);
            if (wide)
            {
                state = Ui.Text("", 12, false, "Fg2"); state.Visibility = Visibility.Collapsed; var dot = Rond = new System.Windows.Controls.Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Child = glyph, Margin = new Thickness(12, 0, 10, 0) };
                var texts = Ui.Stack(label, state); texts.VerticalAlignment = VerticalAlignment.Center; texts.Margin = new Thickness(0, 0, 8, 0); HorizontalContentAlignment = HorizontalAlignment.Stretch;
                if (!big) Content = new DockPanel { Children = { dot, texts } };
                else { VerticalContentAlignment = VerticalAlignment.Stretch; Content = Ui.Corners(dot, texts); }
            }
            else { label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(4, 6, 4, 0); Content = Ui.Stack(glyph, label); }
            AutomationProperties.SetName(this, name); if (id != null) AutomationProperties.SetAutomationId(this, id); Click += (s, e) => click(); was = "?"; Active(null);
        }
        readonly System.Windows.Controls.Border Rond;
        public string Sign { set => glyph.Text = value; }
        public string Label { set => label.Text = value; }
        public string State { set { if (state == null) return; state.Text = value; state.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible; } }
        public void Active(string color)
        {
            if (color == was) return; if (IsLoaded) Anim.Pop(glyph); was = color;
            if (wide) Rond.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, color ?? "Fill"); else SetResourceReference(BackgroundProperty, color ?? "Card");
            if (wide) SetResourceReference(BackgroundProperty, "Card");
            foreach (var t in wide ? new[] { glyph } : new[] { glyph, label }) if (color == null) t.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); else t.Foreground = Brushes.White;
            AutomationProperties.SetItemStatus(this, color == null ? "désactivé" : "activé");
        }
    }

    /// <summary>Le curseur du panneau Paramètres, debout ou couché : tout le bloc se remplit de blanc. Un clic sur le symbole du bas (ou de gauche) fait autre chose, comme couper le son.</summary>
    class Pillar : Grid
    {
        public readonly Slider Level; readonly System.Windows.Controls.Border fill = new System.Windows.Controls.Border { Background = Brushes.White }; readonly TextBlock sign, percent = Ui.Text("", 11, true); readonly Action press; readonly double round, foot; readonly bool flat; bool on, asked; Point from; bool? above;
        /// <param name="mark">Le symbole du bas, ou l'image d'une application.</param>
        public Pillar(string name, string id, double value, Action<double> set, FrameworkElement mark, string pressName, string pressId, Action press, double round = Metric.Tile, string caption = null, bool flat = false)
        {
            this.flat = flat; if (flat) fill.HorizontalAlignment = HorizontalAlignment.Left; else fill.VerticalAlignment = VerticalAlignment.Bottom; this.press = press; this.round = round; foot = round > 14 ? 30 : 22; sign = mark as TextBlock; Background = Brushes.Transparent;
            var back = new System.Windows.Controls.Border { CornerRadius = new CornerRadius(round) }; back.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Fill");
            Level = new Slider { Orientation = flat ? Orientation.Horizontal : Orientation.Vertical, Minimum = 0, Maximum = 1, Value = value, SmallChange = .02, LargeChange = .1, Style = null, Template = new ControlTemplate(typeof(Slider)) { VisualTree = new FrameworkElementFactory(typeof(System.Windows.Controls.Border)) }, FocusVisualStyle = (Style)Application.Current.Resources["Focus"] };
            AutomationProperties.SetName(Level, name); if (id != null) AutomationProperties.SetAutomationId(Level, id);
            var key = new Button { Style = (Style)Application.Current.Resources["Bare"], Content = mark, Width = 36, Height = 36, IsHitTestVisible = false, VerticalAlignment = flat ? VerticalAlignment.Center : VerticalAlignment.Bottom, HorizontalAlignment = flat ? HorizontalAlignment.Left : HorizontalAlignment.Center, Margin = flat ? new Thickness(foot - 18, 0, 0, 0) : new Thickness(0, 0, 0, foot - 18) }; AutomationProperties.SetName(key, pressName); if (pressId != null) AutomationProperties.SetAutomationId(key, pressId); key.Click += (s, e) => press();
            percent.HorizontalAlignment = flat ? HorizontalAlignment.Right : HorizontalAlignment.Center; percent.VerticalAlignment = flat ? VerticalAlignment.Center : VerticalAlignment.Top; percent.Margin = flat ? new Thickness(0, 0, 14, 0) : new Thickness(0, 9, 0, 0); percent.Opacity = 0; percent.IsHitTestVisible = false;
            foreach (var e in new UIElement[] { back, fill, Level, percent, key }) Children.Add(e);
            if (caption != null) { var t = Ui.Text(caption, 11); t.VerticalAlignment = VerticalAlignment.Top; t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(6, 26, 6, 0); if (flat) { t.VerticalAlignment = VerticalAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(foot + 18, 0, 50, 0); } t.IsHitTestVisible = false; t.Name = "Cap"; Children.Add(t); title = t; }
            Level.ValueChanged += (s, e) => { Show(); if (!Quiet) set(e.NewValue); }; SizeChanged += (s, e) => { Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), round, round); Show(); };
            MouseEnter += (s, e) => Say(true); MouseLeave += (s, e) => { if (!on) Say(false); }; MouseWheel += (s, e) => { e.Handled = true; if (Level.IsEnabled) Level.Value = Math.Round(Level.Value * 50 + Math.Sign(e.Delta)) / 50; };
            PreviewMouseLeftButtonDown += (s, e) => { e.Handled = true; from = e.GetPosition(this); asked = flat ? Math.Abs(from.X - foot) < 18 && Math.Abs(from.Y - ActualHeight / 2) < 18 : Math.Abs(from.X - ActualWidth / 2) < 18 && Math.Abs(ActualHeight - foot - from.Y) < 18; on = CaptureMouse(); if (!asked) To(from); };
            PreviewMouseMove += (s, e) => { if (!on) return; var p = e.GetPosition(this); if (asked && Math.Abs(flat ? p.X - from.X : p.Y - from.Y) < 5) return; asked = false; To(p); };
            PreviewMouseLeftButtonUp += (s, e) => { if (!on) return; e.Handled = true; bool tap = asked; ReleaseMouseCapture(); if (tap) { Anim.Pop(mark); press(); } };
            LostMouseCapture += (s, e) => { on = false; if (!IsMouseOver) Say(false); };
        }
        readonly TextBlock title;
        /// <summary>Vrai pendant qu'on le remet à jour : rien n'est réglé.</summary>
        public bool Quiet; public bool Held => on;
        /// <summary>Le met à cette valeur sans rien régler, sauf si on le tient.</summary>
        public void Tell(double v) { if (on) return; Quiet = true; Level.Value = v; Quiet = false; }
        public string Sign { set { if (sign != null) sign.Text = value; } }
        public bool Off { set { Level.IsEnabled = !value; Opacity = value ? .45 : 1; } }
        /// <summary>Coupé : il se vide sans perdre sa valeur.</summary>
        public bool Empty { set { if (empty == value) return; empty = value; Show(); } } bool empty;
        void To(Point p) { if (Level.IsEnabled) Level.Value = Math.Max(0, Math.Min(1, (flat ? p.X : ActualHeight - p.Y) / Math.Max(1, Long))); }
        double Long => flat ? ActualWidth : ActualHeight;
        void Say(bool yes) { if (Anim.On) percent.BeginAnimation(OpacityProperty, new DoubleAnimation(yes ? 1 : 0, TimeSpan.FromMilliseconds(140))); else percent.Opacity = yes ? 1 : 0; }
        void Show()
        {
            double v = Level.IsEnabled ? Level.Value : 0, h = Math.Max(0, empty ? 0 : v * Long); if (flat) fill.Width = h; else fill.Height = h; percent.Text = Math.Round(Level.Value * 100) + " %"; AutomationProperties.SetItemStatus(Level, percent.Text);
            // Sur le blanc, le symbole et les mots sont noirs.
            void Ink(TextBlock t, bool over) { if (t == null) return; if (over) t.Foreground = Black; else t.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); }
            Ink(sign, h > foot); bool top = h > Long - (flat ? 28 : 18); if (above != top) { above = top; Ink(percent, top); } Ink(title, flat ? title != null && h > foot + 18 + title.ActualWidth / 2 : h > ActualHeight - 34);
        }
        static readonly Brush Black = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
    }
}
