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
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Une ligne chantée ; sans texte, un passage sans paroles.</summary>
    class Verse { public double At, End; public string Text = ""; }

    /// <summary>Les paroles d'un titre. « Timed » : chaque ligne a son heure.</summary>
    class Song
    {
        public List<Verse> Lines = new List<Verse>(); public bool Timed, Instrumental;
        const double Pause = 4.5; // un silence plus court ne se montre pas

        static readonly Regex Stamp = new Regex(@"\[(\d+):(\d+(?:[.:]\d+)?)\]"), Word = new Regex(@"<\d+:\d+(?:[.:]\d+)?>");
        /// <summary>Lit le format LRC : « [01:23.45] une ligne ».</summary>
        public static Song Read(string lrc, double end)
        {
            var all = new List<Verse>();
            foreach (var raw in lrc.Split('\n'))
            {
                var at = Stamp.Matches(raw); if (at.Count == 0) continue; var text = Word.Replace(Stamp.Replace(raw, ""), "").Trim();
                foreach (Match m in at) all.Add(new Verse { At = int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture), Text = text });
            }
            all = all.OrderBy(v => v.At).ToList(); while (all.Count > 0 && all[all.Count - 1].Text == "") all.RemoveAt(all.Count - 1);
            if (all.Count > 0 && all[0].At > Pause) all.Insert(0, new Verse());
            for (int i = 0; i < all.Count; i++) all[i].End = i + 1 < all.Count ? all[i + 1].At : Math.Max(end, all[i].At + 5);
            return new Song { Timed = true, Lines = all.Where(v => v.Text != "" || v.End - v.At > Pause).ToList() };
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

    /// <summary>« Paroles » : la pochette à gauche, les paroles en grand à droite, qui défilent avec la musique sur les couleurs de la pochette.</summary>
    class Lyrics : Pane
    {
        const double Cover = 236, Early = .22 /*le mouvement part un peu avant la voix*/, Look = .3 /*la ligne chantée est au tiers de la hauteur*/;
        static Lyrics open; static readonly Dictionary<string, double> shifts = new Dictionary<string, double>(); static readonly IEasingFunction Soft = Fixed(new QuarticEase { EasingMode = EasingMode.EaseOut });
        static IEasingFunction Fixed(EasingFunctionBase f) { f.Freeze(); return f; }

        /// <summary>L'ouvre, la ramène devant, ou la réduit si elle y est déjà.</summary>
        public static void Open(DockWindow dock)
        {
            if (open == null) { open = new Lyrics(dock); open.Appear(980, 640); } else if (Native.GetForegroundWindow() == open.Handle) Moves.Minimize(open.Handle); else open.Come();
        }
        protected override bool Full { get => Settings.Current.LyricsFull; set => Settings.Current.LyricsFull = value; }

        // ---- Une ligne à l'écran
        class Row : Grid
        {
            public readonly Verse V; public readonly TranslateTransform At = new TranslateTransform(); public readonly ScaleTransform Size = new ScaleTransform(Away, Away); public readonly FrameworkElement Body; public readonly Ellipse[] Dots;
            public const double Away = .94;
            public Row(Verse v, int n)
            {
                V = v; Background = Brushes.Transparent; var g = new TransformGroup(); g.Children.Add(Size); g.Children.Add(At); RenderTransform = g; RenderTransformOrigin = new Point(0, .5);
                if (v.Text != "" || v.End <= 0) Body = Ui.Text(v.Text, 30, true).With(t => { t.FontWeight = FontWeights.Bold; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; });
                else
                {
                    Dots = Enumerable.Range(0, 3).Select(_ => new Ellipse { Opacity = .3 }.With(e => e.SetResourceReference(Shape.FillProperty, "Fg"))).ToArray(); var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left }; foreach (var d in Dots) s.Children.Add(d); Body = s;
                }
                Body.Opacity = 0; AutomationProperties.SetAutomationId(Body, "lyrics-line-" + n); Children.Add(Body);
            }
            public void Font(double size)
            {
                if (Body is TextBlock t) { t.FontSize = size; t.LineHeight = Math.Round(size * 1.24); Margin = new Thickness(0, 0, 0, t.Text == "" ? 0 : Math.Round(size * .62)); }
                else { foreach (var d in Dots) { d.Width = d.Height = Math.Round(size * .36); d.Margin = new Thickness(0, Math.Round(size * .3), Math.Round(size * .3), Math.Round(size * .3)); } Margin = new Thickness(0, 0, 0, Math.Round(size * .62)); }
            }
        }

        readonly Grid behind = new Grid { IsHitTestVisible = false }, stage = new Grid { ClipToBounds = true, Background = Brushes.Transparent }, art = new Grid { Width = Cover, Height = Cover }, bar = new Grid(); readonly StackPanel stack = new StackPanel(), note = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock title = Ui.Text("", 17, true), artist = Ui.Text("", 13, false, "Fg2"), gone = Ui.Text("", 11, false, "Fg2"), left = Ui.Text("", 11, false, "Fg2"), late = Ui.Text("", 12, false, "Fg2"); readonly Slider seek; readonly FrameworkElement times, tune; readonly ScaleTransform held = new ScaleTransform(1, 1);
        readonly DispatcherTimer beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(80) }, let = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; readonly Playhead head = new Playhead();
        Track track; Song song; string key; readonly List<Row> rows = new List<Row>(); int now = -2, turn; bool first = true, sync, moving, reading, dark; ImageSource shownArt; double hand, y; DateTime handAt = DateTime.MinValue, retry = DateTime.MaxValue; RotateTransform turnBack;

        Lyrics(DockWindow dock) : base(dock, "Paroles", "lyrics", "lyrics-", Cover + 60)
        {
            MinWidth = 700; MinHeight = 580; Icon = Mark;
            art.RenderTransform = held; art.RenderTransformOrigin = new Point(.5, .5); foreach (var t in new[] { title, artist }) t.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetAutomationId(title, "lyrics-title"); AutomationProperties.SetAutomationId(gone, "lyrics-at"); AutomationProperties.SetAutomationId(late, "lyrics-late"); late.Width = 84; late.TextAlignment = TextAlignment.Center; late.VerticalAlignment = VerticalAlignment.Center;
            seek = Ui.Level("Position dans le titre", 0, 1, 0, v => { if (moving) return; let.Stop(); let.Start(); }); seek.SmallChange = 5; seek.LargeChange = 10; let.Tick += (s, e) => { let.Stop(); if (track != null) { head.Seek(track, seek.Value); handAt = DateTime.MinValue; Tick(); } };
            var under = new Grid(); left.HorizontalAlignment = HorizontalAlignment.Right; under.Children.Add(gone); under.Children.Add(left); times = Ui.Stack(seek, under); times.Margin = new Thickness(0, 14, 0, 0);
            var both = new StackPanel { Orientation = Orientation.Horizontal, Children = { Step("\uE738", "Retarder les paroles", -.5), late, Step("\uE710", "Avancer les paroles", .5) } }; tune = new Capsule { Child = both, Padding = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center }; ((Border)tune).SetResourceReference(Border.BackgroundProperty, "Fill"); DockPanel.SetDock(tune, Dock.Bottom);
            title.Margin = new Thickness(0, 16, 0, 0); artist.Margin = new Thickness(0, 2, 0, 0); bar.Margin = new Thickness(0, 8, 0, 0); var column = new DockPanel { LastChildFill = false, Margin = new Thickness(24, 46, 24, 18) }; column.Children.Add(tune); var top = Ui.Stack(art, title, artist, times, bar); DockPanel.SetDock(top, Dock.Top); column.Children.Add(top);

            var sheet = new Canvas { Margin = new Thickness(44, 0, 40, 0) }; sheet.Children.Add(stack); stage.Children.Add(sheet); stage.Children.Add(note);
            var fade = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Transparent, .02), new GradientStop(Colors.Black, .16), new GradientStop(Colors.Black, .74), new GradientStop(Colors.Transparent, .99) }, 90) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0) }; stage.OpacityMask = fade; stage.SizeChanged += (s, e) => fade.EndPoint = new Point(0, stage.ActualHeight); // en absolu : les lignes hors de vue ne comptent pas
            sheet.SizeChanged += (s, e) => { stack.Width = sheet.ActualWidth; Fonts(); }; stage.MouseWheel += (s, e) => { Roll(e.Delta * .8); e.Handled = true; };
            Frame(column, stage, behind);

            PreviewKeyDown += (s, e) =>
            {
                if (track == null) return; e.Handled = true;
                if (e.Key == Key.Space) track.Toggle(); else if (e.Key == Key.Left || e.Key == Key.Right) { var (at, end) = head.Read(track); if (end > 0) { head.Seek(track, Math.Min(end - 1, at + (e.Key == Key.Left ? -5 : 5))); Tick(); } } else e.Handled = false;
            };
            Refresh += Update; beat.Tick += (s, e) => Tick(); Closed += (s, e) => { open = null; beat.Stop(); let.Stop(); turn++; }; Loaded += (s, e) => Update();
        }
        Button Step(string glyph, string name, double by) { var b = Ui.Icon(glyph, name, () => { if (key == null) return; shifts[key] = Shift + by; Late(); Tick(); }, 11); b.Width = b.Height = b.MinHeight = 26; b.Margin = new Thickness(0); b.ToolTip = name; b.Focusable = false; return b; }
        double Shift => key != null && shifts.TryGetValue(key, out var v) ? v : 0;
        void Late() => late.Text = Shift == 0 ? "À l'heure" : (Shift > 0 ? "+" : "−") + Math.Abs(Shift).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " s";

        // ------------------------------------------------------------------ Le titre en cours

        async void Update()
        {
            var t = await Music.Read(); if (open != this) return;
            if (first || t != track)
            {
                track = t; var k = t == null ? null : t.Artist + "\n" + t.Title; bool other = first || k != key; first = false; key = k; title.Text = t?.Title ?? ""; title.ToolTip = title.Text; artist.Text = t?.Artist ?? "";
                if (other || t?.Art != shownArt) { art.Children.Clear(); var pic = Music.Picture(t, Cover, 14); if (t != null) Music.Keys(pic, t); art.Children.Add(pic); if (IsLoaded && other) Anim.Grow(pic, .86); }
                bar.Children.Clear(); if (t != null) bar.Children.Add(Music.Buttons(t, 42)); tune.Visibility = times.Visibility = Visibility.Hidden;
                double size = t == null || t.Playing ? 1 : .84; Anim.Glide(held, ScaleTransform.ScaleXProperty, size, 420, 0, Anim.Spring); Anim.Glide(held, ScaleTransform.ScaleYProperty, size, 420, 0, Anim.Spring); // en pause, la pochette recule
                if (other || t?.Art != shownArt || dark != Theme.Dark) Paint(t?.Art); if (other) Load();
            }
            else if (dark != Theme.Dark) Paint(shownArt);
            if (track != null && DateTime.UtcNow > retry && !reading) Load();
            Times(); bool run = track?.Playing == true && song?.Timed == true && WindowState != WindowState.Minimized; if (run != beat.IsEnabled) { if (run) beat.Start(); else beat.Stop(); } Tick();
        }
        void Times()
        {
            var (at, end) = track == null ? (0, 0) : head.Read(track); times.Visibility = end > 0 ? Visibility.Visible : Visibility.Hidden; tune.Visibility = song?.Timed == true && end > 0 ? Visibility.Visible : Visibility.Hidden; if (end <= 0 || let.IsEnabled || seek.IsMouseCaptureWithin) return;
            moving = true; seek.Maximum = end; seek.Value = at; moving = false; gone.Text = Clock(at); left.Text = "−" + Clock(end - at);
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

        void Clear() { rows.Clear(); stack.Children.Clear(); now = -2; hand = 0; handAt = DateTime.MinValue; }
        void Fill()
        {
            Clear(); sync = song.Timed && head.Read(track).end > 0; int n = 0;
            foreach (var v in song.Lines)
            {
                var r = new Row(v, n++); rows.Add(r); stack.Children.Add(r); if (!song.Timed) { r.Size.ScaleX = r.Size.ScaleY = 1; continue; }
                r.Cursor = Cursors.Hand; r.MouseLeftButtonUp += (s, e) => { if (!sync || track == null) return; handAt = DateTime.MinValue; head.Seek(track, Math.Max(0, v.At - Shift)); Tick(); };
                r.MouseEnter += (s, e) => { if (sync && rows.IndexOf(r) != now) Anim.Glide(r.Body, OpacityProperty, .8, 160); }; r.MouseLeave += (s, e) => Light(r, 220, 0);
            }
            Fonts(); y = stage.ActualHeight * .5; foreach (var r in rows) r.At.Y = y; if (sync) Tick(); else Place(true, 60); // tout monte en place, une ligne après l'autre
        }
        void Fonts()
        {
            if (rows.Count == 0) return; double size = Math.Round(Math.Max(24, Math.Min(46, stack.Width / 20))) * (song.Timed ? 1 : .72); foreach (var r in rows) r.Font(Math.Round(size)); stack.UpdateLayout(); if (now > -2 || !sync) Place(false);
        }
        bool Free => (DateTime.UtcNow - handAt).TotalSeconds < 4;
        double Above(Row r) => VisualTreeHelper.GetOffset(r).Y;

        /// <summary>Toutes les lignes glissent à leur nouvelle place ; celles d'en dessous partent un peu après, comme tirées par la première.</summary>
        void Place(bool move, int lag = 34, int time = 640)
        {
            double high = stage.ActualHeight; if (high <= 0 || rows.Count == 0) return; int lead = Math.Max(0, now);
            double goal = !sync ? Math.Min(56, Math.Max(high - stack.ActualHeight - 60, hand == 0 ? 56 : hand)) : Free ? hand : high * Look - Above(rows[lead]), was = y; y = goal;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; double a = Above(r), h = r.ActualHeight; bool seen = a + h + goal > -40 && a + goal < high + 40 || a + h + was > -40 && a + was < high + 40; int wait = move ? Math.Min(8, Math.Max(0, i - lead)) * lag : 0;
                Anim.Glide(r.At, TranslateTransform.YProperty, goal, move && seen ? time : 0, wait, Soft); if (sync) { double k = i == now ? 1 : Row.Away; Anim.Glide(r.Size, ScaleTransform.ScaleXProperty, k, move && seen ? 420 : 0, 0, Soft); Anim.Glide(r.Size, ScaleTransform.ScaleYProperty, k, move && seen ? 420 : 0, 0, Soft); }
                Light(r, move && seen ? 420 : 0, move && lag > 34 ? wait : 0);
            }
        }
        void Light(Row r, int ms, int wait)
        {
            int i = rows.IndexOf(r); if (i < 0) return; Anim.Glide(r.Body, OpacityProperty, !sync ? .94 : i == now ? 1 : Free ? .6 : i < now ? .32 : .48, ms, wait, Soft); AutomationProperties.SetItemStatus(r.Body, i == now ? "chantée" : "");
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
            double p = at + Shift + Early; int i = rows.FindLastIndex(r => r.V.At <= p); bool back = rolled && !Free; rolled = Free;
            if (i != now || back)
            {
                bool start = now == -2; now = i; Place(true, start ? 60 : 34); if (!start && !back && turnBack != null && Anim.On) Anim.Glide(turnBack, RotateTransform.AngleProperty, turnBack.Angle + 14, 640, 0, Soft); // les couleurs tournent avec les lignes, puis plus rien ne bouge jusqu'à la suivante
            }
            if (i >= 0 && rows[i].Dots is Ellipse[] d) { var v = rows[i].V; double part = (p - v.At) / Math.Max(.1, v.End - v.At) * 3; for (int k = 0; k < 3; k++) { double o = Math.Round(.3 + .7 * Math.Max(0, Math.Min(1, part - k)), 1); if (d[k].Opacity != o) d[k].Opacity = o; } }
        }

        // ------------------------------------------------------------------ Les couleurs de la pochette, floues, derrière tout

        async void Paint(ImageSource a)
        {
            shownArt = a; dark = Theme.Dark; bool d = dark; var b = a as BitmapSource; var soft = b == null ? null : await Task.Run(() => { try { return Blur(b, d); } catch (Exception e) { Log.Write("Fond des paroles", e); return null; } }); if (a != shownArt || d != dark || open != this) return;
            var old = behind.Children.Cast<Border>().ToList(); turnBack = null;
            if (soft != null)
            {
                turnBack = new RotateTransform(0, .5, .5); var g = new TransformGroup(); g.Children.Add(new ScaleTransform(1.55, 1.55, .5, .5)); g.Children.Add(turnBack);
                var layer = new Border { Background = new ImageBrush(soft) { Stretch = Stretch.Fill, RelativeTransform = g }, Opacity = 0 }; Round(layer); behind.Children.Add(layer); Anim.Glide(layer, OpacityProperty, .86, 700);
            }
            foreach (var x in old) Anim.Glide(x, OpacityProperty, 0, 700); if (old.Count > 0) { await Task.Delay(Anim.On ? 750 : 1); foreach (var x in old) behind.Children.Remove(x); }
        }
        /// <summary>Une toute petite image très floue, étirée ensuite : bien plus léger qu'un vrai flou. Assez sombre, ou assez claire, pour qu'on lise dessus.</summary>
        static BitmapSource Blur(BitmapSource a, bool dark)
        {
            const int N = 48, Reach = 5; var s = new FormatConvertedBitmap(new TransformedBitmap(a, new ScaleTransform((double)N / a.PixelWidth, (double)N / a.PixelHeight)), PixelFormats.Bgr32, null, 0); int w = s.PixelWidth, h = s.PixelHeight; var raw = new byte[w * h * 4]; s.CopyPixels(raw, w * 4, 0);
            var p = raw.Select(x => (double)x).ToArray();
            for (int pass = 0; pass < 3; pass++) { p = Smear(p, w, h, 4, w * 4); p = Smear(p, h, w, w * 4, 4); }
            for (int i = 0; i < p.Length; i += 4)
            {
                double l = .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2]; for (int c = 0; c < 3; c++) p[i + c] = Math.Max(0, Math.Min(255, l + (p[i + c] - l) * 1.45)); l = Math.Max(1, .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2]);
                for (int c = 0; c < 3; c++) p[i + c] = dark ? p[i + c] * Math.Min(1, 100 / l) : p[i + c] + (255 - p[i + c]) * Math.Max(0, (208 - l) / (255 - l));
            }
            var r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p.Select(x => (byte)x).ToArray(), w * 4); r.Freeze(); return r;
            double[] Smear(double[] src, int along, int across, int step, int line)
            {
                var o = new double[src.Length];
                for (int j = 0; j < across; j++) for (int i = 0; i < along; i++) for (int c = 0; c < 3; c++) { double t = 0; for (int k = -Reach; k <= Reach; k++) t += src[j * line + Math.Max(0, Math.Min(along - 1, i + k)) * step + c]; o[j * line + i * step + c] = t / (2 * Reach + 1); }
                return o;
            }
        }

        // ------------------------------------------------------------------ L'icône : une bulle et des guillemets

        public static readonly ImageSource Mark = Draw();
        static ImageSource Draw()
        {
            var fill = new LinearGradientBrush(Color.FromRgb(0xFF, 0x7A, 0x9E), Color.FromRgb(0x8A, 0x4D, 0xF5), 60); var ink = new LinearGradientBrush(Color.FromRgb(0xF0, 0x5C, 0x9C), Color.FromRgb(0x8A, 0x4D, 0xF5), 60);
            var g = new DrawingGroup(); g.Children.Add(new GeometryDrawing(fill, null, new RectangleGeometry(new Rect(0, 0, 64, 64), 15, 15)));
            g.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse("M22,13 H42 A10,10 0 0 1 52,23 V33 A10,10 0 0 1 42,43 H31 L21.5,51.5 A1.2,1.2 0 0 1 19.5,50.6 V42.7 A10,10 0 0 1 12,33 V23 A10,10 0 0 1 22,13 Z")));
            const string One = "M{0},20.5 A4.6,4.6 0 1 0 {1},29.4 C{2},32 {3},33.6 {4},34.4 L{5},36.6 C{6},34.6 {7},30.8 {7},25.2 A4.7,4.7 0 0 0 {0},20.5 Z";
            foreach (var x in new[] { 25.4, 38.6 }) g.Children.Add(new GeometryDrawing(ink, null, Geometry.Parse(string.Format(CultureInfo.InvariantCulture, One, x, x + 1.4, x + .9, x - .6, x - 2.4, x - 1.2, x + 3, x + 4.9))));
            var i = new DrawingImage(g); i.Freeze(); return i;
        }
    }
}
