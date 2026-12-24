using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Docks
{
    /// <summary>Trouve dans une ligne de français le moment dont elle parle : « appeler Paul demain à 18 h 30 », « dans 10 min », « lundi matin ».
    /// Il faut une heure, ou un moment de la journée ; et l'heure seule doit suivre un mot comme « à », ou commencer la ligne : « film de 2 h » n'en est pas une.</summary>
    static class When
    {
        const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;
        const string Soft = @"(?![a-zà-ÿ])", Before = @"(?<![a-zà-ÿ0-9])", Noon = @"apr[èe]s[- ]midi", Part = @"(?<p>matin|midi|soir|" + Noon + ")";
        static readonly string[] days = { "dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi" };
        static readonly string[] months = { "janvier", "f[ée]vrier", "mars", "avril", "mai", "juin", "juillet", "ao[ûu]t", "septembre", "octobre", "novembre", "d[ée]cembre" };

        static readonly Regex soon = new Regex(Before + @"dans\s+(?>(?<half>une\s+demi[- ]heure)|(?<q>un\s+quart\s+d['’]heure)|(?<h>\d{1,2}|une)\s?h(eures?)?" + Soft + @"(\s?(?<m>[0-5]\d)(?!\d)(\s?min(utes?)?" + Soft + @")?|\s+et\s+(?<and>demie?|quart))?|(?<n>\d{1,3}|une)\s?(minutes?|min|mn)" + Soft + ")", O);
        static readonly Regex time = new Regex(@"(?<pre>" + Before + @"(à|a|vers|dès|avant)\s+|^\W*)?(?<![\d:.,/])(?>((?<h>2[0-3]|[01]?\d)(\s?:(?<m>[0-5]\d)|\s?h(eures?)?" + Soft + @"(\s?(?<m>[0-5]\d)(?!\d))?)|" + Before + @"(?<w>midi|minuit)" + Soft + @")(\s+et\s+(?<and>demie?|quart)" + Soft + @")?(\s+(du\s+(?<p>matin|soir)|de\s+l['’]\s?(?<p>" + Noon + "))" + Soft + @")?)(?![\d:]|\s+d(e\s|['’]))", O);
        static readonly Regex day = new Regex(@"(" + Before + @"pour\s+)?(" + Before + @"le\s+)?" + Before + @"(?>(?<next>apr[èe]s[- ]demain|demain)(\s+" + Part + Soft + @")?|(?<now>aujourd['’]hui)|(ce|cet)\s+" + Part + "|(?<week>" + string.Join("|", days) + @")(\s+(?<no>dernier|pass[ée]))?(\s+prochain)?(\s+(?<d>[0-3]?\d)(er)?\s+(?<mo>" + string.Join("|", months) + @"))?(\s+" + Part + ")?|(?<d>[0-3]?\\d)(er)?\\s+(?<mo>" + string.Join("|", months) + @")(\s+(?<y>20\d\d))?(\s+au\s+" + Part + @")?|(?<d>[0-3]\d)/(?<mn>[01]\d)(/(?<y>20\d\d|\d\d))?|dans\s+(?<in>\d{1,2}|une?)\s+(?<unit>jours?|semaines?))" + "(?![a-zà-ÿ0-9/])", O);
        static readonly Regex past = new Regex(Before + "hier" + Soft, O), ask = new Regex(@"^(rappel\s*:\s*|(rappelle|rappeler)[- ]moi\s+(de\s+|d['’]\s?)?)", O);

        /// <param name="said">Les mots qui disent le moment ; vide s'il n'y en a pas.</param>
        /// <param name="what">Ce qu'il y a à faire, sans ces mots.</param>
        public static DateTime? Read(string line, DateTime now, out string said, out string what)
        {
            said = what = ""; line = (line ?? "").Trim(); if (line.Length > 400 || past.IsMatch(line)) return null;
            var s = soon.Match(line); DateTime? due;
            if (s.Success)
            {
                int m = s.Groups["half"].Success ? 30 : s.Groups["q"].Success ? 15 : s.Groups["n"].Success ? Count(s, "n") : Count(s, "h") * 60 + (s.Groups["m"].Success ? Count(s, "m") : And(s));
                if (m == 0) return null; due = now.AddMinutes(m); said = s.Value; what = Rest(line, s);
            }
            else
            {
                var d = day.Match(line); var t = time.Match(d.Success ? line.Remove(d.Index, d.Length).Insert(d.Index, new string('_', d.Length)) : line);
                if (d.Groups["no"].Success || t.Success && !d.Success && !t.Groups["pre"].Success || !t.Success && !d.Groups["p"].Success) return null;
                due = At(d, t, now); if (due == null || due <= now) return null; said = ((d.Success ? d.Value : "") + " " + (t.Success ? t.Value : "")).Trim(); what = Rest(line, d, t);
            }
            said = Regex.Replace(said.ToLowerInvariant(), @"\s+", " "); return due;
        }

        static int Count(Match m, string g) => m.Groups[g].Value.StartsWith("un", StringComparison.OrdinalIgnoreCase) ? 1 : int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
        static int And(Match m) => !m.Groups["and"].Success ? 0 : char.ToLowerInvariant(m.Groups["and"].Value[0]) == 'q' ? 15 : 30;

        static DateTime? At(Match d, Match t, DateTime now)
        {
            string part = (t.Groups["p"].Success ? t.Groups["p"].Value : d.Groups["p"].Value).ToLowerInvariant(); bool late = part == "soir" || part.StartsWith("apr"); int min;
            if (!t.Success) min = 60 * (part == "matin" ? 9 : part == "midi" ? 12 : part == "soir" ? 19 : 15);
            else if (t.Groups["w"].Success) min = (char.ToLowerInvariant(t.Groups["w"].Value[2]) == 'd' ? 12 : 24) * 60 + And(t); // minuit : la fin du jour dit
            else { int h = Count(t, "h"); if (late && h > 0 && h < 12) h += 12; min = h * 60 + (t.Groups["m"].Success ? Count(t, "m") : And(t)); }

            var today = now.Date; DateTime On(DateTime x) => x.AddMinutes(min);
            if (!d.Success) return On(today) > now ? On(today) : On(today.AddDays(1));
            if (d.Groups["next"].Success) return On(today.AddDays(d.Groups["next"].Value.StartsWith("d", StringComparison.OrdinalIgnoreCase) ? 1 : 2));
            if (d.Groups["in"].Success) return On(today.AddDays(Count(d, "in") * (d.Groups["unit"].Value.StartsWith("j", StringComparison.OrdinalIgnoreCase) ? 1 : 7)));
            if (d.Groups["d"].Success)
            {
                int month = d.Groups["mn"].Success ? Count(d, "mn") : 1 + Array.FindIndex(months, x => Regex.IsMatch(d.Groups["mo"].Value, "^" + x + "$", O)), year = d.Groups["y"].Success ? Count(d, "y") : now.Year; if (year < 100) year += 2000;
                DateTime? Date(int y) => month >= 1 && month <= 12 && Count(d, "d") >= 1 && Count(d, "d") <= DateTime.DaysInMonth(y, month) ? On(new DateTime(y, month, Count(d, "d"))) : (DateTime?)null;
                var there = Date(year); return there <= now && !d.Groups["y"].Success ? Date(year + 1) : there;
            }
            if (d.Groups["week"].Success)
            {
                int ahead = (Array.IndexOf(days, d.Groups["week"].Value.ToLowerInvariant()) - (int)now.DayOfWeek + 7) % 7; var there = On(today.AddDays(ahead)); return there > now ? there : there.AddDays(7);
            }
            return On(today); // aujourd'hui, ce soir…
        }

        static string Rest(string line, params Match[] said)
        {
            foreach (var m in said.Where(m => m.Success).OrderByDescending(m => m.Index)) line = line.Remove(m.Index, m.Length).Insert(m.Index, " ");
            line = ask.Replace(Regex.Replace(line, @"\s+", " ").Trim(Edge), "").Trim(Edge); return line == "" ? "" : char.ToUpper(line[0]) + line.Substring(1);
        }
        static readonly char[] Edge = " \t,;:.-–—•*·[]_".ToCharArray();

        /// <summary>« Aujourd'hui 18:00 », « Lundi 09:00 », « 3 janvier 14:30 ».</summary>
        public static string Say(DateTime d, DateTime now)
        {
            int n = (int)(d.Date - now.Date).TotalDays; var fr = CultureInfo.GetCultureInfo("fr-FR"); var s = n == 0 ? "aujourd'hui" : n == 1 ? "demain" : n == -1 ? "hier" : n > 1 && n < 7 ? d.ToString("dddd", fr) : d.ToString(d.Year == now.Year ? "d MMMM" : "d MMMM yyyy", fr);
            return char.ToUpper(s[0], fr) + s.Substring(1) + " " + d.ToString("HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
