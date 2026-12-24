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
        public const double Menu = 13, MenuGap = 5, Row = 8;
        /// <summary>Marque un contenu qui est un menu : marges et coins plus petits.</summary>
        public const string IsMenu = "menu";

        /// <summary>Le verre d'une fenêtre : un trait clair dedans, un trait sombre dehors.</summary>
        public static (Border outer, Border inner) Glass(string tint, double round, Thickness pad)
        {
            var inner = new Border { CornerRadius = new CornerRadius(round), BorderThickness = new Thickness(1), Padding = pad }; inner.SetResourceReference(Border.BackgroundProperty, tint); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke");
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
}
