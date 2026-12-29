using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Docks
{
    enum TileKind { App, Folder, Control, Separator }

    /// <summary>Une case du dock. Le contenu est dessiné sur 64×64, puis mis à l'échelle par le dock.</summary>
    class Tile : Border
    {
        public const double Design = 64;
        public readonly string Id;
        public readonly TileKind Kind;
        public Func<string> LabelText;
        public Action Click;
        public Action<bool> Wheel;                 // vrai : vers le haut
        public Func<PanelWindow, UIElement> Menu;  // clic droit
        public Action Repaint;                     // redessine l'icône
        public string[] From = new string[0];      // d'où vient l'icône d'une application
        public Favorite Fav;                       // null : appli ouverte non épinglée, ou contrôle
        public List<AppWindow> Windows = new List<AppWindow>();

        // État d'animation, piloté par le dock
        public double Appear = 0, Push = 0, Offset = 0, Top, Size, BounceStart = -1;
        public bool Leaving;
        public readonly ScaleTransform Scale = new ScaleTransform(1, 1);
        public readonly Ellipse Dot;

        public Tile(string id, TileKind kind, UIElement content)
        {
            Id = id; Kind = kind; Child = content;
            Width = Design; Height = Design; Background = Brushes.Transparent;
            LayoutTransform = null; RenderTransform = Scale;
            if (kind == TileKind.App)
            {
                Dot = new Ellipse { Width = 4, Height = 4, IsHitTestVisible = false };
                Dot.SetResourceReference(Shape.FillProperty, "Fg");
            }
            if (kind == TileKind.Separator)
            {
                Height = 1; IsHitTestVisible = false;
                this.SetResourceReference(BackgroundProperty, "Sep");
            }
        }

        /// <summary>Hauteur par rapport à la largeur ; seule la case de l'heure est plus haute que large.</summary>
        public double Tall { get => tall; set { tall = value; Height = Design * value; } }
        double tall = 1;
        /// <summary>Largeur par rapport à la hauteur, dans les docks du bas.</summary>
        public double Long { get => wide; set { wide = value; Width = Design * value; } }
        double wide = 1;
        public double High => Size * tall;

        public bool IsSeparator => Kind == TileKind.Separator;
        public string Label => LabelText?.Invoke() ?? "";
        public ImageSource Image { set { if (picture != null) Tint.Show(picture, value); } }
        /// <summary>Son icône posée sur un carré, ou telle quelle s'il n'y en a pas.</summary>
        public void Show(Plate plate, ImageSource plain) { if (picture == null) return; if (plate != null) Tint.Show(picture, plate); else Tint.Show(picture, plain); }
        Image picture;

        int count; Border badge;
        /// <summary>Pastille rouge en haut à droite ; 0 : aucune.</summary>
        public int Badge
        {
            get => count;
            set
            {
                if (value == count) return; bool more = value > count; count = value;
                if (badge == null)
                {
                    badge = new Border { Height = 24, MinWidth = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(0, -1, -1, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), Child = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                    var was = Child; Child = null; var g = new Grid(); g.Children.Add(was); g.Children.Add(badge); Child = g;
                }
                badge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed; if (count == 0) return;
                ((TextBlock)badge.Child).Text = count > 99 ? "99+" : count.ToString(); if (more) Anim.Pop(badge);
            }
        }

        public static Tile Icon(string id, TileKind kind, ImageSource src)
        {
            var i = new Image { Source = src, Stretch = Stretch.Uniform, Margin = new Thickness(3) };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return new Tile(id, kind, i) { picture = i };
        }

        protected override AutomationPeer OnCreateAutomationPeer() => IsSeparator ? null : new Peer(this);
        class Peer : FrameworkElementAutomationPeer, IInvokeProvider
        {
            readonly Tile t;
            public Peer(Tile t) : base(t) { this.t = t; }
            protected override string GetNameCore() => t.Label;
            protected override string GetAutomationIdCore() => t.Id;
            protected override string GetItemStatusCore() => t.Badge > 0 ? t.Badge.ToString() : "";
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
            public override object GetPattern(PatternInterface p) => p == PatternInterface.Invoke ? this : base.GetPattern(p);
            public void Invoke() => t.Dispatcher.BeginInvoke(new Action(() => t.Click?.Invoke()));
        }
    }

    /// <summary>Case de réglage : un symbole seul, coloré quand la fonction est active.</summary>
    class ControlFace : Border
    {
        readonly TextBlock glyph; string was;
        /// <summary>Le symbole, pour le faire bouger.</summary>
        public TextBlock Sign => glyph;
        public ControlFace(string g)
        {
            glyph = new TextBlock { Text = g, FontSize = 27, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "Glyphs");
            Child = glyph; Active(null);
        }
        public string Glyph { set { if (glyph.Text == value) return; glyph.Text = value; if (IsLoaded) Anim.Pop(glyph); } }
        public void Active(string color)
        {
            if (IsLoaded && color != was) Anim.Pop(glyph); was = color; glyph.SetResourceReference(TextBlock.ForegroundProperty, color ?? "Fg");
        }
    }

    /// <summary>Anneau de batterie façon widget « Batteries » d'Apple : % au centre, symbole dans l'ouverture du haut.</summary>
    class BatteryRing : Grid
    {
        readonly Path track = new Path(), arc = new Path();
        readonly TextBlock number, icon;
        readonly double size, thick;
        const double Gap = 62; // ouverture, en degrés

        public BatteryRing(double size)
        {
            this.size = size; thick = size * 0.095;
            Width = Height = size; HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
            foreach (var p in new[] { track, arc })
            {
                p.StrokeThickness = thick; p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; Children.Add(p);
            }
            track.SetResourceReference(Shape.StrokeProperty, "Track");
            track.Data = Arc(1);
            number = new TextBlock { FontSize = size * 0.34, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, size * 0.04, 0, 0) };
            number.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"); number.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            icon = new TextBlock { FontSize = size * 0.27, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -size * 0.06, 0, 0) };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "Glyphs");
            Children.Add(number); Children.Add(icon);
        }

        Geometry Arc(double f)
        {
            double r = (size - thick) / 2, c = size / 2, a0 = Gap / 2, a1 = a0 + (360 - Gap) * Math.Max(0.001, f);
            Point P(double a) { var t = (a - 90) * Math.PI / 180; return new Point(c + r * Math.Cos(t), c + r * Math.Sin(t)); }
            var g = new PathGeometry(new[] { new PathFigure(P(a0), new[] { new ArcSegment(P(a1), new Size(r, r), 0, a1 - a0 > 180, SweepDirection.Clockwise, true) }, false) });
            g.Freeze(); return g;
        }

        static readonly DependencyProperty Level = DependencyProperty.Register("Level", typeof(double), typeof(BatteryRing), new PropertyMetadata(0.0, (o, e) => ((BatteryRing)o).arc.Data = ((BatteryRing)o).Arc((double)e.NewValue)));
        int drawn = -1;
        public void Update()
        {
            int p = MouseBattery.Percent; bool ok = p >= 0;
            number.Text = ok ? p.ToString() : "–";
            icon.Text = MouseBattery.Charging ? "\uE945" : "\uE962";
            arc.Visibility = ok ? Visibility.Visible : Visibility.Hidden;
            if (ok && p != drawn) { drawn = p; if (Anim.On) BeginAnimation(Level, new DoubleAnimation(p / 100.0, TimeSpan.FromMilliseconds(900)) { EasingFunction = Anim.Out }); else { BeginAnimation(Level, null); SetValue(Level, p / 100.0); } }
            var color = !ok ? "Fg2" : p <= 15 && !MouseBattery.Charging ? "Red" : p <= 30 && !MouseBattery.Charging ? "Orange" : "Green";
            arc.SetResourceReference(Shape.StrokeProperty, color);
            icon.SetResourceReference(TextBlock.ForegroundProperty, MouseBattery.Charging ? "Green" : "Fg");
            Opacity = ok && !MouseBattery.Online ? 0.55 : 1;
        }

        public static string Describe()
        {
            if (MouseBattery.Percent < 0) return "Souris : batterie non détectée";
            return $"{MouseBattery.Name} : {MouseBattery.Percent} %" + (MouseBattery.Charging ? ", en charge" : MouseBattery.Online ? "" : " (en veille)");
        }
    }
}
