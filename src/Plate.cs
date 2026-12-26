using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Pose une icône sur un carré arrondi, comme sur Mac. Une icône déjà carrée remplit la place ; les autres reçoivent un fond de la couleur du dock, noir ou blanc (l'inverse seulement si l'icône y serait invisible).</summary>
    class Plate
    {
        Int32Rect box; bool full; double lum; readonly BitmapSource icon;
        const double Side = 256, Inset = 9, Radius = 62, Share = .74;

        /// <summary>Repère le dessin dans l'image. Peut se faire hors du fil d'affichage.</summary>
        public Plate(BitmapSource src)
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
            full = n > .92 * box.Width * box.Height && ratio > .92 && ratio < 1.09; lum = sum / n;
        }

        public ImageSource Draw()
        {
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); double s = Side - 2 * Inset; var place = new Rect(Inset, Inset, s, s);
            using (var dc = v.RenderOpen())
            {
                var shape = new RectangleGeometry(place, Radius, Radius); var part = new CroppedBitmap(icon, box);
                if (full) { dc.PushClip(shape); dc.DrawImage(part, place); }
                else
                {
                    Color C(byte g, byte b) => Color.FromRgb(g, g, b);
                    bool dark = Theme.Dark ? lum > 32 : lum > 235;
                    dc.DrawGeometry(dark ? new LinearGradientBrush(C(62, 64), C(36, 38), 90) : new LinearGradientBrush(C(255, 255), C(233, 237), 90), null, shape);
                    double k = s * Share / Math.Max(box.Width, box.Height), w = box.Width * k, h = box.Height * k; dc.DrawImage(part, new Rect((Side - w) / 2, (Side - h) / 2, w, h));
                }
            }
            var r = new RenderTargetBitmap((int)Side, (int)Side, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
    }
}
