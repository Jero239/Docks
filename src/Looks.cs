using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Docks
{
    /// <summary>L'allure des paroles sur le bureau : l'animation, le fond, la police, les couleurs, et ce qui suit la musique. Une ambiance gardée est la même chose, avec un nom.</summary>
    [DataContract]
    class Look
    {
        /// <summary>Ce qu'un son fait bouger.</summary>
        public const int Words = 1, Ground = 2, Light = 4;
        [DataMember] public int Style, Back; [DataMember(EmitDefaultValue = false)] public string Font, Ink, Sung, Small;
        [DataMember] public int Bass = Words | Ground | Light, High = Ground; [DataMember] public double BassForce = 1, HighForce = 1;
        /// <summary>Pour une ambiance gardée : son nom, les artistes pour qui elle se met toute seule, et ses heures, en minutes.</summary>
        [DataMember(EmitDefaultValue = false)] public string Name, Artist; [DataMember(EmitDefaultValue = false)] public int? From, Until;
        [OnDeserializing] void Defaults(StreamingContext c) { Bass = Words | Ground | Light; High = Ground; BassForce = HighForce = 1; }

        public Look Copy() => (Look)MemberwiseClone();
        public bool Same(Look o) => o != null && Style == o.Style && Back == o.Back && Font == o.Font && Ink == o.Ink && Sung == o.Sung && Small == o.Small && Bass == o.Bass && High == o.High && Math.Abs(BassForce - o.BassForce) < .01 && Math.Abs(HighForce - o.HighForce) < .01;
        public Hues Write(Hues h) => h.Written(Tint_(Ink), Tint_(Sung), Tint_(Small));
        public static Color? Tint_(string hex) { if (hex == null) return null; try { return (Color)ColorConverter.ConvertFromString(hex); } catch (FormatException) { return null; } }
        /// <summary>Ce que reçoivent les mots, le fond ou la lumière : la basse, les aigus, le plus fort des deux, ou rien.</summary>
        public double Feel(int what, double bass, double high) => Math.Min(1.35, Math.Max((Bass & what) != 0 ? bass * BassForce : 0, (High & what) != 0 ? high * HighForce : 0));
        public bool For(string artist) => !string.IsNullOrWhiteSpace(Artist) && !string.IsNullOrWhiteSpace(artist) && Artist.Split(',').Select(a => a.Trim()).Any(a => a != "" && artist.Split(',', '&', ';').Select(x => x.Trim()).Concat(new[] { artist.Trim() }).Any(x => string.Compare(x, a, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) == 0));
        public int Start => From ?? 21 * 60; public int End => Until ?? 7 * 60;
        public bool At(int minute) => From != null && (Start <= End ? minute >= Start && minute < End : minute >= Start || minute < End);
    }

    /// <summary>L'ambiance du moment : celle de l'artiste, sinon celle de l'heure, sinon celle qu'on a réglée.</summary>
    static class Looks
    {
        static Settings S => Settings.Current; static Look hand; static string artist;
        /// <summary>L'allure a changé.</summary>
        public static event Action Changed;
        static Look Base { get { if (S.Stage == null) S.Stage = new Look { Style = S.StageStyle }; return S.Stage; } }
        public static List<Look> Kept => S.Looks ?? (S.Looks = new List<Look>());
        public static string Playing => artist;
        static Look Auto() { int m = (int)DateTime.Now.TimeOfDay.TotalMinutes; return Kept.FirstOrDefault(l => l.For(artist)) ?? Kept.FirstOrDefault(l => l.At(m)); }
        public static Look Now => hand ?? Auto() ?? Base;
        /// <summary>Change un détail. Quand une ambiance s'est mise toute seule, le changement ne vaut que jusqu'au prochain artiste : ni elle ni le réglage de tous les jours ne sont abîmés.</summary>
        public static void Change(Action<Look> how) { var l = Now.Copy(); l.Name = l.Artist = null; l.From = l.Until = null; how(l); Put(l); }
        static void Put(Look l) { if (hand != null || Auto() != null) hand = l; else { S.Stage = l; S.StageStyle = l.Style; } Settings.Save(); Changed?.Invoke(); }
        public static void Use(Look l) => Change(x => { x.Style = l.Style; x.Back = l.Back; x.Font = l.Font; x.Ink = l.Ink; x.Sung = l.Sung; x.Small = l.Small; x.Bass = l.Bass; x.High = l.High; x.BassForce = l.BassForce; x.HighForce = l.HighForce; });
        public static void Play(string who) { if (who == artist) return; artist = who; hand = null; }
        /// <summary>Garde l'ambiance du moment.</summary>
        public static Look Keep()
        {
            var l = Now.Copy(); l.Artist = null; l.From = l.Until = null; var name = l.Back > 0 ? Scenery.Name(l.Back) : l.Style > 0 ? Act.All.First(a => a.value == l.Style).name : "Ambiance"; l.Name = name; for (int i = 2; Kept.Any(k => k.Name == l.Name); i++) l.Name = name + " " + i; Kept.Add(l); Settings.Save(); return l;
        }
        public static void Edited() { Settings.Save(); Changed?.Invoke(); }
    }

    /// <summary>Réglages › Paroles sur le bureau.</summary>
    partial class Prefs
    {
        UIElement Stage()
        {
            Fonts_.Warm(); var kept = new Border(); var back = new Border(); var words = new Border(); var react = new Border(); Look drawn = null; int opened = -1; var tiles = new List<(int kind, Image pic, Border ring, TextBlock name, Button b)>(); (BitmapSource, Hues, bool) seen = default; System.Windows.Threading.DispatcherTimer soon = null;
            void Fill() { drawn = Looks.Now; kept.Child = Kept_(); words.Child = Words_(); react.Child = React_(); Back_(); }
            void Again() { if (!ReferenceEquals(drawn, Looks.Now) && soon?.IsEnabled != true) Fill(); } Looks.Changed += Again; kept.Unloaded += (s, e) => Looks.Changed -= Again; Fill(); return Ui.Stack(Group(null, OnDesk()), kept, back, words, react);

            // ---- Les ambiances gardées
            UIElement Kept_()
            {
                var rows = new List<UIElement>(); int i = 0; foreach (var l in Looks.Kept.ToList())
                {
                    int me = i++; var l_ = l; var s = new StackPanel(); bool on = l.Same(Looks.Now); string when = string.Join("  ·  ", new[] { string.IsNullOrWhiteSpace(l.Artist) ? null : l.Artist.Trim(), l.From == null ? null : Mode.Clock(l.Start) + " – " + Mode.Clock(l.End) }.Where(x => x != null));
                    var more = Ui.Icon("\uE712", "Régler " + l.Name, () => { opened = opened == me ? -1 : me; kept.Child = Kept_(); }, 15); var tail = new StackPanel { Orientation = Orientation.Horizontal }; if (when != "") tail.Children.Add(Ui.Text(when, 12, false, "Fg2").With(x => { x.Margin = new Thickness(0, 0, 10, 0); x.MaxWidth = 300; })); if (on) tail.Children.Add(Ui.Glyph("\uE73E", 15, "Accent").With(x => x.Margin = new Thickness(0, 0, 8, 0)));
                    var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); var row = Way(null, l.Name, () => Looks.Use(l_), tail); AutomationProperties.SetItemStatus(row, on ? "activé" : "désactivé"); AutomationProperties.SetAutomationId(row, "look-" + me); AutomationProperties.SetAutomationId(more, "look-more-" + me); Grid.SetColumn(more, 1); more.Margin = new Thickness(0, 0, 6, 0); g.Children.Add(row); g.Children.Add(more); s.Children.Add(g);
                    if (opened == me) s.Children.Add(Detail(l_)); rows.Add(s);
                }
                rows.Add(Way("\uE710", "Garder l'ambiance du moment", () => { Looks.Keep(); opened = Looks.Kept.Count - 1; kept.Child = Kept_(); }).With(b => AutomationProperties.SetAutomationId(b, "look-keep"))); return Group("Ambiances", rows.ToArray());
            }
            UIElement Detail(Look l)
            {
                TextBox Field(string name, string text, int wide, Action<string> set, string id) { var b = new TextBox { Style = (Style)Application.Current.Resources["Field"], Text = text ?? "", Width = wide, MaxLength = 200, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); b.TextChanged += (s, e) => set(b.Text.Trim()); return b; }
                var name = Field("Nom de l'ambiance", l.Name, 240, v => { if (v == "") return; l.Name = v; Looks.Edited(); }, "look-name"); var who = Field("Artiste", l.Artist, 240, v => { l.Artist = v == "" ? null : v; Looks.Edited(); }, "look-artist");
                var playing = Looks.Playing; var now = string.IsNullOrWhiteSpace(playing) ? null : Ui.Pill("Celui du moment", () => { var all = (who.Text ?? "").Split(',').Select(x => x.Trim()).Where(x => x != "").ToList(); if (!all.Contains(playing)) all.Add(playing); who.Text = string.Join(", ", all); }).With(b => { b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(8, 0, 0, 0); AutomationProperties.SetAutomationId(b, "look-now"); });
                Grid Hour(string text, int at, Action<int> set) { int kept_ = at; var g = Slide(text, 0, 95, at / 15.0, v => { int x = (int)Math.Round(v) * 15; if (x == kept_) return; kept_ = x; set(x); Looks.Edited(); }, () => Mode.Clock(kept_)); g.Visibility = l.From == null ? Visibility.Collapsed : Visibility.Visible; return g; }
                var from = Hour("À partir de", l.Start, v => l.From = v); var until = Hour("Jusqu'à", l.End, v => l.Until = v); int start = l.Start;
                var box = Ui.Stack(Line3("Nom", name, null), Line3("Toute seule pour l'artiste", who, now), Toggle("Toute seule à une heure", l.From != null, on => { if (!on) start = l.Start; l.From = on ? start : (int?)null; l.Until = l.End; from.Visibility = until.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Looks.Edited(); }), from, until,
                    Way("\uE8FB", "Y mettre l'ambiance du moment", () => { var n = Looks.Now; int i = Looks.Kept.IndexOf(l); var c = n.Copy(); c.Name = l.Name; c.Artist = l.Artist; c.From = l.From; c.Until = l.Until; if (i >= 0) Looks.Kept[i] = c; Looks.Edited(); kept.Child = Kept_(); }), Way("\uE74D", "Supprimer", () => { Looks.Kept.Remove(l); opened = -1; Looks.Edited(); kept.Child = Kept_(); }, null, "Warn").With(b => AutomationProperties.SetAutomationId(b, "look-delete")));
                box.Margin = new Thickness(22, 0, 0, 6); return box;
            }

            // ---- Le fond, en images
            async void Back_()
            {
                var (art, hues) = Concert.Colours; void Rings() { foreach (var (kind, _, ring, t, b) in tiles) { bool on = Looks.Now.Back == kind; if (on) ring.SetResourceReference(Border.BorderBrushProperty, "Accent"); else ring.BorderBrush = Brushes.Transparent; t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal; AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); } }
                if (back.Child != null && seen == (art, hues, World.On)) { Rings(); return; } seen = (art, hues, World.On); // les images restent : seul le choix a bougé
                var wrap = new WrapPanel { Margin = new Thickness(8) }; back.Child = Group("Fond", wrap); int mine = ++backs; tiles.Clear();
                foreach (var (kind, name) in Scenery.Choices)
                {
                    var pic = new Image { Stretch = Stretch.UniformToFill }; var clip = new Border { Width = 148, Height = 84, CornerRadius = new CornerRadius(10), Child = new Grid { Children = { pic }, Clip = new RectangleGeometry(new Rect(0, 0, 148, 84), 10, 10) } }; clip.SetResourceReference(Border.BackgroundProperty, "Fill");
                    var ring = new Border { CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2.5), Padding = new Thickness(2), BorderBrush = Brushes.Transparent, Child = clip }; var t = Ui.Text(name, 12); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 0);
                    var b = new Button { Content = Ui.Stack(ring, t), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(4), Margin = new Thickness(2) }; AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, "back-" + kind); b.Click += (s, e) => Looks.Change(l => l.Back = kind); wrap.Children.Add(b); tiles.Add((kind, pic, ring, t, b));
                }
                Rings(); foreach (var (kind, i, _, _, _) in tiles.ToList()) { var p = await Scenery.Picture(kind, art, hues); if (mine != backs) return; i.Source = p; }
            }

            // ---- Les mots : animation, police, couleurs
            UIElement Words_()
            {
                var l = Looks.Now; Button Pick(string text, string value, string id, Action<Button> open) { var v = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Text(value, 13, false, "Fg2").With(x => x.Margin = new Thickness(0, 0, 8, 0)), Ui.Glyph("\uE76C", 11, "Fg2") } }; Button b = null; b = Way(null, text, () => open(b), v); AutomationProperties.SetAutomationId(b, id); AutomationProperties.SetItemStatus(b, value); return b; }
                return Group("Mots", Pick("Animation", Act.All.First(a => a.value == l.Style).name, "words-style", b => Beside(b, w => { var s = new StackPanel { MinWidth = 200 }; foreach (var (v, name) in Act.All) s.Children.Add(Ui.Row(null, name, () => { w.Dismiss(); Looks.Change(x => x.Style = v); }, Ui.Tick(l.Style == v))); return Ui.AsMenu(s); })),
                    Pick("Police", l.Font ?? "Automatique", "words-font", b => Beside(b, w => FontList(w, l.Font))),
                    Line3("Couleur des mots", null, Dots(l.Ink, "ink", v => Looks.Change(x => x.Ink = v))), Line3("Mot fort", null, Dots(l.Sung, "sung", v => Looks.Change(x => x.Sung = v))), Line3("Petits mots", null, Dots(l.Small, "small", v => Looks.Change(x => x.Small = v))));
            }
            UIElement FontList(PanelWindow w, string on)
            {
                // La liste s'ouvre tout de suite ; chaque nom prend ensuite son écriture, d'abord ceux qu'on voit.
                var s = new StackPanel(); var names = new List<(string f, TextBlock t)>(); void Add(string name) => s.Children.Add(Ui.Row(null, name ?? "Automatique", () => { w.Dismiss(); Looks.Change(x => x.Font = name); }, Ui.Tick(on == name)).With(b => { if (name != null) { var t = ((Grid)b.Content).Children.OfType<TextBlock>().First(); t.Height = 20; names.Add((name, t)); } })); Add(null); foreach (var f in Fonts_.All()) Add(f); int near = Math.Max(0, names.FindIndex(x => x.f == on)); Dress();
                async void Dress() { foreach (var (f, t) in names.Select((x, i) => (x, i)).OrderBy(x => Math.Abs(x.i - near)).Select(x => x.x)) { await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background); t.FontFamily = new FontFamily(f); t.FontSize = 15; } }
                var menu = Ui.AsMenu(s); var v = new ScrollViewer { Content = menu, Height = 460, MinWidth = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; v.Loaded += (o, e) => { var b = s.Children.OfType<Button>().FirstOrDefault(x => AutomationProperties.GetName(x) == on); if (b != null) v.ScrollToVerticalOffset(b.TranslatePoint(new Point(), s).Y - 200); }; return v;
            }
            void Beside(FrameworkElement b, Func<PanelWindow, UIElement> page) { var p = b.PointToScreen(new Point()); double k = PresentationSource.FromVisual(b)?.CompositionTarget?.TransformToDevice.M11 ?? 1; dock.OpenBeside(page, new System.Drawing.Rectangle((int)(p.X + b.ActualWidth * k) - (int)(300 * k), (int)p.Y, (int)(290 * k), (int)(b.ActualHeight * k)), k); }

            // ---- Ce qui suit la musique
            UIElement React_()
            {
                var l = Looks.Now; UIElement[] Sound(string name, string id, Func<Look, int> get, Action<Look, int> set, Func<Look, double> force, Action<Look, double> push)
                {
                    var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; foreach (var (bit, what) in new[] { (Docks.Look.Words, "Mots"), (Docks.Look.Ground, "Fond"), (Docks.Look.Light, "Lumière") }) { bool on = (get(l) & bit) != 0; var b = Ui.Pill(what, () => Looks.Change(x => set(x, get(x) ^ bit)), on ? "Accent" : null); b.Margin = new Thickness(6, 0, 0, 0); b.MinWidth = 86; AutomationProperties.SetName(b, name + " : " + what); AutomationProperties.SetAutomationId(b, id + "-" + bit); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); line.Children.Add(b); }
                    double now = force(l); return new UIElement[] { Line3(name, null, line), Slide("Force", 0, 2, now, v => { now = v; if (soon == null) { soon = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; soon.Tick += (s, e) => { var end = later; Looks.Change(x => end(x)); drawn = Looks.Now; soon.Stop(); }; } later = x => push(x, Math.Round(now, 2)); soon.Stop(); soon.Start(); }, () => Math.Round(now * 100) + " %", get(l) != 0) };
                }
                return Group("Ce qui suit la musique", Sound("Les basses", "bass", x => x.Bass, (x, v) => x.Bass = v, x => x.BassForce, (x, v) => x.BassForce = v).Concat(Sound("Les aigus", "high", x => x.High, (x, v) => x.High = v, x => x.HighForce, (x, v) => x.HighForce = v)).ToArray());
            }
        }
        Action<Look> later; int backs;

        /// <summary>Les pastilles d'une couleur de mots : celle de la pochette, blanc, les couleurs d'Apple, puis les dernières de la pipette.</summary>
        static UIElement Dots(string now, string id, Action<string> pick)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; var (_, hues) = Concert.Colours; var own = new LinearGradientBrush(hues.Pale, hues.Vivid, 45); int n = 0;
            var all = new List<(string hex, string name)> { (null, "D'après la pochette"), ("#FFFFFF", "Blanc") }; all.AddRange(Tint.Choices.Where(c => c.name != "Gris" && c.name != "Indigo")); all.AddRange(S.Colors.Take(3).Where(c => all.All(a => a.hex != c)).Select(c => (c, c))); if (now != null && all.All(a => a.hex != now)) all.Add((now, now));
            foreach (var (hex, name) in all)
            {
                bool on = now == hex; var dot = new Ellipse { Width = 20, Height = 20, StrokeThickness = 1, Fill = hex == null ? own : (Brush)new SolidColorBrush(Docks.Look.Tint_(hex) ?? Colors.White) }; dot.SetResourceReference(Shape.StrokeProperty, "Sep"); var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = dot }; if (on) ring.SetResourceReference(Border.BorderBrushProperty, "Fg");
                var b = new Button { Content = ring, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(1), MinHeight = 30, ToolTip = name }; AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, "dot-" + id + "-" + n++); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); b.Click += (s, e) => pick(hex); line.Children.Add(b);
            }
            return line;
        }
    }
}
