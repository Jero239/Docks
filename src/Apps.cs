using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    static partial class Icons
    {
        static readonly ConcurrentDictionary<string, ImageSource> cache = new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Icône haute définition de n'importe quel élément du shell (exe, dossier, appli du Store…).</summary>
        public static ImageSource Get(string path, int size = 256, bool fresh = false)
        {
            if (string.IsNullOrEmpty(path)) return null; if (path == Explorer.App) return AppIcon.Of("fichiers");
            var key = size + "|" + path;
            if (!fresh && cache.TryGetValue(key, out var hit)) return hit;
            var img = Load(path, size); if (img != null) cache[key] = img;
            return img;
        }
        /// <summary>Les dossiers ont changé d'icône : tout sera relu.</summary>
        public static void Forget() => cache.Clear();
        static BitmapSource Load(string path, int size)
        {
            BitmapSource img = null; var link = Links.Icon(path);
            if (link != null && link.Count > 0)
            {
                bool Drawn(string f) => Pictures.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant());
                img = link.Where(f => !Drawn(f)).Select(Own).FirstOrDefault(i => i != null) ?? link.OrderBy(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).Select(f => Drawn(f) ? Real(f, size) : Load(f, size)).FirstOrDefault(i => i != null);
                if (img != null && img.PixelWidth > size) { img = new CachedBitmap(new TransformedBitmap(img, new ScaleTransform((double)size / img.PixelWidth, (double)size / img.PixelHeight)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); img.Freeze(); } if (img != null) return img;
            }
            if (size == 256 && Source(path) is string exe) { var s = Stamp(exe); if ((img = Own(exe)) != null) { stamps[path] = s; return img; } }
            try
            {
                if (Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var o) == 0)
                    // Quand l'icône est trop petite, Windows l'entoure d'un cadre : on redemande alors une taille plus basse.
                    foreach (var n in new[] { size, 48, 32 })
                    {
                        BitmapSource Ask(int d) { if (((IShellItemImageFactory)o).GetImage(new SIZE { cx = d, cy = d }, 4 /*ICONONLY*/, out var hbm) != 0) return null; try { return FromHBitmap(hbm); } finally { Native.DeleteObject(hbm); } }
                        var got = Ask(n); if (got == null) continue; img = got;
                        if (!Framed(n > 48 && n < 256 ? Ask(256) ?? img : img)) break; // réduit, le cadre devient flou et ne se reconnaît plus
                    }
            }
            catch (Exception e) { Log.Write("Icône de " + path, e); }
            return img;
        }

        // ---- Une application mise à jour peut changer d'icône : Windows garde souvent l'ancienne, on lit donc celle du programme lui-même.
        static readonly ConcurrentDictionary<string, string> stamps = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static string Stamp(string f) { try { var i = new FileInfo(f); return i.Exists ? i.LastWriteTimeUtc.Ticks + "|" + i.Length : null; } catch (Exception) { return null; } }
        /// <summary>Le programme dont cet élément montre l'icône ; null si c'est à Windows de le savoir.</summary>
        static string Source(string path)
        {
            bool Holds(string f) => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase); if (Holds(path) && System.IO.Path.IsPathRooted(path)) return path;
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                dynamic l = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(path); string at = l.IconLocation ?? ""; int cut = at.LastIndexOf(','); if (cut < 0) return null;
                if (at.Substring(cut + 1).Trim() != "0") return null; string f = Environment.ExpandEnvironmentVariables(at.Substring(0, cut).Trim().Trim('"')); if (f == "") f = l.TargetPath;
                return Holds(f) && File.Exists(f) ? f : null;
            }
            catch (Exception) { return null; }
        }
        /// <summary>Relit cette icône. Vrai si elle a changé.</summary>
        public static bool Renew(string path)
        {
            var key = "256|" + path; if (!cache.TryGetValue(key, out var old)) return false;
            if (stamps.TryGetValue(path, out var was)) { var exe = Source(path); var now = exe == null ? null : Stamp(exe); if (now == was || now == null) return false; } // en pleine mise à jour, le fichier manque un instant
            var img = Load(path, 256); if (img == null || Same(old as BitmapSource, img)) return false;
            foreach (var k in cache.Keys.Where(k => k.EndsWith("|" + path, StringComparison.OrdinalIgnoreCase)).ToList()) cache.TryRemove(k, out _); cache[key] = img; return true;
        }
        static bool Same(BitmapSource a, BitmapSource b)
        {
            if (a == null || a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight || a.Format != b.Format) return false;
            int n = a.PixelWidth * 4; byte[] x = new byte[n * a.PixelHeight], y = new byte[x.Length]; a.CopyPixels(x, n, 0); b.CopyPixels(y, n, 0); return x.SequenceEqual(y);
        }
        /// <summary>L'icône principale d'un programme, lue dans son fichier. Null s'il n'en a pas de grande : Windows s'en sort mieux avec les petites.</summary>
        static BitmapSource Own(string exe)
        {
            try
            {
                if (exe.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) { var ico = File.ReadAllBytes(exe); int n = ico.Length < 6 ? 0 : ico[4] + 256 * ico[5]; return Enumerable.Range(0, n).Any(i => 6 + 16 * i < ico.Length && ico[6 + 16 * i] == 0) ? Pull(exe) : null; }
                var m = LoadLibraryEx(exe, IntPtr.Zero, 0x22 /*données seulement*/); if (m == IntPtr.Zero) return null; bool big = false;
                try
                {
                    EnumResourceNames(m, new IntPtr(14) /*groupe d'icônes*/, (mod, type, name, l) =>
                    {
                        var r = FindResource(m, name, type); if (r == IntPtr.Zero) return false; int size = SizeofResource(m, r); var p = LockResource(LoadResource(m, r)); if (p == IntPtr.Zero || size < 6) return false;
                        int n = Marshal.ReadInt16(p, 4); for (int i = 0; i < n && 6 + 14 * i < size; i++) big |= Marshal.ReadByte(p, 6 + 14 * i) == 0; return false; // 0 : 256 pixels ; seule la première compte
                    }, IntPtr.Zero);
                }
                finally { FreeLibrary(m); }
                return big ? Pull(exe) : null;
            }
            catch (Exception e) { Log.Write("Icône dans " + exe, e); return null; }

            BitmapSource Pull(string file)
            {
                if (PrivateExtractIcons(file, 0, 256, 256, out var h, out _, 1, 0) != 1 || h == IntPtr.Zero) return null;
                try { var i = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Pbgra32, null, 0); i.Freeze(); return i; } finally { DestroyIcon(h); }
            }
        }
        delegate bool EnumNames(IntPtr m, IntPtr type, IntPtr name, IntPtr l);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string f, IntPtr z, uint flags);
        [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr m);
        [DllImport("kernel32", EntryPoint = "EnumResourceNamesW")] static extern bool EnumResourceNames(IntPtr m, IntPtr type, EnumNames cb, IntPtr l);
        [DllImport("kernel32", EntryPoint = "FindResourceW")] static extern IntPtr FindResource(IntPtr m, IntPtr name, IntPtr type);
        [DllImport("kernel32")] static extern int SizeofResource(IntPtr m, IntPtr r);
        [DllImport("kernel32")] static extern IntPtr LoadResource(IntPtr m, IntPtr r);
        [DllImport("kernel32")] static extern IntPtr LockResource(IntPtr d);
        [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "PrivateExtractIconsW")] static extern int PrivateExtractIcons(string f, int index, int cx, int cy, out IntPtr icon, out int id, int n, int flags);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);

        static readonly string[] Pictures = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff" };
        /// <summary>Aperçu d'un fichier comme dans l'Explorateur : l'image ou la vidéo elle-même, sinon son icône.</summary>
        public static ImageSource Preview(string path, int size) => Real(path, size) ?? Ask(path, size, 0) ?? Get(path, size);
        /// <summary>La même chose pour une grille de fichiers, en disant si c'est le fichier lui-même qu'on voit ou seulement son icône.</summary>
        public static (BitmapSource img, bool real) Look(string path, int size = 256)
        {
            var r = Directory.Exists(path) ? null : Real(path, size); return r != null ? (r, true) : (Load(path, 256) ?? Ask(path, 256, 0), false);
        }
        /// <summary>Miniature de Windows (photos remises droites, vidéos). Si elles sont coupées dans Windows, l'image est lue directement.</summary>
        static BitmapSource Real(string path, int size)
        {
            var r = Ask(path, size, 8 /*THUMBNAILONLY*/); if (r != null) return r;
            if (Pictures.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant())) try { return Shots.Load(path, size); } catch { }
            return null;
        }
        static BitmapSource Ask(string path, int size, int how)
        {
            try
            {
                if (Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var o) == 0 && ((IShellItemImageFactory)o).GetImage(new SIZE { cx = size, cy = size }, how, out var hbm) == 0)
                    try { return FromHBitmap(hbm); } finally { Native.DeleteObject(hbm); }
            }
            catch (Exception e) { Log.Write("Aperçu de " + path, e); }
            return null;
        }

        /// <summary>Vrai si l'image n'est qu'un cadre au ras des bords, vide juste à l'intérieur, avec une petite icône au milieu.</summary>
        static bool Framed(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight; if (b.Format != PixelFormats.Pbgra32 || w < 24 || w != h) return false;
            var p = new int[w * h]; b.CopyPixels(p, w * 4, 0); int A(int x, int y) => p[y * w + x] >> 24 & 255; int edge = Math.Max(2, w / 32), inside = w / 8;
            for (int k = 1; k < 8; k++)
            {
                int at = k * w / 8; int Most(Func<int, int> a) => Enumerable.Range(0, edge).Max(a);
                if (Math.Min(Math.Min(Most(d => A(at, d)), Most(d => A(at, h - 1 - d))), Math.Min(Most(d => A(d, at)), Most(d => A(w - 1 - d, at)))) < 25) return false; // le trait fait tout le tour
                if (Math.Max(Math.Max(A(at, inside), A(at, h - 1 - inside)), Math.Max(A(inside, at), A(w - 1 - inside, at))) > 12) return false;
            }
            return true;
        }

        static BitmapSource FromHBitmap(IntPtr hbm)
        {
            // CreateBitmapSourceFromHBitmap perd la transparence : on relit les pixels et on les déclare en alpha prémultiplié.
            var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
            if (src.Format.BitsPerPixel != 32) { src.Freeze(); return src; }
            var px = new byte[stride * h]; src.CopyPixels(px, stride, 0);
            bool alpha = false; for (int i = 3; i < px.Length && !alpha; i += 4) alpha = px[i] != 0;
            var r = BitmapSource.Create(w, h, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, px, stride);
            r.Freeze(); return r;
        }

        public static string DisplayName(string path)
        {
            if (path == Explorer.App) return "Finder";
            try
            {
                if (Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var o) == 0 &&
                    ((IShellItem)o).GetDisplayName(0, out var n) == 0) return n;
            }
            catch (Exception e) { Log.Write("Nom de " + path, e); }
            return null;
        }
    }

    /// <summary>Suit la taille d'une fenêtre en plein écran : Windows ne prévient que tard quand elle en sort.</summary>
    class Follow
    {
        readonly Native.WinEventProc proc; IntPtr hook, on;
        public Follow(Action moved) { var d = System.Windows.Threading.Dispatcher.CurrentDispatcher; proc = (k, ev, h, obj, c, th, t) => { if (obj == 0 && h == on) d.BeginInvoke(moved); }; }
        public void On(IntPtr h)
        {
            if (h == on) return; on = h; if (hook != IntPtr.Zero) { Native.UnhookWinEvent(hook); hook = IntPtr.Zero; }
            if (h != IntPtr.Zero) { var thread = Native.GetWindowThreadProcessId(h, out var pid); hook = Native.SetWinEventHook(0x800B /*place*/, 0x800B, IntPtr.Zero, proc, pid, thread, 0); }
        }
    }

    class AppInfo
    {
        public string Name { get; set; }
        public string Path, Exe, Aumid;
        public ImageSource Icon => Icons.Get(Path, 64);
        public string PinGlyph => Pinned ? "\uE73E" : "\uE710";
        public string PinHelp => (Pinned ? "Retirer du dock : " : "Garder dans le dock : ") + Name;
        public bool Pinned { get { var me = ToFavorite(); return Settings.Current.Favorites.Any(f => Apps.Twin(f, me)); } }
        public Favorite ToFavorite() => new Favorite { Name = Name, Path = Path, Exe = Exe, Aumid = Aumid };
    }

    static class Apps
    {
        public const string AppsFolder = "shell:AppsFolder\\";
        static Task<List<AppInfo>> all; static Thread reader;

        /// <summary>Toutes les applications du menu Démarrer, y compris celles du Store.</summary>
        public static Task<List<AppInfo>> All(bool refresh = false)
        {
            if (all != null && (!refresh || !all.IsCompleted)) return all;
            var before = reader; var known = all?.Result; var t = new TaskCompletionSource<List<AppInfo>>();
            var th = new Thread(() =>
            {
                before?.Join(); // deux lectures à la fois se gênent : l'une finit en libérant ce que l'autre utilise
                var list = new List<AppInfo>();
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
                    {
                        string id = i.Path, name = i.Name;
                        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) continue;
                        if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue; // liens « site de l'éditeur »
                        if (Explorer.On && Explorer.IsTheirs(id)) continue; string exe = null;
                        try { exe = i.ExtendedProperty("System.Link.TargetParsingPath") as string; } catch { }
                        list.Add(new AppInfo { Name = name, Path = AppsFolder + id, Exe = exe, Aumid = id });
                    }
                }
                catch (Exception e) { Log.Write("Liste des applications", e); if (known != null) list = known.Where(a => a.Path != Explorer.App).ToList(); }
                if (Explorer.On) list.Add(Explorer.Info);
                t.SetResult(list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); reader = th; th.Start();
            return all = t.Task;
        }

        /// <summary>La même application. Deux raccourcis de noms différents vers un même programme restent deux choses.</summary>
        public static bool Twin(Favorite a, Favorite b)
        {
            bool Eq(string x, string y) => x != null && string.Equals(x, y, StringComparison.OrdinalIgnoreCase); bool Link(Favorite f) => f.Path?.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) == true;
            if (Eq(a.Path, b.Path) || Eq(a.Aumid, b.Aumid)) return true; if (!Eq(a.Exe, b.Exe) || a.Exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) || a.Aumid != null && b.Aumid != null) return false; return Eq(a.Name, b.Name) || !(Link(a) && Link(b));
        }
        public static Favorite FromFile(string path)
        {
            var f = new Favorite { Path = path, Name = Icons.DisplayName(path) ?? System.IO.Path.GetFileNameWithoutExtension(path) };
            if (f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) f.Name = Describe(path) ?? f.Name.Substring(0, f.Name.Length - 4);
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) f.Exe = path;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                if (f.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) f.Name = f.Name.Substring(0, f.Name.Length - 4);
                try
                {
                    dynamic l = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(path);
                    string exe = l.TargetPath;
                    if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) f.Exe = exe;
                    // On garde notre copie du raccourci : l'original peut être supprimé du Bureau.
                    var dir = System.IO.Path.Combine(Log.Dir, "Raccourcis"); Directory.CreateDirectory(dir);
                    var copy = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(path));
                    if (!string.Equals(copy, path, StringComparison.OrdinalIgnoreCase)) File.Copy(path, copy, true);
                    f.Path = copy;
                }
                catch (Exception e) { Log.Write("Raccourci " + path, e); }
            }
            return f;
        }

        /// <summary>Premier lancement : on reprend les applications épinglées à la barre des tâches.</summary>
        public static List<Favorite> Defaults()
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var list = new List<Favorite> { new Favorite { Name = "Explorateur de fichiers", Path = win + "\\explorer.exe", Exe = win + "\\explorer.exe" } };
            try
            {
                var pins = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (Directory.Exists(pins))
                    foreach (var l in Directory.GetFiles(pins, "*.lnk").Take(9))
                    {
                        var f = FromFile(l);
                        if (f.Exe != null && !list.Any(x => string.Equals(x.Exe, f.Exe, StringComparison.OrdinalIgnoreCase))) list.Add(f);
                    }
            }
            catch (Exception e) { Log.Write("Applications épinglées", e); }
            list.Add(new Favorite { Name = "Paramètres", Path = AppsFolder + "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", Aumid = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel" });
            Explorer.Swap(list); return list;
        }

        /// <summary>Beaucoup d'applications (Discord, par exemple) changent de dossier à chaque version : retrouve le programme dans le plus récent. Null s'il n'a pas bougé.</summary>
        public static string Moved(string exe)
        {
            try
            {
                if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !System.IO.Path.IsPathRooted(exe)) return null;
                string rest = System.IO.Path.GetFileName(exe), dir = System.IO.Path.GetDirectoryName(exe);
                if (File.Exists(exe))
                {
                    // « app-1.2.3 » : l'ancienne version reste un moment à côté de la nouvelle.
                    Version V(string n) => n.StartsWith("app-", StringComparison.OrdinalIgnoreCase) && Version.TryParse(n.Substring(4), out var v) ? v : null; var mine = V(System.IO.Path.GetFileName(dir)); if (mine == null) return null;
                    var next = new DirectoryInfo(System.IO.Path.GetDirectoryName(dir)).GetDirectories("app-*").Where(d => V(d.Name) > mine && File.Exists(System.IO.Path.Combine(d.FullName, rest))).OrderByDescending(d => V(d.Name)).FirstOrDefault();
                    return next == null ? null : System.IO.Path.Combine(next.FullName, rest);
                }
                for (int up = 0; up < 3; up++)
                {
                    string name = System.IO.Path.GetFileName(dir), parent = System.IO.Path.GetDirectoryName(dir); if (string.IsNullOrEmpty(name) || parent == null) return null;
                    if (name.Any(char.IsDigit) && Directory.Exists(parent))
                    {
                        var start = new string(name.TakeWhile(c => !char.IsDigit(c)).ToArray());
                        var found = new DirectoryInfo(parent).GetDirectories(start + "*").Where(d => d.Name.Length > start.Length && char.IsDigit(d.Name[start.Length]) && File.Exists(System.IO.Path.Combine(d.FullName, rest))).OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault();
                        if (found != null) return System.IO.Path.Combine(found.FullName, rest);
                    }
                    rest = System.IO.Path.Combine(name, rest); dir = parent;
                }
            }
            catch (Exception) { /* dossier interdit ou disque débranché */ }
            return null;
        }

        public static string Describe(string exe)
        {
            try { var d = FileVersionInfo.GetVersionInfo(exe).FileDescription; return string.IsNullOrWhiteSpace(d) ? null : d.Trim(); } catch { return null; }
        }
    }

    class AppWindow { public IntPtr Hwnd; public string Exe, Aumid; public string Title => Native.Text(Hwnd); }

    static class Running
    {
        class Proc { public string Exe, Aumid; }
        static readonly Dictionary<uint, Proc> procs = new Dictionary<uint, Proc>();
        static readonly Dictionary<IntPtr, AppWindow> known = new Dictionary<IntPtr, AppWindow>();
        static readonly uint self = (uint)Process.GetCurrentProcess().Id;

        /// <summary>Fenêtres ouvertes, de la plus récente à la plus ancienne (celles que montrerait Alt+Tab).</summary>
        public static List<AppWindow> Windows()
        {
            var list = new List<AppWindow>(); var seen = new HashSet<IntPtr>(); var pids = new HashSet<uint>();
            Native.EnumWindows((h, l) =>
            {
                if (!Native.IsWindowVisible(h)) return true; if (Explorer.Hides(h)) return true; if (Finder.Owns(h)) { list.Add(new AppWindow { Hwnd = h, Aumid = Explorer.Id }); return true; }
                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                bool app = (ex & Native.WS_EX_APPWINDOW) != 0;
                if (!app && ((ex & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero)) return true;
                if (Native.DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
                Native.GetWindowThreadProcessId(h, out var pid);
                if (pid == self || Native.Text(h) == "" || Native.Class(h) == "Progman") return true;
                seen.Add(h); pids.Add(pid);
                if (!known.TryGetValue(h, out var w)) known[h] = w = Identify(h, pid);
                list.Add(w);
                return true;
            }, IntPtr.Zero);
            foreach (var h in known.Keys.Where(k => !seen.Contains(k)).ToList()) known.Remove(h);
            foreach (var p in procs.Keys.Where(k => !pids.Contains(k)).ToList()) procs.Remove(p);
            return list;
        }

        public static string ExeOf(uint pid)
        {
            var ph = Native.OpenProcess(0x1000, false, pid); if (ph == IntPtr.Zero) return null;
            var s = new StringBuilder(1024); int n = s.Capacity; bool ok = Native.QueryFullProcessImageName(ph, 0, s, ref n);
            Native.CloseHandle(ph); return ok ? s.ToString() : null;
        }

        public static AppWindow Identify(IntPtr h, uint pid)
        {
            if (!procs.TryGetValue(pid, out var p))
            {
                p = new Proc();
                var ph = Native.OpenProcess(0x1000, false, pid);
                if (ph != IntPtr.Zero)
                {
                    var s = new StringBuilder(1024); int n = s.Capacity;
                    if (Native.QueryFullProcessImageName(ph, 0, s, ref n)) p.Exe = s.ToString();
                    n = 512; var a = new StringBuilder(n);
                    if (Native.GetApplicationUserModelId(ph, ref n, a) == 0) p.Aumid = a.ToString();
                    Native.CloseHandle(ph);
                }
                procs[pid] = p;
            }
            string id = null;
            if (Native.SHGetPropertyStoreForWindow(h, typeof(IPropertyStore).GUID, out var ps) == 0) id = ps.Get(PROPERTYKEY.AppId);
            return new AppWindow { Hwnd = h, Exe = p.Exe, Aumid = id ?? p.Aumid };
        }

        static bool Eq(string a, string b) => !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        public static bool SameId(Favorite f, AppWindow w) => Eq(f.Aumid, w.Aumid);
        /// <summary>De quoi rouvrir l'application d'une case. Une application du Store s'ouvre par son nom : son fichier seul ne démarre pas toujours.</summary>
        public static string Again(Tile t)
        {
            if (t.Fav != null) return t.Fav.Path; var w = t.Windows.FirstOrDefault(); if (w == null) return null;
            bool store = w.Exe == null || w.Exe.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0 || w.Exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
            return store && w.Aumid != null && Icons.DisplayName(Apps.AppsFolder + w.Aumid) != null ? Apps.AppsFolder + w.Aumid : w.Exe;
        }
        /// <summary>Clic avec Maj sur une application déjà ouverte : une fenêtre de plus. Pas pour les fenêtres du dock lui-même.</summary>
        public static bool Another(Tile t) => Native.GetAsyncKeyState(0x10) < 0 && !Eq(Again(t), System.Reflection.Assembly.GetEntryAssembly().Location);

        public static bool SameExe(Favorite f, AppWindow w) => Eq(f.Exe, w.Exe) && !w.Exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);

        public static void Activate(IntPtr h)
        {
            if (Native.IsIconic(h) && !Assistant.Do(Assistant.Show, h)) Native.ShowWindowAsync(h, Native.SW_RESTORE);
            Native.SetForegroundWindow(h);
        }

        /// <summary>
        /// Vrai quand un jeu (ou une vidéo) est en plein écran : sur n'importe quel écran s'il est au premier plan,
        /// ou s'il couvre encore la place du dock pendant qu'on clique sur un autre écran.
        /// </summary>
        /// <summary>Le menu Démarrer (ou sa recherche) est ouvert.</summary>
        public static bool InStart(IntPtr fg)
        {
            if (Native.Class(fg) != "Windows.UI.Core.CoreWindow") return false; Native.GetWindowThreadProcessId(fg, out var pid);
            return new[] { "StartMenuExperienceHost.exe", "SearchHost.exe", "SearchApp.exe" }.Contains(System.IO.Path.GetFileName(ExeOf(pid) ?? ""), StringComparer.OrdinalIgnoreCase);
        }
        /// <summary>Le menu Démarrer, la recherche, les réglages rapides ou le centre de notifications de Windows.</summary>
        public static bool InShell(IntPtr fg)
        {
            if (InStart(fg)) return true; var c = Native.Class(fg); if (c == "ControlCenterWindow") return true; if (c != "Windows.UI.Core.CoreWindow") return false;
            Native.GetWindowThreadProcessId(fg, out var pid); return string.Equals(System.IO.Path.GetFileName(ExeOf(pid) ?? ""), "ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase);
        }
        public static bool Fullscreen(IntPtr fg) => System.Windows.Forms.Screen.AllScreens.Any(s => Covers(fg, s.Bounds));
        public static bool InGame(System.Drawing.Rectangle dockScreen, POINT dock, bool was)
        {
            if (Native.SHQueryUserNotificationState(out var state) == 0 && state == 3 /*jeu en plein écran exclusif*/) return true;
            var fg = Native.GetForegroundWindow();
            if (Fullscreen(fg)) return true;
            return was && Covers(Native.GetAncestor(Native.WindowFromPoint(dock), 2 /*fenêtre principale*/), dockScreen);
        }
        static readonly Dictionary<IntPtr, int> behind = new Dictionary<IntPtr, int>();
        /// <summary>Après une vidéo ou un jeu en plein écran, Windows oublie parfois de remettre une barre des tâches devant les fenêtres, surtout sur un autre écran : on le fait pour lui.</summary>
        public static void Bars(List<AppWindow> windows)
        {
            foreach (var c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, c, null)) != IntPtr.Zero;)
                {
                    if (!Native.IsWindowVisible(h) || (Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0) { behind.Remove(h); continue; }
                    var b = System.Windows.Forms.Screen.FromHandle(h).Bounds; if (windows.Any(w => !Native.IsIconic(w.Hwnd) && Covers(w.Hwnd, b))) { behind.Remove(h); continue; }
                    behind.TryGetValue(h, out int n); behind[h] = ++n; if (n % 3 == 0) Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE | 0x4000 /*sans attendre*/);
                }
        }
        /// <summary>Cette fenêtre occupe tout cet écran, en plein écran.</summary>
        public static bool Covers(IntPtr h, System.Drawing.Rectangle m)
        {
            if (h == IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(h, out var pid);
            if (pid == self || !Native.GetWindowRect(h, out var r)) return false;
            if (r.Left > m.Left || r.Top > m.Top || r.Right < m.Right || r.Bottom < m.Bottom) return false;
            if (Native.IsZoomed(h) && (Native.GetWindowLong(h, Native.GWL_STYLE) & 0x00C00000) == 0x00C00000) return false; // simple fenêtre agrandie
            var c = Native.Class(h);
            return c != "Progman" && c != "WorkerW" && c != "XamlExplorerHostIslandWindow" && c != "Windows.UI.Core.CoreWindow";
        }
    }

    static class Trash
    {
        public const string Path = "::{645FF040-5081-101B-9F08-00AA002F954E}";
        public static long Count()
        {
            var i = new Native.SHQUERYRBINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.SHQUERYRBINFO>() };
            return Native.SHQueryRecycleBin(null, ref i) == 0 ? i.count : 0;
        }
        public static void Empty() => Emptied();
        public static Task Emptied() => Task.Run(() => Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7));
        public static Task Put(string[] files) => Task.Run(() =>
        {
            // AllDialogs : même comportement que l'Explorateur, qui prévient si un fichier ne peut qu'être supprimé définitivement.
            foreach (var f in files)
                try
                {
                    if (Directory.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(f, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                catch (Exception e) { Log.Write("Mise à la corbeille de " + f, e); }
        });
    }
}
