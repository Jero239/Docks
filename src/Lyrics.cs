using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Une ligne chantée ; sans texte, un passage sans paroles.</summary>
    class Verse { public double At, End; public string Text = ""; public List<Beat> Beats = new List<Beat>(); }
    /// <summary>Un mot de la ligne, et quand il est chanté.</summary>
    struct Beat { public int From, Length; public double At, End; }

    /// <summary>Les paroles d'un titre. « Timed » : chaque ligne a son heure.</summary>
    class Song
    {
        public List<Verse> Lines = new List<Verse>(); public bool Timed, Instrumental;
        const double Pause = 4.5; // un silence plus court ne se montre pas

        static readonly Regex Stamp = new Regex(@"\[(\d+):(\d+(?:[.:]\d+)?)\]"), Word = new Regex(@"<(\d+):(\d+(?:[.:]\d+)?)>"), Piece = new Regex(@"[\u2E80-\u9FFF]|[^\s\u2E80-\u9FFF]+"); // en chinois et en japonais, chaque signe compte pour un mot
        static double Clock(Match m) => int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture);
        /// <summary>Lit le format LRC : « [01:23.45] une ligne ».</summary>
        public static Song Read(string lrc, double end)
        {
            var all = new List<Verse>();
            foreach (var raw in lrc.Split('\n'))
            {
                var at = Stamp.Matches(raw); if (at.Count == 0) continue; var beats = Told(Stamp.Replace(raw, "").Trim(), out var text);
                foreach (Match m in at) all.Add(new Verse { At = Clock(m), Text = text, Beats = at.Count == 1 ? beats : new List<Beat>() });
            }
            all = all.OrderBy(v => v.At).ToList(); while (all.Count > 0 && all[all.Count - 1].Text == "") all.RemoveAt(all.Count - 1);
            if (all.Count > 0 && all[0].At > Pause) all.Insert(0, new Verse());
            for (int i = 0; i < all.Count; i++) all[i].End = i + 1 < all.Count ? all[i + 1].At : Math.Max(end, all[i].At + 5);
            foreach (var v in all.Where(v => v.Text != "")) if (v.Beats.Count > 0) Close(v); else v.Beats = Guess(v);
            return new Song { Timed = true, Lines = all.Where(v => v.Text != "" || v.End - v.At > Pause).ToList() };
        }
        /// <summary>Quelques paroles donnent l'heure de chaque mot : « <01:23.45> mot ».</summary>
        static List<Beat> Told(string line, out string text)
        {
            var r = new List<Beat>(); var marks = Word.Matches(line); var clean = new StringBuilder(); Add(line.Substring(0, marks.Count > 0 ? marks[0].Index : line.Length));
            for (int i = 0; i < marks.Count; i++)
            {
                int from = marks[i].Index + marks[i].Length, to = i + 1 < marks.Count ? marks[i + 1].Index : line.Length; double at = Clock(marks[i]); if (r.Count > 0 && r[r.Count - 1].End == 0) { var last = r[r.Count - 1]; last.End = at; r[r.Count - 1] = last; }
                int n = Add(line.Substring(from, to - from)); if (n > 0) r.Add(new Beat { From = clean.ToString().TrimEnd().Length - n, Length = n, At = at });
            }
            text = clean.ToString().TrimEnd(); return r;
            int Add(string part) { if (clean.Length == 0 || clean[clean.Length - 1] == ' ') part = part.TrimStart(); clean.Append(part); return part.Trim().Length; }
        }
        static void Close(Verse v) { var b = v.Beats[v.Beats.Count - 1]; if (b.End <= b.At) { b.End = Math.Max(b.At + .2, Math.Min(v.End, b.At + 1.2)); v.Beats[v.Beats.Count - 1] = b; } }
        /// <summary>Le plus souvent, seule la ligne a une heure : ses mots se partagent le temps selon leur longueur, et le dernier est tenu s'il en reste.</summary>
        static List<Beat> Guess(Verse v)
        {
            var words = Piece.Matches(v.Text).Cast<Match>().ToList(); double Weight(Match m) => m.Length == 1 && m.Value[0] >= '\u2E80' ? 2.4 : m.Value.Count(char.IsLetterOrDigit) + 1.2;
            double all = words.Sum(Weight), room = (v.End - v.At) * .92, sung = Math.Min(room, all * .105 + .25), held = Math.Min(.8, room - sung), at = v.At; var r = new List<Beat>();
            foreach (var m in words) { double d = sung * Weight(m) / all; r.Add(new Beat { From = m.Index, Length = m.Length, At = at, End = at += d }); }
            if (r.Count > 0) { var b = r[r.Count - 1]; b.End += held; r[r.Count - 1] = b; } return r;
        }
        public static Song Plain(string text) => new Song { Lines = Regex.Replace(text.Replace("\r", "").Trim(), "\n{3,}", "\n\n").Split('\n').Select(l => new Verse { Text = l.Trim() }).ToList() };
    }

    /// <summary>Les paroles viennent de LRCLIB, un service libre et sans compte. On ne lui donne que le titre, l'artiste et la durée, et seulement quand la fenêtre est ouverte.</summary>
    static class LyricBook
    {
        [DataContract] class Found
        {
            [DataMember(Name = "duration")] public double? Length = null; [DataMember(Name = "instrumental")] public bool? Instrumental = null;
            [DataMember(Name = "plainLyrics")] public string Plain = null; [DataMember(Name = "syncedLyrics")] public string Synced = null;
            public bool Timed => !string.IsNullOrWhiteSpace(Synced);
        }
        // Remplacé pendant les essais.
        static readonly string Site = Environment.GetEnvironmentVariable("DOCKS_PAROLES") ?? "https://lrclib.net";
        static readonly Dictionary<string, Song> known = new Dictionary<string, Song>();

        /// <summary>Null : ce titre n'a pas de paroles. Lève une exception si le service ne répond pas.</summary>
        public static Song Get(string artist, string title, double length)
        {
            var key = artist + "\n" + title; lock (known) if (known.TryGetValue(key, out var k)) return k;
            var s = Look(artist, title, length); lock (known) { if (known.Count > 60) known.Clear(); known[key] = s; } return s;
        }

        static Song Look(string artist, string title, double length)
        {
            Found spare = null;
            foreach (var (who, what) in Guesses(artist, title))
            {
                var q = "track_name=" + Uri.EscapeDataString(what) + "&artist_name=" + Uri.EscapeDataString(who);
                var one = length > 0 ? Ask<Found>("/api/get?" + q + "&duration=" + Math.Round(length)) : null; if (one?.Timed == true) return Song.Read(one.Synced, length);
                double Off(Found f) => length > 0 && f.Length is double d ? Math.Abs(d - length) : 0;
                var all = (Ask<Found[]>("/api/search?" + q) ?? new Found[0]).OrderBy(Off).ToList();
                // Une autre version du morceau, trop longue ou trop courte, ne serait jamais en rythme.
                if (all.FirstOrDefault(f => f.Timed && Off(f) < 20) is Found good) return Song.Read(good.Synced, length > 0 ? length : good.Length ?? 0);
                spare = spare ?? new[] { one }.Concat(all).FirstOrDefault(f => f != null && (f.Instrumental == true || !string.IsNullOrWhiteSpace(f.Plain)));
            }
            return spare == null ? null : spare.Instrumental == true ? new Song { Instrumental = true } : Song.Plain(spare.Plain);
        }

        static readonly Regex Noise = new Regex(@"\s*[\(\[][^\)\]]*\b(official|officiel|officielle|video|vidéo|clip|audio|lyrics?|paroles|visuali[sz]er|remaster(ed)?|hd|hq|4k|mv|feat\.?|ft\.?|prod\.?)\b[^\)\]]*[\)\]]|\s+-\s+(\d{4}\s+)?remaster(ed)?.*$|\s+(feat|ft)\.\s.*$|\s*\|.*$", RegexOptions.IgnoreCase),
            Channel = new Regex(@"\s+-\s+Topic$|VEVO$|\s+Official$", RegexOptions.IgnoreCase);
        /// <summary>Un navigateur donne le nom de la vidéo et de la chaîne : « Artiste - Titre (Clip officiel) », « ArtisteVEVO ».</summary>
        public static List<(string who, string what)> Guesses(string artist, string title)
        {
            var r = new List<(string, string)>(); string who = Channel.Replace(artist, "").Trim(), what = Noise.Replace(title, "").Trim(); int cut = what.IndexOf(" - ", StringComparison.Ordinal); if (cut < 0) cut = what.IndexOf(" – ", StringComparison.Ordinal);
            if (cut > 0) Add(what.Substring(0, cut), what.Substring(cut + 3)); Add(artist, title); Add(who, what); Add(Regex.Split(who, @"\s*(?:,|&|;| x | feat\.? )\s*", RegexOptions.IgnoreCase)[0], what);
            return r;
            void Add(string a, string b) { a = a.Trim(); b = b.Trim(' ', '"', '«', '»', '“', '”'); if (a != "" && b != "" && !r.Contains((a, b))) r.Add((a, b)); }
        }

        static T Ask<T>(string path) where T : class
        {
            var q = (HttpWebRequest)WebRequest.Create(Site + path); q.UserAgent = "Docks"; q.Timeout = q.ReadWriteTimeout = 12000;
            try { using (var a = q.GetResponse()) using (var s = a.GetResponseStream()) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(s); }
            catch (WebException e) when ((e.Response as HttpWebResponse)?.StatusCode is HttpStatusCode c && (c == HttpStatusCode.NotFound || c == HttpStatusCode.BadRequest)) { e.Response.Dispose(); return null; }
        }
    }

    /// <summary>Où en est la lecture. Les lecteurs ne le disent que de temps en temps : entre deux, on compte.</summary>
    class Playhead
    {
        TimeSpan pos; DateTimeOffset stamp; DateTime seen, jumped, asked; double jump = -1, start, end, rate; Track of;
        /// <summary>En secondes ; « end » vaut 0 si le lecteur ne dit rien.</summary>
        public (double at, double end) Read(Track t)
        {
            try
            {
                var now = DateTime.UtcNow;
                if (t != of || (now - asked).TotalMilliseconds > 300) // demander au lecteur coûte plus que compter
                {
                    of = t; asked = now; var l = t.Session.GetTimelineProperties(); var i = t.Session.GetPlaybackInfo(); start = l.StartTime.TotalSeconds; end = l.EndTime.TotalSeconds - start;
                    bool plays = i.PlaybackStatus == global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; rate = plays ? i.PlaybackRate ?? 1 : 0; if (plays && rate <= 0) rate = 1;
                    if (l.Position != pos || l.LastUpdatedTime != stamp) { pos = l.Position; stamp = l.LastUpdatedTime; seen = now; }
                }
                if (end <= 0) return (0, 0);
                if (jump >= 0)
                {
                    if (stamp.UtcDateTime <= jumped && (now - jumped).TotalSeconds < 2) return (Math.Min(end, jump + (now - jumped).TotalSeconds * rate), end); jump = -1;
                }
                double since = (now - stamp.UtcDateTime).TotalSeconds; if (since < 0 || since > end + 5) since = (now - seen).TotalSeconds;
                return (Math.Max(0, Math.Min(end, pos.TotalSeconds - start + since * rate)), end);
            }
            catch (Exception) { return (0, 0); } // le lecteur vient de se fermer
        }
        public async void Seek(Track t, double at)
        {
            jump = Math.Max(0, at); jumped = DateTime.UtcNow; try { await t.Session.TryChangePlaybackPositionAsync((long)(jump * 1e7)); } catch (Exception e) { Log.Write("Aller dans le titre", e); }
        }
    }

    /// <summary>« Paroles » : la pochette en grand à gauche, les paroles à droite, qui défilent avec la musique sur les couleurs de la pochette. Tout y est blanc, en clair comme en sombre.</summary>
    class Lyrics : Pane
    {
        const double Early = .22 /*le mouvement part un peu avant la voix*/, Look = .46 /*la ligne chantée est au milieu, un peu au-dessus*/; double cover = 300;
        static Lyrics open; static readonly Dictionary<string, double> shifts = new Dictionary<string, double>(); /// <summary>L'avance réglée à la main pour ce titre.</summary>
        internal static double ShiftOf(string key) => key != null && shifts.TryGetValue(key, out var v) ? v : 0;
        static readonly IEasingFunction Soft = Fixed(new QuarticEase { EasingMode = EasingMode.EaseOut });
        static IEasingFunction Fixed(EasingFunctionBase f) { f.Freeze(); return f; }

        /// <summary>L'ouvre, la ramène devant, ou la réduit si elle y est déjà.</summary>
        public static void Open(DockWindow dock)
        {
            if (open == null) { open = new Lyrics(dock); open.Appear(1120, 680); } else if (Native.GetForegroundWindow() == open.Handle) Moves.Minimize(open.Handle); else open.Come();
        }
        protected override bool Full { get => Settings.Current.LyricsFull; set => Settings.Current.LyricsFull = value; }

        // ---- Une ligne à l'écran
        class Row : Grid
        {
            public readonly Verse V; public readonly TranslateTransform At = new TranslateTransform(); public readonly ScaleTransform Size = new ScaleTransform(); public readonly FrameworkElement Body; public readonly Ellipse[] Dots;
            /// <summary>Ce qui s'estompe : le texte de la ligne et, pendant qu'on la chante, ses mots un par un par-dessus.</summary>
            public readonly Grid Shell = new Grid { Opacity = 0 }; readonly Border veil = new Border(); readonly Grid soft = new Grid(); Canvas words, small; public readonly List<Sung> Sings = new List<Sung>(); double haze; Thickness gap;
            /// <summary>À venir, chantée ; et un mot pas encore chanté dans la ligne en cours.</summary>
            public const double Next = .31, Past = .43, Dim = .5;
            public Row(Verse v, int n)
            {
                V = v; Background = Brushes.Transparent; var g = new TransformGroup(); g.Children.Add(Size); g.Children.Add(At); RenderTransform = g; RenderTransformOrigin = new Point(0, .5);
                if (v.Text != "" || v.End <= 0) Body = Ui.Text(v.Text, 30, true).With(t => { t.FontWeight = FontWeights.Bold; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; });
                else
                {
                    Dots = Enumerable.Range(0, 3).Select(_ => new Ellipse { Opacity = .35, Fill = Brushes.White, RenderTransformOrigin = new Point(.5, .5) }).ToArray(); var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, RenderTransformOrigin = new Point(.5, .5) }; foreach (var d in Dots) s.Children.Add(d); Body = s; Folded = true; Height = 0;
                }
                AutomationProperties.SetAutomationId(Body, "lyrics-line-" + n); soft.Children.Add(Body); veil.Child = soft; Shell.Children.Add(veil); Children.Add(Shell);
            }
            /// <summary>Les lignes loin de la voix sont floues. Le flou est gardé en image : la ligne peut glisser sans qu'on le refasse.</summary>
            public void Haze(double r)
            {
                if (r == haze) return; haze = r; if (r <= 0) { soft.Effect = null; veil.CacheMode = null; return; }
                if (soft.Effect is BlurEffect b) b.Radius = r; else soft.Effect = new BlurEffect { Radius = r, RenderingBias = RenderingBias.Performance }; if (veil.CacheMode == null) veil.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
            }
            /// <summary>Où tombe un bout du texte ; null s'il est coupé entre deux lignes.</summary>
            Rect? Spot(TextPointer p, double line, int from, int to)
            {
                Rect a = p.GetPositionAtOffset(from).GetCharacterRect(LogicalDirection.Forward), z = p.GetPositionAtOffset(to).GetCharacterRect(LogicalDirection.Backward); if (a.IsEmpty || z.IsEmpty || Math.Abs(a.Top - z.Top) > 1) return null;
                return new Rect(Math.Min(a.Left, z.Left), Math.Round((a.Top + a.Height / 2) / line - .5) * line, Math.Abs(z.Left - a.Left), line);
            }
            static TextPointer First(TextBlock t) { var p = t.ContentStart; while (p != null && p.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text) p = p.GetNextContextPosition(LogicalDirection.Forward); return p; }
            /// <summary>Avant d'être chantés, les mots sont un rien plus petits, chacun à sa place : ils grandiront un par un.</summary>
            public void Shrink(bool yes)
            {
                if (yes == (small != null)) return; if (!yes) { soft.Children.Remove(small); small = null; if (words == null) Body.Opacity = 1; return; }
                if (words != null || !(Body is TextBlock t) || V.Beats.Count == 0 || !(First(t) is TextPointer p)) return; var c = new Canvas { IsHitTestVisible = false };
                foreach (var b in V.Beats) { if (!(Spot(p, t.LineHeight, b.From, b.From + b.Length) is Rect r)) return; var w = Sung.Copy(t.Text.Substring(b.From, b.Length), t, t.Foreground); w.RenderTransformOrigin = new Point(.5, .5); w.RenderTransform = new ScaleTransform(Sung.Small, Sung.Small); Canvas.SetLeft(w, r.X); Canvas.SetTop(w, r.Y + t.FontSize * .01); c.Children.Add(w); }
                small = c; soft.Children.Add(c); Body.Opacity = 0;
            }
            /// <summary>Pose chaque mot exactement sur le sien ; un mot tenu longtemps est découpé en lettres.</summary>
            public void Split()
            {
                Join(); if (!(Body is TextBlock t) || V.Beats.Count == 0 || !(First(t) is TextPointer p)) return;
                var c = new Canvas { IsHitTestVisible = false }; var ink = ((SolidColorBrush)FindResource("Fg")).Color;
                foreach (var b in V.Beats)
                {
                    var word = t.Text.Substring(b.From, b.Length); bool back = word.Any(x => x >= '\u0590' && x <= '\u08FF'), big = b.End - b.At > .85 && b.Length > 1 && b.Length < 13 && word.All(x => x < '\u0530'); int n = big ? b.Length : 1; double d = (b.End - b.At) / n;
                    for (int i = 0; i < n; i++)
                    {
                        int from = b.From + i, to = big ? from + 1 : b.From + b.Length; if (!(Spot(p, t.LineHeight, from, to) is Rect r)) { Sings.Clear(); return; } // un mot coupé en deux : la ligne s'allume d'un bloc
                        var s = new Sung(big ? word.Substring(i, 1) : word, t, ink, b.At + i * d, b.At + (i + 1) * d, b.End, big, back); Canvas.SetLeft(s, r.X); Canvas.SetTop(s, r.Y); c.Children.Add(s); Sings.Add(s);
                    }
                }
                Shrink(false); words = c; Shell.Children.Add(c); Body.Opacity = 0; Haze(0);
            }
            public void Join() { if (words == null) return; Shell.Children.Remove(words); words = null; Sings.Clear(); Body.Opacity = 1; }
            public bool Open => words != null;
            Grid aloft; public bool Up => aloft != null;
            /// <summary>La ligne chantée passe sur une couche à elle : seul ce petit bout d'écran est redessiné à chaque image. Sa place reste vide dans la liste.</summary>
            public void Lift(Canvas over)
            {
                if (Up || ActualHeight <= 0) return; aloft = new Grid { Width = ActualWidth, Height = ActualHeight, RenderTransform = RenderTransform, RenderTransformOrigin = RenderTransformOrigin, IsHitTestVisible = false }; Canvas.SetTop(aloft, VisualTreeHelper.GetOffset(this).Y);
                Height = ActualHeight; Children.Remove(Shell); aloft.Children.Add(Shell); over.Children.Add(aloft);
            }
            public void Land() { Join(); if (!Up) return; ((Canvas)aloft.Parent).Children.Remove(aloft); aloft.Children.Remove(Shell); aloft = null; Children.Add(Shell); Height = Folded ? 0 : double.NaN; }
            /// <summary>Un passage sans paroles ne prend de la place que pendant qu'il dure.</summary>
            public bool Folded; public void Fold(bool yes) { Folded = yes; Height = yes ? 0 : double.NaN; Margin = yes ? new Thickness(0) : gap; }
            // ---- Les trois points : chacun grandit, monte et s'allume à son tour ; à la fin ils gonflent, puis s'effacent juste avant la voix
            static readonly double[] DotSize = { 0, .75, .7, 1.05, 1, 1 }, DotLift = { 0, 0, .9, -.12, 1, 0 }, DotLight = { 0, .35, .6, 1, 1, 1 }; readonly Spring[] springs = Enumerable.Range(0, 9).Select(i => i % 3 == 0 ? new Spring(.7, .6) : i % 3 == 1 ? new Spring(1.25, .4) : new Spring(1, .5)).ToArray(); double breath = double.NaN;
            public void Breathe(double p, bool alive)
            {
                double dt = p - breath, part = (p - V.At) / Math.Max(.1, V.End - V.At) * 3, last = V.End - Early - p; bool snap = !alive || double.IsNaN(breath) || dt < -.1 || dt > .4; breath = p;
                for (int k = 0; k < 3; k++)
                {
                    double t = Math.Max(0, Math.Min(1, part - k)), size = springs[k * 3].Go(Spring.Path(DotSize, t), dt, snap), up = springs[k * 3 + 1].Go(Spring.Path(DotLift, t), dt, snap), light = springs[k * 3 + 2].Go(Spring.Path(DotLight, t), dt, snap); if (!alive) { size = 1; up = 0; light = Math.Round(light, 1); }
                    light = Math.Max(0, Math.Min(1, light)); if (Dots[k].Opacity != light) Dots[k].Opacity = light; if (!(Dots[k].RenderTransform is MatrixTransform m) || m.IsFrozen) Dots[k].RenderTransform = m = new MatrixTransform(); var to = new Matrix(size, 0, 0, size, 0, up * Dots[k].Height * 2.8); if (m.Matrix != to) m.Matrix = to;
                }
                double all = !alive ? 1 : last < .45 ? last > .2 ? 1 + .19 * Math.Sin((.45 - last) / .25 * Math.PI / 2) : Math.Max(0, last / .2) * 1.19 : Math.Min(1, Math.Max(0, 1 - Math.Pow(1 - Math.Min(1, (p + Early - V.At) / .3), 3)));
                if (!(Body.RenderTransform is ScaleTransform s) || s.IsFrozen) Body.RenderTransform = s = new ScaleTransform(); if (s.ScaleX != all) s.ScaleX = s.ScaleY = all;
            }
            public void Font(double size)
            {
                Shrink(false); gap = new Thickness(0, 0, 0, Math.Round(size * .42)); if (Body is TextBlock t) { t.FontSize = size; t.LineHeight = Math.Round(size * 1.2); if (t.Text == "") gap = new Thickness(0); }
                else foreach (var d in Dots) { d.Width = d.Height = Math.Round(size * .36); d.Margin = new Thickness(Math.Round(size * .04), Math.Round(size * .36), Math.Round(size * .2), Math.Round(size * .24)); }
                Margin = Folded ? new Thickness(0) : gap;
            }
        }

        /// <summary>Un ressort : ce qui bouge rejoint son but sans à-coup, et le dépasse un peu.</summary>
        class Spring
        {
            readonly double w, d; double x, v; public Spring(double hertz, double damping) { w = hertz * 2 * Math.PI; d = damping; }
            public double Go(double goal, double dt, bool snap)
            {
                if (snap) { v = 0; return x = goal; } if (dt <= 0) return x; double k = w * Math.Sqrt(1 - d * d), e = Math.Exp(-d * w * dt), c = Math.Cos(k * dt), s = Math.Sin(k * dt), o = x - goal, b = (v + d * w * o) / k;
                x = goal + e * (o * c + b * s); v = e * ((b * k - d * w * o) * c - (o * k + d * w * b) * s); return x;
            }
            /// <summary>Une courbe donnée par quelques points : moment, valeur, moment, valeur…</summary>
            public static double Path(double[] p, double t)
            {
                int i = 0; while (i + 4 < p.Length && t > p[i + 2]) i += 2; double k = Math.Max(0, Math.Min(1, (t - p[i]) / (p[i + 2] - p[i]))); return p[i + 1] + (p[i + 3] - p[i + 1]) * (.5 - .5 * Math.Cos(k * Math.PI));
            }
        }

        // ---- Un mot, ou une lettre d'un mot tenu : petit et pâle, il grandit, monte et brille pendant qu'on le chante, puis se repose
        class Sung : Grid
        {
            public const double Small = .95; static readonly double[] Grow = { 0, Small, .7, 1.04, 1, 1 }, GrowBig = { 0, Small, .7, 1.175, 1, 1 }, Rise = { 0, .01, .9, -.0167, 1, 0 }, RiseBig = { 0, .02, .9, -.036, 1, 0 }, Shine = { 0, 0, .15, 1, .6, 1, 1, 0 };
            readonly double at, end, till, tall; readonly bool big; readonly GradientStop lit, dim; readonly MatrixTransform move = new MatrixTransform(); readonly Border glow; readonly Spring size, lift, light = new Spring(1.18, .56); int stage = -1; double last = double.NaN;
            public double Rest => Math.Max(end, till) + 1;
            public static TextBlock Copy(string text, TextBlock like, Brush b) => new TextBlock { Text = text, Foreground = b, FontSize = like.FontSize, FontFamily = like.FontFamily, FontWeight = like.FontWeight, LineHeight = like.LineHeight, LineStackingStrategy = like.LineStackingStrategy };
            /// <param name="till">La fin du mot entier : une lettre brille jusque-là.</param>
            public Sung(string text, TextBlock like, Color ink, double at, double end, double till, bool big, bool back)
            {
                this.at = at; this.end = Math.Max(end, at + .08); this.till = big ? till : this.end; this.big = big; tall = like.FontSize; size = new Spring(.88, big ? .8 : .64); lift = new Spring(1.45, big ? .75 : .52);
                var pale = Color.FromArgb((byte)(ink.A * Row.Dim), ink.R, ink.G, ink.B); lit = new GradientStop(ink, 0); dim = new GradientStop(pale, 0); var front = Copy(text, like, new LinearGradientBrush(new GradientStopCollection { lit, dim }, new Point(back ? 1 : 0, 0), new Point(back ? 0 : 1, 0)));
                var halo = Copy(text, like, Brushes.White); halo.Effect = new BlurEffect { Radius = tall * (big ? .42 : .26), RenderingBias = RenderingBias.Performance };
                glow = new Border { Child = halo, Opacity = 0, CacheMode = new BitmapCache(big ? .5 : 1) }; Children.Add(glow); Children.Add(front); RenderTransform = move; RenderTransformOrigin = new Point(.5, .5);
            }
            public void Show(double p)
            {
                int s = p <= at ? 0 : p >= Rest ? 2 : 1; if (s == stage && s != 1) { last = p; return; } double dt = p - last; bool snap = s != 1 || double.IsNaN(last) || dt < -.1 || dt > .4; stage = s; last = p;
                double t = Math.Max(0, Math.Min(1, (p - at) / (end - at))), fill = big ? Math.Sin(t * Math.PI / 2) : t, edge = -.2 + 1.2 * fill; lit.Offset = edge; dim.Offset = edge + .2;
                double k = size.Go(Spring.Path(big ? GrowBig : Grow, t), dt, snap), up = lift.Go(Spring.Path(big ? RiseBig : Rise, t), dt, snap), g = light.Go(s == 2 ? 0 : Spring.Path(Shine, (p - at) / (till - at)), dt, snap);
                move.Matrix = new Matrix(k, 0, 0, k, 0, up * tall); glow.Opacity = Math.Max(0, Math.Min(1, g * (big ? .8 : .45)));
            }
        }

        // ---- Le fond : les couleurs de la pochette, floues, qui se déforment et coulent comme un liquide
        /// <summary>D'après l'idée de Kawarp (licence MIT). Tout se calcule sur une image minuscule, que la carte graphique ne fait qu'étirer.</summary>
        internal class Flow
        {
            const int W = 96, H = 60, Step = 4, S = 64; readonly float[] src; readonly byte[] raw = new byte[W * H * 4]; readonly double[] push = new double[(W / Step + 1) * (H / Step + 1) * 2]; public readonly WriteableBitmap Image = new WriteableBitmap(W, H, 96, 96, PixelFormats.Bgr32, null);
            public double Time = 40; public Flow(float[] src) { this.src = src; Draw(); }
            public void Draw()
            {
                const int cols = W / Step + 1; double t = Time;
                for (int j = 0; j <= H / Step; j++) for (int i = 0; i < cols; i++)
                {
                    double u = (double)i * Step / W, v = (double)j * Step / H, far = Math.Min(1, Math.Sqrt((u - .5) * (u - .5) + (v - .5) * (v - .5)) / .7), k = 1 - far * far * (3 - 2 * far); int n = (j * cols + i) * 2;
                    // De grandes masses lentes, et par-dessus des remous plus petits et plus vifs.
                    push[n] = k * (.40 * Math.Sin(1.6 * u + 1.0 * v + .23 * t) + .25 * Math.Sin(-.9 * u + 1.8 * v - .17 * t + 2) + .22 * Math.Sin(4.1 * u - 2.2 * v + .31 * t + 5) + .13 * Math.Sin(2.3 * u + 4.6 * v - .27 * t + 1));
                    push[n + 1] = k * (.40 * Math.Sin(-1.2 * u + 1.5 * v - .19 * t + 4) + .25 * Math.Sin(1.9 * u + .7 * v + .15 * t + 1) + .22 * Math.Sin(2.0 * u + 4.3 * v + .29 * t + 3) + .13 * Math.Sin(-4.4 * u + 2.1 * v - .33 * t));
                }
                for (int y = 0, o = 0; y < H; y++) for (int x = 0; x < W; x++, o += 4)
                {
                    int i = x / Step, j = y / Step, n = (j * cols + i) * 2; double fx = x % Step / (double)Step, fy = y % Step / (double)Step, X = x / (W - 1.0) + Mix(n, fx, fy), Y = y / (H - 1.0) + Mix(n + 1, fx, fy);
                    X = Math.Max(0, Math.Min(.9999, X)) * (S - 1); Y = Math.Max(0, Math.Min(.9999, Y)) * (S - 1); int a = (int)X, b = (int)Y; float p = (float)(X - a), q = (float)(Y - b); int m = (b * S + a) * 3;
                    for (int c = 0; c < 3; c++) raw[o + c] = (byte)((src[m + c] * (1 - p) + src[m + 3 + c] * p) * (1 - q) + (src[m + S * 3 + c] * (1 - p) + src[m + S * 3 + 3 + c] * p) * q);
                }
                Image.WritePixels(new Int32Rect(0, 0, W, H), raw, W * 4, 0);
                double Mix(int n, double fx, double fy) => (push[n] * (1 - fx) + push[n + 2] * fx) * (1 - fy) + (push[n + cols * 2] * (1 - fx) + push[n + cols * 2 + 2] * fx) * fy;
            }
            /// <summary>La pochette en tout petit, très floue, aux couleurs plus vives, et jamais trop claire pour du texte blanc.</summary>
            public static float[] Melt(BitmapSource a)
            {
                var one = new FormatConvertedBitmap(new TransformedBitmap(a, new ScaleTransform((double)S / a.PixelWidth, (double)S / a.PixelHeight)), PixelFormats.Bgr32, null, 0); int w = one.PixelWidth, h = one.PixelHeight; var raw = new byte[w * h * 4]; one.CopyPixels(raw, w * 4, 0);
                var p = new float[S * S * 3]; for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) for (int c = 0; c < 3; c++) p[(y * S + x) * 3 + c] = raw[(Math.Min(y, h - 1) * w + Math.Min(x, w - 1)) * 4 + c];
                for (int pass = 0; pass < 3; pass++) { p = Smear(p, 3, S * 3); p = Smear(p, S * 3, 3); }
                for (int i = 0; i < p.Length; i += 3)
                {
                    float l = .114f * p[i] + .587f * p[i + 1] + .299f * p[i + 2]; for (int c = 0; c < 3; c++) p[i + c] = Math.Max(0, Math.Min(255, l + (p[i + c] - l) * 3.1f)) * .68f;
                    l = Math.Max(1, .114f * p[i] + .587f * p[i + 1] + .299f * p[i + 2]); float k = Math.Min(1, 122 / l); for (int c = 0; c < 3; c++) p[i + c] = p[i + c] * k + 8;
                }
                return p;
                float[] Smear(float[] from, int step, int line)
                {
                    const int R = 5; var o = new float[from.Length]; for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) for (int c = 0; c < 3; c++) { float t = 0; for (int k = -R; k <= R; k++) t += from[j * line + Math.Max(0, Math.Min(S - 1, i + k)) * step + c]; o[j * line + i * step + c] = t / (2 * R + 1); } return o;
                }
            }
        }

        readonly Grid behind = new Grid { IsHitTestVisible = false }, stage = new Grid { ClipToBounds = true, Background = Brushes.Transparent }, art = new Grid(), hover = new Grid { Opacity = 0, Background = Brushes.Transparent }, bar = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; readonly StackPanel column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left }; readonly Canvas front = new Canvas { IsHitTestVisible = false }; readonly StackPanel stack = new StackPanel(), note = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock title = Ui.Text("", 17, true), artist = Ui.Text("", 13, false, "Fg2"), gone = Ui.Text("", 12, true, "Fg2"), left = Ui.Text("", 12, true, "Fg2"), late = Ui.Text("", 12, false, "Fg2"); readonly Slider seek; readonly FrameworkElement times, tune; readonly ScaleTransform held = new ScaleTransform(1, 1); readonly Slider sound; readonly Button mute, open_; readonly FrameworkElement loud; Origin from; bool hearing; int listens;
        readonly DispatcherTimer beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(80) }, let = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; readonly Playhead head = new Playhead();
        Track track; Song song; string key; readonly List<Row> rows = new List<Row>(); int now = -2, turn; bool first = true, sync, moving, reading; ImageSource shownArt; double hand, y; DateTime handAt = DateTime.MinValue, retry = DateTime.MaxValue; Flow melt; TimeSpan stir; double flow; TimeSpan drawn; DateTime flowAt; TimeSpan turned; bool drawing;
        /// <summary>
        /// 0 : tout, le fond coule sans arrêt, donc toute la fenêtre est redessinée. 1 : les mots s'animent, le fond ne coule qu'un instant à chaque ligne ; s'il s'avère que le processeur peine.
        /// 2 : pas de vraie carte graphique, la ligne s'allume d'un bloc.
        /// </summary>
        static int level = Environment.GetEnvironmentVariable("DOCKS_CARTE") is string v && int.TryParse(v, out var n) ? n : RenderCapability.Tier >> 16 >= 2 ? 0 : 2; static readonly bool chosen = Environment.GetEnvironmentVariable("DOCKS_CARTE") != null; // choisi par les essais
        /// <summary>Selon les réglages ou le mode en cours. « Aucune », comme en mode Jeu au départ : la ligne change d'un coup, et tout le reste du PC est pour le jeu.</summary>
        static bool Still => !Anim.On || Modes.LyricsStyle == 2; static int Depth => Modes.LyricsStyle > 0 ? 2 : level; static bool Rich => !Still && Depth < 2; bool still, rich;
        static void Go(IAnimatable x, DependencyProperty p, double goal, int ms, int delay = 0, IEasingFunction f = null) => Anim.Glide(x, p, goal, Still ? 0 : ms, delay, f);
        TimeSpan spent; DateTime since;
        /// <summary>Plus d'un demi-cœur, ou d'un dixième de la carte graphique, pendant cinq secondes, c'est trop pour des paroles.</summary>
        async void Watch()
        {
            if (level > 0 || chosen) return; var t = DateTime.UtcNow; double s = (t - since).TotalSeconds; if (s < 5) return; TimeSpan used; using (var me = System.Diagnostics.Process.GetCurrentProcess()) used = me.TotalProcessorTime;
            if (s < 7 && (used - spent).TotalSeconds / s > .5) level = 1; spent = used; since = t; if (await Task.Run(Perf.Mine) > .1 && s < 7) level = 1;
        }

        Lyrics(DockWindow dock) : base(dock, "Paroles", "lyrics", "lyrics-", 400)
        {
            MinWidth = 700; MinHeight = 560; Icon = Mark; Bare();
            foreach (var (k, c) in new (string, uint)[] { ("Fg", 0xFFFFFFFF), ("Fg2", 0xB8FFFFFF), ("Fill", 0x2EFFFFFF), ("FillHover", 0x42FFFFFF), ("Card", 0x1FFFFFFF), ("Track", 0x38FFFFFF), ("Accent", 0xFFFFFFFF) }) { var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); Resources[k] = b; }
            art.RenderTransform = held; art.RenderTransformOrigin = new Point(.5, .5); foreach (var t in new[] { title, artist }) t.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(title, "lyrics-title"); AutomationProperties.SetAutomationId(gone, "lyrics-at"); AutomationProperties.SetAutomationId(late, "lyrics-late"); late.Width = 84; late.TextAlignment = TextAlignment.Center; late.VerticalAlignment = VerticalAlignment.Center;
            // Les boutons de lecture sont sur la pochette, sous la souris ; en pause, ils restent là.
            var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)), CornerRadius = new CornerRadius(Round_) }; hover.Children.Add(shade); hover.Children.Add(bar); bar.LayoutTransform = new ScaleTransform(1.3, 1.3); art.MouseEnter += (s, e) => Reveal(); art.MouseLeave += (s, e) => Reveal();
            seek = Ui.Level("Position dans le titre", 0, 1, 0, v => { if (moving) return; let.Stop(); let.Start(); }); seek.SmallChange = 5; seek.LargeChange = 10; let.Tick += (s, e) => { let.Stop(); if (track != null) { head.Seek(track, seek.Value); handAt = DateTime.MinValue; Tick(); } };
            var line = new DockPanel(); DockPanel.SetDock(gone, Dock.Left); DockPanel.SetDock(left, Dock.Right); foreach (var t in new[] { gone, left }) { t.VerticalAlignment = VerticalAlignment.Center; t.MinWidth = 34; System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); } left.TextAlignment = TextAlignment.Right; seek.Margin = new Thickness(6, 0, 6, 0); foreach (var x in new UIElement[] { gone, left, seek }) line.Children.Add(x); times = line; times.Margin = new Thickness(2, 14, 2, 0);
            // Le volume de l'appli qui joue, pas celui de tout le PC : un jeu garde le sien. La molette sur la pochette le règle aussi.
            sound = Ui.Level("Volume de la musique", 0, 1, 0, v => { if (hearing) return; var a = from?.Sound(); if (a != null) Audio.SetApp(a.Exe, (float)v, false); else Audio.Set((float)v); Sign(v, false); });
            foreach (var x in new[] { seek, sound }) x.Style = (Style)Application.Current.Resources["Slim"];
            mute = Ui.Icon("\uE995", "Couper la musique", () => { var a = from?.Sound(); if (a != null) Audio.SetApp(a.Exe, a.Volume, !a.Muted); else Audio.Muted = !Audio.Muted; Listen(); }, 14); mute.Height = mute.MinHeight = 26; AutomationProperties.SetAutomationId(mute, "lyrics-mute");
            loud = (FrameworkElement)Ui.Before(mute, sound); art.PreviewMouseWheel += (s, e) => { if (!loud.IsVisible) return; sound.Value += Math.Sign(e.Delta) * sound.SmallChange; e.Handled = true; };
            open_ = Ui.Pill("", () => from?.Show(track?.Title)); open_.Focusable = false; open_.Margin = new Thickness(14, 0, 0, 0); AutomationProperties.SetAutomationId(open_, "lyrics-app");
            loud.Visibility = open_.Visibility = Visibility.Hidden; loud.VerticalAlignment = open_.VerticalAlignment = VerticalAlignment.Center; var under = new DockPanel { Margin = new Thickness(0, 16, 0, 0) }; DockPanel.SetDock(open_, Dock.Right); under.Children.Add(open_); under.Children.Add(loud);
            var both = new StackPanel { Orientation = Orientation.Horizontal, Children = { Step("\uE738", "Retarder les paroles", -.5), late, Step("\uE710", "Avancer les paroles", .5) } }; tune = new Capsule { Child = both, Padding = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Opacity = .55 }; ((Border)tune).SetResourceReference(Border.BackgroundProperty, "Fill"); tune.MouseEnter += (s, e) => Go(tune, OpacityProperty, 1, 160); tune.MouseLeave += (s, e) => Go(tune, OpacityProperty, .55, 240);
            artist.Margin = new Thickness(0, 3, 0, 0); title.Margin = new Thickness(0, 6, 0, 0); var mark = Ui.Glyph("\uE7F4", 14); var say = Ui.Text("", 13); mark.Margin = new Thickness(0, 0, 8, 0); say.VerticalAlignment = VerticalAlignment.Center; var desk = Ui.Pill("", () => Concert.Toggle(dock)); desk.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, say } }; desk.Focusable = false; desk.HorizontalAlignment = HorizontalAlignment.Left; desk.Margin = new Thickness(0, 12, 0, 0); AutomationProperties.SetAutomationId(desk, "lyrics-desk");
            void Desk() { say.Text = Concert.Word; AutomationProperties.SetName(desk, Concert.Word); } Desk(); Concert.Changed += Desk; Closed += (s, e) => Concert.Changed -= Desk;
            foreach (var x in new UIElement[] { art, times, title, artist, under, desk }) column.Children.Add(x); var half = new Grid(); half.Children.Add(column); half.Children.Add(tune);
            var floor = new Border { Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2C)) }; Round(floor); behind.Children.Add(floor); behind.SizeChanged += (s, e) => Arrange_(e.NewSize.Width, e.NewSize.Height);

            var sheet = new Canvas { Margin = new Thickness(0, 0, 44, 0) }; sheet.Children.Add(stack); stage.Children.Add(sheet); front.Margin = sheet.Margin; stage.Children.Add(front); stage.Children.Add(note);
            var stops = new[] { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 1), new GradientStop(Colors.Transparent, 1) }; var fade = new LinearGradientBrush(new GradientStopCollection(stops), 90) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0) }; stage.OpacityMask = fade; // en absolu : les lignes hors de vue ne comptent pas
            stage.SizeChanged += (s, e) => { double h = Math.Max(200, stage.ActualHeight); fade.EndPoint = new Point(0, h); stops[0].Offset = 16 / h; stops[1].Offset = 76 / h; stops[2].Offset = 1 - 76 / h; stops[3].Offset = 1 - 16 / h; };
            sheet.SizeChanged += (s, e) => { stack.Width = sheet.ActualWidth; Fonts(); }; stage.MouseWheel += (s, e) => { Roll(e.Delta * .8); e.Handled = true; };
            Frame(half, stage, behind);

            PreviewKeyDown += (s, e) =>
            {
                if (track == null) return; e.Handled = true;
                if (e.Key == Key.Space) track.Toggle(); else if (e.Key == Key.Left || e.Key == Key.Right) { var (at, end) = head.Read(track); if (end > 0) { head.Seek(track, Math.Min(end - 1, at + (e.Key == Key.Left ? -5 : 5))); Tick(); } } else e.Handled = false;
            };
            Refresh += Update; beat.Tick += (s, e) => Tick(); Closed += (s, e) => { open = null; beat.Stop(); Live(false); let.Stop(); turn++; }; Loaded += (s, e) => Update();
        }
        const double Round_ = 10;
        /// <summary>La pochette prend un tiers de la largeur, ou la moitié de la hauteur ; les paroles commencent juste avant le milieu.</summary>
        void Arrange_(double w, double h)
        {
            cover = Math.Round(Math.Min(w * .30, h * .52) * 1.1); double edge = Math.Round(Math.Max(28, (w * .5 - cover * 1.25) * .7)); art.Width = art.Height = column.Width = cover; column.Margin = new Thickness(edge, 0, 0, 0); tune.Margin = new Thickness(edge + (cover - 146) / 2, 0, 0, 16); Left_ = Math.Round((w * .5 - cover * .075) * .92);
            title.FontSize = Math.Round(Math.Max(18, Math.Min(32, cover * .066))); artist.FontSize = Math.Round(Math.Max(13, Math.Min(21, cover * .046))); gone.FontSize = left.FontSize = Math.Round(Math.Max(11, Math.Min(14, cover * .036)));
        }
        void Reveal() => Go(hover, OpacityProperty, track != null && (art.IsMouseOver || !track.Playing) ? 1 : 0, 200);
        Button Step(string glyph, string name, double by) { var b = Ui.Icon(glyph, name, () => { if (key == null) return; shifts[key] = Shift + by; Late(); Tick(); }, 11); b.Width = b.Height = b.MinHeight = 26; b.Margin = new Thickness(0); b.ToolTip = name; b.Focusable = false; return b; }
        double Shift => key != null && shifts.TryGetValue(key, out var v) ? v : 0;
        void Late() => late.Text = Shift == 0 ? "À l'heure" : (Shift > 0 ? "+" : "−") + Math.Abs(Shift).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " s";

        // ------------------------------------------------------------------ Le titre en cours

        async void Update()
        {
            var t = await Music.Read(); if (open != this) return;
            if (first || t != track)
            {
                bool moved = first || t?.App != track?.App; track = t; if (moved) Source(); var k = t == null ? null : t.Artist + "\n" + t.Title; bool other = first || k != key; first = false; key = k; title.Text = t?.Title ?? ""; title.ToolTip = title.Text; artist.Text = t?.Artist ?? "";
                if (other || t?.Art != shownArt)
                {
                    (hover.Parent as Grid)?.Children.Remove(hover); art.Children.Clear(); var pic = Music.Picture(t, 100, Round_); pic.Width = pic.Height = double.NaN; var whole = new Grid(); if (t != null) Music.Keys(whole, t);
                    whole.Children.Add(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(Round_), Margin = new Thickness(4, 12, 4, -8), Opacity = .34, Effect = new BlurEffect { Radius = 24 }, CacheMode = new BitmapCache(.5) }); whole.Children.Add(pic); whole.Children.Add(hover); art.Children.Add(whole); if (IsLoaded && other && !Still) Anim.Grow(whole, .86); // l'ombre est gardée en image
                }
                bar.Children.Clear(); if (t != null) bar.Children.Add(Music.Buttons(t, 42)); tune.Visibility = times.Visibility = Visibility.Hidden;
                Reveal(); double size = t == null || t.Playing ? 1 : .94; Go(held, ScaleTransform.ScaleXProperty, size, 420, 0, Anim.Spring); Go(held, ScaleTransform.ScaleYProperty, size, 420, 0, Anim.Spring); // en pause, la pochette recule
                if (other || t?.Art != shownArt) Paint(t?.Art); if (other) Load();
            }
            if (track != null && DateTime.UtcNow > retry && !reading) Load();
            if (++listens % 4 == 0 && WindowState != WindowState.Minimized) Listen(); Times(); bool run = track?.Playing == true && song?.Timed == true && WindowState != WindowState.Minimized; if (run != beat.IsEnabled) { if (run) beat.Start(); else { beat.Stop(); Live(false); } } Tick();
        }
        /// <summary>L'appli qui joue a changé : son nom sur le bouton, et son volume.</summary>
        async void Source()
        {
            var id = track?.App; if (id == null) { from = null; loud.Visibility = open_.Visibility = Visibility.Hidden; return; }
            var o = await Origin.Find(id); if (open != this || track?.App != id) return; from = o; Audio.ForgetApps(); Listen(); if (o?.Name == null || o.Path == null) { open_.Visibility = Visibility.Hidden; return; }
            var pic = new Image { Width = 18, Height = 18, Margin = new Thickness(-4, 0, 7, 0), Source = await Task.Run(() => Icons.Get(o.Path, 64)) }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); if (open != this || from != o) return;
            open_.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { pic, Ui.Text("Ouvrir " + o.Name, 13).With(x => { x.MaxWidth = 120; x.VerticalAlignment = VerticalAlignment.Center; }) } }; AutomationProperties.SetName(open_, "Ouvrir " + o.Name); open_.Visibility = Visibility.Visible;
        }
        /// <summary>Le volume a pu changer ailleurs : dans l'appli, au clavier.</summary>
        void Listen()
        {
            if (from == null) return; var a = from.Sound(); float v = a?.Volume ?? Audio.Volume; bool cut = a?.Muted ?? Audio.Muted; loud.Visibility = v < 0 ? Visibility.Hidden : Visibility.Visible; if (v < 0) return;
            if (!sound.IsMouseCaptureWithin) { hearing = true; sound.Value = v; hearing = false; } Sign(v, cut);
        }
        void Sign(double v, bool cut) { ((TextBlock)mute.Content).Text = cut || v <= 0 ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995"; sound.Opacity = cut ? .4 : 1; }
        void Times()
        {
            var (at, end) = track == null ? (0, 0) : head.Read(track); times.Visibility = end > 0 ? Visibility.Visible : Visibility.Hidden; tune.Visibility = song?.Timed == true && end > 0 ? Visibility.Visible : Visibility.Hidden; if (end <= 0 || let.IsEnabled || seek.IsMouseCaptureWithin) return;
            moving = true; seek.Maximum = end; seek.Value = at; moving = false; gone.Text = Clock(at); left.Text = Clock(end);
            string Clock(double s) => TimeSpan.FromSeconds(Math.Floor(s)).ToString(s >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
        }

        async void Load()
        {
            int mine = ++turn; reading = true; retry = DateTime.MaxValue; song = null; Say(null, null); Clear(); Late(); var t = track; if (t == null) { reading = false; Say("\uE8D6", "Rien en lecture"); return; }
            try
            {
                await Task.Delay(500); if (mine != turn) return; // le temps que le lecteur donne la durée, ou qu'on passe encore au suivant
                double length = head.Read(t).end; var ask = Task.Run(() => LyricBook.Get(t.Artist, t.Title, length)); if (await Task.WhenAny(ask, Task.Delay(700)) != ask && mine == turn) Say(null, "Recherche…");
                var s = await ask; if (mine != turn) return; song = s; reading = false;
                if (s == null || s.Lines.Count == 0) Say(s?.Instrumental == true ? "\uE8D6" : "\uE8BD", s?.Instrumental == true ? "Instrumental" : "Pas de paroles pour ce titre"); else { Say(null, null); Fill(); Update(); }
            }
            catch (Exception e) { if (mine != turn) return; reading = false; if (!(e is WebException)) Log.Write("Paroles", e); retry = DateTime.UtcNow.AddSeconds(15); Say("\uE774", "Paroles injoignables"); }
        }
        void Say(string glyph, string text)
        {
            note.Children.Clear(); if (text == null) return; if (glyph != null) note.Children.Add(Ui.Glyph(glyph, 34, "Fg2")); note.Children.Add(Ui.Text(text, 17, true, "Fg2").With(x => { x.Margin = new Thickness(0, 12, 0, 0); AutomationProperties.SetAutomationId(x, "lyrics-note"); })); Anim.Enter(note, 0, 10);
        }

        // ------------------------------------------------------------------ Les lignes

        void Clear() { rows.Clear(); stack.Children.Clear(); front.Children.Clear(); now = -2; hand = 0; handAt = DateTime.MinValue; }
        void Fill()
        {
            Clear(); still = Still; rich = Rich; sync = song.Timed && head.Read(track).end > 0; int n = 0;
            foreach (var v in song.Lines)
            {
                var r = new Row(v, n++); rows.Add(r); stack.Children.Add(r); if (!song.Timed) { continue; }
                r.Cursor = Cursors.Hand; r.MouseLeftButtonUp += (s, e) => { if (!sync || track == null) return; handAt = DateTime.MinValue; head.Seek(track, Math.Max(0, v.At - Shift)); Tick(); };
                r.MouseEnter += (s, e) => { if (sync && rows.IndexOf(r) != now) { r.Haze(0); Go(r.Shell, OpacityProperty, 1, 160); } }; r.MouseLeave += (s, e) => Light(r, 220, 0);
            }
            Fonts(); y = stage.ActualHeight * .5; foreach (var r in rows) r.At.Y = y; if (sync) Tick(); else Place(true, 60); // tout monte en place, une ligne après l'autre
        }
        void Fonts()
        {
            if (rows.Count == 0) return; double size = Math.Round(Math.Max(26, Math.Min(56, stack.Width / 15.5))) * (song.Timed ? 1 : .72); foreach (var r in rows) { r.Land(); r.Font(Math.Round(size)); } stack.UpdateLayout(); if (now > -2 || !sync) Place(false);
        }
        bool Free => (DateTime.UtcNow - handAt).TotalSeconds < 4;
        double Above(Row r) => VisualTreeHelper.GetOffset(r).Y;

        /// <summary>Toutes les lignes glissent à leur nouvelle place ; celles d'en dessous partent un peu après, comme tirées par la première.</summary>
        void Place(bool move, int lag = 26, int time = 640)
        {
            if (Still) move = false;
            Fold(); double high = stage.ActualHeight; if (high <= 0 || rows.Count == 0) return; int lead = Math.Max(0, now);
            double goal = !sync ? Math.Min(56, Math.Max(high - stack.ActualHeight - 60, hand == 0 ? 56 : hand)) : Free ? hand : high * Look - Above(rows[lead]) - rows[lead].ActualHeight / 2, was = y; y = goal;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; double a = Above(r), h = r.ActualHeight; bool seen = a + h + goal > -40 && a + goal < high + 40 || a + h + was > -40 && a + was < high + 40; int wait = move ? Math.Min(8, Math.Max(0, i - lead)) * lag : 0;
                Go(r.At, TranslateTransform.YProperty, goal, move && seen ? time : 0, wait, Soft); if (sync) { double k = i == now && !Rich && r.Dots == null ? 1.04 : 1; // sans mots animés, c'est la ligne entière qui grandit
                    Go(r.Size, ScaleTransform.ScaleXProperty, k, move && seen ? 420 : 0, 0, Soft); Go(r.Size, ScaleTransform.ScaleYProperty, k, move && seen ? 420 : 0, 0, Soft); }
                Light(r, move && seen ? 260 : 0, move && lag > 26 ? wait : 0);
            }
        }
        /// <summary>Les trois points s'ouvrent quand leur tour vient, et se referment après ; le reste ne saute pas.</summary>
        void Fold()
        {
            if (!rows.Where((r, i) => r.Dots != null && r.Folded == (sync && i == now)).Any()) return; var was = rows.Select(Above).ToList(); for (int i = 0; i < rows.Count; i++) if (rows[i].Dots != null) rows[i].Fold(!(sync && i == now)); stack.UpdateLayout();
            for (int i = 0; i < rows.Count; i++) { double by = was[i] - Above(rows[i]); if (by == 0) continue; double at = rows[i].At.Y; rows[i].At.BeginAnimation(TranslateTransform.YProperty, null); rows[i].At.Y = at + by; }
        }
        void Light(Row r, int ms, int wait)
        {
            int i = rows.IndexOf(r); if (i < 0) return; bool on = sync && i == now;
            if (on && !r.Up && Rich) { r.Haze(0); r.Split(); foreach (var s in r.Sings) s.Show(flow); if (r.Open) { double o = r.Shell.Opacity; r.Shell.BeginAnimation(OpacityProperty, null); r.Shell.Opacity = Math.Min(1, o / Row.Dim); } r.Lift(front); } // ses mots prennent la place du texte, aussi pâles que lui
            bool sang = !on && r.Up; if (sang) { if (ms > 0 && Above(r) + y > stage.ActualHeight * .08 && Above(r) + y < stage.ActualHeight * .7) Later(ms + wait, () => Calm(r)); else Calm(r); }
            Go(r.Shell, OpacityProperty, !sync ? .94 : on ? 1 : r.Dots != null ? 0 : Free ? .6 : i < now ? Row.Past : Row.Next, ms, wait, Soft); if (!sang && !r.Open) Mist(r); AutomationProperties.SetItemStatus(r.Body, i == now ? "chantée" : "");
        }
        async void Later(int ms, Action then) { await Task.Delay(ms); if (open == this) then(); }
        void Calm(Row r) { int i = rows.IndexOf(r); if (i < 0 || i == now) return; r.Land(); Mist(r); }
        /// <summary>De plus en plus flou en s'éloignant de la ligne chantée ; net dès qu'on parcourt les paroles.</summary>
        void Mist(Row r)
        {
            int i = rows.IndexOf(r); if (i < 0) return; double top = Above(r) + y; bool away = top > stage.ActualHeight + 80 || top + r.ActualHeight < -80; if (!away || !sync) r.Shrink(Rich && sync && i > now && !r.Up); r.Haze(!sync || Free || i == now || r.IsMouseOver || away ? 0 : Math.Min(9, Math.Abs(i - Math.Max(0, now)) * 1.6));
        }
        void Roll(double by)
        {
            if (rows.Count == 0) return; double high = stage.ActualHeight, most = sync ? high * Look : 56, least = sync ? high * Look - Above(rows[rows.Count - 1]) : Math.Min(56, high - stack.ActualHeight - 60);
            hand = Math.Max(least, Math.Min(most, y + by)); if (hand == 0) hand = .1; handAt = DateTime.UtcNow; Place(true, 0, 260);
        }

        bool rolled;
        void Tick()
        {
            if (song?.Timed != true || track == null || rows.Count == 0) return; var (at, end) = head.Read(track); if (end > 0 != sync) { sync = end > 0; now = -2; Place(true); } if (!sync) return;
            if (still != Still || rich != Rich) { still = Still; rich = Rich; foreach (var x in rows) if (x.Up) x.Land(); Place(false); }
            double p = at + Shift + Early; int i = rows.FindLastIndex(r => r.V.At <= p); bool back = rolled && !Free; rolled = Free;
            if (i != now || back)
            {
                bool start = now == -2; now = i; Place(true, start ? 60 : 26); if (!start && !back) stir = TimeSpan.FromSeconds(1); // les couleurs coulent avec les lignes, puis plus rien ne bouge jusqu'à la suivante
            }
            Watch(); Draw(at + Shift); var r = i < 0 ? null : rows[i]; Live(Rich && beat.IsEnabled && (Depth == 0 || r?.Dots != null || Singing || stir > TimeSpan.Zero));
        }
        bool Singing => now >= 0 && now < rows.Count && rows[now].Open && flow < rows[now].Sings.Max(s => s.Rest);

        // ------------------------------------------------------------------ Image par image, seulement tant que quelque chose bouge

        void Live(bool on) { if (on == drawing) return; drawing = on; drawn = TimeSpan.Zero; if (on) CompositionTarget.Rendering += Frame; else CompositionTarget.Rendering -= Frame; }
        void Frame(object s, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime; double gap = (t - drawn).TotalMilliseconds; if (gap < (Depth == 0 && Singing ? 15 : 31)) return; drawn = t; if (track == null) return;
            double by = Math.Min(.1, (t - turned).TotalSeconds); if (melt != null && by > (Depth == 0 ? .045 : .03) && (Depth == 0 || stir > TimeSpan.Zero)) { turned = t; double fast = Depth == 0 ? 1 : 3 * Math.Sin(Math.PI * Math.Min(1, stir.TotalSeconds)); stir = by < stir.TotalSeconds ? stir - TimeSpan.FromSeconds(by) : TimeSpan.Zero; melt.Time += by * fast; melt.Draw(); }
            Draw(head.Read(track).at + Shift);
        }
        /// <summary>Remplit les mots de la ligne chantée. Le lecteur se corrige parfois d'un rien : on le rattrape sans à-coup.</summary>
        void Draw(double p)
        {
            var t = DateTime.UtcNow; double dt = (t - flowAt).TotalSeconds, next = flow + (track?.Playing == true ? dt : 0); flowAt = t; flow = dt > .5 || Math.Abs(p - next) > .35 ? p : next + (p - next) * Math.Min(1, dt * 4);
            foreach (var r in rows) if (r.Open) foreach (var s in r.Sings) s.Show(flow); if (now >= 0 && now < rows.Count && rows[now].Dots != null) rows[now].Breathe(flow, Rich);
        }

        // ------------------------------------------------------------------ Les couleurs de la pochette, floues, derrière tout

        async void Paint(ImageSource a)
        {
            shownArt = a; var b = a as BitmapSource; var soft = b == null ? null : await Task.Run(() => { try { return Flow.Melt(b); } catch (Exception e) { Log.Write("Fond des paroles", e); return null; } }); if (a != shownArt || open != this) return;
            var old = behind.Children.Cast<Border>().Skip(1).ToList(); melt = soft == null ? null : new Flow(soft);
            if (melt != null) { var layer = new Border { Background = new ImageBrush(melt.Image) { Stretch = Stretch.Fill }, Opacity = 0 }; Round(layer); behind.Children.Add(layer); Go(layer, OpacityProperty, 1, 900); }
            else foreach (var x in old) Go(x, OpacityProperty, 0, 700);
            if (old.Count > 0) { await Task.Delay(Still ? 1 : 950); foreach (var x in old) behind.Children.Remove(x); }
        }

        // ------------------------------------------------------------------ L'icône : une bulle et des guillemets

        public static ImageSource Mark => AppIcon.Of("paroles");
    }
}
