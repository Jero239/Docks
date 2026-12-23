using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace Docks
{
    /// <summary>
    /// Mise à jour : une version plus récente trouvée dans Téléchargements (Docks.zip ou Docks.exe) remplace celle-ci, sur un clic.
    /// Le dock ne télécharge rien lui-même.
    /// </summary>
    static class Updater
    {
        static readonly string Exe = Assembly.GetExecutingAssembly().Location, Temp = Path.Combine(Log.Dir, "maj");
        public static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version;
        /// <summary>La version prête à être installée, ou null.</summary>
        public static Version Ready { get; private set; }
        static string readyFile;

        public static bool Concerns(string path)
        {
            var n = Path.GetFileName(path); var x = Path.GetExtension(n).ToLowerInvariant();
            return n.StartsWith("Docks", StringComparison.OrdinalIgnoreCase) && (x == ".zip" || x == ".exe");
        }

        /// <summary>Cherche dans le dossier la version la plus récente. Vrai si elle dépasse celle qui tourne.</summary>
        public static bool Find(string dir)
        {
            Version best = null; string file = null;
            try
            {
                Directory.CreateDirectory(Temp); int i = 0;
                foreach (var f in new DirectoryInfo(dir).GetFiles("Docks*").Where(f => Concerns(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).Take(6))
                {
                    var copy = Path.Combine(Temp, i++ + ".exe");
                    try { if (Extract(f.FullName, copy)) { var a = AssemblyName.GetAssemblyName(copy); if (a.Name == "Docks" && a.Version > (best ?? Current)) { best = a.Version; file = copy; } } }
                    catch (Exception e) when (e is IOException || e is InvalidDataException || e is BadImageFormatException || e is UnauthorizedAccessException) { /* incomplet, ou un autre fichier du même nom */ }
                }
            }
            catch (Exception e) { Log.Write("Recherche d'une mise à jour", e); }
            readyFile = file; Ready = best; return best != null;
        }

        static bool Extract(string from, string to)
        {
            const long max = 50_000_000;
            if (from.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { if (new FileInfo(from).Length > max) return false; File.Copy(from, to, true); return true; }
            using (var z = ZipFile.OpenRead(from))
            {
                var e = z.Entries.FirstOrDefault(x => x.Name.Equals("Docks.exe", StringComparison.OrdinalIgnoreCase)); if (e == null || e.Length > max) return false;
                e.ExtractToFile(to, true); return true;
            }
        }

        /// <summary>Met la nouvelle version à la place de celle-ci et la lance. L'ancienne est remise en cas d'échec.</summary>
        public static bool Install()
        {
            var old = Exe + ".old"; bool moved = false;
            try
            {
                if (readyFile == null) return false;
                File.Delete(old); File.Move(Exe, old); moved = true; // Windows laisse renommer un programme qui tourne
                File.Copy(readyFile, Exe);
                Process.Start(new ProcessStartInfo(Exe, "--updated") { UseShellExecute = false }).Dispose();
                return true;
            }
            catch (Exception e)
            {
                Log.Write("Mise à jour", e);
                if (moved) try { File.Delete(Exe); File.Move(old, Exe); } catch (Exception x) { Log.Write("Retour à l'ancienne version", x); }
                return false;
            }
        }

        /// <summary>Au premier lancement d'une nouvelle version : efface les restes.</summary>
        public static void Clean()
        {
            for (int i = 0; i < 10; i++)
                try { File.Delete(Exe + ".old"); if (Directory.Exists(Temp)) Directory.Delete(Temp, true); return; }
                catch (Exception) { Thread.Sleep(500); } // l'ancienne version finit de se fermer
        }
    }
}
