using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Docks
{
    /// <summary>
    /// Les jeux de Steam ou d'Epic ne sont que des liens dans le menu Démarrer (steam://rungameid/…). Windows en fait une feuille blanche dès que leur petite icône manque :
    /// on retrouve la vraie, dans le raccourci, dans le programme du jeu, ou dans les images que Steam garde.
    /// </summary>
    static class Links
    {
        /// <summary>Les fichiers où se trouve l'icône de ce lien, le meilleur d'abord. Null si ce n'est pas un lien.</summary>
        public static List<string> Icon(string path)
        {
            if (path.StartsWith(Apps.AppsFolder, StringComparison.OrdinalIgnoreCase)) path = path.Substring(Apps.AppsFolder.Length); string url = path, icon = null;
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) (url, icon) = Read(path); else if (path.IndexOf("://") < 2) return null; else All().TryGetValue(path.TrimEnd('/'), out icon);
            var l = new List<string>(); if (icon != null && File.Exists(icon)) l.Add(icon);
            var game = Regex.Match(url ?? "", @"^steam://(?:rungameid|run|launch)/(\d+)", RegexOptions.IgnoreCase); if (game.Success) try { l.AddRange(Steam(game.Groups[1].Value)); } catch (Exception e) { Log.Write("Icône du jeu Steam " + game.Groups[1].Value, e); }
            return l;
        }

        static (string url, string icon) Read(string file)
        {
            try { string url = null, icon = null; foreach (var s in File.ReadAllLines(file)) if (s.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) url = s.Substring(4).Trim(); else if (s.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) icon = Environment.ExpandEnvironmentVariables(s.Substring(9).Trim().Trim('"')); return (url, icon); }
            catch (Exception) { return (null, null); }
        }
        static Dictionary<string, string> links; static DateTime read;
        /// <summary>Les liens du menu Démarrer et du Bureau, avec l'icône qu'ils annoncent.</summary>
        static Dictionary<string, string> All()
        {
            var had = links; if (had != null && (DateTime.UtcNow - read).TotalSeconds < 20) return had; var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var where in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
                foreach (var f in Files(Environment.GetFolderPath(where), "*.url", 4)) { var (url, icon) = Read(f); if (url != null && icon != null && (!d.TryGetValue(url.TrimEnd('/'), out var other) || !File.Exists(other))) d[url.TrimEnd('/')] = icon; }
            read = DateTime.UtcNow; return links = d;
        }
        /// <summary>Un dossier interdit n'arrête pas la recherche.</summary>
        static IEnumerable<string> Files(string dir, string what, int deep)
        {
            string[] files = { }, dirs = { }; try { if (Directory.Exists(dir)) { files = Directory.GetFiles(dir, what); if (deep > 1) dirs = Directory.GetDirectories(dir); } } catch (Exception) { } return files.Concat(dirs.SelectMany(d => Files(d, what, deep - 1)));
        }

        static readonly Regex helper = new Regex("crash|unins|redist|setup|install|helper|report|dotnet|vc_?red|dxweb|anticheat|battleye|prereq|updater|python|ffmpeg|config|server", RegexOptions.IgnoreCase);
        static IEnumerable<string> Steam(string id)
        {
            string root = null; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) root = (k?.GetValue("SteamPath") as string)?.Replace('/', '\\'); if (root == null || !Directory.Exists(root)) yield break;
            var list = Path.Combine(root, "steamapps", "libraryfolders.vdf"); var places = new List<string> { root }; if (File.Exists(list)) places.AddRange(Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
            foreach (var place in places.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var about = Path.Combine(place, "steamapps", $"appmanifest_{id}.acf"); if (!File.Exists(about)) continue; var text = File.ReadAllText(about); string Say(string key) => Regex.Match(text, $"\"{key}\"\\s+\"([^\"]+)\"").Groups[1].Value;
                string dir = Path.Combine(place, "steamapps", "common", Say("installdir")); string Bare(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", ""); string name = Bare(Say("name")), folder = Bare(Say("installdir")); if (Say("installdir") == "") continue;
                // Le programme qui porte le nom du jeu d'abord, puis le plus près de la racine, puis le plus gros.
                int Like(string f) { var n = Bare(Path.GetFileNameWithoutExtension(f)); return n == name || n == folder ? 0 : n.Length > 2 && (name.StartsWith(n) || n.StartsWith(name) || folder.StartsWith(n) || n.StartsWith(folder)) ? 1 : 2; }
                foreach (var f in Files(dir, "*.exe", 4).Where(f => !helper.IsMatch(Path.GetFileName(f))).OrderBy(Like).ThenBy(f => f.Count(c => c == '\\')).ThenByDescending(f => new FileInfo(f).Length).Take(3)) yield return f;
            }
            // Les images de la bibliothèque : la petite icône, sinon l'affiche.
            var kept = Path.Combine(root, "appcache", "librarycache"); foreach (var f in new[] { Path.Combine(kept, id + "_icon.jpg") }.Concat(Files(Path.Combine(kept, id), "*.jpg", 1).Where(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f), "^[0-9a-f]{40}$"))).Where(File.Exists)) yield return f;
        }
    }
}
