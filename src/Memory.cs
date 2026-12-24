using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Docks
{
    /// <summary>Une application et la mémoire qu'elle prend, avec les programmes sans fenêtre qu'elle a lancés.</summary>
    class Eater { public string Exe, Name; public long Bytes; public readonly List<uint> Pids = new List<uint>(); }

    /// <summary>Qui prend la mémoire, et de quoi en rendre.</summary>
    static class Memory
    {
        static readonly string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        static readonly string[] keep = { "explorer.exe", "ApplicationFrameHost.exe" };
        static bool System_(string exe) => exe.StartsWith(windows, StringComparison.OrdinalIgnoreCase);

        /// <summary>Les applications de la session, de la plus lourde à la plus légère. Celles de Windows n'y sont que si elles ont une fenêtre.</summary>
        /// <param name="open">Programmes qui ont une fenêtre.</param>
        public static List<Eater> Read(HashSet<string> open)
        {
            Lighten.Measure(); var all = Lighten.Now; uint self = (uint)Process.GetCurrentProcess().Id; ProcessIdToSessionId(self, out var here); var exes = new Dictionary<uint, string>();
            foreach (var id in all.Keys)
            {
                if (id == self || !ProcessIdToSessionId(id, out var s) || s != here || !(Running.ExeOf(id) is string exe)) continue;
                if (!System_(exe) || open.Contains(exe) && !keep.Contains(System.IO.Path.GetFileName(exe), StringComparer.OrdinalIgnoreCase)) exes[id] = exe;
            }
            var l = new Dictionary<string, Eater>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in exes.Keys)
            {
                // Un programme caché compte avec l'application à fenêtre qui l'a lancé, sinon à part.
                var top = id; while (!open.Contains(exes[top]) && exes.ContainsKey(all[top].Parent) && all[all[top].Parent].Start < all[top].Start) top = all[top].Parent; // un numéro peut resservir : le vrai parent est né avant
                if (!open.Contains(exes[top])) top = id;
                if (!l.TryGetValue(exes[top], out var e)) l[exes[top]] = e = new Eater { Exe = exes[top] };
                e.Bytes += all[id].Memory; e.Pids.Add(id);
            }
            return l.Values.OrderByDescending(e => e.Bytes).ToList();
        }

        /// <summary>Demande à Windows de reprendre ce que les programmes gardent sans s'en servir. Rien n'est fermé ; l'application utilisée en ce moment n'est pas touchée.</summary>
        public static void Trim(string front)
        {
            uint self = (uint)Process.GetCurrentProcess().Id; ProcessIdToSessionId(self, out var here);
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    uint id = (uint)p.Id; if (id == self || !ProcessIdToSessionId(id, out var s) || s != here) continue;
                    if (front != null && string.Equals(Running.ExeOf(id), front, StringComparison.OrdinalIgnoreCase)) continue;
                    var h = Native.OpenProcess(0x1100 /*SET_QUOTA | QUERY_LIMITED_INFORMATION*/, false, id); if (h == IntPtr.Zero) continue; // protégé par Windows
                    K32EmptyWorkingSet(h); Native.CloseHandle(h);
                }
        }

        /// <summary>Arrête un programme pour de bon. Faux s'il est protégé.</summary>
        public static bool Kill(Eater e)
        {
            bool ok = true;
            foreach (var id in e.Pids)
                try { using (var p = Process.GetProcessById((int)id)) p.Kill(); }
                catch (ArgumentException) { } // déjà parti avec les autres
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { ok = false; }
            return ok;
        }

        public static string Say(double bytes) => bytes >= 1 << 30 ? (bytes / (1 << 30)).ToString("0.0") + " Go" : Math.Round(bytes / (1 << 20)) + " Mo";

        [DllImport("kernel32")] static extern bool ProcessIdToSessionId(uint pid, out uint session);
        [DllImport("kernel32")] static extern bool K32EmptyWorkingSet(IntPtr h);
    }

    /// <summary>
    /// Le dock rend la mémoire dont il ne se sert plus : celle du démarrage, puis celle des fenêtres et images refermées.
    /// Seulement quand il est au repos, et seulement s'il a grossi depuis la dernière fois : le refaire sans cesse coûterait plus que ça ne rapporte.
    /// </summary>
    static class Lean
    {
        const long Step = 4 << 20, Worth = 40 << 20; static long last, floor; static int calm; static bool after;
        /// <summary>À appeler toutes les 4 secondes.</summary>
        public static async void Beat(bool idle)
        {
            long now = Environment.WorkingSet; bool still = idle && Math.Abs(now - last) < Step; last = now; if (!still) { calm = 0; return; }
            if (++calm < 6) return; calm = 0;
            if (after) { after = false; floor = now; return; } // ce qu'il lui faut vraiment, une fois revenu à sa vie normale
            if (now < floor + Worth) return; after = true;
            await System.Threading.Tasks.Task.Run(() =>
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(2, GCCollectionMode.Forced, true, true); GC.WaitForPendingFinalizers(); GC.Collect();
                using (var me = Process.GetCurrentProcess()) SetProcessWorkingSetSize(me.Handle, new IntPtr(-1), new IntPtr(-1));
            });
        }
        [DllImport("kernel32")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
    }
}
