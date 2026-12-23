using System;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Docks
{
    /// <summary>Lit le texte d'une image avec la reconnaissance de Windows, sur ce PC, sans internet.</summary>
    static class Reader
    {
        /// <summary>Le texte, une ligne par ligne ; vide s'il n'y en a pas ; null si Windows n'a aucune langue pour lire.</summary>
        public static Task<string> Read(BitmapSource img) => Task.Run(async () =>
        {
            var eng = OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(e => e != null);
            if (eng == null) return null;
            // Le texte d'écran est petit : agrandi deux fois, il est bien mieux lu.
            double max = OcrEngine.MaxImageDimension, side = Math.Max(img.PixelWidth, img.PixelHeight), k = Math.Min(max / side, side < 2000 ? 2 : 1);
            BitmapSource s = Math.Abs(k - 1) < .001 ? img : new TransformedBitmap(img, new ScaleTransform(k, k)); s = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0);
            int w = s.PixelWidth, h = s.PixelHeight; var px = new byte[w * h * 4]; s.CopyPixels(px, w * 4, 0);
            using (var b = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore))
                return string.Join("\r\n", (await eng.RecognizeAsync(b)).Lines.Select(l => l.Text)).Trim();
        });
    }
}
