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
        /// <summary>Une version d'essai porte le numéro de la version normale dont elle part, suivi du sien : 1.43.1.2 est « 1.43.1 Essai 2 ».</summary>
        public static bool Trial => Current.Revision > 0;
        public static string Say(Version v) => v.ToString(3) + (v.Revision > 0 ? " Essai " + v.Revision : "");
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
                Link(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Docks.lnk"), "");
            }
            catch (Exception e) { Log.Write("Raccourci du menu Démarrer", e); }
        }
        static void Link(string file, string args)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); var l = shell.CreateShortcut(file);
            l.TargetPath = Exe; l.Arguments = args; l.WorkingDirectory = Path.GetDirectoryName(Exe); l.Save();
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
                    try { if (Extract(f.FullName, copy)) { var a = AssemblyName.GetAssemblyName(copy); if (a.Name == "Docks" && a.Version > (best ?? Current) && Trial == a.Version.Revision > 0) { best = a.Version; file = copy; } } }
                    catch (Exception e) when (e is IOException || e is InvalidDataException || e is BadImageFormatException || e is UnauthorizedAccessException) { /* incomplet, ou un autre fichier du même nom */ }
                }
            }
            catch (Exception e) { Log.Write("Recherche d'une mise à jour", e); }
            if (best == null) try { Directory.Delete(Temp, true); } catch (Exception) { /* encore ouvert : effacé la prochaine fois */ }
            readyFile = file; Ready = best; link = digest = null; return best != null;
        }

        // ---- Versions publiées sur GitHub
        const string Repo = "jero239/docks";
        [DataContract] class Release { [DataMember] public string tag_name = null; [DataMember] public bool prerelease = false; [DataMember] public Asset[] assets = null; }
        [DataContract] class Asset { [DataMember] public string name = null, browser_download_url = null, digest = null; }

        /// <summary>Lit la réponse de GitHub. Vrai si elle annonce une version plus récente que « than », avec son empreinte.</summary>
        static bool Parse(Stream json, Version than, out Version v, out string url, out string sha)
        {
            return Read((Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json), than, out v, out url, out sha);
        }
        static bool Read(Release r, Version than, out Version v, out string url, out string sha)
        {
            v = null; url = sha = null;
            var a = r?.assets?.FirstOrDefault(x => x.name == "Docks.zip");
            if (a?.digest == null || !a.digest.StartsWith("sha256:") || !Version.TryParse((r.tag_name ?? "").TrimStart('v') is var n && n.Contains("-essai.") ? n.Replace("-essai.", ".") : n + ".0", out v) || v <= than) return false;
            if (a.browser_download_url?.StartsWith("https://github.com/" + Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase) != true) return false;
            url = a.browser_download_url; sha = a.digest.Substring(7); return true;
        }

        /// <summary>À appeler après Find. Sans internet, ou tant que le dépôt est privé, ne trouve simplement rien.</summary>
        public static bool FindOnline()
        {
            try { if (Trial) Newest(Ready ?? Current); else Latest(Ready ?? Current); }
            catch (WebException) { }
            catch (Exception e) { Log.Write("Recherche d'une version en ligne", e); }
            return Ready != null;
        }
        static T Ask<T>(string what, Func<Stream, T> read)
        {
            var q = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases" + what); q.UserAgent = "Docks"; q.Timeout = 15000;
            using (var a = q.GetResponse()) using (var s = a.GetResponseStream()) return read(s);
        }
        static void Take(Version v, string url, string sha) { Ready = v; link = url; digest = sha; }
        /// <summary>La dernière version normale : GitHub n'y compte jamais celles d'essai.</summary>
        static bool Latest(Version than) => Ask("/latest", s => { if (!Parse(s, than, out var v, out var url, out var sha)) return false; Take(v, url, sha); return true; });
        /// <summary>La plus récente des versions d'essai.</summary>
        static bool Newest(Version than) => Ask("?per_page=30", s =>
        {
            bool found = false; foreach (var r in (Release[])new DataContractJsonSerializer(typeof(Release[])).ReadObject(s)) if (r.prerelease && Read(r, than, out var v, out var url, out var sha)) { Take(v, url, sha); than = v; found = true; }
            return found;
        });

        // ---- Version normale ou version d'essai

        /// <summary>La version normale, gardée sur le PC tant qu'on essaie l'autre.</summary>
        static readonly string Kept = Path.Combine(Log.Dir, "normale.exe");
        static readonly string Rescue = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Docks, version normale.lnk");
        public const string Back = "--normale", Returned = "--retour";

        /// <summary>Passe à la version d'essai : l'ancienne reste de côté. Faux s'il n'y en a pas, ou si le téléchargement échoue.</summary>
        /// <param name="none">Aucune version d'essai n'est publiée.</param>
        public static bool ToTrial(out bool none)
        {
            none = false;
            try
            {
                var local = Environment.GetEnvironmentVariable("DOCKS_ESSAI_FICHIER"); // pour les essais, sans internet
                if (local != null) { readyFile = local; link = null; } else { if (!Newest(new Version(0, 0))) { none = true; return false; } if (!Fetch()) return false; }
                File.Copy(Exe, Kept, true); Pending = true; if (Install()) return true; Pending = false; return false;
            }
            catch (WebException) { return false; }
            catch (Exception e) { Pending = false; Log.Write("Passage à la version d'essai", e); return false; }
        }
        /// <summary>Remet la version normale : la dernière publiée, ou celle gardée de côté si elle est aussi récente ou sans internet.</summary>
        public static bool ToNormal(bool offline = false)
        {
            try
            {
                var kept = VersionOf(Kept); bool online = false; if (!offline) try { online = Latest(kept ?? new Version(0, 0)) && Fetch(); } catch (WebException) { }
                if (!online) { if (kept == null) return false; readyFile = Kept; link = null; }
                if (!Install(Returned)) return false; Pending = false; return true;
            }
            catch (Exception e) { Log.Write("Retour à la version normale", e); return false; }
        }
        /// <summary>La version d'essai vient d'être installée et personne n'a encore dit qu'elle s'affiche bien.</summary>
        public static bool Pending
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Docks")) return k?.GetValue("Trial") != null; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Docks")) if (value) k.SetValue("Trial", 1); else k.DeleteValue("Trial", false); }
        }
        /// <summary>Tant que l'essai tourne, le menu Démarrer de Windows garde de quoi revenir, même si le dock ne s'affiche plus.</summary>
        public static void Safety()
        {
            try { if (Trial) Link(Rescue, Back); else { File.Delete(Rescue); File.Delete(Kept); Pending = false; } } catch (Exception e) { Log.Write("Raccourci de la version normale", e); }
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
        public static bool Install(string say = "--updated")
        {
            var old = Exe + ".old"; bool moved = false;
            try
            {
                if (readyFile == null) return false;
                File.Delete(old); File.Move(Exe, old); moved = true; // Windows laisse renommer un programme qui tourne
                File.Copy(readyFile, Exe);
                Process.Start(new ProcessStartInfo(Exe, say) { UseShellExecute = false }).Dispose();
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
