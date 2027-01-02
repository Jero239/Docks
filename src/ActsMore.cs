using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Docks
{
    /// <summary>Les polices des paroles sur le bureau.</summary>
    static class Fonts_
    {
        static readonly Dictionary<string, Typeface> kept = new Dictionary<string, Typeface>();
        /// <summary>La plus grasse de cette police ; null si aucune n'est choisie, ou si elle n'est plus sur le PC.</summary>
        public static Typeface Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null; if (kept.TryGetValue(name, out var had)) return had; Typeface t = null;
            try { var f = Families.FirstOrDefault(x => x.Source == name); if (f != null) { var best = f.FamilyTypefaces.Where(x => x.Style == FontStyles.Normal).OrderBy(x => Math.Abs(x.Weight.ToOpenTypeWeight() - 800)).FirstOrDefault(); t = new Typeface(f, FontStyles.Normal, best?.Weight ?? FontWeights.Bold, FontStretches.Normal); } } catch (Exception e) { Log.Write("Police des paroles", e); }
            return kept[name] = t;
        }
        static List<FontFamily> families; static List<FontFamily> Families => families ?? (families = Fonts.SystemFontFamilies.ToList());
        /// <summary>Celles qui savent écrire le français, sans les polices de symboles ni les variantes d'une même famille.</summary>
        public static List<string> All() => known ?? (known = Look_()); static volatile List<string> known;
        /// <summary>Les cherche à l'avance : le premier passage est long.</summary>
        public static void Warm() { if (known == null) System.Threading.Tasks.Task.Run(() => { try { All(); } catch (Exception e) { Log.Write("Polices", e); } }); }
        static List<string> Look_()
        {
            bool Writes(FontFamily f) { try { var t = new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal); return t.TryGetGlyphTypeface(out var g) && !g.Symbol && "aZéàç".All(c => g.CharacterToGlyphMap.ContainsKey(c)); } catch (Exception) { return false; } }
            var names = Families.Select(f => f.Source).ToList(); return Families.Where(f => !f.Source.StartsWith("Global ") && !f.Source.Contains("MDL2") && !f.Source.Contains(" Math") && !f.Source.Contains("Fluent Icons") && Writes(f)).Select(f => f.Source).Distinct().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    /// <summary>« Mosaïque » : les mots remplissent toute la place comme des carreaux, gros et petits ; chacun se pose quand il est chanté.</summary>
    class MosaicAct : Act
    {
        class Cell { public readonly List<(string t, Beat b, double w, Rect ink)> Words = new List<(string, Beat, double, Rect)>(); public double Aspect; }
        class Page { public double At; public readonly List<(Mot m, Beat b, int n)> Tiles = new List<(Mot, Beat, int)>(); }
        readonly List<Page> pages = new List<Page>(); Page shown; double swell;
        public override void Say(Verse v)
        {
            Children.Clear(); pages.Clear(); shown = null; var all = Words(v).ToList(); int seed = Seed(v.Text);
            for (int i = 0; i < all.Count;) { int left = all.Count - i, n = left <= 9 ? left : left < 14 ? (left + 1) / 2 : 7; pages.Add(Make(all.GetRange(i, n), seed + i)); i += n; }
        }
        Page Make(List<(string text, Beat beat)> words, int seed)
        {
            const double Size = 100; var cells = new List<Cell>();
            foreach (var (text, b) in words)
            {
                var t = text.Trim(',', '.', ';', ':', '"', '«', '»', '(', ')').ToUpper(); if (t == "") t = text; var ink = Type(t, Heavy, Size).BuildGeometry(new Point()).Bounds; if (ink.IsEmpty) ink = new Rect(0, 0, 40, 70); double w = Math.Max(.62, (ink.Width + 26) / (ink.Height + 30));
                // Deux petits mots qui se suivent se partagent un carreau, l'un sur l'autre.
                var last = cells.LastOrDefault(); if (t.Length <= 3 && last != null && last.Words.Count == 1 && last.Words[0].t.Length <= 3 && words.Count > 3) { last.Words.Add((t, b, w, ink)); last.Aspect = Math.Max(last.Aspect, w) * .62; } else { var c = new Cell { Aspect = w }; c.Words.Add((t, b, w, ink)); cells.Add(c); }
            }
            // Toutes les façons de couper en rangées : celle qui remplit le mieux la place, avec des rangées de hauteurs différentes.
            double W = Width * .96, H = Height * .96, best = double.MaxValue, natural = 0; var rows = new List<(int from, int n)>(); int cuts = 1 << Math.Max(0, cells.Count - 1);
            for (int m = 0; m < cuts; m++)
            {
                var r = new List<(int, int)>(); int from = 0; for (int i = 0; i < cells.Count; i++) if (i == cells.Count - 1 || (m >> i & 1) != 0) { r.Add((from, i + 1 - from)); from = i + 1; }
                var high = r.Select(x => W / cells.Skip(x.Item1).Take(x.Item2).Sum(c => c.Aspect)).ToList(); double all = high.Sum(), cost = Math.Abs(Math.Log(all / H)) * 3 - .35 * Math.Min(1.2, Math.Log(high.Max() / high.Min())) + (high.Max() > H * .72 && r.Count > 1 ? .5 : 0); if (cost < best) { best = cost; rows = r; natural = all; }
            }
            double fit = Math.Max(.5, Math.Min(1.45, H / natural)), slim = Math.Min(1, H / (natural * fit)), total = natural * fit * slim, y = (Height - total) / 2, gap = Math.Max(5, Height * .012); var page = new Page { At = words[0].beat.At }; int no = seed;
            foreach (var (from, n) in rows)
            {
                var line = cells.GetRange(from, n); double high = W / line.Sum(c => c.Aspect) * fit * slim, x = (Width - W) / 2;
                foreach (var c in line)
                {
                    double wide = W * c.Aspect / line.Sum(q => q.Aspect); for (int i = 0; i < c.Words.Count; i++) { double part = high / c.Words.Count; var (t, b, _, ink) = c.Words[i]; page.Tiles.Add((Tile(t, ink, new Rect(x + gap / 2, y + part * i + gap / 2, Math.Max(8, wide - gap), Math.Max(8, part - gap)), no), b, no)); no++; } x += wide;
                }
                y += high;
            }
            return page;
        }
        Mot Tile(string t, Rect ink, Rect r, int n)
        {
            // Quatre habits qui tournent : uni vif, sombre, clair, et de verre ; jamais deux fois le même côte à côte.
            int kind = n % 4; Color back = kind == 0 ? hues.Vivid : kind == 1 ? Mix(hues.Deep, Colors.Black, .25) : kind == 2 ? hues.Pale : Color.FromArgb(46, 255, 255, 255), fore = kind == 0 ? Readable(hues.Vivid) : kind == 1 ? hues.Pale : kind == 2 ? Mix(hues.Deep, Colors.Black, .3) : Colors.White; if (t.Length <= 3 && (kind == 1 || kind == 3 && hues.Small != hues.Pale)) fore = hues.Small;
            double padX = Math.Min(r.Width * .1, r.Height * .16), padY = Math.Min(r.Height * .15, r.Width * .16), kx = (r.Width - 2 * padX) / ink.Width, ky = (r.Height - 2 * padY) / ink.Height; kx = Math.Min(kx, ky * 1.7); ky = Math.Min(ky, kx * 1.9); // étiré, mais toujours lisible
            var g = new GeometryGroup { FillRule = FillRule.Nonzero, Transform = new MatrixTransform(kx, 0, 0, ky, r.X + r.Width / 2 - kx * (ink.X + ink.Width / 2), r.Y + r.Height / 2 - ky * (ink.Y + ink.Height / 2)) }; g.Children.Add(Type(t, Heavy, 100).BuildGeometry(new Point())); g.Freeze();
            double round = Math.Min(22, r.Height * .14); var box = new RectangleGeometry(r, round, round); box.Freeze(); var d = new DrawingGroup(); d.Children.Add(new GeometryDrawing(Ink(back), kind == 3 ? new Pen(Ink(Color.FromArgb(70, 255, 255, 255)), 1.5) : null, box)); d.Children.Add(new GeometryDrawing(Ink(fore), null, g)); return new Mot(d, box, kind == 3 ? Color.FromArgb(95, hues.Pale.R, hues.Pale.G, hues.Pale.B) /* on le voit à travers le verre */ : kind == 1 ? hues.Pale : back, 26);
        }
        public override void Draw(double p, double kick, double dt)
        {
            var g = pages.LastOrDefault(x => x.At <= p + .05) ?? pages.FirstOrDefault(); if (g == null) return; if (g != shown) { shown = g; Children.Clear(); foreach (var x in g.Tiles) Children.Add(x.m); } swell += (kick - swell) * Math.Min(1, dt * 24);
            foreach (var (m, b, n) in g.Tiles)
            {
                double t = (p - b.At + .05) / .3, e = Spring(t), sung = p < b.At ? 0 : p > b.End ? Math.Max(0, 1 - (p - b.End) / .4) : 1, mine = n % 3 == 0 ? 1 : n % 3 == 1 ? .35 : -.25; // les carreaux ne battent pas tous ensemble
                m.Put(t <= 0 ? .5 : .5 + .5 * e + .035 * sung + .05 * swell * mine, 0, 0, Math.Max(0, Math.Min(1, t * 3.5)), t <= 0 ? 0 : Math.Min(1, t * 3) * Math.Min(1, .5 * sung + .55 * Shine), t <= 0 ? -7 : -7 * (1 - Ease(t)) * (n % 2 == 0 ? 1 : -1));
            }
        }
    }

    /// <summary>« Œil de poisson » : toute la phrase est là, et une loupe glisse dessus en suivant la voix ; les lettres grossissent et s'arrondissent sous elle.</summary>
    class BulgeAct : Act
    {
        class Letter { public Mot M; public Beat B; public double W, X; public Point Home; public bool Glue; }
        class Row { public readonly List<Letter> All = new List<Letter>(); public double Wide; }
        List<Row> rows = new List<Row>(); double size, lens = double.NaN, across, swell; int line;
        static bool Apart(string t) => t.All(c => c < 0x590 || c >= 0x2E80 && c < 0xFB00); // l'arabe ou l'hindi ne se coupent pas lettre par lettre
        public override void Say(Verse v)
        {
            Children.Clear(); rows = new List<Row>(); lens = double.NaN; var words = Words(v).ToList(); if (words.Count == 0) return; double Wide(string t) => Type(t, Heavy, 100).WidthIncludingTrailingWhitespace; const double Gap = 27;
            double all = words.Sum(c => Wide(c.text) + (Spaced(v, c.beat) ? Gap : 0)); int want = all < 620 ? 1 : all < 1500 ? 2 : all < 2600 ? 3 : 4; double most = all / want, x = 0; rows.Add(new Row());
            foreach (var (text, b) in words)
            {
                double w = Wide(text); var r = rows[rows.Count - 1]; if (r.All.Count > 0 && x + w * .55 > most && rows.Count < want) { r.Wide = x - (r.All[r.All.Count - 1].Glue ? 0 : Gap); rows.Add(r = new Row()); x = 0; }
                if (Apart(text)) { var e = StringInfo.GetTextElementEnumerator(text); while (e.MoveNext()) { var t = e.GetTextElement(); double lw = Wide(t); r.All.Add(new Letter { B = b, W = lw, X = x + lw / 2, Glue = true }); r.All[r.All.Count - 1].M = null; texts[r.All[r.All.Count - 1]] = t; x += lw; } } else { var l = new Letter { B = b, W = w, X = x + w / 2, Glue = true }; r.All.Add(l); texts[l] = text; x += w; }
                if (Spaced(v, b)) { r.All[r.All.Count - 1].Glue = false; x += Gap; }
            }
            var end = rows[rows.Count - 1]; end.Wide = x - (end.All[end.All.Count - 1].Glue ? 0 : Gap);
            // Chaque lettre est dessinée à sa plus grande taille : elle reste nette sous la loupe.
            size = Math.Min(Height * (rows.Count == 1 ? .46 : rows.Count == 2 ? .36 : rows.Count == 3 ? .27 : .21), Width * .3); var strong = words.Where(c => c.text.Count(char.IsLetter) > 4).OrderByDescending(c => c.text.Length).Select(c => c.beat.From).DefaultIfEmpty(-1).First();
            foreach (var r in rows) foreach (var l in r.All) { var f = Type(texts[l], Heavy, size); var ink = l.B.From == strong ? hues.Vivid : l.B.Length <= 3 ? hues.Small : hues.Pale; l.M = new Mot(Shape(f, -f.WidthIncludingTrailingWhitespace / 2, -f.Height / 2), ink, ink, size * .16); var at = Shape(f, -f.WidthIncludingTrailingWhitespace / 2, -f.Height / 2).Bounds; l.Home = at.IsEmpty ? new Point() : new Point(at.X + at.Width / 2, at.Y + at.Height / 2); Children.Add(l.M); } texts.Clear();
        }
        readonly Dictionary<Letter, string> texts = new Dictionary<Letter, string>();
        public override void Draw(double p, double kick, double dt)
        {
            if (rows.Count == 0) return; Letter on = null; int n = 0; for (int i = 0; i < rows.Count; i++) foreach (var l in rows[i].All) if (l.B.At <= p + .08) { on = l; n = i; } if (on == null) on = rows[0].All[0];
            // Sous la voix : la loupe avance dans le mot au rythme où il est chanté.
            double a = rows[n].All.Where(l => l.B.From == on.B.From).Min(l => l.X - l.W / 2), z = rows[n].All.Where(l => l.B.From == on.B.From).Max(l => l.X + l.W / 2), goal = a + (z - a) * Math.Max(0, Math.Min(1, (p - on.B.At) / Math.Max(.12, on.B.End - on.B.At)));
            if (double.IsNaN(lens) || n != line) { lens = n != line && !double.IsNaN(lens) ? a : goal; line = n; if (across == 0) across = n; } lens += (goal - lens) * (1 - Math.Exp(-dt * 9)); across += (n - across) * (1 - Math.Exp(-dt * 7)); swell += (kick - swell) * Math.Min(1, dt * 24);
            double top = 0; var high = new double[rows.Count]; for (int i = 0; i < rows.Count; i++) { double near = Math.Exp(-(i - across) * (i - across) / .55); high[i] = .36 + .64 * near; top += high[i]; } double k0 = Math.Min(1, Height * .94 / (top * size * 1.02)), y = Height / 2 - top * size * k0 / 2 * 1.02;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; double tall = high[i] * size * k0 * 1.02, near = Math.Exp(-(i - across) * (i - across) / .55), wide = 190 + 30 * swell; double Lens(Letter l) { double u = (l.X - lens) / wide; return (.34 + (.66 + .1 * swell) * Math.Exp(-u * u) * near) * k0; }
                var s = r.All.Select(Lens).ToArray(); double sum = 0; for (int j = 0; j < s.Length; j++) sum += (r.All[j].W + (r.All[j].Glue ? 0 : 27)) * s[j] * size / 100; double max = Width * .97, k = sum > max ? max / sum : 1, x = (Width - sum * k) / 2, mid = y + tall / 2;
                for (int j = 0; j < s.Length; j++)
                {
                    var l = r.All[j]; double w = l.W * s[j] * size / 100 * k, c = s[j] * k, u = (x + w / 2 - Width / 2) / (Width / 2), t = (p - l.B.At + .1) / .3, sung = p < l.B.At ? 0 : p > l.B.End ? Math.Max(0, 1 - (p - l.B.End) / .5) : 1;
                    // Comme au bord d'une boule de verre, les lettres loin de la loupe s'inclinent et s'enfoncent.
                    double bend = (i - (rows.Count - 1) / 2.0) * -14 * u * u; l.M.Put(c, x + w / 2 - l.Home.X + l.Home.X * c, mid - l.Home.Y + l.Home.Y * c + bend, .32 + .68 * Ease(t), t <= 0 ? 0 : Math.Min(1, .42 * sung + .4 * Shine * near), u * 5 * (i - (rows.Count - 1) / 2.0), 1); x += w + (l.Glue ? 0 : 27 * s[j] * size / 100 * k);
                }
                y += tall;
            }
        }
    }

    /// <summary>« Mots qui tombent » : chaque mot tombe de tout son poids, s'écrase, et fait sauter les autres ; à la phrase suivante, le sol cède.</summary>
    class FallAct : Act
    {
        class Stone { public Mot M; public Beat B; public double Turn, Weight; public Point At; }
        List<Stone> now = new List<Stone>(); readonly List<(Stone s, double vx, double spin)> gone = new List<(Stone, double, double)>(); double since, swell;
        public override void Say(Verse v)
        {
            foreach (var (s, _, _) in gone) Children.Remove(s.M); gone.Clear(); since = 0; var r = new Random(Seed(v.Text)); foreach (var s in now) gone.Add((s, (s.At.X / Width - .5) * 420 + r.Next(-60, 60), r.Next(-70, 70))); now = new List<Stone>(); if (v.Text == "") return;
            double size = Height * .27, wide = Width * .94; List<List<(string t, Beat b, double w)>> rows; double gap; var all = Words(v).Select(c => (c.text.ToUpper(), c.beat)).ToList();
            while (true)
            {
                rows = new List<List<(string, Beat, double)>> { new List<(string, Beat, double)>() }; gap = size * .24; double x = 0; foreach (var (t, b) in all) { double w = Type(t, Heavy, size).WidthIncludingTrailingWhitespace; if (x > 0 && x + w > wide) { rows.Add(new List<(string, Beat, double)>()); x = 0; } rows[rows.Count - 1].Add((t, b, w)); x += w + (Spaced(v, b) ? gap : 0); }
                if (size < 30 || size * .98 * rows.Count <= Height * .96 && rows.All(q => q.Sum(c => c.w) <= wide)) break; size *= .9;
            }
            var strong = all.Where(c => c.Item1.Count(char.IsLetter) > 4).OrderByDescending(c => c.Item1.Length).Select(c => c.beat.From).DefaultIfEmpty(-1).First(); double line = size * .98, y = (Height - line * rows.Count) / 2;
            foreach (var q in rows)
            {
                double x = (Width - q.Select((c, i) => c.w + (i < q.Count - 1 && Spaced(v, c.b) ? gap : 0)).Sum()) / 2;
                foreach (var (t, b, w) in q) { var f = Type(t, Heavy, size); var ink = b.From == strong ? hues.Vivid : t.Count(char.IsLetter) <= 3 ? hues.Small : hues.Pale; var s = new Stone { M = new Mot(Shape(f, x, y + (line - f.Height) / 2), ink, ink, size * .2), B = b, Turn = r.NextDouble() * 5 - 2.5, Weight = Math.Min(1, .35 + w / (Width * .5)), At = new Point(x + w / 2, y + line / 2) }; now.Add(s); Children.Add(s.M); x += w + (Spaced(v, b) ? gap : 0); }
                y += line;
            }
        }
        const double Drop = .2;
        public override void Draw(double p, double kick, double dt)
        {
            since += dt; swell += (kick - swell) * Math.Min(1, dt * 26);
            foreach (var (s, vx, spin) in gone) { double t = Math.Max(0, since - .03 * (1 - s.At.Y / Height)); s.M.Put(1, vx * t, 2600 * t * t, s.At.Y + 2600 * t * t > Height * 1.9 ? 0 : Math.Max(0, 1 - t * 1.6), 0, s.Turn + spin * t); } if (since > .8 && gone.Count > 0) { foreach (var (s, _, _) in gone) Children.Remove(s.M); gone.Clear(); }
            foreach (var s in now)
            {
                double t = p - s.B.At + .04; if (t <= -Drop) { s.M.Put(1, 0, 0, 0, 0); continue; } double fall = Math.Min(1, (t + Drop) / Drop), dy = -(Height * .5 + 120) * (1 - fall * fall), hit = t < 0 ? 0 : Math.Exp(-t / .07), turn = s.Turn * (1 + (t < 0 ? 2.4 * (1 - fall) : 1.6 * hit));
                // Le choc des autres mots : il le soulève, d'autant plus qu'il est près et qu'ils sont lourds.
                double jump = 0, tip = 0; if (t > 0) foreach (var o in now) { double a = p - o.B.At + .04; if (o == s || a < 0 || a > .5 || o.B.At <= s.B.At) continue; double far = (o.At - s.At).Length / Width, force = o.Weight * Math.Exp(-far * 2.2); jump += force * Math.Exp(-a / .11) * Math.Sin(Math.Min(Math.PI, a / .17 * Math.PI)); tip += force * Math.Exp(-a / .13) * Math.Sin(a * 46) * (o.At.X > s.At.X ? 1 : -1); }
                if (t > 0) { jump += .34 * swell * (1 - .4 * s.Weight); } double sung = t < 0 ? 0 : p > s.B.End ? Math.Max(0, 1 - (p - s.B.End) / .5) : 1; s.M.Put((1 + .06 * hit) * (t < 0 ? 1.25 - .25 * fall : 1), 0, dy - Height * .085 * jump, Math.Min(1, fall * 2.2), Math.Min(1, .9 * hit + .22 * sung + .36 * Shine * (t > 0 ? 1 : 0)), turn + 3.2 * tip, 1 - .22 * hit);
            }
        }
    }

    /// <summary>« Journal » : des mots découpés et collés de travers, comme des bouts de journaux, d'affiches et de tickets.</summary>
    class PressAct : Act
    {
        static readonly Typeface[] faces = { new Typeface(new FontFamily("Georgia, Times New Roman"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), new Typeface(new FontFamily("Impact"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), new Typeface(new FontFamily("Courier New"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), new Typeface(new FontFamily("Segoe UI Black, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), new Typeface(new FontFamily("Times New Roman"), FontStyles.Italic, FontWeights.Bold, FontStretches.Normal) };
        class Scrap { public Mot M; public Beat B; public double Turn, Late; public int N; }
        class Piece { public string T; public Typeface F; public Beat B; public int Kind; public double W, H, Late; public Rect Ink; public bool Glue, Strong; }
        List<Scrap> now = new List<Scrap>(); double swell;
        public override void Say(Verse v)
        {
            foreach (var s in now) { var m = s.M; Anim.Glide(m, OpacityProperty, 0, 220); Later(m); } now = new List<Scrap>(); if (v.Text == "") return; var r = new Random(Seed(v.Text)); var words = Words(v).ToList(); int last = -1, kind = -1; int Turn(int n, ref int was) { int x; do x = r.Next(n); while (x == was); return was = x; }
            var strong = words.Where(c => c.text.Count(char.IsLetter) > 4).OrderByDescending(c => c.text.Count(char.IsLetter)).Select(c => c.beat.From).DefaultIfEmpty(-1).First(); var all = new List<Piece>();
            foreach (var (text, b) in words)
            {
                var t = text.Trim(',', '.', ';', ':', '"', '«', '»', '(', ')'); if (t == "") t = text; bool big = b.From == strong;
                // Le mot fort est collé lettre par lettre.
                if (big && t.Length <= 9 && t.All(char.IsLetter) && t.All(c => c < 0x590)) for (int i = 0; i < t.Length; i++) all.Add(new Piece { T = r.Next(3) == 0 ? t.Substring(i, 1).ToLower() : t.Substring(i, 1).ToUpper(), F = Face(faces[Turn(faces.Length, ref last)]), B = b, Kind = Turn(4, ref kind), Glue = i < t.Length - 1, Strong = true, Late = i * .035 });
                else { int f = Turn(faces.Length, ref last); all.Add(new Piece { T = f == 1 || r.Next(4) == 0 ? t.ToUpper() : t, F = Face(faces[f]), B = b, Kind = t.Length > 3 && r.Next(4) == 0 ? 4 : Turn(4, ref kind) }); }
            }
            foreach (var c in all) { c.Ink = Type(c.T, c.F, 100).BuildGeometry(new Point()).Bounds; if (c.Ink.IsEmpty) c.Ink = new Rect(0, 0, 40, 70); double k = (c.Strong ? 92 : 62 + r.Next(26)) / Math.Max(48, c.Ink.Height); c.H = c.Ink.Height * k + (c.Kind == 4 ? 44 : 34); c.W = c.Ink.Width * k + (c.Kind == 4 ? 84 : c.Strong ? 30 : 46); }
            List<List<Piece>> rows; double scale = Height * .34 / 126; while (true) { rows = new List<List<Piece>> { new List<Piece>() }; double x = 0; for (int i = 0; i < all.Count; i++) { int j = i; double w = all[i].W; while (all[j].Glue) { j++; w += all[j].W - 3; } if (x > 0 && (x + w) * scale > Width * .95) { rows.Add(new List<Piece>()); x = 0; } for (int q = i; q <= j; q++) rows[rows.Count - 1].Add(all[q]); x += w + 16; i = j; } if (scale < .25 || rows.Sum(q => q.Max(c => c.H) * .96) * scale <= Height * .94 && rows.All(q => q.Sum(c => c.W) * scale <= Width * .98)) break; scale *= .92; }
            double y = Height / 2 - rows.Sum(q => q.Max(c => c.H) * .96) * scale / 2; int n = 0;
            foreach (var q in rows)
            {
                double high = q.Max(c => c.H) * .96 * scale, wide = q.Select((c, i) => (c.W + (i == q.Count - 1 ? 0 : c.Glue ? -3 : 16)) * scale).Sum(), x = (Width - wide) / 2;
                foreach (var c in q) { double w = c.W * scale, h = c.H * scale; var s = Paste(c, new Rect(x, y + (high - h) / 2 + (r.NextDouble() - .5) * 10 * scale, w, h), r); s.N = n++; s.Turn = (r.NextDouble() - .5) * (c.Strong ? 13 : w > Width * .3 ? 4 : 8); s.Late = c.Late; now.Add(s); Children.Add(s.M); x += w + (c.Glue ? -3 : 16) * scale; } y += high;
            }
        }
        async void Later(UIElement x) { await System.Threading.Tasks.Task.Delay(260); Children.Remove(x); }
        Scrap Paste(Piece c, Rect r, Random rnd)
        {
            var news = Mix(hues.Pale, Color.FromRgb(246, 240, 226), .72); Color paper = c.Kind == 0 ? news : c.Kind == 1 ? hues.Vivid : c.Kind == 2 ? Mix(hues.Deep, Colors.Black, .45) : c.Kind == 3 ? Mix(hues.Pale, Colors.White, .2) : Mix(news, hues.Vivid, .16), ink = c.Kind == 1 ? Readable(hues.Vivid) : c.Kind == 2 ? hues.Pale : Mix(hues.Deep, Colors.Black, .62); if (c.Strong && c.Kind == 3) { paper = Mix(hues.Deep, Colors.Black, .1); ink = hues.Vivid; }
            Geometry shape; var d = new DrawingGroup();
            if (c.Kind == 4)
            {
                // Un ticket : une encoche ronde de chaque côté, un pointillé, un trait de cadre.
                double e = r.Height * .15; shape = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(r, 7, 7), new GeometryGroup { FillRule = FillRule.Nonzero, Children = { new EllipseGeometry(new Point(r.X, r.Y + r.Height / 2), e, e), new EllipseGeometry(new Point(r.Right, r.Y + r.Height / 2), e, e) } }).GetFlattenedPathGeometry(.2, ToleranceType.Absolute); shape.Freeze(); d.Children.Add(new GeometryDrawing(Ink(paper), null, shape)); var pen = new Pen(Ink(Color.FromArgb(150, ink.R, ink.G, ink.B)), Math.Max(1.4, r.Height * .014)) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
                foreach (var x in new[] { r.X + e * 1.55, r.Right - e * 1.55 }) d.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(x, r.Y + 5), new Point(x, r.Bottom - 5))));
            }
            else
            {
                // Découpé aux ciseaux, ou déchiré : les bords ne sont jamais droits.
                bool torn = c.Kind == 0; double step = torn ? 9 : 1e9, off = torn ? 3.2 : r.Height * .05; var at = new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft }.Select(q => new Point(q.X + (rnd.NextDouble() - .5) * r.Height * .09, q.Y + (rnd.NextDouble() - .5) * off * 2)).ToArray(); var g = new StreamGeometry();
                using (var o = g.Open()) { o.BeginFigure(at[0], true, true); for (int i = 0; i < 4; i++) { var a = at[i]; var b = at[(i + 1) % 4]; double len = (b - a).Length; for (double s = step; s < len; s += step * (.5 + rnd.NextDouble())) { var q = a + (b - a) * (s / len); o.LineTo(new Point(q.X + (rnd.NextDouble() - .5) * off, q.Y + (rnd.NextDouble() - .5) * off), true, false); } o.LineTo(b, true, false); } }
                g.Freeze(); shape = g; d.Children.Add(new GeometryDrawing(Ink(paper), null, shape));
                // Ce qui restait de la page autour du mot : des lignes de texte coupées, à peine visibles.
                if (torn && r.Height > 40) { var faint = Ink(Color.FromArgb(34, ink.R, ink.G, ink.B)); var few = new GeometryGroup(); foreach (var ly in new[] { r.Y + r.Height * .06, r.Bottom - r.Height * .1 }) for (double x = r.X + 8; x < r.Right - 14;) { double w = Math.Min(8 + rnd.Next(34), r.Right - 8 - x); few.Children.Add(new RectangleGeometry(new Rect(x, ly, w, Math.Max(2, r.Height * .025)))); x += w + 6; } few.Freeze(); d.Children.Add(new GeometryDrawing(faint, null, few)); }
            }
            double room = c.Kind == 4 ? r.Height * .58 : 46.0 / c.W * r.Width * .72; if (c.Strong) room = r.Width * .2; double k = Math.Min((r.Width - room) / c.Ink.Width, r.Height * .72 / c.Ink.Height); var word = new GeometryGroup { FillRule = FillRule.Nonzero, Transform = new MatrixTransform(k, 0, 0, k, r.X + r.Width / 2 - k * (c.Ink.X + c.Ink.Width / 2), r.Y + r.Height / 2 - k * (c.Ink.Y + c.Ink.Height / 2)) }; word.Children.Add(Type(c.T, c.F, 100).BuildGeometry(new Point())); word.Freeze(); d.Children.Add(new GeometryDrawing(Ink(ink), null, word));
            return new Scrap { M = new Mot(d, shape, Colors.Black, 20, r.Height * .05), B = c.B };
        }
        public override void Draw(double p, double kick, double dt)
        {
            swell += (kick - swell) * Math.Min(1, dt * 26);
            foreach (var s in now)
            {
                double t = (p - s.B.At - s.Late + .07) / .17, e = Ease(t), sung = p < s.B.At ? 0 : p > s.B.End ? Math.Max(0, 1 - (p - s.B.End) / .3) : 1, side = s.N % 2 == 0 ? 1 : -1; // posé d'un coup de main, puis il tremble un peu sur les basses
                s.M.Put(t <= 0 ? 1.5 : 1.5 - .5 * e + .035 * sung + .03 * swell, 0, -3 * sung - 7 * swell * (s.N % 3 == 0 ? 1 : .3), Math.Max(0, Math.Min(1, t * 4)), .62 * Math.Max(0, Math.Min(1, t * 2)), s.Turn + side * (14 * (1 - e) + 2.4 * swell));
            }
        }
    }
}
