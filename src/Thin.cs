using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Docks
{
    /// <summary>
    /// Fenêtres transparentes. Dans la version normale, WPF recopie chaque image de la carte graphique vers la mémoire du PC, puis la rend à Windows.
    /// Dans la version d'essai, la fenêtre est ordinaire et Windows la compose directement avec sa transparence : rien n'est recopié.
    /// En échange, ses parties vides ne laissent plus passer les clics : on la découpe donc autour de ce qu'elle montre.
    /// </summary>
    static class Thin
    {
        public static readonly bool On = Updater.Trial || Environment.GetEnvironmentVariable("DOCKS_ESSAI") == "1";

        /// <summary>À appeler dans le constructeur, à la place d'AllowsTransparency.</summary>
        public static void Dress(Window w)
        {
            if (!On) { w.AllowsTransparency = true; w.Background = null; return; }
            w.Background = Brushes.Transparent; w.SourceInitialized += (s, e) => Clear(w);
        }
        /// <summary>Une fenêtre ordinaire déjà créée, dont Windows respecte la transparence.</summary>
        public static void Clear(Window w)
        {
            var h = new WindowInteropHelper(w).Handle; HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
            // Un « flou » limité à une zone vide : Windows tient alors compte de la transparence de chaque pixel.
            var none = CreateRectRgn(0, 0, -1, -1); var b = new Blur { flags = 3 /*ENABLE | BLURREGION*/, enable = 1, region = none }; int r = DwmEnableBlurBehindWindow(h, ref b); DeleteObject(none);
            if (r != 0) Log.Write($"Affichage allégé refusé : {r:X8}");
            int off = 1; Native.DwmSetWindowAttribute(h, 3 /*TRANSITIONS_FORCEDISABLED*/, ref off, 4); // le dock a ses propres animations
        }

        /// <summary>Ne garde de la fenêtre que ces rectangles (en pixels de la fenêtre) ; les clics passent à travers le reste.</summary>
        public static void Cut(IntPtr h, ref string last, params Int32Rect[] parts)
        {
            if (!On || h == IntPtr.Zero) return; var key = string.Join(";", parts.Select(p => p.ToString())); if (key == last) return; last = key;
            var all = CreateRectRgn(0, 0, 0, 0); foreach (var p in parts) { var one = CreateRectRgn(p.X, p.Y, p.X + p.Width, p.Y + p.Height); CombineRgn(all, all, one, 2 /*OR*/); DeleteObject(one); }
            if (SetWindowRgn(h, all, true) == 0) DeleteObject(all); // sinon elle appartient à Windows
        }
        /// <summary>Un rectangle WPF en pixels, arrondi vers l'extérieur.</summary>
        public static Int32Rect Px(double x, double y, double w, double h, double k)
        {
            int l = (int)Math.Floor(x * k), t = (int)Math.Floor(y * k); return new Int32Rect(l, t, Math.Max(0, (int)Math.Ceiling((x + w) * k) - l), Math.Max(0, (int)Math.Ceiling((y + h) * k) - t));
        }

        [StructLayout(LayoutKind.Sequential)] struct Blur { public int flags, enable; public IntPtr region; public int max; }
        [DllImport("dwmapi")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref Blur b);
        [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32")] static extern int CombineRgn(IntPtr to, IntPtr a, IntPtr b, int how);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32")] static extern int SetWindowRgn(IntPtr h, IntPtr r, bool draw);
    }
}
