using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Docks
{
    /// <summary>
    /// Les applications les plus utilisées : le temps passé devant, que Windows compte déjà pour son propre menu Démarrer,
    /// et celui que le dock compte lui-même, pour qui a coupé le suivi de Windows. Rien ne sort du PC.
    /// </summary>
    static class Usage
    {
        const double Fades = 30, Launch = 5; // jours pour ne plus compter que la moitié ; minutes que vaut une ouverture
        static Dictionary<string, double> Mine => Settings.Current.Used ?? (Settings.Current.Used = new Dictionary<string, double>());
        static readonly Stopwatch since = Stopwatch.StartNew(), saved = Stopwatch.StartNew(); static IntPtr now;

        /// <summary>Une fenêtre passe devant : le temps écoulé va à celle d'avant.</summary>
        public static void Front(IntPtr h)
        {
            var was = now; double minutes = Math.Min(240, since.Elapsed.TotalMinutes); now = h; since.Restart(); if (was == IntPtr.Zero || was == h || minutes < .02) return;
            Native.GetWindowThreadProcessId(was, out var pid); var exe = pid == 0 ? null : Running.ExeOf(pid); if (exe != null) Add(Path.GetFileName(exe), minutes); // une fenêtre fermée depuis n'est pas comptée
        }
        /// <summary>Ouverte depuis la recherche ou le menu Démarrer.</summary>
        public static void Opened(AppInfo a) { Add(a.Path, Launch); Settings.Save(); saved.Restart(); }
        static void Add(string key, double minutes)
        {
            key = key.ToLowerInvariant(); var m = Mine; var today = (DateTime.Now.Date - new DateTime(2026, 1, 1)).Days;
            if (Settings.Current.UsedDay != today) { double k = Settings.Current.UsedDay == 0 ? 1 : Math.Pow(.5, Math.Max(0, today - Settings.Current.UsedDay) / Fades); foreach (var x in m.Keys.ToList()) if ((m[x] *= k) < .05) m.Remove(x); Settings.Current.UsedDay = today; }
            m.TryGetValue(key, out var had); m[key] = Math.Round(had + minutes, 2); if (saved.Elapsed.TotalMinutes > 10) { saved.Restart(); Settings.Save(); }
        }

        /// <summary>De quoi classer les applications : leur usage, en minutes ; 0 pour celles qui ne servent pas.</summary>
        public static Task<Func<AppInfo, double>> Read()
        {
            var mine = new Dictionary<string, double>(Mine, StringComparer.OrdinalIgnoreCase);
            return Task.Run<Func<AppInfo, double>>(() =>
            {
                var theirs = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); try { Windows(theirs); } catch (Exception e) when (e is System.Security.SecurityException || e is IOException || e is UnauthorizedAccessException) { Log.Write("Usage des applications", e); }
                return a => Of(a, mine) + Of(a, theirs);
            });
        }
        static double Of(AppInfo a, Dictionary<string, double> used)
        {
            double Get(string k) => k != null && used.TryGetValue(k, out var v) ? v : 0;
            var exe = string.IsNullOrEmpty(a.Exe) ? null : a.Exe.Substring(a.Exe.LastIndexOf('\\') + 1); double best = Math.Max(Get(a.Aumid), Math.Max(Get(exe), Get(a.Name + ".lnk")));
            // Le raccourci lance parfois un autre programme que celui qui reste ouvert : « Roblox Player » donne RobloxPlayerBeta.exe.
            var stem = a.Name.Replace(" ", ""); if (stem.Length >= 5) foreach (var x in used) if (x.Key.StartsWith(stem, StringComparison.OrdinalIgnoreCase) && x.Key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) best = Math.Max(best, x.Value);
            return best + Get(a.Path);
        }

        /// <summary>Ce que compte Windows (UserAssist) : le nombre d'ouvertures, le temps devant et la dernière fois.</summary>
        static void Windows(Dictionary<string, double> to)
        {
            using (var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"))
                foreach (var g in root?.GetSubKeyNames() ?? new string[0])
                    using (var k = root.OpenSubKey(g + @"\Count"))
                        foreach (var n in k?.GetValueNames() ?? new string[0])
                        {
                            if (!(k.GetValue(n) is byte[] b) || b.Length < 68) continue; long last = BitConverter.ToInt64(b, 60); if (last <= 0) continue;
                            double minutes = BitConverter.ToInt32(b, 4) * Launch + BitConverter.ToUInt32(b, 12) / 60000.0, days = Math.Max(0, (DateTime.UtcNow - DateTime.FromFileTimeUtc(last)).TotalDays); minutes *= Math.Pow(.5, days / Fades);
                            var name = Turn(n); foreach (var key in new[] { name, name.Substring(name.LastIndexOf('\\') + 1) }.Distinct()) { to.TryGetValue(key, out var had); to[key] = Math.Max(had, minutes); }
                        }
        }
        /// <summary>Windows décale les lettres de treize places.</summary>
        static string Turn(string s)
        {
            var t = new StringBuilder(s.Length); foreach (var c in s) t.Append(c >= 'a' && c <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c >= 'A' && c <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c); return t.ToString();
        }
    }
}
