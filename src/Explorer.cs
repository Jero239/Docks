using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Docks
{
    /// <summary>
    /// Le Finder prend la place de l'Explorateur de Windows : sa case dans les docks et le menu Démarrer, tout dossier que le dock ouvre,
    /// et ceux qu'ouvrent le bureau ou une autre application. Rien n'est changé dans Windows : le réglage coupé, ou le dock fermé, l'Explorateur revient.
    /// </summary>
    static class Explorer
    {
        /// <summary>Le Finder, connu des docks comme une application.</summary>
        public const string Id = "Docks.Finder", App = Apps.AppsFolder + Id;
        const string Theirs = "Microsoft.Windows.Explorer";
        public static bool On => Settings.Current?.MacFinder == true; // pas encore lus pendant le diagnostic
        public static string Reveal => On ? "Afficher dans le Finder" : "Afficher dans l'Explorateur";
        static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static bool Its(string exe) => exe != null && (Eq(exe, "explorer.exe") || exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase));

        // ------------------------------------------------------------------ Sa case à la place de l'autre

        public static AppInfo Info => new AppInfo { Name = "Finder", Path = App, Aumid = Id };
        static Favorite Old => new Favorite { Name = "Explorateur de fichiers", Path = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\explorer.exe", Exe = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\explorer.exe" };
        public static bool IsTheirs(string id) => Eq(id, Theirs);
        /// <summary>L'Explorateur lui-même, et non un raccourci de l'utilisateur qui s'en sert pour ouvrir autre chose.</summary>
        static bool Was(Favorite f) => Its(f.Path) || Eq(f.Aumid, Theirs) || Eq(f.Path, Apps.AppsFolder + Theirs) || Its(f.Exe) && f.Path != null && new[] { "File Explorer.lnk", "Explorateur de fichiers.lnk" }.Contains(Path.GetFileName(f.Path), StringComparer.OrdinalIgnoreCase);
        public static void Swap(List<Favorite> l, List<string> order = null)
        {
            if (l == null) return;
            foreach (var f in l.Where(f => On ? Was(f) : Eq(f.Path, App)).ToList())
            {
                var put = On ? Info.ToFavorite() : Old; int at = order?.IndexOf("fav:" + f.Path) ?? -1, i = l.IndexOf(f); bool there = l.Any(x => x != f && Eq(x.Path, put.Path));
                if (there) { l.RemoveAt(i); if (at >= 0) order.RemoveAt(at); } else { l[i] = put; if (at >= 0) order[at] = "fav:" + put.Path; }
            }
        }
        /// <summary>Met les listes d'applications d'accord avec le réglage.</summary>
        public static void Settle(Settings s)
        {
            Swap(s.Favorites, s.Order); Swap(s.MainPins); Swap(s.HiddenApps); foreach (var w in s.Widgets) Swap(w.Apps);
            // La première fois, il a sa case même si celle de l'Explorateur avait été retirée. Ensuite, elle se retire comme une autre.
            if (!On || s.FinderPut || s.Favorites == null) return; s.FinderPut = true; bool Has(List<Favorite> l) => l == null || l.Any(f => Eq(f.Path, App));
            if (!Has(s.Favorites) && !Has(s.MainPins)) s.Favorites.Insert(0, Info.ToFavorite()); if (Has(s.Favorites)) s.HiddenApps?.RemoveAll(f => Eq(f.Path, App));
        }

        // ------------------------------------------------------------------ Ce que le dock ouvre

        static void Tell(Action<DockWindow> what) { var d = DockWindow.Here; d?.Dispatcher.BeginInvoke(new Action(() => what(d))); }
        /// <summary>Vrai si le Finder s'en charge.</summary>
        public static bool Take(string target, string args)
        {
            if (DockWindow.Here == null) return false; if (!On) { if (!Eq(target, App)) return false; Tell(d => Finder.Call(d)); return true; }
            if (Eq(target, App) || Its(target) && args == "") { Tell(d => Finder.Call(d)); return true; }
            if (Eq(target, Bin.Path) || Eq(target, "shell:RecycleBinFolder")) { Tell(d => Finder.Open(d, Bin.Path)); return true; }
            try { if (!Path.IsPathRooted(target) || !Directory.Exists(target)) return false; } catch (ArgumentException) { return false; }
            Tell(d => Finder.Open(d, target)); return true;
        }
        /// <summary>Montre ce fichier dans son dossier.</summary>
        public static void Show(string file)
        {
            if (On) Tell(d => Finder.Open(d, Path.GetDirectoryName(file) ?? file, file)); else Shell.Open("explorer.exe", "/select,\"" + file + "\"");
        }

        // ------------------------------------------------------------------ Ce que les autres ouvrent

        static Thread thread; static Native.WinEventProc seen; static Dispatcher its; static dynamic shell;
        static readonly HashSet<IntPtr> known = new HashSet<IntPtr>(); static readonly ConcurrentDictionary<IntPtr, bool> veiled = new ConcurrentDictionary<IntPtr, bool>(); static readonly HashSet<uint> early = new HashSet<uint>();
        static string spare; static int until;
        /// <summary>Le Finder n'a pas su ouvrir cette archive : l'Explorateur a le droit de la montrer.</summary>
        public static void Leave(string file) { spare = file; until = Environment.TickCount + 15000; Shell.Open(file); }

        /// <summary>Guette les fenêtres de l'Explorateur, sur un fil à part : elles sont cachées avant d'être vues. Un autre fil les interroge : leur réponse peut tarder, et ferait rater la suivante.</summary>
        public static void Watch()
        {
            if (!On || thread != null) return;
            var ready = new ManualResetEventSlim(); var asks = new Thread(() => { its = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "Explorateur, questions" }; asks.SetApartmentState(ApartmentState.STA); asks.Start(); ready.Wait();
            thread = new Thread(() =>
            {
                seen = Seen; Native.EnumWindows((h, l) => { if (Native.Class(h) == "CabinetWClass") known.Add(h); return true; }, IntPtr.Zero); // celles d'avant restent
                Native.SetWinEventHook(0x8002 /*montrée*/, 0x8002, IntPtr.Zero, seen, 0, 0, 0); Native.GetWindowThreadProcessId(Native.FindWindow("Progman", null), out var pid); Early(pid); Dispatcher.Run();
            }) { IsBackground = true, Name = "Explorateur", Priority = ThreadPriority.Highest /*il dort presque toujours, et doit cacher la fenêtre avant sa première image*/ };
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }
        /// <summary>Prévenu dès qu'une fenêtre est créée, avant qu'elle se montre : trop d'appels pour l'écouter chez toutes les applications.</summary>
        static void Early(uint pid) { if (pid != 0 && early.Add(pid)) Native.SetWinEventHook(0x8000 /*créée*/, 0x8000, IntPtr.Zero, seen, pid, 0, 0); }
        static void Seen(IntPtr k, uint ev, IntPtr h, int obj, int child, uint th, uint time)
        {
            if (obj != 0 || child != 0 || !On || Native.Class(h) != "CabinetWClass") return; Log.Write($"LABO {(ev == 0x8000 ? "créée" : "montrée")} {h} su après {unchecked(Environment.TickCount - (int)time)} ms"); if (veiled.ContainsKey(h)) { Veil(h); return; } if (known.Contains(h)) return;
            Veil(h); known.RemoveWhere(x => !IsWindow(x)); known.Add(h); Native.GetWindowThreadProcessId(h, out var pid); Early(pid); its.BeginInvoke(new Action(() => Follow(h)));
        }

        /// <summary>Une fenêtre qu'il cache, le temps de la fermer : les docks n'en montrent pas l'icône.</summary>
        public static bool Hides(IntPtr h) => veiled.ContainsKey(h);
        static void Veil(IntPtr h)
        {
            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE); veiled.TryAdd(h, (ex & 0x80000) != 0); if ((ex & 0x80000 /*LAYERED*/) == 0) Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | 0x80000); Native.SetLayeredWindowAttributes(h, 0, 0, 2);
        }
        static void Unveil(IntPtr h)
        {
            if (!veiled.TryRemove(h, out var had) || !IsWindow(h)) return; Native.SetLayeredWindowAttributes(h, 0, 255, 2); if (!had) Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) & ~0x80000);
        }
        /// <summary>Le dock se ferme : aucune fenêtre ne reste cachée.</summary>
        public static void Stop() { foreach (var h in veiled.Keys) Unveil(h); }

        static readonly string[] homes = { "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}" /*Ce PC*/, "::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}" /*Accueil*/, "::{679F85CB-0220-4080-B29B-5540CC05AAB6}" /*Accès rapide*/ };
        /// <summary>Attend de savoir quel dossier elle montre : un vrai dossier passe au Finder, le reste (panneau de configuration, téléphone…) lui revient.</summary>
        static async void Follow(IntPtr h)
        {
            try
            {
                var t = Stopwatch.StartNew(); string at = null, was = null; int same = 0;
                while (at == null && t.ElapsedMilliseconds < 4000 && IsWindow(h))
                {
                    await Task.Delay(20); var p = Shown(h, false); if (p == null) continue; same = p == was ? same + 1 : 0; was = p;
                    if (!p.StartsWith("::") || same > 5) at = p; // un endroit spécial peut n'être qu'une étape
                }
                if (at == null || at == "" || Eq(at, spare) && until - Environment.TickCount > 0) { Unveil(h); return; }
                string dir = homes.Contains(at, StringComparer.OrdinalIgnoreCase) ? "" : Eq(at, Bin.Path) ? Bin.Path : null, zip = null;
                if (dir == null) await Task.Run(() => { try { if (!Path.IsPathRooted(at)) return; if (Directory.Exists(at)) dir = at; else if (File.Exists(at) && FileJobs.IsZip(at)) zip = at; } catch (ArgumentException) { } }); // un partage réseau peut répondre lentement
                if (dir == null && zip == null) { Unveil(h); return; }
                Tell(d => { Allow(); if (zip != null) Finder.Open(d, Path.GetDirectoryName(zip), zip, true); else if (dir == "") Finder.Call(d, true); else Finder.Open(d, dir); });
                // Une application qui montre un fichier ne le choisit qu'une fois le dossier ouvert.
                if (dir != null && dir != "" && dir != Bin.Path) for (int i = 0; i < 25 && IsWindow(h); i++) { await Task.Delay(20); var s = Shown(h, true); if (s == null || !Eq(Path.GetDirectoryName(s), dir.Length > 3 ? dir.TrimEnd('\\') : dir)) continue; Tell(d => Finder.Open(d, dir, s)); break; }
                // Encore en train de se charger, elle peut oublier une demande de fermeture : on la refait, sans la montrer.
                for (int i = 0; i < 200 && IsWindow(h); i++) { if (i % 20 == 0) { if (i % 40 == 20) Quit(h); else Native.PostMessage(h, 0x10 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero); } await Task.Delay(50); }
                if (IsWindow(h)) Log.Write("L'Explorateur n'a pas fermé " + at); Unveil(h); veiled.TryRemove(h, out _);
            }
            catch (Exception e) { Log.Write("Dossier ouvert ailleurs", e); Unveil(h); }
        }
        static void Quit(IntPtr h) => Ask(h, w => { w.Quit(); return null; });
        /// <summary>Le dossier de cette fenêtre, ou le fichier qui y est choisi ; null si on ne le sait pas encore.</summary>
        static string Shown(IntPtr h, bool chosen) => Ask(h, w =>
        {
            dynamic view = w.Document; if (view == null) return null; if (!chosen) return view.Folder.Self.Path; dynamic items = view.SelectedItems(); return items.Count == 1 ? (string)items.Item(0).Path : null;
        });
        static string Ask(IntPtr h, Func<dynamic, string> what)
        {
            try
            {
                shell = shell ?? Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic all = shell.Windows(); int n = all.Count;
                for (int i = 0; i < n; i++)
                {
                    dynamic w = all.Item(i); if (w != null && (long)w.HWND == (long)h) return what(w);
                }
            }
            catch (COMException) { shell = null; } // elle s'ouvre encore, ou l'Explorateur a redémarré
            catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
            return null;
        }

        /// <summary>Windows ne laisse passer devant que l'application qui vient de recevoir une entrée : un mouvement nul de la souris en est une.</summary>
        static void Allow() { var i = new INPUT(); SendInput(1, ref i, Marshal.SizeOf<INPUT>()); }
        [StructLayout(LayoutKind.Sequential, Size = 40)] struct INPUT { public uint type; }
        [DllImport("user32")] static extern uint SendInput(uint n, ref INPUT i, int size);
        [DllImport("user32")] static extern bool IsWindow(IntPtr h);
    }

    /// <summary>Ce qu'il y a dans la corbeille : chaque élément y est rangé sous un nom en $R, avec à côté, en $I, d'où il vient et quand il a été jeté.</summary>
    static class Bin
    {
        public const string Path = Trash.Path;
        static readonly ConcurrentDictionary<string, string> names = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static IEnumerable<string> Folders()
        {
            var me = WindowsIdentity.GetCurrent().User.Value;
            return DriveInfo.GetDrives().Where(d => { try { return d.DriveType != DriveType.Network && d.IsReady; } catch (Exception) { return false; } }).Select(d => d.Name + "$Recycle.Bin\\" + me).Where(Directory.Exists).ToList();
        }
        public static List<Entry> Read()
        {
            var l = new List<Entry>();
            foreach (var f in Folders())
                foreach (var i in Directory.EnumerateFiles(f, "$I*"))
                    try
                    {
                        var r = f + "\\$R" + System.IO.Path.GetFileName(i).Substring(2); FileSystemInfo it = Directory.Exists(r) ? new DirectoryInfo(r) : (FileSystemInfo)new FileInfo(r); if (!it.Exists) continue;
                        var b = File.ReadAllBytes(i); if (b.Length < 28) continue; int from = BitConverter.ToInt64(b, 0) >= 2 ? 28 : 24; var was = Encoding.Unicode.GetString(b, from, (b.Length - from) & ~1); int end = was.IndexOf('\0'); if (end >= 0) was = was.Substring(0, end); if (was == "") continue;
                        var e = new Entry(it) { From = was, Name = System.IO.Path.GetFileName(was.TrimEnd('\\')), When = DateTime.FromFileTime(BitConverter.ToInt64(b, 16)) }; names[r] = e.Name; l.Add(e);
                    }
                    catch (Exception x) when (x is IOException || x is UnauthorizedAccessException || x is ArgumentException) { Log.Write("Corbeille : " + i, x); }
            return l;
        }
        /// <summary>Le vrai nom d'un élément jeté ; null pour les autres.</summary>
        public static string Called(string path) => names.TryGetValue(path, out var n) ? n : null;
        static string Note(Entry e) => System.IO.Path.GetDirectoryName(e.Path) + "\\$I" + System.IO.Path.GetFileName(e.Path).Substring(2);

        /// <summary>Le remet d'où il vient. Rend l'endroit où il est maintenant.</summary>
        public static string Back(Entry e)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(e.From)); var to = FileJobs.Free(e.From);
            if (e.Dir) Directory.Move(e.Path, to); else File.Move(e.Path, to); File.Delete(Note(e)); SHUpdateRecycleBinIcon(); return to;
        }
        public static async Task Erase(IntPtr h, List<Entry> l)
        {
            await FileJobs.Erase(h, l.Select(e => e.Path).ToArray()); foreach (var e in l) if (!File.Exists(e.Path) && !Directory.Exists(e.Path)) try { File.Delete(Note(e)); } catch (IOException x) { Log.Write("Corbeille", x); } SHUpdateRecycleBinIcon();
        }
        [DllImport("shell32")] static extern int SHUpdateRecycleBinIcon();
    }
}
