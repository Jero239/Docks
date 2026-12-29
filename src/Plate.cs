using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Pose une icône sur un carré arrondi, comme sur Mac. Une icône déjà carrée remplit la place ; les autres reçoivent un fond de la couleur du dock, noir ou blanc (l'inverse seulement si l'icône y serait invisible).</summary>
    class Plate
    {
        Int32Rect box; bool full; double lum; readonly BitmapSource icon; byte[] ink; /*le dessin seul, pour une icône teintée*/
        const double Side = 256, Inset = 9, Radius = 62, Share = .74;

        /// <summary>Repère le dessin dans l'image. Peut se faire hors du fil d'affichage.</summary>
        /// <param name="tint">Prépare aussi son dessin seul, à poser sur une couleur.</param>
        public Plate(BitmapSource src, bool tint = false)
        {
            icon = src; int w = src.PixelWidth, h = src.PixelHeight; var p = new byte[w * h * 4]; var f = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0); f.Freeze(); f.CopyPixels(p, w * 4, 0);
            int x0 = w, y0 = h, x1 = -1, y1 = -1; long n = 0; double sum = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; if (p[i + 3] < 40) continue;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; n++; sum += .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2];
                }
            if (n == 0) { box = new Int32Rect(0, 0, w, h); return; }
            box = new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1); double ratio = box.Width / (double)box.Height;
            // Un disque couvre 79 % de son carré, un carré aux coins arrondis au moins 93 %.
            full = n > .92 * box.Width * box.Height && ratio > .92 && ratio < 1.09; lum = sum / n; if (tint) Lift(p, w);
        }

        /// <summary>Sépare le dessin de son fond : plus un point s'éloigne de la couleur des coins, plus il appartient au dessin. Sans fond, tout est dessin, et seuls ses clairs et ses sombres restent.</summary>
        void Lift(byte[] p, int stride)
        {
            int w = box.Width, h = box.Height; ink = new byte[w * h]; var far = new double[w * h]; int At(int x, int y) => ((box.Y + y) * stride + box.X + x) * 4;
            var corner = new double[4][]; int side = Math.Max(1, w / 24);
            for (int c = 0; c < 4; c++)
            {
                corner[c] = new double[3]; int cx = (int)(w * (c % 2 == 0 ? .11 : .89)), cy = (int)(h * (c < 2 ? .11 : .89)), n = 0;
                for (int y = Math.Max(0, cy - side / 2); y <= Math.Min(h - 1, cy + side / 2); y++) for (int x = Math.Max(0, cx - side / 2); x <= Math.Min(w - 1, cx + side / 2); x++) { int i = At(x, y); n++; for (int k = 0; k < 3; k++) corner[c][k] += p[i + k]; }
                for (int k = 0; k < 3; k++) corner[c][k] /= n;
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = At(x, y); if (!full) { far[y * w + x] = .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2]; continue; } double u = x / (double)w, v = y / (double)h, d = 0;
                    for (int k = 0; k < 3; k++) d = Math.Max(d, Math.Abs(p[i + k] - ((corner[0][k] * (1 - u) + corner[1][k] * u) * (1 - v) + (corner[2][k] * (1 - u) + corner[3][k] * u) * v))); far[y * w + x] = d;
                }
            var seen = new List<double>(); for (int k = 0; k < far.Length; k += 7) if (p[At(k % w, k / w) + 3] > 128) seen.Add(far[k]); seen.Sort(); if (seen.Count == 0) seen.Add(0); double lo = seen[(int)((seen.Count - 1) * .04)], hi = seen[(int)((seen.Count - 1) * .96)];
            for (int k = 0; k < far.Length; k++)
            {
                double s; if (full) { s = Math.Max(0, Math.Min(1, (far[k] - 14) / (Math.Max(70, hi) * .8 - 14))); s = s * s * (3 - 2 * s); } else s = hi - lo < 24 ? 1 : .42 + .58 * Math.Max(0, Math.Min(1, (far[k] - lo) / (hi - lo)));
                ink[k] = (byte)(s * p[At(k % w, k / w) + 3]);
            }
        }

        // ---- Le verre épais des icônes transparentes : une face, sa tranche qui dépasse en bas et prend la lumière, et un reflet qui en fait le tour
        const double Thick = 14; static Color Light(double k) => Color.FromArgb((byte)Math.Round(255 * k), 255, 255, 255); static Color Shadow(double k) => Color.FromArgb((byte)Math.Round(255 * k), 0, 0, 0);
        static LinearGradientBrush Fade(Point from, Point to, params (double at, Color c)[] all) { var b = new LinearGradientBrush { StartPoint = from, EndPoint = to }; foreach (var (at, c) in all) b.GradientStops.Add(new GradientStop(c, at)); return b; }
        static void Slice(DrawingContext dc, Rect face, bool dark)
        {
            var low = face; low.Offset(0, Thick); var edge = Geometry.Combine(new RectangleGeometry(low, Radius, Radius), new RectangleGeometry(face, Radius, Radius), GeometryCombineMode.Exclude, null);
            dc.DrawGeometry(new SolidColorBrush(Shadow(dark ? .16 : .22)), null, edge);
            dc.DrawGeometry(Fade(new Point(0, .5), new Point(1, .5), (0, Light(.10)), (.16, Light(.45)), (.34, Light(dark ? .92 : 1)), (.6, Light(.5)), (.84, Light(.8)), (1, Light(.12))), null, edge);
        }
        static void Shimmer(DrawingContext dc, Rect face, bool dark)
        {
            RectangleGeometry In(double by) { var r = face; r.Inflate(-by, -by); return new RectangleGeometry(r, Radius - by, Radius - by); }
            dc.DrawGeometry(Fade(new Point(.5, 0), new Point(.5, 1), (0, Light(dark ? .16 : .3)), (.3, Light(0)), (.62, Light(0)), (1, Light(dark ? .26 : .5))), null, In(0)); // la lumière entre par le haut et ressort en bas
            for (int i = 0; i < 6; i++) dc.DrawGeometry(null, new Pen(Fade(new Point(0, 0), new Point(1, 1), (0, Light((dark ? .16 : .3) * (1 - i / 6.0))), (.4, Light(0)), (.65, Light(0)), (1, Light((dark ? .13 : .25) * (1 - i / 6.0)))), 3), In(5 + 3 * i)); // elle s'étale un peu dedans
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Shadow(.14)), 2), In(1)); dc.DrawGeometry(null, new Pen(Fade(new Point(.1, 0), new Point(.9, 1), (0, Light(.95)), (.3, Light(.35)), (.5, Light(.12)), (.74, Light(.3)), (1, Light(.75))), 4), In(2.5));
        }

        static Brush Shine
        {
            get { var b = new LinearGradientBrush { StartPoint = new Point(.1, 0), EndPoint = new Point(.9, 1) }; foreach (var (at, a) in new[] { (0.0, 170), (.28, 60), (.5, 18), (.74, 40), (1.0, 120) }) b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 255, 255, 255), at)); return b; }
        }
        /// <param name="dark">Le verre dessous est sombre.</param>
        public ImageSource Draw(int size, bool dark)
        {
            BitmapSource Inked()
            {
                var c = Tint.Ink(dark); var p = new byte[ink.Length * 4]; for (int i = 0; i < ink.Length; i++) { p[4 * i] = c.B; p[4 * i + 1] = c.G; p[4 * i + 2] = c.R; p[4 * i + 3] = ink[i]; }
                var b = BitmapSource.Create(box.Width, box.Height, 96, 96, PixelFormats.Bgra32, null, p, box.Width * 4); b.Freeze(); return b;
            }
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); double s = Side - 2 * Inset; bool thick = Tint.On && Tint.Clear && ink != null; if (thick) s -= Thick; var place = new Rect((Side - s) / 2, Inset, s, s);
            using (var dc = v.RenderOpen())
            {
                var shape = new RectangleGeometry(place, Radius, Radius); bool tint = Tint.On && ink != null; BitmapSource part = tint ? Inked() : new CroppedBitmap(icon, box);
                if (thick) Slice(dc, place, dark); if (tint) dc.DrawGeometry(Tint.Ground(dark), null, shape);
                if (thick) Shimmer(dc, place, dark);
                if (full) { dc.PushClip(shape); dc.DrawImage(part, place); dc.Pop(); }
                else
                {
                    Color C(byte g, byte b) => Color.FromRgb(g, g, b);
                    bool black = dark ? lum > 32 : lum > 235;
                    if (!tint) dc.DrawGeometry(black ? new LinearGradientBrush(C(62, 64), C(36, 38), 90) : new LinearGradientBrush(C(255, 255), C(233, 237), 90), null, shape);
                    double k = s * Share / Math.Max(box.Width, box.Height), w = box.Width * k, h = box.Height * k; dc.DrawImage(part, new Rect((Side - w) / 2, place.Y + (s - h) / 2, w, h));
                }
                // En Liquid Glass, le bord de l'icône prend aussi la lumière : dessiné une fois, il ne coûte rien.
                if (Theme.Liquid && !(tint && Tint.Clear)) dc.DrawGeometry(null, new Pen(Shine, 4), new RectangleGeometry(new Rect(Inset + 2, Inset + 2, s - 4, s - 4), Radius - 2, Radius - 2));
            }
            var r = new RenderTargetBitmap(size, size, 96 * size / Side, 96 * size / Side, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
    }
}
