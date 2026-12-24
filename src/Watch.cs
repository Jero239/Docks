using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Docks
{
    /// <summary>Repère les téléchargements qui viennent de se terminer.</summary>
    static class Downloading
    {
        static readonly string[] Partial = { ".crdownload", ".part", ".partial", ".opdownload", ".download", ".tmp" };
        class Item { public long Size = -1; public bool Sure; }
        static readonly Dictionary<string, Item> pending = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        static FileSystemWatcher watcher;

        /// <summary>Change à chaque fichier ajouté, renommé ou effacé dans le dossier.</summary>
        public static int Changes => changes;
        static volatile int changes;

        public static bool IsPartial(string p) => Partial.Contains(Path.GetExtension(p).ToLowerInvariant());

        public static void Start(string dir)
        {
            try
            {
                watcher = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                watcher.Created += (s, e) => { changes++; Add(e.FullPath, false); };
                watcher.Deleted += (s, e) => changes++;
                // Un navigateur renomme son fichier provisoire une fois le téléchargement fini.
                watcher.Renamed += (s, e) => { changes++; if (IsPartial(e.OldFullPath)) Add(e.FullPath, true); };
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) { Log.Write("Surveillance des téléchargements", e); }
        }
        static void Add(string path, bool sure) { if (!IsPartial(path)) lock (pending) pending[path] = new Item { Sure = sure }; }

        /// <summary>Les fichiers terminés depuis le dernier appel : taille stable, plus ouverts en écriture, et venus d'Internet.</summary>
        public static List<string> Finished()
        {
            var done = new List<string>();
            lock (pending)
                foreach (var kv in pending.ToList())
                {
                    try
                    {
                        var f = new FileInfo(kv.Key);
                        if (!f.Exists) { pending.Remove(kv.Key); continue; }
                        if (f.Length == 0 || f.Length != kv.Value.Size) { kv.Value.Size = f.Length; continue; }
                        using (f.Open(FileMode.Open, FileAccess.Read, FileShare.Read)) { }
                        pending.Remove(kv.Key);
                        // Windows marque ce qui vient d'Internet ; un fichier simplement copié ici ne l'est pas.
                        if (kv.Value.Sure || Updater.Concerns(kv.Key) || Native.GetFileAttributes(kv.Key + ":Zone.Identifier") != 0xFFFFFFFF) done.Add(kv.Key);
                    }
                    catch (IOException) { /* encore en cours d'écriture */ }
                    catch (UnauthorizedAccessException) { pending.Remove(kv.Key); }
                }
            return done;
        }
    }

    /// <summary>Prévient une seule fois quand un disque est presque plein, jusqu'à ce qu'on y refasse de la place.</summary>
    static class Disks
    {
        const long GB = 1L << 30;
        static long Limit(long total) => Math.Min(total / 10, 15 * GB);

        /// <summary>Met à jour la liste des disques déjà signalés ; vrai s'il faut prévenir maintenant.</summary>
        public static bool Low(string name, long free, long total, List<string> known)
        {
            if (free < Limit(total)) { if (known.Contains(name)) return false; known.Add(name); return true; }
            if (free > Limit(total) * 1.2) known.Remove(name);
            return false;
        }

        public static List<(string name, long free, long total)> Read()
        {
            var l = new List<(string, long, long)>();
            foreach (var d in DriveInfo.GetDrives())
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) l.Add((d.Name.TrimEnd('\\'), d.AvailableFreeSpace, d.TotalSize)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return l;
        }
        public static string Size(long b) => b >= GB ? $"{b / (double)GB:0.#} Go" : $"{b >> 20} Mo";
    }
}
