using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinForms = System.Windows.Forms;
using RadioKind = global::Windows.Devices.Radios.RadioKind;

namespace Docks
{
    /// <summary>« Paramètres » : des blocs sur un quadrillage, comme le Centre de contrôle du Mac. Le crayon permet de les déplacer, les agrandir, en ajouter et en enlever.</summary>
    static class ControlCenter
    {
        static Settings S => Docks.Settings.Current;

        // ------------------------------------------------------------------ Les blocs

        static readonly (int, int)[] one = { (1, 1), (2, 1), (2, 2) }, tall = { (1, 2), (2, 1), (2, 2) }, line = { (2, 1), (2, 2), (1, 1) }, half = { (2, 1), (4, 1) };
        /// <summary>Un bloc prend toutes les tailles, de 1 à 4 cases, sauf celles où il ne pourrait plus servir.</summary>
        static bool Fits(string id, int w, int h)
        {
            if (w < 1 || h < 1 || w > Board.Columns || h > Board.Most) return false;
            switch (id) { case "screen": case "sound": return w * h > 1; case "mixer": return w > 1 && h > 1; case "modes": return w > 1 || h > 2; case "perf": return w > 1; default: return true; }
        }
        /// <summary>Tous les blocs possibles, dans l'ordre où ils sont proposés.</summary>
        static readonly (string id, string name, string glyph, (int, int)[] sizes)[] all =
        {
            ("net", "Internet", "\uE701", line), ("bt", "Bluetooth", "\uE702", line), ("dnd", "Ne pas déranger", "\uE708", one), ("music", "Musique", "\uE8D6", new[] { (2, 2), (4, 1), (4, 2), (1, 1) }),
            ("screen", "Luminosité", "\uE706", tall), ("sound", "Son", "\uE767", tall), ("outs", "Sortie du son", "\uE7F5", line), ("mixer", "Volume par appli", "\uE9E9", new[] { (4, 2), (2, 2) }), ("modes", "Modes", "\uE7FC", half),
            ("mic", "Micro", "\uE720", one), ("dark", "Mode sombre", "\uE793", one), ("awake", "Garder l'écran allumé", "\uEC32", one), ("lock", "Verrouiller", "\uE72E", one), ("sleep", "Mettre en veille", "\uE708", one), ("off", "Éteindre les écrans", "\uE7F4", one),
            ("mute", "Couper le son", "\uE74F", one), ("night", "Éclairage nocturne", "\uE7A1", one), ("shot", "Capture d'écran", "\uE722", one), ("displays", "Écrans", "\uEBC6", one), ("phone", "Partage avec le téléphone", "\uE8EA", one), ("dictate", "Dictée", "\uF8B1", one), ("pick", "Pipette", "\uEF3C", one), ("perf", "Performances", "\uE9D9", new[] { (4, 1), (4, 2), (2, 1) }),
        };
        static List<Block> Fresh() => new List<Block>
        {
            new Block("net", 0, 0, 2, 1), new Block("music", 2, 0, 2, 2), new Block("screen", 0, 1, 1, 2), new Block("sound", 1, 1, 1, 2), new Block("bt", 2, 2, 2, 1),
            new Block("dnd", 0, 3, 1, 1), new Block("mic", 1, 3, 1, 1), new Block("dark", 2, 3, 1, 1), new Block("awake", 3, 3, 1, 1), new Block("phone", 0, 4, 1, 1), new Block("dictate", 1, 4, 1, 1), new Block("displays", 2, 4, 1, 1), new Block("off", 3, 4, 1, 1),
            new Block("modes", 0, 5, 2, 1), new Block("outs", 2, 5, 2, 1), new Block("mixer", 0, 6, 4, 2),
        };

        /// <summary>Ce qui s'affiche, rangé. La première fois : la disposition de départ, sans ce qui avait été masqué.</summary>
        static List<Block> Blocks
        {
            get
            {
                bool born = S.Panel == null;
                if (born) { S.Panel = Fresh(); S.Panel.RemoveAll(b => S.Hidden.Contains(b.Id)); if (S.Music == Docks.Music.InDock) S.Music = Docks.Music.Both; }
                S.Panel.RemoveAll(b => b == null || !all.Any(a => a.id == b.Id) || !Fits(b.Id, b.W, b.H) || b.X < 0 || b.Y < 0 || b.X + b.W > Board.Columns || S.Panel.Find(x => x?.Id == b.Id) != b);
                // Les nouveautés se montrent une fois, à la première place libre ; les enlever est définitif.
                if (S.PanelNews < 1) { S.PanelNews = 1; born = true; foreach (var id in new[] { "phone", "dictate", "displays" }) if (!S.Panel.Any(b => b.Id == id)) Board.Add(S.Panel, new Piece { Id = id, Sizes = one }); }
                if (S.PanelNews < 2) { S.PanelNews = 2; born = true; if (!S.Panel.Any(b => b.Id == "off")) Board.Add(S.Panel, new Piece { Id = "off", Sizes = one }); }
                // La musique a son propre réglage : le bloc le suit.
                if (!Docks.Music.Paneled) S.Panel.RemoveAll(b => b.Id == "music"); else if (!S.Panel.Any(b => b.Id == "music")) Board.Add(S.Panel, new Piece { Id = "music", Sizes = all.First(a => a.id == "music").sizes });
                Board.Settle(S.Panel, null); Board.Tighten(S.Panel); if (born) Docks.Settings.Save(); return S.Panel;
            }
        }

        /// <summary>Éléments qu'on peut masquer dans les réglages.</summary>
        public static (string id, string name)[] Optional => all.Where(a => a.id != "music").Select(a => (a.id, a.name)).Concat(new[] { ("power", "Veille et arrêt") }).ToArray();
        public static bool Has(string id) => id == "power" ? !S.Hidden.Contains(id) : Blocks.Any(b => b.Id == id);
        public static void Set(string id, bool on)
        {
            if (id == "power") { S.Hidden.Remove(id); if (!on) S.Hidden.Add(id); }
            else if (!on) { Blocks.RemoveAll(b => b.Id == id); Board.Tighten(S.Panel); }
            else if (!Has(id)) Board.Add(S.Panel, new Piece { Id = id, Sizes = all.First(a => a.id == id).sizes });
            Docks.Settings.Save();
        }

        // Derniers états connus : le panneau s'ouvre rempli, puis se met à jour.
        static bool? wifi, bt; static List<Screen_> screens;

        /// <summary>Ce que les blocs ouverts partagent : le panneau, la page de détail, et l'état du réseau, lu une fois pour tous.</summary>
        class Here
        {
            public PanelWindow W; public bool Still /*en train d'être modifié : inutile de relire les écrans à chaque taille*/; public Action<Func<PanelWindow, UIElement>> Go; public Action Show;
            public async Task Read()
            {
                var s = await Task.Run(async () => { Net.Refresh(); Dnd.Get(); return (wifi: await Radio.Get(RadioKind.WiFi), bt: await Radio.Get(RadioKind.Bluetooth)); });
                wifi = s.wifi; bt = s.bt; Show?.Invoke();
            }
            /// <summary>Montre l'état tout de suite, puis à chaque lecture.</summary>
            public void Live(Action a) { Show += a; a(); }
        }

        // ------------------------------------------------------------------ Le panneau

        public static UIElement Build(PanelWindow w, DockWindow dock)
        {
            w.Steady = false; var h = new Here { W = w }; h.Go = page => w.Navigate(x => Page(x, "Paramètres", () => x.Navigate(y => Build(y, dock)), page));
            Piece Find(string id) { var a = all.First(x => x.id == id); return new Piece { Id = id, Name = a.name, Glyph = a.glyph, Sizes = a.sizes, Fits = (x, y) => Fits(a.id, x, y), Make = (x, y) => Make(h, a.id, a.name, a.glyph, x, y) }; }
            Board board = null; var more = new StackPanel { Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed }; var foot = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            board = new Board(Blocks, Find, () => Keep(board, more));

            var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top }; line.SetResourceReference(Border.BackgroundProperty, "Sep");
            void Change() { w.Steady = h.Still = true; board.Editing = true; Foot(); More(board, more); }
            void Foot()
            {
                foot.Children.Clear(); foot.Children.Add(line); var bar = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 9, 0, 0) }; foot.Children.Add(bar);
                void Put(Button b, string id, Dock side) { AutomationProperties.SetAutomationId(b, id); DockPanel.SetDock(b, side); bar.Children.Add(b); }
                if (board.Editing)
                {
                    Put(Ui.Pill("Terminé", () => w.Navigate(y => Build(y, dock)), "Accent"), "cc-done", Dock.Right);
                    Put(Ui.Pill("Disposition de départ", () => { S.Panel = null; if (!Docks.Music.Paneled) S.Music = Docks.Music.Docked ? Docks.Music.Both : Docks.Music.InSettings; w.Navigate(y => { var p = Build(y, dock); Edit_(p); return p; }); }), "cc-reset", Dock.Left); return;
                }
                Put(Ui.Icon("\uE70F", "Modifier", Change, 16), "cc-edit", Dock.Left);
                if (Has("power")) Put(Ui.Icon("\uE7E8", "Veille et arrêt", () => h.Go(x => Panels.PowerMenu(x, dock.Handle)), 16), "cc-power", Dock.Right);
                Put(Ui.Icon("\uE713", "Réglages", () => { w.Dismiss(); Prefs.Open(dock); }, 16), "cc-settings", Dock.Right);
            }
            Foot(); _ = h.Read(); int n = 0; w.Refresh += () => { if (++n % 4 == 0) _ = h.Read(); else h.Show?.Invoke(); };
            // Un peu de place autour, pour les ronds qui dépassent des blocs pendant qu'on modifie.
            var root = Ui.Stack(board, more); root.Margin = new Thickness(7); var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(-7) };
            // La barre du bas reste toujours visible, même quand les blocs dépassent de l'écran.
            DockPanel.SetDock(foot, Dock.Bottom); var view = new DockPanel { Tag = Metric.IsBoard, Children = { foot, scroll } };
            // En Liquid Glass, pas de panneau derrière : chaque bloc est son propre morceau de verre, et la barre du bas aussi.
            w.Stones = () =>
            {
                line.Visibility = Visibility.Hidden; double end = foot.TranslatePoint(new Point(), w).Y - 6; var l = new List<(Rect at, double round)> { (Around(foot, 1, 8, -2), 99) };
                foreach (var (c, round) in board.Hosts.Concat(more.IsVisible ? new[] { ((FrameworkElement)more, Metric.Tile) } : new (FrameworkElement, double)[0])) { var r = c == more ? Around(c, 7, 6, 4) : Around(c, 0, 0, 0); r.Intersect(new Rect(0, 0, w.ActualWidth, Math.Max(0, end))); if (!r.IsEmpty && r.Height > 1) l.Add((r, round)); }
                return l; Rect Around(FrameworkElement e, double x, double low, double high) => new Rect(e.TranslatePoint(new Point(-x, high), w), e.TranslatePoint(new Point(e.ActualWidth + x, e.ActualHeight + low), w));
            };
            starts.Remove(view); starts.Add(view, Change); return view;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, Action> starts = new System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, Action>();
        static void Edit_(UIElement panel) { if (starts.TryGetValue(panel, out var go)) go(); }

        /// <summary>Garde la disposition, et la présence de la musique.</summary>
        static void Keep(Board board, StackPanel more)
        {
            S.Panel = board.Blocks; bool music = board.Has("music"); if (music != Docks.Music.Paneled) S.Music = music ? (Docks.Music.Docked ? Docks.Music.Both : Docks.Music.InSettings) : Docks.Music.Docked ? Docks.Music.InDock : Docks.Music.Nowhere;
            Docks.Settings.Save(); if (board.Editing) More(board, more);
        }
        /// <summary>Sous les blocs : ceux qu'on peut ajouter.</summary>
        static void More(Board board, StackPanel more)
        {
            more.Children.Clear(); var left = all.Where(a => !board.Has(a.id)).ToList(); more.Visibility = left.Count > 0 ? Visibility.Visible : Visibility.Collapsed; if (left.Count == 0) return;
            more.Children.Add(Ui.Text("Ajouter", 13, true).With(t => t.Margin = new Thickness(2, 0, 0, 8))); var list = new WrapPanel { Width = Board.Wide + 6, HorizontalAlignment = HorizontalAlignment.Left }; more.Children.Add(list);
            foreach (var a in left)
            {
                var b = Ui.Pill("", () => board.Add(a.id)); b.Padding = new Thickness(10, 3, 12, 4); b.Margin = new Thickness(0, 0, 6, 6); b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Glyph(a.glyph, 13).With(g => g.Margin = new Thickness(0, 0, 7, 0)), Ui.Text(a.name, 12) } };
                AutomationProperties.SetName(b, "Ajouter " + a.name); AutomationProperties.SetAutomationId(b, "cc-add-" + a.id); list.Children.Add(b);
            }
        }

        public static UIElement Page(PanelWindow w, string from, Action goBack, Func<PanelWindow, UIElement> build)
        {
            // Le rond du retour, et le titre de la page à sa droite (Ui.Title se décale tout seul).
            var back = Ui.Icon("\uE76B", from, goBack, 12); back.Width = 28; back.HorizontalAlignment = HorizontalAlignment.Left; back.VerticalAlignment = VerticalAlignment.Top; back.SetResourceReference(Control.BackgroundProperty, "Fill"); AutomationProperties.SetAutomationId(back, "cc-back");
            return new Grid { Tag = PanelWindow.Deep, Children = { build(w), back } };
        }

        // ------------------------------------------------------------------ Briques

        static Border Card(UIElement c, double pad = 10)
        {
            var b = new Border { CornerRadius = new CornerRadius(Metric.Tile), Padding = new Thickness(pad), Child = c }; b.SetResourceReference(Border.BackgroundProperty, "Card"); return b;
        }

        /// <summary>Bouton rond : coloré quand la fonction est active.</summary>
        internal class Round : Button
        {
            readonly TextBlock glyph; string was;
            public Round(string g, string name, string id, Action click)
            {
                Style = (Style)Application.Current.Resources["Round"]; Content = glyph = Ui.Glyph(g, 15); glyph.Tag = g;
                AutomationProperties.SetName(this, name); AutomationProperties.SetAutomationId(this, id); Click += (s, e) => click(); Active(null);
            }
            public string Glyph { set => glyph.Text = value; }
            public void Active(string color)
            {
                if (IsLoaded && color != was) Anim.Pop(glyph); was = color; Metric.Lit(c => SetResourceReference(BackgroundProperty, c), glyph, null, color, "Fill");
                AutomationProperties.SetItemStatus(this, color == null ? "désactivé" : "activé");
            }
        }

        static Button Plain(UIElement content, string name, string id, Action click)
        {
            var b = new Button { Content = content, Style = (Style)Application.Current.Resources["Row"], MinHeight = 28, Padding = new Thickness(6, 3, 6, 3) };
            AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); b.Click += (s, e) => click(); return b;
        }

        // ------------------------------------------------------------------ Chaque bloc

        static FrameworkElement Make(Here h, string id, string name, string glyph, int x, int y)
        {
            var w = h.W; Slab b = null; void Then(Func<PanelWindow, UIElement> page) => b.MouseRightButtonUp += (s, e) => { e.Handled = true; h.Go(page); };
            switch (id)
            {
                case "net": return Link(h, id, "Wi-Fi", glyph, x > 1, Panels.Network, y > 1);
                case "bt": return Link(h, id, name, glyph, x > 1, Panels.Bluetooth, y > 1);
                case "dnd": return Link(h, id, name, glyph, x > 1, null, y > 1);
                case "music": return Music(w, x, y);
                case "screen": return Light(h, x, y);
                case "sound": return Sound(h, x > y);
                case "outs": return Outs(h, x > 1, y > 1);
                case "mixer": return Mixer(h, x);
                case "modes": return Card(Modes.Row(w, h.Go, y > x), 6);
                case "perf": return Performance(w, x, y);
                case "mic": b = Key("Micro", () => { Audio.MicMuted = !Audio.MicMuted; h.Show(); }); h.Live(() => { b.IsEnabled = Audio.HasMic; bool on = Audio.HasMic && !Audio.MicMuted; b.Sign = on || !Audio.HasMic ? "\uE720" : "\uF781"; Say(on, "Accent", on ? "Activé" : Audio.HasMic ? "Coupé" : "Absent"); }); Then(Panels.Sound); return b;
                case "dark": b = Key("Sombre", () => { bool on = !Theme.Dark; Task.Run(() => Theme.SetDark(on)); }); h.Live(() => Say(Theme.Dark, "Accent")); return b;
                case "awake": b = Key("Éveillé", () => { Awake.Set(!Awake.Active); h.Show(); }); h.Live(() => Say(Awake.Active, "Orange")); Then(Durations); return b;
                case "mute": b = Key("Muet", () => { Audio.Muted = !Audio.Muted; h.Show(); }); h.Live(() => { b.IsEnabled = Audio.Volume >= 0; Say(Audio.Volume >= 0 && Audio.Muted, "Red"); }); return b;
                case "lock": return Key("Verrouiller", () => { w.Dismiss(); Power.Lock(); });
                case "sleep": return Key("Veille", () => { w.Dismiss(); Power.Sleep(); });
                case "off": return Key("Éteindre", () => { w.Dismiss(); Power.ScreensOff(DockWindow.Here.Handle); });
                case "night": return Key("Nocturne", () => { w.Dismiss(); Shell.Open("ms-settings:nightlight"); });
                case "shot": return Key("Capture", () => { w.Dismiss(); DockWindow.Here.TakeShot(); });
                case "displays": b = Key("Écrans", () => h.Go(Displays.Page)); int kind = 0; h.Live(() => { if (kind == 0) kind = Displays.Now; b.State = WinForms.Screen.AllScreens.Length < 2 && kind != Displays.Same ? "Un seul" : Displays.All.FirstOrDefault(d => d.kind == kind).brief ?? ""; }); return b;
                case "phone": b = Key("Téléphone", () => h.Go(Phone.Page)); h.Live(() => Say(Phone.On, "Accent", Phone.On ? "Visible" : "Coupé")); return b;
                case "dictate": return Key("Dictée", () => { w.Dismiss(); DockWindow.Here.Dictate(); });
                case "pick": return Key("Pipette", () => { w.Dismiss(); DockWindow.Here.PickColor(); });
            }
            return new Border();
            Slab Key(string text, Action click) => new Slab(glyph, name, text, "cc-" + id, click, x > 1, big: x > 1 && y > 1, disc: x == 1 && y == 1);
            void Say(bool on, string color, string state = null) { b.Active(on ? color : null); b.State = state ?? (on ? "Activé" : "Désactivé"); }
        }

        /// <summary>Internet, Bluetooth et Ne pas déranger. En large, le rond allume et le texte ouvre le détail ; en petit, c'est le clic droit.</summary>
        static FrameworkElement Link(Here h, string id, string title, string glyph, bool wide, Func<PanelWindow, UIElement> page, bool high)
        {
            Round dot = null; Slab key = null; bool big = wide && high; TextBlock head = Ui.Text(title, big ? 15 : 13, true), sub = Ui.Text("", 12, false, "Fg2"); bool busy = false; FrameworkElement root = null;
            void Open() { if (page != null) h.Go(page); else Toggle(); }
            if (wide)
            {
                dot = new Round(glyph, title, "cc-" + id, Toggle) { Width = 40, Height = 40 }; var text = Plain(Ui.Stack(head, sub), title + ", détails", "cc-" + id + "-open", Open); text.Margin = new Thickness(4, 0, 0, 0); text.MinHeight = 44;
                if (!big) root = Card(new DockPanel { VerticalAlignment = VerticalAlignment.Center, Children = { dot, text } });
                else { ((TextBlock)dot.Content).FontSize = 22; root = Card(Ui.Corners(dot, text), 0); text.Margin = new Thickness(-6, 0, -6, -4); }
            }
            else root = key = new Slab(glyph, title, id == "dnd" ? "Silence" : title, "cc-" + id, Toggle, disc: !high);
            root.MouseRightButtonUp += (s, e) => { if (page == null) return; e.Handled = true; h.Go(page); };

            void Toggle()
            {
                if (id == "dnd") { Quiet(); return; } bool? now = id == "net" ? wifi : bt; if (now == null || id == "net" && Net.Type == Net.Kind.Ethernet) { Open(); return; }
                Switch(id == "net" ? RadioKind.WiFi : RadioKind.Bluetooth, now != true);
            }
            async void Quiet() { bool want = !Dnd.Now; if (await Task.Run(() => Dnd.Set(want))) h.Show(); else { h.W.Dismiss(); Shell.Open("ms-settings:notifications"); } }
            async void Switch(RadioKind k, bool on)
            {
                busy = true; root.IsEnabled = false; sub.Text = on ? "Activation…" : "Désactivation…"; bool ok = await Radio.Set(k, on); busy = false; root.IsEnabled = true; if (ok) await h.Read(); else sub.Text = "Refusé par Windows";
            }
            void Say(string name, string sign, string state, string color)
            {
                if (busy) return; sub.Text = state; if (wide) { head.Text = id == "dnd" ? "Silence" : name; dot.Glyph = sign; dot.Active(color); AutomationProperties.SetName(dot, name); } else { if (id == "net") key.Label = name; key.Sign = sign; key.Active(color); AutomationProperties.SetName(key, name); }
            }
            h.Live(() =>
            {
                if (id == "net")
                {
                    // Par câble, on annonce Ethernet ; l'interrupteur du Wi-Fi reste dans le détail.
                    bool cable = Net.Type == Net.Kind.Ethernet, air = Net.Type == Net.Kind.Wifi, wired = cable || wifi == null && !air;
                    Say(cable ? "Ethernet" : wired ? "Internet" : "Wi-Fi", wired ? "\uE839" : glyph, air ? Net.Name : cable ? (Net.Internet ? "Connecté" : "Sans internet") : wifi == false ? "Désactivé" : "Non connecté", air || cable ? "Accent" : null);
                }
                else if (id == "bt") Say(title, glyph, bt == null ? "Absent" : bt == true ? "Activé" : "Désactivé", bt == true ? "Accent" : null);
                else Say(title, glyph, Dnd.Now ? "Activé" : "Désactivé", Dnd.Now ? "Indigo" : null);
            });
            return root;
        }

        static UIElement Durations(PanelWindow w)
        {
            Button For(string t, double h) => Ui.Row(null, t, () => { Awake.Set(true, h > 0 ? TimeSpan.FromHours(h) : (TimeSpan?)null); w.Dismiss(); });
            return Ui.Stack(Ui.Title("Garder l'écran allumé"), For("Pendant 30 minutes", .5), For("Pendant 1 heure", 1), For("Pendant 2 heures", 2), For("Pendant 5 heures", 5), For("Sans limite", 0),
                Ui.Line(), Ui.Row(null, "Désactiver", () => { Awake.Set(false); w.Dismiss(); })).With(s => s.Width = 240);
        }

        // ------------------------------------------------------------------ Luminosité

        /// <summary>S'il y a la place, un curseur par écran, sinon tous ensemble ; couchés quand le bloc est plus large que haut. Le soleil ouvre le détail.</summary>
        static FrameworkElement Light(Here h, int x, int y)
        {
            bool flat = x > y; int room = flat ? y : x == 1 ? 1 : x * 2;             var host = new Grid(); int stamp = Brightness.Stamp; var bars = new List<(Pillar bar, List<Screen_> of)>(); string key = null;
            double Of(Screen_ s) => (double)(s.Value - s.Min) / Math.Max(1, s.Max - s.Min);
            void Show()
            {
                var l = screens ?? new List<Screen_>(); var k = string.Join("|", l.Select(s => s.Name));
                if (k != key)
                {
                    key = k; host.Children.Clear(); host.ColumnDefinitions.Clear(); host.RowDefinitions.Clear(); bars.Clear(); var groups = l.Count < 2 || l.Count > room ? new[] { l }.ToList() : l.Select(s => new List<Screen_> { s }).ToList();
                    foreach (var g in groups)
                    {
                        var of = g; bool each = groups.Count > 1; Pillar bar = null;
                        bar = new Pillar(each ? "Luminosité " + g[0].Name : "Luminosité", null, 0, v => { foreach (var s in of) { s.Value = s.Min + (int)Math.Round((s.Max - s.Min) * v); Brightness.Set(s, s.Value); } }, Ui.Glyph("\uE706", 20), "Écrans", each && bars.Count > 0 ? null : "cc-screen", () => h.Go(Panels.Screen), caption: each ? g[0].Name : null, flat: flat);
                        if (flat) { host.RowDefinitions.Add(new RowDefinition()); if (bars.Count > 0) bar.Margin = new Thickness(0, Board.Gap, 0, 0); Grid.SetRow(bar, bars.Count); }
                        else { host.ColumnDefinitions.Add(new ColumnDefinition()); if (bars.Count > 0) bar.Margin = new Thickness(Board.Gap, 0, 0, 0); Grid.SetColumn(bar, bars.Count); }
                        host.Children.Add(bar); bars.Add((bar, of));
                    }
                }
                else for (int i = 0; i < bars.Count; i++) { var names = bars[i].of.Select(s => s.Name).ToList(); bars[i].of.Clear(); bars[i].of.AddRange(l.Where(s => names.Contains(s.Name))); }
                foreach (var (bar, of) in bars) { bar.Off = of.Count == 0; if (of.Count > 0) bar.Tell(of.Average(Of)); }
            }
            async void Load()
            {
                List<Screen_> l;
                try { l = await Brightness.Read(); } catch (Exception e) { Log.Write("Lecture de la luminosité", e); l = new List<Screen_>(); }
                if (bars.Any(b => b.bar.Held)) return; screens = l; Show();
            }
            h.W.Refresh += () => { if (stamp == Brightness.Stamp) return; stamp = Brightness.Stamp; Load(); };
            Show(); if (!h.Still || screens == null) Load(); return host;
        }

        // ------------------------------------------------------------------ Son

        static string Speaker(double v, bool cut) => cut ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995";
        static FrameworkElement Sound(Here h, bool flat)
        {
            Pillar bar = null; bar = new Pillar("Volume", "cc-sound", Math.Max(0, Audio.Volume), v => { Audio.Volume = (float)v; if (Audio.Muted && v > 0) Audio.Muted = false; Update(); }, Ui.Glyph("", 20), "Couper le son", "cc-mute", () => { if (Audio.Volume >= 0) Audio.Muted = !Audio.Muted; h.Show(); }, flat: flat);
            bar.MouseRightButtonUp += (s, e) => { e.Handled = true; h.Go(Panels.Sound); };
            void Update() { float v = Audio.Volume; bool cut = v < 0 || Audio.Muted; bar.Off = v < 0; if (v >= 0) bar.Tell(v); bar.Empty = cut; bar.Sign = Speaker(v, cut); }
            h.Live(Update); return bar;
        }
        /// <summary>Où sort le son ; un clic ouvre la liste.</summary>
        static FrameworkElement Outs(Here h, bool wide, bool high)
        {
            var b = new Slab("\uE7F5", "Sortie du son", wide ? "Sortie du son" : "Sortie", "cc-outs", () => h.Go(Panels.Sound), wide, big: wide && high, disc: !wide && !high); int n = 0;
            h.Live(() => { if (n++ % 3 != 0) return; var l = Audio.Outputs(); var o = l.Find(d => d.Default) ?? l.FirstOrDefault(); b.State = o?.Name ?? "Aucune sortie"; b.Sign = o?.Glyph ?? "\uE7F5"; AutomationProperties.SetName(b, "Sortie du son : " + (o?.Name ?? "aucune")); }); return b;
        }

        static FrameworkElement Music(PanelWindow w, int x, int y)
        {
            const double Pad = 12; var host = new Grid(); Track shown = null; bool first = true;
            async void Update()
            {
                var t = await Docks.Music.Read(); if (t == shown && !first) return; first = false; shown = t; host.Children.Clear();
                double W = x * Board.Step - Board.Gap - 2 * Pad, H = y * Board.Step - Board.Gap - 2 * Pad; bool beside = y > 1 && x > y, slim = x == 1, mini = slim && y == 1, small = x == 2 && y == 2;
                // La pochette grandit avec le bloc ; il reste toujours de la place pour le titre et les boutons.
                double side = mini ? Board.Side : slim ? W : y == 1 ? 50 : small ? 52 : beside ? Math.Min(H, W - 130) : Math.Min(W, H - 118); var pic = Docks.Music.Picture(t, side, mini ? Metric.Tile : side > 90 ? 14 : 10);
                if (t != null)
                {
                    pic = Docks.Music.Keys(pic, t);
                    // Sans la place pour les boutons, un clic sur la pochette met en pause.
                    if (mini || x == 2 && y == 1) { pic.Cursor = System.Windows.Input.Cursors.Hand; pic.ToolTip = t.Title; pic.MouseLeftButtonUp += (s, e) => t.Toggle(); }
                }
                if (mini) { host.Children.Add(pic); return; }
                var texts = Ui.Stack(Ui.Text(t?.Title ?? "Musique", side > 90 ? 15 : slim ? 12 : 13, true), Ui.Text(t?.Artist ?? "Rien en lecture", slim ? 11 : 12, false, "Fg2")); var bar = t == null || x == 2 && y == 1 ? null : Docks.Music.Buttons(t);
                if (bar != null && (slim || x == 3 && y == 1)) { bar.Children.RemoveAt(2); bar.Children.RemoveAt(0); }
                if (y == 1)
                {
                    var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center }; pic.Margin = new Thickness(0, 0, 10, 0); if (bar != null) { DockPanel.SetDock(bar, Dock.Right); row.Children.Add(bar); } texts.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(pic); row.Children.Add(texts); host.Children.Add(row); return;
                }
                bool middle = !beside && !small; pic.HorizontalAlignment = middle ? HorizontalAlignment.Center : HorizontalAlignment.Left; pic.VerticalAlignment = VerticalAlignment.Top; texts.VerticalAlignment = VerticalAlignment.Top; host.Children.Add(pic); host.Children.Add(texts);
                texts.Margin = beside ? new Thickness(side + 14, 4, 0, 0) : new Thickness(0, side + 8, 0, 0); if (middle) foreach (TextBlock l in texts.Children) l.HorizontalAlignment = HorizontalAlignment.Center;
                if (bar != null) { bar.VerticalAlignment = VerticalAlignment.Bottom; bar.Margin = new Thickness(beside ? side + 14 : 0, 0, 0, -4); if (!beside || W - side > 150) foreach (Button b in bar.Children) b.Margin = new Thickness(5, 0, 5, 0); host.Children.Add(bar); }
                if (bar != null && x > 2 && y > 1) host.Children.Add(new Progress(t, w) { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(beside ? side + 14 : 0, 0, 0, 36) });
                if (t?.Playing == true && beside && x > 3) { texts.Margin = new Thickness(side + 14, 4, 30, 0); host.Children.Add(new Dance(14) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 0, 0) }); }
            }
            Update(); w.Refresh += Update; return Card(host, x == 1 && y == 1 ? 0 : Pad);
        }

        // ------------------------------------------------------------------ Volume par appli

        static string Called(string exe) => Apps.Describe(exe) ?? System.IO.Path.GetFileNameWithoutExtension(exe);
        /// <summary>Un curseur debout par application, avec son icône ; un clic sur l'icône la coupe. Le titre ouvre la liste entière.</summary>
        static FrameworkElement Mixer(Here h, int x)
        {
            int room = x > 3 ? 6 : x > 2 ? 4 : 3; double pad = 10, wide = (x * Board.Step - Board.Gap - 2 * pad - (room - 1) * 8) / room; var row = new StackPanel { Orientation = Orientation.Horizontal }; var none = Ui.Text("Aucune appli ne fait de son", 12, false, "Fg2"); none.TextWrapping = TextWrapping.Wrap; none.TextAlignment = TextAlignment.Center; none.HorizontalAlignment = HorizontalAlignment.Center;
            var head = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Text("Volume par appli", 12, true), Ui.Glyph("\uE76C", 9, "Fg2").With(g => g.Margin = new Thickness(5, 1, 0, 0)) } }; var open = Plain(head, "Volume par appli", "cc-mixer", () => h.Go(AppVolumes)); open.MinHeight = 22; open.Padding = new Thickness(6, 0, 6, 0); open.Margin = new Thickness(-4, -4, -4, 5); open.HorizontalAlignment = HorizontalAlignment.Left; DockPanel.SetDock(open, Dock.Top);
            var bars = new List<(string exe, Pillar bar, Image pic)>(); string key = null; int n = 0;
            void Update()
            {
                var apps = Audio.Apps(); var k = string.Join("|", apps.Select(a => a.Exe));
                if (k != key)
                {
                    key = k; row.Children.Clear(); bars.Clear(); none.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                    foreach (var a in apps.Take(apps.Count > room ? room - 1 : room))
                    {
                        var exe = a.Exe; var name = Called(exe); var pic = AppIcon(exe, 24);
                        var bar = new Pillar("Volume de " + name, null, a.Volume, v => Audio.SetApp(exe, (float)v, false), pic, "Couper " + name, null, () => { var c = Audio.Apps().FirstOrDefault(z => z.Exe == exe); if (c != null) Audio.SetApp(exe, c.Volume, !c.Muted); Update(); }, 13) { Width = wide, ToolTip = name, Margin = new Thickness(row.Children.Count > 0 ? 8 : 0, 0, 0, 0) };
                        row.Children.Add(bar); bars.Add((exe, bar, pic));
                    }
                    if (apps.Count > room) row.Children.Add(new Slab("\uE712", "Toutes les applis", "+ " + (apps.Count - room + 1), "cc-mixer-more", () => h.Go(AppVolumes), false, 13) { Width = wide, Margin = new Thickness(8, 0, 0, 0) });
                }
                foreach (var (exe, bar, pic) in bars) { var a = apps.First(z => z.Exe == exe); bar.Tell(a.Volume); bar.Empty = a.Muted; pic.Opacity = a.Muted ? .4 : 1; }
            }
            Audio.ForgetApps(); Update(); h.W.Refresh += () => { if (++n % 2 == 0) Update(); }; return Card(new DockPanel { Children = { open, new Grid { Children = { row, none } } } }, pad);
        }
        /// <summary>La liste entière, avec les noms.</summary>
        static UIElement AppVolumes(PanelWindow w)
        {
            var list = new StackPanel { Margin = new Thickness(8, 0, 8, 6) }; string key = null; bool self = false; var rows = new List<(string exe, Slider s, Button b)>(); int n = 0;
            void Update()
            {
                var apps = Audio.Apps(); var k = string.Join("|", apps.Select(a => a.Exe));
                if (k != key)
                {
                    key = k; list.Children.Clear(); rows.Clear(); if (apps.Count == 0) list.Children.Add(Ui.Text("Aucune appli ne fait de son", 12, false, "Fg2"));
                    foreach (var a in apps)
                    {
                        var name = Called(a.Exe); var s = Ui.Level("Volume de " + name, 0, 1, a.Volume, v => { if (!self) Audio.SetApp(a.Exe, (float)v, false); });
                        var b = new Button { Content = AppIcon(a.Exe, 24), Style = (Style)Application.Current.Resources["Row"], Width = 34, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(-4, 0, 8, 0) };
                        AutomationProperties.SetName(b, "Couper " + name); b.Click += (o, e) => { var c = Audio.Apps().FirstOrDefault(x => x.Exe == a.Exe); if (c != null) Audio.SetApp(a.Exe, c.Volume, !c.Muted); Update(); };
                        list.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 12) }.With(d => { d.Children.Add(b); d.Children.Add(Ui.Stack(Ui.Text(name, 12).With(t => t.Margin = new Thickness(0, 0, 0, 4)), s)); })); rows.Add((a.Exe, s, b));
                    }
                }
                self = true; foreach (var (exe, s, b) in rows) { var a = apps.First(x => x.Exe == exe); if (!s.IsMouseCaptureWithin) s.Value = a.Volume; b.Opacity = a.Muted ? .4 : 1; } self = false;
            }
            Audio.ForgetApps(); Update(); w.Refresh += () => { if (++n % 2 == 0) Update(); }; return new ScrollViewer { Content = Ui.Stack(Ui.Title("Volume par appli"), list).With(s => s.Width = Ui.Wide), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        static Image AppIcon(string exe, double size)
        {
            var i = new Image { Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            async void Load() => i.Source = await Task.Run(() => Icons.Get(exe, 64));
            Load(); return i;
        }

        // ------------------------------------------------------------------ Performances

        static FrameworkElement Performance(PanelWindow w, int x, int y)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 }; bool all = x > 2;
            (TextBlock, Graph) Col(string label)
            {
                var v = Ui.Text("–", 13, true); var gr = new Graph { Height = y > 1 ? y * Board.Step - Board.Gap - 72 : 14, Margin = new Thickness(0, y > 1 ? 8 : 3, 0, 0) };
                g.Children.Add(Ui.Stack(v, Ui.Text(label, 11, false, "Fg2"), gr).With(s => s.Margin = new Thickness(g.Children.Count > 0 ? 10 : 0, 0, 0, 0))); return (v, gr);
            }
            var (tc, gc) = Col("Processeur"); var (tg, gg) = all ? Col("Graphique") : (null, null); var (tm, gm) = Col("Mémoire"); int seen = -1;
            void Update()
            {
                if (seen == Perf.Version) return; seen = Perf.Version;
                string Last(float[] a) => a.Length == 0 ? "–" : Math.Round(a[a.Length - 1] * 100) + " %";
                tc.Text = Last(Perf.Cpu); if (all) tg.Text = Last(Perf.Gpu) + (Perf.GpuTemp > 0 ? $"  {Perf.GpuTemp}°" : "");
                if (Perf.RamTotal > 0) tm.Text = $"{Math.Round(Perf.RamUsed)} / {Math.Round(Perf.RamTotal)} Go";
                gc.Values = Perf.Cpu; gm.Values = Perf.Ram; if (all) gg.Values = Perf.Gpu;
            }
            Update(); w.Refresh += Update; g.Margin = new Thickness(12, 0, 12, 0);
            var b = new Button { Style = (Style)Application.Current.Resources["Slab"], Tag = new CornerRadius(Metric.Tile), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = g }; AutomationProperties.SetName(b, "Performances, ouvrir le Gestionnaire des tâches"); AutomationProperties.SetAutomationId(b, "cc-perf"); b.Click += (s, e) => { w.Dismiss(); Shell.Open("taskmgr.exe"); }; return b;
        }

        /// <summary>Petite courbe remplie : verte, orange au-delà de 70 %, rouge au-delà de 85 %.</summary>
        internal class Graph : FrameworkElement
        {
            float[] values = new float[0]; public string Color; public Graph() => SetResourceReference(Theme.Ink, "Green");
            public float[] Values { set { values = value; InvalidateVisual(); } }
            protected override void OnRender(DrawingContext dc)
            {
                double W = ActualWidth, H = ActualHeight; int n = values.Length; if (n < 2) return;
                float last = values[n - 1]; var brush = (SolidColorBrush)FindResource(Color ?? (last > .85 ? "Red" : last > .7 ? "Orange" : "Green")); var c = brush.Color;
                Point P(int i) => new Point(W - (n - 1 - i) * W / (Perf.Keep - 1), H - 1 - values[i] * (H - 2));
                var line = new StreamGeometry(); using (var x = line.Open()) { x.BeginFigure(P(0), false, false); for (int i = 1; i < n; i++) x.LineTo(P(i), true, true); }
                var area = new StreamGeometry(); using (var x = area.Open()) { x.BeginFigure(new Point(P(0).X, H), true, true); for (int i = 0; i < n; i++) x.LineTo(P(i), false, false); x.LineTo(new Point(W, H), false, false); }
                dc.DrawGeometry(new SolidColorBrush(System.Windows.Media.Color.FromArgb(80, c.R, c.G, c.B)), null, area); dc.DrawGeometry(null, new Pen(brush, 1.5), line);
            }
        }
    }
}
