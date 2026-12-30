using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Le même dessin en grand : Windows ne garde des icônes en arrière-plan qu'une image minuscule, l'appli en a presque toujours une grande dans ses fichiers.</summary>
    static partial class Icons
    {
        /// <summary>Une taille d'une icône, lue seulement si on en a besoin.</summary>
        class Entry { public int Size, Bits; public Func<BitmapSource> Read; }

        static readonly ConcurrentDictionary<string, (BitmapSource img, bool deep)> larger = new ConcurrentDictionary<string, (BitmapSource, bool)>(); static readonly ConcurrentDictionary<string, int> dug = new ConcurrentDictionary<string, int>();
        /// <summary>Deux fois la taille affichée : réduite de moitié, une image a des bords lisses.</summary>
        static readonly int Want = 48 * (int)Math.Ceiling(System.Drawing.Graphics.FromHwnd(IntPtr.Zero).DpiX / 96);

        /// <summary>La grande image de cette icône, ou null. En profondeur : aussi dans les fichiers voisins du programme, plus long, donc à préparer d'avance.</summary>
        public static BitmapSource Larger(string exe, byte[] png, BitmapSource shot, bool deep, List<IntPtr> windows = null)
        {
            if (shot.PixelWidth >= Want) return null; var key = exe + "|" + png.Aggregate(17, (h, x) => unchecked(h * 31 + x)) + "|" + png.Length;
            if (larger.TryGetValue(key, out var had) && (had.img != null || had.deep || !deep)) return had.img;
            if (deep && dug.AddOrUpdate(exe, 1, (_, n) => n + 1) > 12) deep = false; // une icône animée : ses images n'en finissent pas
            BitmapSource found = null; double best = 10; int w = shot.PixelWidth, h2 = shot.PixelHeight; var clock = Stopwatch.StartNew(); if (Seen(shot))
                foreach (var f in Near(exe, deep))
                {
                    if (clock.ElapsedMilliseconds > 6000) break;
                    try
                    {
                        Groups(f, g =>
                        {
                            var sizes = g.GroupBy(e => e.Size).Select(s => s.OrderByDescending(e => e.Bits).First()).OrderBy(e => e.Size).ToList(); if (sizes.Count == 0 || sizes.Last().Size <= w) return;
                            foreach (var e in sizes.Where(e => e.Size >= w).Take(3))
                            {
                                var i = e.Read(); if (i == null) continue; var (mean, off) = Far(i, shot); if (mean >= best || off > .04 * w * h2) continue;
                                var big = sizes.Where(s => s.Size >= Want).Select(s => s.Read()).Where(b => b != null).ToList(); var pick = big.FirstOrDefault(Smooth) ?? big.FirstOrDefault() ?? sizes.Last().Read(); if (pick != null) { found = pick; best = mean; }
                            }
                        });
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is FileFormatException || e is ArgumentException || e is OverflowException || e is COMException) { /* fichier illisible : on passe */ }
                    if (best < 1) break;
                }
            // À défaut, celle que l'appli donne à sa fenêtre.
            if (found == null && deep && windows != null && Seen(shot)) foreach (var h in windows.Take(20)) if (OfWindow(h) is BitmapSource i && i.PixelWidth > w) { var (mean, off) = Far(i, shot); if (mean < best && off <= .04 * w * h2) { best = mean; found = i; } }
            larger[key] = (found, deep); return found;
        }

        static BitmapSource OfWindow(IntPtr h)
        {
            if (SendMessageTimeout(h, 0x7F /*WM_GETICON*/, new IntPtr(1) /*la grande*/, IntPtr.Zero, 2 /*ABORTIFHUNG*/, 60, out var i) == IntPtr.Zero || i == IntPtr.Zero) return null;
            try { var b = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHIcon(i, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Pbgra32, null, 0); b.Freeze(); return b; } catch (Exception e) when (e is COMException || e is ArgumentException) { return null; }
        }
        [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint how, uint ms, out IntPtr got);

        /// <summary>Où une appli range ses icônes : dans son programme, sinon à côté.</summary>
        static IEnumerable<string> Near(string exe, bool deep)
        {
            yield return exe; string dir = Path.GetDirectoryName(exe), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), name = Path.GetFileNameWithoutExtension(exe); bool system = exe.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase);
            string Mun(string f) => Path.Combine(win, "SystemResources", Path.GetFileName(f) + ".mun"); // Windows 11 met là les images de ses propres programmes
            if (system && File.Exists(Mun(exe))) yield return Mun(exe); if (!deep) yield break; var list = new List<string>();
            try
            {
                if (system)
                {
                    if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) { dir = Environment.SystemDirectory; list.AddRange(new[] { "stobject.dll", "hotplug.dll", "bthprops.cpl", "fsquirt.exe", "pnidui.dll", "SndVolSSO.dll", "dxgwdi.dll" }.Select(f => Path.Combine(dir, f)).Where(File.Exists)); }
                    else list.AddRange(Directory.GetFiles(dir, name.Substring(0, Math.Min(8, name.Length)) + "*").Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)));
                    list.AddRange(list.Select(Mun).Where(File.Exists).ToList());
                }
                else
                {
                    // Une appli faite avec Electron (Discord, par exemple) garde ses images dans des archives.
                    foreach (var d in new[] { Path.Combine(dir, "resources") }.Concat(Directory.Exists(Path.Combine(dir, "modules")) ? Directory.GetDirectories(Path.Combine(dir, "modules")).SelectMany(m => Directory.GetDirectories(m)) : new string[0]).Where(Directory.Exists)) list.AddRange(Directory.GetFiles(d, "*.asar"));
                    var kinds = new[] { ".ico", ".png", ".exe", ".dll" }; var rooms = new[] { "resources", "assets", "images", "icons", "img", "res" };
                    list.AddRange(new[] { dir }.Concat(Directory.GetDirectories(dir).Where(d => rooms.Contains(Path.GetFileName(d).ToLowerInvariant()))).SelectMany(d => Directory.GetFiles(d)).Where(f => kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => Array.IndexOf(kinds, Path.GetExtension(f).ToLowerInvariant())).Take(80));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* dossier fermé */ }
            foreach (var f in list) if (!f.Equals(exe, StringComparison.OrdinalIgnoreCase)) yield return f;
        }

        /// <summary>Chaque icône d'un fichier, avec toutes ses tailles.</summary>
        static void Groups(string file, Action<List<Entry>> each)
        {
            var kind = Path.GetExtension(file).ToLowerInvariant();
            if (kind == ".ico" || kind == ".png")
            {
                if (new FileInfo(file).Length > 1 << 20) return; BitmapDecoder d; using (var s = File.OpenRead(file)) d = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                each(d.Frames.Where(f => f.PixelWidth == f.PixelHeight && f.PixelWidth <= 512).Select(f => { if (f.CanFreeze) f.Freeze(); return new Entry { Size = f.PixelWidth, Bits = f.Format.BitsPerPixel, Read = () => f }; }).ToList()); return;
            }
            if (kind == ".asar") { Archive(file, each); return; }
            var m = LoadLibraryEx(file, IntPtr.Zero, 0x22 /*données seulement*/); if (m == IntPtr.Zero) return;
            try
            {
                EnumResourceNames(m, new IntPtr(14) /*groupe d'icônes*/, (mod, type, name, l) =>
                {
                    try
                    {
                        var r = FindResource(m, name, type); if (r == IntPtr.Zero) return true; int size = SizeofResource(m, r); var p = LockResource(LoadResource(m, r)); if (p == IntPtr.Zero || size < 6) return true;
                        var g = new List<Entry>(); int n = Marshal.ReadInt16(p, 4);
                        for (int i = 0; i < n && 6 + 14 * (i + 1) <= size; i++) { int at = 6 + 14 * i, wide = Marshal.ReadByte(p, at), id = (ushort)Marshal.ReadInt16(p, at + 12); if (wide == 0) wide = 256; g.Add(new Entry { Size = wide, Bits = Marshal.ReadInt16(p, at + 6), Read = () => One(m, id, wide) }); }
                        each(g);
                    }
                    catch (Exception e) { Log.Write("Icônes de " + file, e); return false; } // une erreur ici, appelée par Windows, fermerait le programme
                    return true;
                }, IntPtr.Zero);
            }
            finally { FreeLibrary(m); }
        }
        static readonly System.Text.RegularExpressions.Regex Packed = new System.Text.RegularExpressions.Regex("\"([^\"]*(?:tray|icon|logo|status|badge|notif|app)[^\"]*\\.(?:png|ico))\":\\{\"size\":(\\d+),\"offset\":\"(\\d+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        /// <summary>Une archive d'Electron : la liste des fichiers en tête, puis tous leurs octets à la suite.</summary>
        static void Archive(string file, Action<List<Entry>> each)
        {
            using (var s = File.OpenRead(file)) using (var r = new BinaryReader(s))
            {
                if (r.ReadInt32() != 4) return; long start = 8L + r.ReadUInt32(); r.ReadInt32(); int n = r.ReadInt32(); if (n <= 0 || n > 32 << 20 || n > start) return; var names = System.Text.Encoding.UTF8.GetString(r.ReadBytes(n));
                foreach (var m in Packed.Matches(names).Cast<System.Text.RegularExpressions.Match>().Where(m => m.Groups[2].Length < 7).OrderByDescending(m => m.Groups[1].Value.IndexOf("tray", StringComparison.OrdinalIgnoreCase) >= 0).Take(150))
                {
                    long at = start + long.Parse(m.Groups[3].Value); int size = int.Parse(m.Groups[2].Value); if (at + size > s.Length || size < 60) continue; s.Position = at; BitmapDecoder d;
                    try { d = BitmapDecoder.Create(new MemoryStream(r.ReadBytes(size)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); } catch (Exception e) when (e is NotSupportedException || e is FileFormatException) { continue; }
                    each(d.Frames.Where(f => f.PixelWidth == f.PixelHeight && f.PixelWidth <= 512).Select(f => { if (f.CanFreeze) f.Freeze(); return new Entry { Size = f.PixelWidth, Bits = f.Format.BitsPerPixel, Read = () => f }; }).ToList());
                }
            }
        }
        static BitmapSource One(IntPtr m, int id, int size)
        {
            var r = FindResource(m, new IntPtr(id), new IntPtr(3) /*icône*/); if (r == IntPtr.Zero) return null; var h = CreateIconFromResourceEx(LockResource(LoadResource(m, r)), SizeofResource(m, r), true, 0x30000, size, size, 0); if (h == IntPtr.Zero) return null;
            try { var i = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Pbgra32, null, 0); i.Freeze(); return i; } finally { DestroyIcon(h); }
        }
        [DllImport("user32")] static extern IntPtr CreateIconFromResourceEx(IntPtr bits, int size, bool icon, int version, int cx, int cy, int flags);

        static byte[] Dots(BitmapSource b) { var c = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0); var d = new byte[c.PixelWidth * c.PixelHeight * 4]; c.CopyPixels(d, c.PixelWidth * 4, 0); return d; }
        static bool Seen(BitmapSource b) => Dots(b).Where((x, i) => i % 4 == 3 && x > 60).Count() > b.PixelWidth * b.PixelHeight / 20;
        /// <summary>Ses bords sont adoucis, et non découpés en escalier.</summary>
        static bool Smooth(BitmapSource b) => Dots(b).Where((x, i) => i % 4 == 3 && x > 8 && x < 247).Count() > b.PixelWidth;
        /// <summary>Une icône toute noire sur le verre sombre, ou toute blanche sur le verre clair, ne se verrait pas : elle prend le ton inverse. Les autres restent comme elles sont.</summary>
        public static BitmapSource Readable(BitmapSource i, bool dark)
        {
            if (i == null) return null; var known = readable.GetOrCreateValue(i); lock (known) return known[dark ? 1 : 0] ?? (known[dark ? 1 : 0] = Flip(i, dark));
        }
        class Pair { readonly BitmapSource[] two = new BitmapSource[2]; public BitmapSource this[int n] { get => two[n]; set => two[n] = value; } }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, Pair> readable = new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, Pair>();
        static BitmapSource Flip(BitmapSource i, bool dark)
        {
            var b = i.Format == PixelFormats.Bgra32 ? i : new FormatConvertedBitmap(i, PixelFormats.Bgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; var px = new byte[4 * w * h]; b.CopyPixels(px, 4 * w, 0); double all = 0, lost = 0;
            for (int n = 0; n < px.Length; n += 4)
            {
                int a = px[n + 3], most = Math.Max(px[n], Math.Max(px[n + 1], px[n + 2])), least = Math.Min(px[n], Math.Min(px[n + 1], px[n + 2])); all += a; if (most - least < 40 && (dark ? most < 70 : least > 200)) lost += a;
            }
            if (all == 0 || lost < .85 * all) return i;
            for (int n = 0; n < px.Length; n += 4) for (int c = 0; c < 3; c++) px[n + c] = (byte)(255 - px[n + c]);
            var to = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, 4 * w); to.Freeze(); return to;
        }

        /// <summary>De combien une grande image, ramenée à la taille de la petite, s'en éloigne : en moyenne, et le nombre de points tout autres.</summary>
        public static (double mean, int off) Far(BitmapSource big, BitmapSource small)
        {
            int w = small.PixelWidth, h = small.PixelHeight, W = big.PixelWidth, H = big.PixelHeight; byte[] s = Dots(small), g = Dots(big); double sum = 0; int off = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int x0 = x * W / w, x1 = Math.Max(x0 + 1, (x + 1) * W / w), y0 = y * H / h, y1 = Math.Max(y0 + 1, (y + 1) * H / h); double worst = 0;
                    for (int c = 0; c < 4; c++) { double t = 0; for (int j = y0; j < y1; j++) for (int i = x0; i < x1; i++) t += g[(j * W + i) * 4 + c]; double d = Math.Abs(t / ((x1 - x0) * (y1 - y0)) - s[(y * w + x) * 4 + c]); sum += d; worst = Math.Max(worst, d); }
                    if (worst > 100) off++;
                }
            return (sum / (4.0 * w * h), off);
        }
    }
}
