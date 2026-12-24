using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace Docks
{
    /// <summary>
    /// Mise à jour, toujours sur un clic : une version plus récente publiée sur GitHub (si le dépôt est public),
    /// ou déjà présente dans Téléchargements (Docks.zip ou Docks.exe), remplace celle-ci.
    /// </summary>
    static class Updater
    {
        static readonly string Exe = Assembly.GetExecutingAssembly().Location, Temp = Path.Combine(Log.Dir, "maj");
        public static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version;
        /// <summary>La version prête à être installée, ou null.</summary>
        public static Version Ready { get; private set; }
        /// <summary>Vrai si cette version reste à télécharger.</summary>
        public static bool Online => link != null;
        static string readyFile, link, digest;

        /// <summary>
        /// Plusieurs copies de Docks.exe peuvent traîner sur le PC : c'est toujours la plus récente qui doit tourner, même si Windows ou un raccourci en lance une ancienne.
        /// Renvoie la copie à lancer à la place de celle-ci, ou null si c'est la bonne ; elle devient alors celle du démarrage de Windows.
        /// </summary>
        public static string Better()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Docks"))
                {
                    var known = k.GetValue("Exe") as string; if (!Same(known, Exe) && VersionOf(known) > Current) return known;
                    // Ouvert depuis le zip : Windows efface ce dossier au redémarrage, la mise à jour avec.
                    if (Exe.IndexOf(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Docks\Docks.exe");
                        if (!(VersionOf(home) >= Current)) { Directory.CreateDirectory(Path.GetDirectoryName(home)); File.Copy(Exe, home, true); }
                        return home;
                    }
                    if (!Same(known, Exe)) Shortcut();
                    k.SetValue("Exe", Exe);
                }
                if (Settings.AutoStart) { if (Same(Settings.AutoStartExe, Exe)) Settings.Hurry(true); else Settings.AutoStart = true; }
            }
            catch (Exception e) { Log.Write("Recherche de la copie la plus récente", e); }
            return null;
        }
        /// <summary>« Docks » dans le menu Démarrer : plus besoin de rouvrir le zip, qui contient une ancienne version.</summary>
        static void Shortcut()
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); var l = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Docks.lnk"));
                l.TargetPath = Exe; l.WorkingDirectory = Path.GetDirectoryName(Exe); l.Save();
            }
            catch (Exception e) { Log.Write("Raccourci du menu Démarrer", e); }
        }
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static Version VersionOf(string exe)
        {
            try { if (File.Exists(exe)) { var a = AssemblyName.GetAssemblyName(exe); if (a.Name == "Docks") return a.Version; } } catch (Exception) { /* pas un Docks.exe */ }
            return null;
        }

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
            if (best == null) try { Directory.Delete(Temp, true); } catch (Exception) { /* encore ouvert : effacé la prochaine fois */ }
            readyFile = file; Ready = best; link = digest = null; return best != null;
        }

        // ---- Versions publiées sur GitHub
        const string Repo = "jero239/docks";
        [DataContract] class Release { [DataMember] public string tag_name = null; [DataMember] public Asset[] assets = null; }
        [DataContract] class Asset { [DataMember] public string name = null, browser_download_url = null, digest = null; }

        /// <summary>Lit la réponse de GitHub. Vrai si elle annonce une version plus récente que « than », avec son empreinte.</summary>
        static bool Parse(Stream json, Version than, out Version v, out string url, out string sha)
        {
            v = null; url = sha = null;
            var r = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
            var a = r?.assets?.FirstOrDefault(x => x.name == "Docks.zip");
            if (a?.digest == null || !a.digest.StartsWith("sha256:") || !Version.TryParse((r.tag_name ?? "").TrimStart('v') + ".0", out v) || v <= than) return false;
            if (a.browser_download_url?.StartsWith("https://github.com/" + Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase) != true) return false;
            url = a.browser_download_url; sha = a.digest.Substring(7); return true;
        }

        /// <summary>À appeler après Find. Sans internet, ou tant que le dépôt est privé, ne trouve simplement rien.</summary>
        public static bool FindOnline()
        {
            try
            {
                var q = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases/latest"); q.UserAgent = "Docks"; q.Timeout = 15000;
                using (var a = q.GetResponse()) using (var s = a.GetResponseStream())
                    if (Parse(s, Ready ?? Current, out var v, out var url, out var sha)) { Ready = v; link = url; digest = sha; }
            }
            catch (WebException) { }
            catch (Exception e) { Log.Write("Recherche d'une version en ligne", e); }
            return Ready != null;
        }

        /// <summary>Télécharge la version annoncée si besoin, et vérifie que c'est bien elle.</summary>
        public static bool Fetch()
        {
            if (link == null) return readyFile != null;
            try
            {
                Directory.CreateDirectory(Temp); string zip = Path.Combine(Temp, "Docks.zip"), exe = Path.Combine(Temp, "Docks.exe");
                Download(link, digest, zip);
                if (!Extract(zip, exe)) return false;
                var a = AssemblyName.GetAssemblyName(exe); if (a.Name != "Docks" || a.Version != Ready) throw new InvalidDataException("Version inattendue : " + a.FullName);
                readyFile = exe; link = null; return true;
            }
            catch (Exception e) { Log.Write("Téléchargement de la mise à jour", e); return false; }
        }
        static void Download(string url, string sha256, string to)
        {
            using (var c = new WebClient()) { c.Headers.Add("User-Agent", "Docks"); c.DownloadFile(url, to); }
            using (var f = File.OpenRead(to)) using (var h = SHA256.Create())
                if (!BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").Equals(sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Empreinte incorrecte");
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
