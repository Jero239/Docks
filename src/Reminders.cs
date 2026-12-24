using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Docks
{
    /// <summary>Un rappel écrit dans une note : la ligne, les mots qui disent l'heure, et le moment. « Off » : déjà vu, ou retiré.</summary>
    [DataContract] class Alert { [DataMember] public string Line, Said, What; [DataMember] public long Due; [DataMember] public bool Off; }

    /// <summary>Les rappels des notes. Une ligne qui dit une heure prévient à cette heure ; la notification reste jusqu'à ce qu'on s'en occupe.</summary>
    static class Reminders
    {
        static readonly HashSet<Alert> ringing = new HashSet<Alert>(), told = new HashSet<Alert>();
        public static bool On => !Settings.Current.Muted.Contains("notes");
        public static List<Alert> Of(Memo m) => On && m.Alerts != null ? m.Alerts.Where(a => !a.Off).OrderBy(a => a.Due).ToList() : new List<Alert>();
        public static List<string> Lines(Memo m) => ((m.Title ?? "") + "\n" + (m.Text ?? "")).Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList();

        /// <summary>La note vient de changer. Seules les lignes nouvelles sont lues : « demain » reste celui du jour où il a été écrit.</summary>
        public static void Follow(Memo m, List<string> before)
        {
            var lines = Lines(m); var had = m.Alerts ?? new List<Alert>(); var old = new HashSet<string>(before); var next = new List<Alert>(); var free = had.Where(a => !lines.Contains(a.Line)).ToList();
            foreach (var l in lines.Distinct())
            {
                var same = had.FirstOrDefault(a => a.Line == l); if (same != null) { next.Add(same); continue; } if (old.Contains(l)) continue;
                if (!(When.Read(l, DateTime.Now, out var said, out var what) is DateTime due)) continue;
                // La même ligne, retouchée ailleurs que sur l'heure : c'est le même rappel, même s'il a été retiré.
                var kin = free.FirstOrDefault(a => a.Said == said && Near(a.Line, l)); if (kin != null) { free.Remove(kin); kin.Line = l; kin.What = what; next.Add(kin); }
                else next.Add(new Alert { Line = l, Said = said, What = what, Due = due.Ticks });
            }
            m.Alerts = next.Count > 0 ? next : null;
        }
        /// <summary>Vrai si l'essentiel du début et de la fin est pareil.</summary>
        static bool Near(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length), i = 0, j = 0; while (i < n && a[i] == b[i]) i++; while (j < n - i && a[a.Length - 1 - j] == b[b.Length - 1 - j]) j++; return i + j >= .6 * Math.Max(a.Length, b.Length);
        }

        /// <summary>Appelé régulièrement, jamais pendant un jeu. Ce qui est arrivé à l'heure pendant que le dock était fermé, ou en jeu, est dit dès que possible.</summary>
        public static void Tick(DockWindow dock)
        {
            long now = DateTime.Now.Ticks; List<(Memo m, Alert a)> due = null;
            foreach (var m in Notes.All) if (m.Alerts != null) foreach (var a in m.Alerts) if (!a.Off && a.Due <= now && !ringing.Contains(a)) (due = due ?? new List<(Memo, Alert)>()).Add((m, a));
            if (due == null) return;
            if (!On) { foreach (var d in due) d.a.Off = true; Notes.Changed(); return; }
            foreach (var (m, a) in due.OrderBy(d => d.a.Due))
            {
                if (ringing.Count >= 3) return; // les suivants attendent leur tour
                ringing.Add(a); void Done() { ringing.Remove(a); a.Off = true; Notes.Changed(); }
                dock.Remind(string.IsNullOrEmpty(a.What) ? m.Name : a.What, When.Say(new DateTime(a.Due), DateTime.Now), told.Add(a),
                    open: () => Notes.Open(dock, m), seen: Done,
                    later: () => { ringing.Remove(a); a.Due = DateTime.Now.AddMinutes(10).Ticks; Notes.Changed(); },
                    lost: () => ringing.Remove(a)); // un jeu l'a cachée : elle reviendra
            }
        }
    }
}
