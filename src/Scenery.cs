using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Docks
{
    /// <summary>Le fond des paroles posées sur le bureau : il change au fil du titre, avance et s'éclaire sur les basses. Toujours assez sombre pour du texte blanc.</summary>
    class Scenery : Grid
    {
        public const int Paper = 0, Colors_ = 1, Hall = 2, Cover = 3;
        abstract class Layer : Grid { public int Kind; public abstract void Draw(double time, double kick, double dt); }

        readonly Grid layers = new Grid(), over = new Grid(); readonly Rectangle plate = new Rectangle { Opacity = 0 }, flash = new Rectangle { Opacity = 0 }, dim = new Rectangle { Fill = Brushes.Black, Opacity = 0 }; BitmapSource wall, cover; float[] melt; Hues hues = Hues.Plain; double time, swell, rest = 1; Layer shown;
        public Scenery()
        {
            IsHitTestVisible = false; Background = Brushes.Black; ClipToBounds = true; Children.Add(layers); foreach (var r in new[] { dim, plate }) Children.Add(r);
            var light = new RadialGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { Center = new Point(.5, .55), GradientOrigin = new Point(.5, .55), RadiusX = .75, RadiusY = .75 }; light.Freeze(); flash.Fill = light; Children.Add(flash);
            // Les bords restent un peu plus sombres : l'heure, la liste et la barre s'y lisent toujours.
            var edge = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0, 0, 0, 0), .45), new GradientStop(Color.FromArgb(150, 0, 0, 0), 1) }) { RadiusX = .8, RadiusY = .8 }; edge.Freeze(); over.Children.Add(new Rectangle { Fill = edge });
            var side = new LinearGradientBrush(Color.FromArgb(130, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0); side.Freeze(); over.Children.Add(new Rectangle { Fill = side, HorizontalAlignment = HorizontalAlignment.Left, Width = 560 }); over.Opacity = 0; Children.Add(over);
        }
        /// <summary>Le vrai fond d'écran, tel quel : la scène s'ouvre et se ferme sans qu'on voie le passage.</summary>
        public void Open(BitmapSource paper) { wall = paper; if (wall != null) Put(new PaperLayer(wall), 0); }
        public void Wake() { rest = 0; Anim.Glide(over, OpacityProperty, 1, 900); Anim.Glide(dim, OpacityProperty, .3, 900); }
        /// <summary>Redevient le simple fond d'écran.</summary>
        public void Calm() { rest = 1; foreach (var x in new UIElement[] { over, dim, plate, flash }) Anim.Glide(x, OpacityProperty, 0, 500); if (wall != null && shown?.Kind != Paper) Put(new PaperLayer(wall), 500); }

        public void Song(BitmapSource art, float[] soft, Hues h) { cover = art; melt = soft; hues = h; }
        bool Can(int kind) => kind == Paper ? wall != null : kind == Hall || cover != null;
        /// <summary>Le fond de ce passage ; jamais deux fois le même de suite, et jamais un fond qui n'existe pas.</summary>
        public void Show(int want, bool other)
        {
            for (int i = 0; i < 4 && (!Can(want) || !other && want == shown?.Kind); i++) want = (want + 1) % 4; if (!Can(want) || !other && want == shown?.Kind) return;
            Put(want == Paper ? new PaperLayer(wall) : want == Colors_ ? new ColorLayer(melt) : want == Hall ? new HallLayer(hues) : (Layer)new CoverLayer(cover), 1100); AutomationId = want;
        }
        public int AutomationId { get; private set; }
        async void Put(Layer l, int ms)
        {
            var old = layers.Children.Cast<Layer>().ToList(); shown = l; if (ms > 0) l.Opacity = 0; layers.Children.Add(l); if (ms > 0) Anim.Glide(l, OpacityProperty, 1, ms); Anim.Glide(dim, OpacityProperty, rest > 0 && ms == 0 ? 0 : l.Kind == Paper ? .3 : .06, Math.Max(ms, 1)); l.Draw(time, 0, 0);
            await System.Threading.Tasks.Task.Delay(ms + 60); foreach (var x in old) layers.Children.Remove(x);
        }
        /// <summary>L'aplat de couleur d'une phrase ; null : aucun.</summary>
        public void Plate(Color? c) { if (c is Color k) { var b = new SolidColorBrush(k); b.Freeze(); plate.Fill = b; } Anim.Glide(plate, OpacityProperty, c == null ? 0 : .94, 180); }

        public void Draw(double dt, double kick)
        {
            time += dt; if (rest < 1) { swell += (kick - swell) * Math.Min(1, dt * 22); flash.BeginAnimation(OpacityProperty, null); flash.Opacity = .42 * swell; } else swell *= Math.Exp(-dt * 8); foreach (Layer l in layers.Children) l.Draw(time, swell, dt);
        }

        /// <summary>Un fond qui avance doucement, et d'un coup sur les basses.</summary>
        static ScaleTransform Push(FrameworkElement x) { var s = new ScaleTransform(1, 1); x.RenderTransform = s; x.RenderTransformOrigin = new Point(.5, .5); return s; }

        class PaperLayer : Layer
        {
            readonly ScaleTransform size; double since;
            public PaperLayer(BitmapSource b) { Kind = Paper; var i = new Image { Source = b, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; size = Push(i); Children.Add(i); }
            public override void Draw(double time, double kick, double dt) { since += dt; double k = 1 + .05 * (1 - Math.Cos(Math.Min(since, 1e6) * .09)) / 2 + .045 * kick; size.ScaleX = size.ScaleY = k; }
        }
        class ColorLayer : Layer
        {
            readonly Lyrics.Flow flow; readonly ScaleTransform size; double due;
            public ColorLayer(float[] m) { Kind = Colors_; flow = new Lyrics.Flow(m); var r = new Rectangle { Fill = new ImageBrush(flow.Image) { Stretch = Stretch.Fill } }; size = Push(r); Children.Add(r); }
            public override void Draw(double time, double kick, double dt) { due += dt; if (due > .03) { flow.Time += due * (1.1 + 5 * kick); due = 0; flow.Draw(); } size.ScaleX = size.ScaleY = 1.02 + .05 * kick; }
        }
        /// <summary>La pochette en très grand, très floue, qui tourne lentement.</summary>
        class CoverLayer : Layer
        {
            readonly ScaleTransform size = new ScaleTransform(1.03, 1.03); readonly RotateTransform turn = new RotateTransform();
            public CoverLayer(BitmapSource b)
            {
                Kind = Cover; var v = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 26, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality } }; using (var d = v.RenderOpen()) d.DrawImage(b, new Rect(-40, -40, 272, 272)); var t = new RenderTargetBitmap(192, 192, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze();
                var g = new TransformGroup(); g.Children.Add(size); g.Children.Add(turn); var i = new Image { Source = t, Stretch = Stretch.Fill, RenderTransform = g, RenderTransformOrigin = new Point(.5, .5) };
                // Un carré aussi large que la diagonale de l'écran : il le couvre toujours, même en biais.
                var c = new Canvas(); c.Children.Add(i); c.SizeChanged += (s, e) => { double w = e.NewSize.Width, h = e.NewSize.Height, d = Math.Sqrt(w * w + h * h); i.Width = i.Height = d; Canvas.SetLeft(i, (w - d) / 2); Canvas.SetTop(i, (h - d) / 2); }; Children.Add(c); Children.Add(new Rectangle { Fill = Brushes.Black, Opacity = .46 });
            }
            public override void Draw(double time, double kick, double dt) { turn.Angle = time * 2.2 % 360; size.ScaleX = size.ScaleY = 1.03 + .08 * kick; }
        }
        /// <summary>Une salle noire : des ronds de lumière sur le sol, qui s'allument l'un après l'autre sur les basses.</summary>
        class HallLayer : Layer
        {
            readonly List<Ellipse> spots = new List<Ellipse>(); readonly double[] lit = new double[6]; readonly Ellipse haze; double wave;
            public HallLayer(Hues h)
            {
                Kind = Hall; var sky = new LinearGradientBrush(Color.FromRgb(6, 6, 9), Color.FromRgb((byte)(h.Deep.R / 3 + 8), (byte)(h.Deep.G / 3 + 8), (byte)(h.Deep.B / 3 + 10)), 90); sky.Freeze(); Background = sky; var c = new Canvas { Width = 1600, Height = 900 };
                var air = new RadialGradientBrush(Color.FromArgb(110, h.Vivid.R, h.Vivid.G, h.Vivid.B), Color.FromArgb(0, h.Vivid.R, h.Vivid.G, h.Vivid.B)); air.Freeze(); haze = new Ellipse { Width = 1900, Height = 620, Fill = air }; Canvas.SetLeft(haze, -150); Canvas.SetTop(haze, 470); c.Children.Add(haze);
                for (int i = 0; i < 6; i++)
                {
                    double far = Math.Pow(.68, i), w = 1000 * far, high = 150 * far, y = 560 + 290 * far; var b = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(235, h.Pale.R, h.Pale.G, h.Pale.B), 0), new GradientStop(Color.FromArgb(200, h.Pale.R, h.Pale.G, h.Pale.B), .82), new GradientStop(Color.FromArgb(0, h.Pale.R, h.Pale.G, h.Pale.B), 1) }); b.Freeze();
                    var e = new Ellipse { Width = w, Height = high, Fill = b }; Canvas.SetLeft(e, 800 - w / 2); Canvas.SetTop(e, y - high / 2); spots.Add(e); c.Children.Add(e);
                }
                Children.Add(new Viewbox { Stretch = Stretch.UniformToFill, Child = c });
            }
            public override void Draw(double time, double kick, double dt)
            {
                wave += (kick - wave) * Math.Min(1, dt * 14); lit[0] = kick; for (int i = lit.Length - 1; i > 0; i--) lit[i] += (lit[i - 1] - lit[i]) * Math.Min(1, dt * 16); for (int i = 0; i < spots.Count; i++) spots[i].Opacity = .1 + .5 * lit[i]; haze.Opacity = .35 + .5 * wave;
            }
        }
    }
}
