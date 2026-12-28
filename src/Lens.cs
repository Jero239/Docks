using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Docks
{
    /// <summary>
    /// Le bord intérieur d'un verre. En Liquid Glass, il a une épaisseur : la lumière s'accroche en haut à gauche et ressort en bas à droite, et s'éteint vers le milieu.
    /// Rien n'y est animé : dessiné une fois, il ne coûte plus rien à la carte graphique.
    /// </summary>
    class Lens : Border
    {
        const int Bands = 7; const double Step = 1.25;
        static readonly Pen[] light = Make(Bands, .30), dim = Make(Bands, .75), thinLight = Make(2, .16), thinDim = Make(2, .4);

        /// <summary>Les traits du bord vers l'intérieur, de plus en plus faibles.</summary>
        static Pen[] Make(int n, double force)
        {
            var all = new Pen[n];
            for (int i = 0; i < n; i++)
            {
                double left = 1 - (double)i / n, a = left * left * force; var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                foreach (var (at, part) in new[] { (0.0, 1.0), (.3, .35), (.5, .12), (.72, .3), (1.0, .75) }) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * a * part), 255, 255, 255), at));
                all[i] = new Pen(b, Step + .1); all[i].Freeze();
            }
            return all;
        }

        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d); if (!Theme.Liquid || Backdrop.Live && Prism.On) return; // le verre porte déjà sa propre lumière
            var pens = Theme.Dark ? light : dim; double r = CornerRadius.TopLeft;
            int n = Backdrop.Live ? 2 : Bands; if (n < Bands) pens = Theme.Dark ? thinLight : thinDim; // le vrai verre se voit déjà à la façon dont il courbe l'image : un reflet suffit
            for (int i = 0; i < n; i++)
            {
                double at = BorderThickness.Left + (i + .5) * Step, w = ActualWidth - 2 * at, h = ActualHeight - 2 * at; if (w <= 0 || h <= 0) return; double c = Math.Max(0, r - at); d.DrawRoundedRectangle(null, pens[i], new Rect(at, at, w, h), c, c);
            }
        }
    }
}
