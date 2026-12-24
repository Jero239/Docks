using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace Docks
{
    /// <summary>L'image d'un fichier dans une grille : gardée d'une ouverture à l'autre, et relue seulement si le fichier a changé.</summary>
    static class Thumbs
    {
        public class Look
        {
            public string Stamp;
            public BitmapSource Image;
            /// <summary>L'aperçu du fichier lui-même, et non une icône : il reçoit des coins arrondis.</summary>
            public bool Real;
        }

        public const double Wide = 88, High = 66;
        const double Icon = 58;
        const int Kept = 160;
        static readonly ConcurrentDictionary<string, Look> looks = new ConcurrentDictionary<string, Look>(StringComparer.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ Les plus récents d'un dossier

        /// <summary>Les derniers téléchargements déjà lus ; null tant que le dossier ne l'a pas été.</summary>
        public static List<string> Latest { get; private set; }
        static int warmed = -1;

        /// <summary>Les douze plus récents, sans les fichiers cachés ni ceux encore en cours de téléchargement. Null si le dossier est inaccessible.</summary>
        public static List<string> Read(string dir)
        {
            try
            {
                const FileAttributes Hidden = FileAttributes.Hidden | FileAttributes.System;
                return Latest = new DirectoryInfo(dir).EnumerateFileSystemInfos()
                    .Where(f => (f.Attributes & Hidden) == 0 && !Downloading.IsPartial(f.Name))
                    .OrderByDescending(f => f.LastWriteTimeUtc).Take(12).Select(f => f.FullName).ToList();
            }
            catch (Exception e) { Log.Write("Téléchargements", e); return Latest = null; }
        }

        /// <summary>Prépare la liste et les images avant qu'on ouvre le menu. Ne fait rien si le dossier n'a pas bougé.</summary>
        public static void Warm(string dir)
        {
            int now = Downloading.Changes; if (now == warmed) return;
            warmed = now;
            foreach (var f in Read(dir) ?? new List<string>()) Get(f);
        }

        // ------------------------------------------------------------------ L'image d'un fichier

        /// <summary>La fenêtre Fichiers est fermée : ses images ne servent plus.</summary>
        public static void Forget() { looks.Clear(); warmed = -1; }
        public static Look Known(string path) => looks.TryGetValue(path, out var l) ? l : null;

        /// <summary>À appeler hors du fil d'affichage.</summary>
        public static Look Get(string path)
        {
            var stamp = Stamp(path); if (looks.TryGetValue(path, out var had) && had.Stamp == stamp) return had;
            var (img, real) = Icons.Look(path); var l = new Look { Stamp = stamp, Image = img, Real = real && Solid(img) };
            if (looks.Count >= Kept) looks.Clear();
            return looks[path] = l;
        }
        static string Stamp(string path)
        {
            try { var f = new FileInfo(path); return f.Exists ? f.LastWriteTimeUtc.Ticks + "|" + f.Length : Directory.GetLastWriteTimeUtc(path).Ticks.ToString(); }
            catch (Exception) { return null; }
        }

        /// <summary>Opaque jusque dans les coins. Une image détourée, elle, se montre telle quelle.</summary>
        static bool Solid(BitmapSource b)
        {
            var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); var p = new byte[4]; int w = b.PixelWidth - 1, h = b.PixelHeight - 1;
            return new[] { (0, 0), (w, 0), (0, h), (w, h) }.All(at => { c.CopyPixels(new Int32Rect(at.Item1, at.Item2, 1, 1), p, 4, 0); return p[3] > 250; });
        }

        // ------------------------------------------------------------------ Son dessin

        /// <summary>Une case toujours de la même taille, quelle que soit l'image.</summary>
        /// <param name="wanted">Faux : la case n'est déjà plus à l'écran, son image ne sert plus.</param>
        public static FrameworkElement Show(string path, Action<ImageSource> got, Func<bool> wanted = null)
        {
            var box = new Grid { Width = Wide, Height = High }; var known = Known(path); if (known != null) Put(known); Load(); return box;

            async void Load()
            {
                try
                {
                    if (wanted != null && known == null) { await System.Threading.Tasks.Task.Delay(40); if (!wanted()) return; }
                    var l = await System.Threading.Tasks.Task.Run(() => Get(path)); if (l == known) return;
                    Put(l); if (known == null && Anim.On) box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                }
                catch (Exception e) { Log.Write("Vignette de " + path, e); }
            }
            void Put(Look l) { box.Children.Clear(); if (l.Image == null) return; box.Children.Add(l.Real ? Photo(l.Image, path) : Plain(l.Image)); got(l.Image); }
        }

        static UIElement Plain(BitmapSource img)
        {
            var i = new Image { Source = img, Width = Icon, Height = Icon, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i;
        }

        static readonly string[] Media = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v" };
        static UIElement Photo(BitmapSource img, string path)
        {
            double w = img.PixelWidth, h = img.PixelHeight, ratio = w / h;
            // Photos et vidéos remplissent la case. Une page, une bande très étroite ou une toute petite image gardent leur forme.
            bool fill = Media.Contains(Path.GetExtension(path).ToLowerInvariant()) && w >= Wide && h >= High && ratio > .45 && ratio < 2.3;
            double k = Math.Min(1, Math.Min(Wide / w, High / h)), radius = fill ? 9 : 5;
            var g = new Grid { Width = fill ? Wide : Math.Max(6, w * k), Height = fill ? High : Math.Max(6, h * k), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var pic = new Rectangle { RadiusX = radius, RadiusY = radius, Fill = new ImageBrush(img) { Stretch = Stretch.UniformToFill } }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            // Un filet détache une image blanche d'un panneau blanc, ou noire d'un panneau noir.
            var line = new Rectangle { RadiusX = radius, RadiusY = radius, StrokeThickness = 1 }; line.SetResourceReference(Shape.StrokeProperty, "Track");
            g.Children.Add(pic); g.Children.Add(line); return g;
        }

        // ------------------------------------------------------------------ Son nom

        /// <summary>Le nom sur deux lignes au plus, coupé au milieu comme dans le Finder : la fin et l'extension restent lisibles.</summary>
        public static string Short(string name, double width, double size)
        {
            var face = new Typeface((FontFamily)Application.Current.Resources["Font"], FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            bool Fits(string t) => new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, Brushes.Black, 1) { MaxTextWidth = width }.Height < size * 3;
            if (Fits(name)) return name;
            int tail = Math.Min(name.Length / 2, Math.Min(12, Path.GetExtension(name).Length + 5)); var end = name.Substring(name.Length - tail).TrimStart();
            string Cut(int n) => name.Substring(0, n).TrimEnd() + "…" + end;
            int low = 1, high = name.Length - tail;
            while (low < high) { int mid = (low + high + 1) / 2; if (Fits(Cut(mid))) low = mid; else high = mid - 1; }
            return Cut(low);
        }
    }
}
