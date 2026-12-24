using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Docks
{
    /// <summary>
    /// Le nombre à voir dans une application, sur son icône. Il vient du titre de sa fenêtre quand elle l'y écrit (« (3) Discord »),
    /// sinon du nombre de notifications arrivées depuis la dernière fois qu'on l'a regardée.
    /// </summary>
    static class Badges
    {
        class Heard { public string Aumid, App; public int Count; }
        static readonly List<Heard> heard = new List<Heard>();
        static readonly HashSet<string> counts = new HashSet<string>(); // celles qui ont déjà écrit un nombre dans leur titre

        public static void Arrived(string aumid, string app)
        {
            if (aumid == null && app == null) return;
            var h = heard.FirstOrDefault(x => Same(x.Aumid, aumid) || x.Aumid == null && Same(x.App, app)); if (h == null) heard.Add(h = new Heard { Aumid = aumid, App = app });
            h.Count++;
        }

        /// <summary>Met les pastilles à jour. À chaque relevé des fenêtres.</summary>
        public static void Show(IEnumerable<Tile> tiles)
        {
            var front = Native.GetForegroundWindow();
            foreach (var t in tiles) if (t.Kind == TileKind.App && !t.Leaving) t.Badge = Settings.Current.Badges ? Of(t, front) : 0;
        }

        static int Of(Tile t, IntPtr front)
        {
            int written = t.Windows.Select(w => Written(w.Title, t.Label)).DefaultIfEmpty(0).Max(); if (written > 0) counts.Add(t.Id);
            var mine = heard.Where(h => Is(h, t)).ToList(); if (mine.Count == 0) return written;
            // Regardée, ou lue ailleurs : le nombre a disparu de son titre.
            if (t.Windows.Any(w => w.Hwnd == front) || written == 0 && t.Windows.Count > 0 && counts.Contains(t.Id)) { foreach (var h in mine) heard.Remove(h); return written; }
            return written > 0 ? written : mine.Sum(h => h.Count);
        }

        static bool Is(Heard h, Tile t) =>
            h.Aumid != null && (Same(h.Aumid, t.Fav?.Aumid) || Same(Apps.AppsFolder + h.Aumid, t.Fav?.Path) || t.Windows.Any(w => Same(h.Aumid, w.Aumid))) || Same(h.App, t.Label);
        static bool Same(string a, string b) => !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        static readonly Regex Before = new Regex(@"^\W*[(\[](\d{1,4})\+?[)\]]\s*(.+)$"), After = new Regex(@"^(.+?)\s*[(\[](\d{1,4})\+?[)\]]$"), Slack = new Regex(@" - (\d{1,4}) (?:new items?|nouve\w+ éléments?)\b");
        /// <summary>Le nombre écrit dans le titre, s'il accompagne le nom de l'application : « (2) facture.pdf » n'en est pas un.</summary>
        public static int Written(string title, string app)
        {
            var name = (app ?? "").Split(' ')[0]; if (name.Length < 2 || string.IsNullOrEmpty(title)) return 0;
            var m = Before.Match(title); if (m.Success && m.Groups[2].Value.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return int.Parse(m.Groups[1].Value);
            m = After.Match(title); if (m.Success && m.Groups[1].Value.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return int.Parse(m.Groups[2].Value);
            m = Slack.Match(title); return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
    }
}
