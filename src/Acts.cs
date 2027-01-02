using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace Docks
{
    /// <summary>Les couleurs du titre, prises à sa pochette : pâle pour la plupart des mots, vive pour les mots forts, profonde pour les grands aplats.</summary>
    class Hues
    {
        public readonly Color Pale, Vivid, Deep; /// <summary>Les petits mots : ceux d'une ou deux lettres, et la phrase d'avant.</summary>
        public readonly Color Small; /// <summary>Pour les fonds animés : la deuxième couleur de la pochette, une claire et une très sombre.</summary>
        public readonly Color Second, Light, Dark;
        Hues(Hues h, Color? words, Color? sung, Color? small) { Pale = words ?? h.Pale; Vivid = sung ?? h.Vivid; Small = small ?? Pale; Deep = h.Deep; Second = h.Second; Light = h.Light; Dark = h.Dark; }
        /// <summary>Les couleurs choisies pour les mots remplacent celles de la pochette ; les fonds gardent les leurs.</summary>
        public Hues Written(Color? words, Color? sung, Color? small) => words == null && sung == null && small == null ? this : new Hues(this, words, sung, small);
        public Hues(double hue, double rich, double? ground = null, double? second = null) { Second = Of(second ?? hue + .09, .72 * rich, .44); Light = Of(hue, .6 * rich, .84); double d = ground ?? hue; if (d > .09 && d < .2) d = .045; /* un jaune sombre tourne au kaki : plutôt un brun rouge */ Pale = Of(hue, .55 * rich, .86); Vivid = Of(hue, .95 * rich, .62); Deep = Of(d, .68 * rich, .2); Dark = Of(d, .62 * rich, .15); Small = Pale; }
        public static readonly Hues Plain = new Hues(.6, .12);
        static Color Of(double h, double s, double l)
        {
            double q = l < .5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q; byte C(double t) { t = (t % 1 + 1) % 1; return (byte)Math.Round(255 * (t < 1 / 6.0 ? p + (q - p) * 6 * t : t < .5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p)); }
            return Color.FromRgb(C(h + 1 / 3.0), C(h), C(h - 1 / 3.0));
        }
        /// <summary>La teinte qui ressort le plus de l'image ; presque grise si elle n'en a pas.</summary>
        public static Hues Read(BitmapSource a)
        {
            const int N = 40; var b = new FormatConvertedBitmap(new TransformedBitmap(a, new ScaleTransform((double)N / a.PixelWidth, (double)N / a.PixelHeight)), PixelFormats.Bgr32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; var px = new byte[w * h * 4]; b.CopyPixels(px, w * 4, 0);
            var sum = new double[24]; var wide = new int[24]; double all = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double r = px[i + 2] / 255.0, g = px[i + 1] / 255.0, c = px[i] / 255.0, max = Math.Max(r, Math.Max(g, c)), min = Math.Min(r, Math.Min(g, c)), d = max - min; if (d < .06) continue;
                double t = max == r ? (g - c) / d % 6 : max == g ? (c - r) / d + 2 : (r - g) / d + 4; t = (t / 6 + 1) % 1; double k = d * d / max * Math.Sqrt(max); int n = (int)(t * 24) % 24; sum[n] += k; all += k; if (d > .15) wide[n]++;
            }
            if (all / (w * h) < .008) return Plain; int best = Enumerable.Range(0, 24).OrderByDescending(i => sum[i] + .5 * (sum[(i + 1) % 24] + sum[(i + 23) % 24])).First(); double left = sum[(best + 23) % 24], right = sum[(best + 1) % 24], mid = sum[best];
            int floor = Enumerable.Range(0, 24).OrderByDescending(i => wide[i]).First(); // la couleur qui prend le plus de place : celle des aplats
            int Far(int i) { int d = Math.Abs(i - best); return Math.Min(d, 24 - d); } int other = Enumerable.Range(0, 24).Where(i => Far(i) >= 3 && (sum[i] > sum[best] * .07 || wide[i] > w * h / 16)).OrderByDescending(i => sum[i] + wide[i] * .004).DefaultIfEmpty(-1).First();
            return new Hues((best + .5 + (right - left) / (left + mid + right + 1e-9)) / 24, Math.Min(1, .45 + all / (w * h) * 4), wide[floor] > 0 ? (floor + .5) / 24 : (double?)null, other >= 0 ? (other + .5) / 24 : (double?)null);
        }
    }

    /// <summary>Un mot dessiné une fois, net et flou, puis seulement déplacé, grossi ou estompé par la carte graphique.</summary>
    class Mot : Grid
    {
        readonly UIElement sharp; readonly Border soft; readonly MatrixTransform move = new MatrixTransform(); (double, double, double, double, double, double, double)? was;
        class Sheet : FrameworkElement { public Drawing D; protected override void OnRender(DrawingContext c) => c.DrawDrawing(D); }
        /// <summary>Un mot avec son carreau ou son papier ; son ombre, ou sa lueur, a la forme donnée.</summary>
        public Mot(Drawing d, Geometry shade, Color halo, double blur, double sink = 0)
        {
            var r = shade.Bounds; Width = r.Width; Height = r.Height; Canvas.SetLeft(this, r.X); Canvas.SetTop(this, r.Y); IsHitTestVisible = false; var at = new TranslateTransform(-r.X, -r.Y); at.Freeze(); var g = new DrawingGroup { Transform = at }; g.Children.Add(d); g.Freeze(); var s = new GeometryGroup { FillRule = FillRule.Nonzero, Transform = at }; s.Children.Add(shade); s.Freeze(); var b = new SolidColorBrush(halo); b.Freeze();
            soft = new Border { Child = new Path { Data = s, Fill = b, Effect = new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Performance } }, CacheMode = new BitmapCache(.5), Opacity = 0, RenderTransform = new TranslateTransform(0, sink) }; sharp = new Sheet { D = g, Width = r.Width, Height = r.Height, CacheMode = new BitmapCache(1), Opacity = 0 }; Children.Add(soft); Children.Add(sharp);
            RenderTransformOrigin = new Point(.5, .5); RenderTransform = move; Visibility = Visibility.Hidden;
        }
        public Mot(Geometry g, Color ink, Color halo, double blur)
        {
            var r = g.Bounds; if (r.IsEmpty) r = new Rect(0, 0, 1, 1); var at = new GeometryGroup { FillRule = FillRule.Nonzero, Transform = new TranslateTransform(-r.X, -r.Y) }; at.Children.Add(g); at.Freeze(); Width = r.Width; Height = r.Height; Canvas.SetLeft(this, r.X); Canvas.SetTop(this, r.Y); IsHitTestVisible = false;
            Path Draw(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return new Path { Data = at, Fill = b }; }
            soft = new Border { Child = Draw(halo).With(x => x.Effect = new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Performance }), CacheMode = new BitmapCache(.5), Opacity = 0 }; sharp = Draw(ink); sharp.CacheMode = new BitmapCache(1); sharp.Opacity = 0; Children.Add(soft); Children.Add(sharp);
            RenderTransformOrigin = new Point(.5, .5); RenderTransform = move; Visibility = Visibility.Hidden;
        }
        /// <param name="turn">En degrés.</param><param name="tall">Écrasé (moins de 1) ou étiré.</param>
        public void Put(double k, double dx, double dy, double clear, double glow, double turn = 0, double tall = 1)
        {
            var now = (k, dx, dy, clear, glow, turn, tall); if (now.Equals(was)) return; was = now; var v = clear <= .002 && glow <= .002 ? Visibility.Hidden : Visibility.Visible; if (Visibility != v) Visibility = v; if (v != Visibility.Visible) return;
            var m = new Matrix(k, 0, 0, k * tall, 0, 0); if (turn != 0) m.Rotate(turn); m.OffsetX = dx; m.OffsetY = dy; move.Matrix = m; sharp.Opacity = clear; soft.Opacity = glow;
        }
    }

    /// <summary>Une façon d'animer les paroles posées sur le bureau. Tout se calcule depuis l'instant du titre : on peut avancer ou reculer sans rien casser.</summary>
    abstract class Act : Canvas
    {
        public const int Auto = 0, Thread = 1, Block = 2, Wall = 3, Giant = 4, Mosaic = 5, Bulge = 6, Fall = 7, Press = 8;
        public static readonly (int value, string name)[] All = { (Auto, "Automatique"), (Thread, "Mots sur le fond"), (Block, "Bloc lumineux"), (Wall, "Mur en 3D"), (Giant, "Mot géant"), (Mosaic, "Mosaïque"), (Bulge, "Œil de poisson"), (Fall, "Mots qui tombent"), (Press, "Journal") };
        public static Act Of(int kind, double w, double h, Hues hues, string font) { Act a = kind == Block ? new BlockAct() : kind == Wall ? new WallAct() : kind == Giant ? new GiantAct() : kind == Mosaic ? new MosaicAct() : kind == Bulge ? new BulgeAct() : kind == Fall ? new FallAct() : kind == Press ? (Act)new PressAct() : new ThreadAct(); a.Kind = kind; a.Width = w; a.Height = h; a.hues = hues; a.own = Fonts_.Get(font); a.Ready(); return a; }
        public int Kind { get; private set; } protected Hues hues; Typeface own;
        /// <summary>La lueur des mots, qui suit ce que les réglages lui font suivre.</summary>
        public double Shine;
        protected virtual void Ready() { }
        /// <summary>Une nouvelle ligne, ou un passage sans paroles (sans texte).</summary>
        public abstract void Say(Verse v);
        /// <param name="p">L'instant du titre.</param><param name="kick">Le coup de basse du moment, de 0 à 1.</param>
        public abstract void Draw(double p, double kick, double dt);
        /// <summary>L'aplat de couleur que demande cette phrase derrière elle.</summary>
        public virtual Color? Plate => null;

        static readonly Typeface black = new Typeface(new FontFamily("Segoe UI Black, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
        protected Typeface Heavy => own ?? black;
        /// <summary>L'écriture choisie dans les réglages, sinon celle de l'animation.</summary>
        protected Typeface Face(Typeface f) => own ?? f;
        protected static FormattedText Type(string t, Typeface f, double size) => new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, f, size, Brushes.White, 1);
        protected static Geometry Shape(FormattedText t, double x, double y) { var g = t.BuildGeometry(new Point(x, y)); g.Freeze(); return g; }
        protected static IEnumerable<(string text, Beat beat)> Words(Verse v) => v.Beats.Count > 0 ? v.Beats.Select(b => (v.Text.Substring(b.From, b.Length), b)) : v.Text == "" ? new (string, Beat)[0] : new[] { (v.Text, new Beat { Length = v.Text.Length, At = v.At, End = v.End }) };
        /// <summary>En chinois et en japonais, les signes se suivent sans espace.</summary>
        protected static bool Spaced(Verse v, Beat b) => b.From + b.Length < v.Text.Length && v.Text[b.From + b.Length] == ' ';
        protected static double Ease(double t) { t = Math.Max(0, Math.Min(1, t)); return 1 - Math.Pow(1 - t, 3); }
        /// <summary>Dépasse un peu, puis se pose.</summary>
        protected static double Spring(double t) { t = Math.Max(0, Math.Min(1, t)) - 1; return 1 + 2.4 * t * t * t + 1.4 * t * t; }
        protected static Color Mix(Color a, Color b, double k) => Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
        protected static Brush Ink(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        /// <summary>Du noir ou du blanc, selon ce qui se lit le mieux sur cette couleur.</summary>
        protected static Color Readable(Color c) => .299 * c.R + .587 * c.G + .114 * c.B > 140 ? Color.FromRgb(16, 14, 18) : Colors.White;
        public static int Seed(string s) { int h = 17; foreach (var c in s ?? "") h = unchecked(h * 31 + c); return h & 0x7fffffff; }
    }
    /// <summary>« Mots sur le fond » : la phrase se pose mot après mot, du flou au net, aux couleurs du titre ; la précédente monte et s'efface.</summary>
    class ThreadAct : Act
    {
        class Bloc : Canvas { public readonly List<(Mot m, Beat b)> Words = new List<(Mot, Beat)>(); public double Top, High; public readonly ScaleTransform Size = new ScaleTransform(1, 1); public readonly TranslateTransform At = new TranslateTransform(); }
        Bloc now, old;
        public override void Say(Verse v)
        {
            if (old != null) { var gone = old; Anim.Glide(gone, OpacityProperty, 0, 420); Later(gone); } old = now; now = v.Text == "" ? null : Make(v);
            if (old != null)
            {
                double k = .6, goal = now == null ? old.Top + old.High / 2 - 40 : now.Top - 34 - old.High * k / 2; Anim.Glide(old.Size, ScaleTransform.ScaleXProperty, k, 620); Anim.Glide(old.Size, ScaleTransform.ScaleYProperty, k, 620); Anim.Glide(old.At, TranslateTransform.YProperty, goal - (old.Top + old.High / 2), 620); Anim.Glide(old, OpacityProperty, now == null ? 0 : .34, 620);
                foreach (var (m, _) in old.Words) m.Put(1, 0, 0, 1, 0);
            }
            if (now != null) Children.Add(now);
        }
        async void Later(UIElement x) { await System.Threading.Tasks.Task.Delay(460); Children.Remove(x); }
        Bloc Make(Verse v)
        {
            double size = Height * .175, wide = Width * .94; List<List<(string t, Beat b, double w)>> rows; double gap;
            while (true)
            {
                rows = new List<List<(string, Beat, double)>> { new List<(string, Beat, double)>() }; gap = size * .26; double x = 0;
                foreach (var (t, b) in Words(v)) { double w = Type(t, Heavy, size).WidthIncludingTrailingWhitespace; if (x > 0 && x + w > wide) { rows.Add(new List<(string, Beat, double)>()); x = 0; } rows[rows.Count - 1].Add((t, b, w)); x += w + (Spaced(v, b) ? gap : 0); }
                if (size < 30 || rows.Count <= (size > Height * .12 ? 2 : 3) && rows.All(r => r.Sum(c => c.w) <= wide)) break; size *= .88;
            }
            // Un mot fort par phrase : le plus long, et le dernier à longueur égale.
            var strong = Words(v).Where(c => c.text.Count(char.IsLetter) > 4).OrderByDescending(c => c.text.Count(char.IsLetter)).ThenByDescending(c => c.beat.From).Select(c => c.beat.From).DefaultIfEmpty(-1).First();
            double line = size * 1.06, high = line * rows.Count, y = Math.Min(Height - high, Height * .57 - high / 2); var o = new Bloc { Top = y, High = high, Width = Width, Height = Height }; var g = new TransformGroup(); g.Children.Add(o.Size); g.Children.Add(o.At); o.RenderTransform = g; o.Size.CenterX = Width / 2; o.Size.CenterY = y + high / 2;
            foreach (var r in rows)
            {
                double all = r.Select((c, i) => c.w + (i < r.Count - 1 && Spaced(v, c.b) ? gap : 0)).Sum(), x = (Width - all) / 2;
                foreach (var (t, b, w) in r) { var f = Type(t, Heavy, size); var ink = b.From == strong ? hues.Vivid : t.Count(char.IsLetter) <= 3 ? hues.Small : hues.Pale; var m = new Mot(Shape(f, x, y + (line - f.Height) / 2), ink, ink, size * .3); o.Words.Add((m, b)); o.Children.Add(m); x += w + (Spaced(v, b) ? gap : 0); }
                y += line;
            }
            return o;
        }
        public override void Draw(double p, double kick, double dt)
        {
            if (now == null) return;
            foreach (var (m, b) in now.Words)
            {
                double t = (p - b.At + .06) / .34, e = Ease(t), sung = p < b.At ? 0 : p > b.End ? Math.Max(0, 1 - (p - b.End) / .5) : Math.Min(1, (p - b.At) / .1);
                m.Put(.9 + .1 * e + .028 * sung + .045 * kick, 0, 16 * (1 - e), Math.Max(0, Math.Min(1, t * 1.25 - .25)), t <= 0 ? 0 : Math.Max(Math.Min(1, t * 2.4) * (1 - e) * .95, .3 * sung + .34 * Shine));
            }
        }
    }

    /// <summary>« Bloc lumineux » : de gros mots blancs empilés, bombés comme sur une boule, qui brillent et gonflent sur les basses.</summary>
    class BlockAct : Act
    {
        class Page { public double At; public readonly List<(Mot m, Beat b)> Words = new List<(Mot, Beat)>(); public Canvas Body; public readonly ScaleTransform Size = new ScaleTransform(1, 1); }
        readonly List<Page> pages = new List<Page>(); Page shown; double swell;
        public override void Say(Verse v)
        {
            Children.Clear(); pages.Clear(); shown = null; var rows = new List<List<(string t, Beat b)>>(); int long_ = 0;
            foreach (var c in Words(v)) { if (rows.Count == 0 || long_ > 0 && long_ + 1 + c.text.Length > 11) { rows.Add(new List<(string, Beat)>()); long_ = 0; } rows[rows.Count - 1].Add((c.text.ToLower(), c.beat)); long_ += c.text.Length + 1; }
            for (int i = 0; i < rows.Count;) { int left = rows.Count - i, n = left <= 4 ? left : left == 5 ? 3 : 4; pages.Add(Make(v, rows.GetRange(i, n))); i += n; }
        }
        Page Make(Verse v, List<List<(string t, Beat b)>> rows)
        {
            const double Size = 100, Line = 92; double gap = 25; var wides = rows.Select(r => r.Select((c, i) => Type(c.t, Heavy, Size).WidthIncludingTrailingWhitespace + (i < r.Count - 1 && Spaced(v, c.b) ? gap : 0)).Sum()).ToList(); double wide = wides.Max(), high = Line * rows.Count, k = Math.Min(Width * .8 / (wide * 1.14), Height * .9 / high); k = Math.Min(k, Height * .3 / Size);
            double hw = Math.Max(wide / 2, high * .55), hh = high / 2; Point Bulge(Point a) { double u = a.X / hw, w = a.Y / hh, bend = rows.Count > 3 ? 1 : rows.Count == 3 ? .9 : rows.Count == 2 ? .6 : .35; return new Point(Width / 2 + k * hw * u * (1 - .2 * bend + .34 * bend * (1 - w * w)), Height / 2 + k * hh * (Math.Sin(1.2 * w) / Math.Sin(1.2) * bend + w * (1 - bend)) * (1 - .09 * u * u)); }
            var p = new Page { At = rows[0][0].b.At, Body = new Canvas { Width = Width, Height = Height } }; p.Size.CenterX = Width / 2; p.Size.CenterY = Height / 2; p.Body.RenderTransform = p.Size;
            for (int i = 0; i < rows.Count; i++) { double x = -wides[i] / 2, y = -hh + Line * i; foreach (var (t, b) in rows[i]) { var f = Type(t, Heavy, Size); var m = new Mot(Warp(Shape(f, x, y + (Line - f.Height) / 2), Bulge), Colors.White, Lighter(hues.Pale), Size * k * .22); p.Words.Add((m, b)); p.Body.Children.Add(m); x += f.WidthIncludingTrailingWhitespace + (Spaced(v, b) ? gap : 0); } }
            return p;
        }
        static Color Lighter(Color c) => Color.FromRgb((byte)((c.R + 255) / 2), (byte)((c.G + 255) / 2), (byte)((c.B + 255) / 2));
        /// <summary>Déforme un dessin point par point ; les longs traits droits sont coupés, pour se courber aussi.</summary>
        static Geometry Warp(Geometry g, Func<Point, Point> to)
        {
            var flat = g.GetFlattenedPathGeometry(.25, ToleranceType.Absolute); var r = new StreamGeometry { FillRule = flat.FillRule };
            using (var c = r.Open())
                foreach (var f in flat.Figures)
                {
                    var at = f.StartPoint; c.BeginFigure(to(at), true, true); var all = new List<Point>();
                    void Line(Point n) { int cut = Math.Max(1, (int)((n - at).Length / 9)); for (int i = 1; i <= cut; i++) all.Add(to(at + (n - at) * ((double)i / cut))); at = n; }
                    foreach (var s in f.Segments) if (s is PolyLineSegment l) foreach (var n in l.Points) Line(n); else if (s is LineSegment o) Line(o.Point); Line(f.StartPoint); c.PolyLineTo(all, true, false);
                }
            r.Freeze(); return r;
        }
        public override void Draw(double p, double kick, double dt)
        {
            var g = pages.LastOrDefault(x => x.At <= p + .05) ?? pages.FirstOrDefault(); if (g == null) return; if (g != shown) { shown = g; Children.Clear(); Children.Add(g.Body); }
            swell += (kick - swell) * Math.Min(1, dt * 24); g.Size.ScaleX = 1 + .05 * swell; g.Size.ScaleY = 1 + .075 * swell;
            foreach (var (m, b) in g.Words) { double t = (p - b.At + .04) / .26; m.Put(t <= 0 ? .6 : .6 + .4 * Spring(t), 0, 0, Math.Max(0, Math.Min(1, t * 3)), t <= 0 ? 0 : Math.Min(1, t * 3) * (.38 + .62 * Shine)); }
        }
    }

    /// <summary>« Mur en 3D » : les mots s'empilent sur les deux murs d'un immeuble, qui se tourne vers le dernier chanté.</summary>
    class WallAct : Act
    {
        const double Wide = 4.3, Turn = 40 * Math.PI / 180; class Brick { public GeometryModel3D Shape; public ImageBrush Ink; public readonly TranslateTransform3D At = new TranslateTransform3D(); public readonly ScaleTransform3D Size = new ScaleTransform3D(1, 0, 1); public double High, Y, Goal, Born; public bool Right; }
        readonly Model3DGroup house = new Model3DGroup(); readonly AxisAngleRotation3D yaw = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0); readonly ScaleTransform3D beat = new ScaleTransform3D(1, 1, 1); readonly List<Brick> bricks = new List<Brick>(); List<(string t, Beat b)> words = new List<(string, Beat)>(); int next; bool right = true; double angle, clock, last = -1;
        static readonly Typeface tall = new Typeface(new FontFamily("Georgia, Times New Roman"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        protected override void Ready()
        {
            var t = new Transform3DGroup(); t.Children.Add(beat); t.Children.Add(new RotateTransform3D(yaw)); t.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), -24))); house.Transform = t;
            var all = new Model3DGroup(); all.Children.Add(new AmbientLight(Colors.White)); all.Children.Add(house); var v = new Viewport3D { Width = Width, Height = Height, ClipToBounds = false, IsHitTestVisible = false, Camera = new PerspectiveCamera(new Point3D(0, 1.4, 7.6), new Vector3D(0, .02, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(Width / Height * 2.05 / 7.6) * 180 / Math.PI) }; v.Children.Add(new ModelVisual3D { Content = all }); Children.Add(v);
        }
        public override void Say(Verse v) { while (next < words.Count) Lay(words[next++].t); words = Words(v).Select(c => (c.text, c.beat)).ToList(); next = 0; }
        void Lay(string text)
        {
            text = text.Trim(',', '.', ';', ':', '"', '«', '»', '(', ')').ToUpper(); if (text == "") return; var g = Type(text, Face(tall), 200).BuildGeometry(new Point()); var r = g.Bounds; if (r.IsEmpty) return; right = !right;
            // Le mot prend toute la largeur du mur : court, il est plus haut ; long, il est étiré vers le haut.
            double high = Math.Max(.62, Math.Min(1.35, Wide * r.Height / r.Width * 1.2)); const int W = 640; int H = (int)(W * high / Wide), pad = 6;
            var d = new DrawingVisual(); using (var c = d.RenderOpen()) { c.PushTransform(new MatrixTransform((W - 2.0 * pad) / r.Width, 0, 0, (H - 2.0 * pad) / r.Height, pad - r.X * (W - 2.0 * pad) / r.Width, pad - r.Y * (H - 2.0 * pad) / r.Height)); var ink = new SolidColorBrush(right ? hues.Pale : Mix(hues.Pale, hues.Vivid, .35)); c.DrawGeometry(ink, null, g); }
            var b = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); b.Render(d); b.Freeze(); var k = new Brick { High = high, Right = right, Born = clock, Ink = new ImageBrush(b) }; RenderOptions.SetCachingHint(k.Ink, CachingHint.Cache);
            double x = Math.Cos(Turn) * Wide, z = -Math.Sin(Turn) * Wide, gap = .07; var p = right ? new[] { new Point3D(gap, 0, 0), new Point3D(x, 0, z), new Point3D(x, high, z), new Point3D(gap, high, 0) } : new[] { new Point3D(-x, 0, z), new Point3D(-gap, 0, 0), new Point3D(-gap, high, 0), new Point3D(-x, high, z) };
            var mesh = new MeshGeometry3D { Positions = new Point3DCollection(p), TextureCoordinates = new PointCollection(new[] { new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0) }), TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 }) }; mesh.Freeze();
            var t = new Transform3DGroup(); t.Children.Add(k.Size); t.Children.Add(k.At); k.Shape = new GeometryModel3D(mesh, new DiffuseMaterial(k.Ink)) { Transform = t }; foreach (var o in bricks) if (o.Right == right) o.Goal += high + .1; bricks.Add(k); house.Children.Add(k.Shape);
        }
        public override void Draw(double p, double kick, double dt)
        {
            clock += dt; if (last >= 0 && p < last - 1) next = 0; last = p; while (next < words.Count && words[next].b.At <= p + .05) Lay(words[next++].t); double go = 1 - Math.Exp(-dt * 11);
            for (int i = bricks.Count - 1; i >= 0; i--)
            {
                var k = bricks[i]; k.Y += (k.Goal - k.Y) * go; k.At.OffsetY = k.Y; k.Size.ScaleY = Math.Max(.01, Spring((clock - k.Born) / .3)); k.Ink.Opacity = Math.Max(0, Math.Min(1, 2.2 - (k.Y + k.High) / 2)) * Math.Min(1, (clock - k.Born) / .12); if (k.Y > 4.6) { house.Children.Remove(k.Shape); bricks.RemoveAt(i); }
            }
            double to = bricks.Count == 0 ? 0 : right ? -24 : 24; angle += (to - angle) * (1 - Math.Exp(-dt * 5)); yaw.Angle = angle; beat.ScaleX = beat.ScaleZ = 1 + .03 * kick; beat.ScaleY = 1 + .05 * kick;
        }
    }

    /// <summary>« Mot géant » : un seul mot à la fois, aussi grand que possible ; l'écriture et le fond changent à chaque phrase.</summary>
    class GiantAct : Act
    {
        static readonly Typeface[] faces = { null, new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), new Typeface(new FontFamily("Impact"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), new Typeface(new FontFamily("Georgia"), FontStyles.Italic, FontWeights.Bold, FontStretches.Normal), new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Condensed) };
        List<(string t, Beat b)> words = new List<(string, Beat)>(); readonly Dictionary<int, Mot> made = new Dictionary<int, Mot>(); int shown = -1, turn = -1; Color? plate; public override Color? Plate => plate;
        public override void Say(Verse v)
        {
            Children.Clear(); made.Clear(); shown = -1; words = Words(v).Select(c => (c.text, c.beat)).ToList(); if (words.Count == 0) { plate = null; return; } turn = turn < 0 ? Seed(v.Text) % faces.Length : turn + 1; plate = turn % 2 == 1 ? hues.Deep : (Color?)null;
        }
        Mot Make(int i)
        {
            if (made.TryGetValue(i, out var had)) return had; var t = words[i].t.Trim(',', '.', ';', ':', '"', '«', '»', '(', ')'); if (t == "") t = words[i].t; int face = turn % faces.Length; if (face == 2) t = t.ToUpper(); else if (face == 0 || face == 3) t = t.ToLower();
            var g = Type(t, Face(faces[face] ?? Heavy), 200).BuildGeometry(new Point()); var r = g.Bounds; if (r.IsEmpty) r = new Rect(0, 0, 1, 1); double k = Math.Min(Width * .84 / r.Width, Height * .64 / r.Height); var all = new GeometryGroup { FillRule = FillRule.Nonzero, Transform = new MatrixTransform(k, 0, 0, k, Width / 2 - k * (r.X + r.Width / 2), Height / 2 - k * (r.Y + r.Height / 2)) }; all.Children.Add(g); all.Freeze();
            var ink = turn % 3 == 0 ? Colors.White : turn % 3 == 1 ? hues.Pale : hues.Vivid; var m = new Mot(all, ink, ink, 40); made[i] = m; Children.Add(m); return m;
        }
        public override void Draw(double p, double kick, double dt)
        {
            int i = words.FindLastIndex(w => w.b.At <= p + .04); if (i != shown) { foreach (var o in made.Keys.Where(k => k != i && k != i + 1).ToList()) { Children.Remove(made[o]); made.Remove(o); } shown = i; if (i + 1 < words.Count) Make(i + 1); } if (i < 0) return;
            var b = words[i].b; double age = p - b.At + .04, e = Ease(age / .2); Make(i).Put(1.12 - .12 * e + .03 * Math.Min(1, age / 2) + .05 * kick, 0, 0, Math.Min(1, age / .05), Math.Max(.7 * (1 - e), .36 * Shine));
        }
    }
}
