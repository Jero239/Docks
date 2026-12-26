using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Automation;

namespace Docks
{
    /// <summary>Toutes les icônes d'une seule couleur, comme sur iPhone : le fond prend la couleur, le dessin devient blanc.</summary>
    static class Tint
    {
        public static readonly (string hex, string name)[] Choices =
        {
            ("#FF3B30", "Rouge"), ("#FF9500", "Orange"), ("#FFCC00", "Jaune"), ("#34C759", "Vert"), ("#30B0C7", "Turquoise"), ("#007AFF", "Bleu"), ("#5856D6", "Indigo"), ("#AF52DE", "Violet"), ("#FF6FA5", "Rose"), ("#8E8E93", "Gris"), ("#2C2C2E", "Noir"),
        };
        /// <summary>Au lieu d'une couleur : un carré de verre, qui laisse voir ce qu'il y a derrière.</summary>
        public const string Glass = "verre"; public static bool Clear => Settings.Current.Tint == Glass;
        public static bool On => Clear || Now != null;
        public static Color? Now { get { var h = Settings.Current.Tint; if (h == null || h == Glass) return null; try { return (Color)ColorConverter.ConvertFromString(h); } catch (FormatException) { return null; } } }
        /// <summary>Le dessin : blanc, ou presque noir sur une couleur (ou un dock) trop claire pour que le blanc se voie.</summary>
        public static Color Ink { get { if (Clear) return Theme.Dark ? Colors.White : Color.FromRgb(58, 58, 60); var c = Now ?? Colors.White; return .299 * c.R + .587 * c.G + .114 * c.B > 185 ? Mix(c, Colors.Black, .82) : Colors.White; } }
        public static Color Mix(Color a, Color b, double k) { byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * k); return Color.FromRgb(M(a.R, b.R), M(a.G, b.G), M(a.B, b.B)); }
        public static Brush Ground { get { if (Clear) return Theme.Dark ? White(72, 40) : White(190, 120); var c = Now ?? Colors.White; return new LinearGradientBrush(Mix(c, Colors.White, .14), Mix(c, Colors.Black, .12), 90); } }

        /// <summary>Le bord lumineux du carré de verre.</summary>
        public static Pen Edge { get { var p = new Pen(Theme.Dark ? White(120, 34) : White(255, 170), 4); p.Freeze(); return p; } }
        static Brush White(byte top, byte low) { var b = new LinearGradientBrush(Color.FromArgb(top, 255, 255, 255), Color.FromArgb(low, 255, 255, 255), 60); b.Freeze(); return b; }

        /// <summary>L'icône telle qu'elle se montre : posée sur la couleur choisie, ou telle quelle sans couleur. À appeler sur le fil d'affichage.</summary>
        public static async Task<ImageSource> Of(Task<ImageSource> icon, int size = 256)
        {
            var i = await icon; if (!On || !(i is BitmapSource b)) return i; var p = await Task.Run(() => new Plate(b, true)); return On ? p.Draw(size) : i;
        }

        /// <summary>De 0 à 360.</summary>
        public static double Hue
        {
            get { var c = Now ?? Colors.White; double r = c.R, g = c.G, b = c.B, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b)); if (d == 0) return 0; double h = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d; return (h * 60 + 360) % 360; }
        }
        public static string FromHue(double h)
        {
            byte At(double n) { double k = (n + h / 60) % 6; return (byte)Math.Round(255 * (.95 - .75 * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))))); } return $"#{At(5):X2}{At(3):X2}{At(1):X2}";
        }

        /// <summary>Les pastilles à choisir, et la première pour garder les couleurs d'origine.</summary>
        public static UIElement Dots(Action<string> pick)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; var many = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) }; var some = new[] { 0, 1, 3, 5, 7 }; for (int i = 0; i < some.Length; i++) many.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(Choices[some[i]].hex), i / 4.0));
            var pane = White(150, 20);
            foreach (var (hex, name) in new[] { ((string)null, "Couleurs d'origine"), (Glass, "Transparent") }.Concat(Choices))
            {
                bool on = Settings.Current.Tint == hex; var dot = new Ellipse { Width = 20, Height = 20, StrokeThickness = 1, Fill = hex == null ? many : hex == Glass ? pane : (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) }; dot.SetResourceReference(Shape.StrokeProperty, hex == Glass ? "Fg2" : "Sep");
                var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = dot }; if (on) ring.SetResourceReference(Border.BorderBrushProperty, "Fg");
                var b = new Button { Content = ring, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(1), MinHeight = 30, ToolTip = name }; AutomationProperties.SetName(b, name); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); b.Click += (s, e) => pick(hex); line.Children.Add(b);
            }
            return line;
        }
    }
}
