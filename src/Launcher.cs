using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Le menu Démarrer façon « Apps » de macOS : la recherche en haut, toutes les applications en grille, la session et l'arrêt en bas.</summary>
    static class Launcher
    {
        const int Column = 104, Across = 7, First = 42;

        public static UIElement Panel(PanelWindow w, DockWindow dock) => Search.Panel(w, dock, Column * Across + 24 /*barre de défilement*/, (rows, box, kinds) => Home(w, dock, rows, box, kinds));

        /// <summary>L'onglet à retrouver en revenant d'une application.</summary>
        static string kept;
        class Cell { public Button Face; public AppInfo App; public Image Pic; public int Rank; public Group In; }
        class Group { public string Kind; public StackPanel All; public FrameworkElement Head; public WrapPanel Grid; public List<Cell> Cells = new List<Cell>(); }

        static UIElement Home(PanelWindow w, DockWindow dock, StackPanel rows, TextBox box, FrameworkElement kinds)
        {
            double high = Math.Max(200, Math.Min(480, w.MaxHeight - 206)); var page = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; var groups = new List<Group>(); Cell at = null; bool gone = false; w.Leaves += () => gone = true;
            string tab = kept; kept = null; /*null : toutes*/ Dictionary<string, int> awaited = null; // combien d'applications par genre, le temps de les poser
            ScrollViewer Roll(UIElement e) => new ScrollViewer { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            var home = Roll(page); var found = Roll(rows); found.Visibility = Visibility.Collapsed; var both = new Grid { Height = high }; both.Children.Add(home); both.Children.Add(found);
            // Les onglets : tous les genres qui ont une application. La molette les fait défiler s'il y en a trop.
            var tabs = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, Height = Segments.Tall + 24, Margin = new Thickness(-10, -4, -10, -10) }; /*de la place autour, pour que la bulle et son ombre ne soient pas coupées*/ tabs.PreviewMouseWheel += (s, e) => { if (tabs.ScrollableWidth <= 0) return; e.Handled = true; tabs.ScrollToHorizontalOffset(tabs.HorizontalOffset - e.Delta); };

            box.TextChanged += (s, e) => { bool look = box.Text.Trim() != ""; home.Visibility = look ? Visibility.Collapsed : Visibility.Visible; found.Visibility = look ? Visibility.Visible : Visibility.Collapsed; tabs.Visibility = look ? Visibility.Hidden : Visibility.Visible; /*les genres de résultats prennent leur place*/ if (look) Mark(null); };
            box.PreviewKeyDown += (s, e) =>
            {
                if (box.Text.Trim() != "") return;
                if (e.Key == Key.Enter) { if (at != null) { e.Handled = true; Run(at.App); } return; }
                if (e.Key != Key.Right && e.Key != Key.Left && e.Key != Key.Down && e.Key != Key.Up) return;
                var lines = groups.Where(Shown).SelectMany(g => g.Cells).Select(c => (c, p: c.Face.TranslatePoint(new Point(), page))).GroupBy(x => Math.Round(x.p.Y)).OrderBy(l => l.Key).Select(l => l.OrderBy(x => x.p.X).ToList()).ToList(); if (lines.Count == 0) return; e.Handled = true;
                int y = lines.FindIndex(l => l.Any(x => x.c == at)); if (y < 0) { Mark(lines[0][0].c); return; } double from = lines[y].First(x => x.c == at).p.X;
                if (e.Key == Key.Right || e.Key == Key.Left) { var flat = lines.SelectMany(l => l.Select(x => x.c)).ToList(); Mark(flat[Math.Max(0, Math.Min(flat.Count - 1, flat.IndexOf(at) + (e.Key == Key.Right ? 1 : -1)))]); return; }
                y += e.Key == Key.Down ? 1 : -1; if (y >= 0 && y < lines.Count) Mark(lines[y].OrderBy(x => Math.Abs(x.p.X - from)).First().c);
            };
            Load(); kinds.Margin = new Thickness(0, 2, 0, 8); kinds.VerticalAlignment = VerticalAlignment.Top; return Ui.Stack(Ui.Line(), new Grid { Children = { tabs, kinds } }, both, Ui.Line(), Foot());

            void Run(AppInfo a) { w.Dismiss(); Usage.Opened(a); Task.Run(() => Shell.Open(a.Path)); }
            void Mark(Cell c)
            {
                if (at != null) { at.Face.ClearValue(Control.BackgroundProperty); AutomationProperties.SetItemStatus(at.Face, ""); }
                at = c; if (c == null) return; c.Face.SetResourceReference(Control.BackgroundProperty, "Fill"); AutomationProperties.SetItemStatus(c.Face, "choisi"); (c.In.Cells.IndexOf(c) < Across && c.In.Head.IsVisible ? c.In.Head : c.Face).BringIntoView(); c.Face.BringIntoView();
            }

            // ---- Les genres
            bool Shown(Group g) => g.Cells.Count > 0 && (tab == null || g.Kind == tab);
            Group For(string kind)
            {
                var g = groups.FirstOrDefault(x => x.Kind == kind); if (g != null) return g;
                var head = Ui.Text(kind, 15, true); head.Margin = new Thickness(10, 12, 0, 2); g = new Group { Kind = kind, Head = head, Grid = new WrapPanel { ItemWidth = Column } }; g.All = Ui.Stack(head, g.Grid); g.All.Background = Brushes.Transparent; AutomationProperties.SetAutomationId(head, "kind-head");
                var order = Kinds.All; int n = groups.TakeWhile(x => order.IndexOf(x.Kind) < order.IndexOf(kind)).Count(); groups.Insert(n, g); page.Children.Insert(n, g.All); Catch(g.All, e => kind, on => { if (on) g.All.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "Card"); else g.All.Background = Brushes.Transparent; }); return g;
            }
            // Les petits groupes tiennent à plusieurs sur une ligne.
            void Fit(Group g) { int n = awaited != null && awaited.TryGetValue(g.Kind, out var k) ? k : g.Cells.Count; g.All.Width = Column * (tab != null ? Across : Math.Max(g.Kind.Length > 12 ? 2 : 1, Math.Min(Across, n))); }
            void Add(Cell c, string kind)
            {
                var g = For(kind); int n = g.Cells.TakeWhile(x => x.Rank < c.Rank).Count(); g.Cells.Insert(n, c); g.Grid.Children.Insert(n, c.Face); c.In = g; Fit(g);
            }
            void Sift() { foreach (var g in groups) { g.All.Visibility = Shown(g) ? Visibility.Visible : Visibility.Collapsed; g.Head.Visibility = tab == null ? Visibility.Visible : Visibility.Collapsed; Fit(g); } }
            void Tabs()
            {
                var names = groups.Where(g => g.Cells.Count > 0).Select(g => g.Kind).ToList(); if (tab != null && !names.Contains(tab)) tab = null; names.Insert(0, "Tout"); Segments bar = null;
                bar = new Segments(names, tab == null ? 0 : names.IndexOf(tab), i => { tab = i == 0 ? null : names[i]; Mark(null); Sift(); home.ScrollToTop(); foreach (var g in groups.Where(Shown).Take(2)) Anim.Cascade(g.Grid, 0, 12); }, n => (n, "kind-" + n), 9);
                Catch(bar, e => { int i = bar.Under(e.GetPosition(bar)); bar.Offer(i > 0 ? i : -1); return i > 0 ? names[i] : null; }, on => { if (!on) bar.Offer(-1); }); bar.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => box.Focus()), true); /*on continue d'écrire et de se déplacer aux flèches*/ bar.Margin = new Thickness(10, 6, 10, 18); tabs.Content = bar; Sift();
            }
            // Une application glissée sur un onglet ou dans un autre groupe change de genre.
            void Catch(FrameworkElement on, Func<DragEventArgs, string> where, Action<bool> light)
            {
                on.AllowDrop = true; Cell Held(DragEventArgs e) => e.Data.GetData("docks-app") as Cell;
                void Over(object s, DragEventArgs e) { var c = Held(e); var to = c == null ? null : where(e); bool ok = to != null && to != c.In.Kind; light(ok); e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; }
                on.DragEnter += Over; on.DragOver += Over; on.DragLeave += (s, e) => light(false);
                on.Drop += (s, e) => { var c = Held(e); var to = c == null ? null : where(e); light(false); e.Handled = true; if (to == null || to == c.In.Kind) return; w.Caught = true; Move(c, to); };
            }
            void Move(Cell c, string kind)
            {
                Kinds.Put(c.App, kind); c.In.Cells.Remove(c); c.In.Grid.Children.Remove(c.Face); Add(c, kind); Tabs(); Anim.Pop(c.Face);
            }

            async void Load()
            {
                try
                {
                    var use = Usage.Read(); var all = await Apps.All(); var used = await use; var kinds = await Task.Run(() => Kinds.Sort(all)); if (gone) return; var order = Kinds.All; int made = 0; awaited = kinds.Values.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
                    // Dans un genre, les plus utilisées d'abord ; celles qui ne servent pas, par ordre alphabétique.
                    var left = new List<Cell>(); bool first = true;
                    var rank = all.OrderByDescending(a => Math.Round(used(a))).Select((a, i) => (a, i)).ToDictionary(x => x.a, x => x.i);
                    foreach (var a in all.OrderBy(a => kinds[a] != tab).ThenBy(a => order.IndexOf(kinds[a])).ThenBy(a => rank[a]))
                    {
                        if (gone) return; if (made == First) { Tabs(); Cascade(); first = false; await Dispatcher.Yield(DispatcherPriority.Background); if (gone) return; } // la première page d'abord, le reste sans la retenir
                        var i = new Image { Width = 52, Height = 52, Margin = new Thickness(0, 0, 0, 7) }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
                        var t = Ui.Text(a.Name, 12); t.TextAlignment = TextAlignment.Center; var b = new Button { Content = Ui.Stack(i, t), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(5, 10, 5, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false };
                        var c = new Cell { Face = b, App = a, Pic = i, Rank = rank[a] }; made++; AutomationProperties.SetName(b, a.Name); AutomationProperties.SetAutomationId(b, "start-app"); b.Click += (s, e) => Run(a); b.MouseRightButtonUp += (s, e) => { e.Handled = true; Choices(a); };
                        Panels.Draggable(w, b, () => Dragging.Data(b, new DataObject("docks-app", c), new Image { Source = i.Source, Width = 52, Height = 52 }, DragDropEffects.Move)); left.Add(c); Add(c, kinds[a]);
                    }
                    awaited = null; Tabs(); if (first) Cascade();
                    // Les images de l'onglet ouvert passent devant.
                    while (left.Count > 0) { var c = left.FirstOrDefault(x => Shown(x.In)) ?? left[0]; left.Remove(c); var pic = await Tint.Of(Task.Run(() => Icons.Get(c.App.Path, 128)), 128); if (gone) return; c.Pic.Source = pic; }
                }
                catch (Exception e) { Log.Write("Menu Démarrer", e); }
                void Cascade() { foreach (var g in groups.Where(Shown).Take(4)) Anim.Cascade(g.Grid, 0, 14); }
            }
            void Back() { kept = tab; w.Navigate(x => Panel(x, dock)); }
            void Under(string from, Func<PanelWindow, UIElement> page) => w.Navigate(x => ControlCenter.Page(x, from, Back, y => ((FrameworkElement)page(y)).With(p => { p.Width = 330; p.HorizontalAlignment = HorizontalAlignment.Left; })));
            void Choices(AppInfo a) => Under("Applications", x =>
            {
                var pin = MainDocks.Pins.FirstOrDefault(f => Apps.Twin(f, a.ToFavorite())); bool side = a.Pinned;
                return Ui.Stack(Ui.Title(a.Name), Ui.Row("\uE8A7", "Ouvrir", () => Run(a)), a.Exe == null || a.Exe.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) ? null : Ui.Row("\uE7EF", "Ouvrir en administrateur", () => { w.Dismiss(); Task.Run(() => Shell.Admin(a.Exe)); }), Ui.Line(),
                    Ui.Row(pin == null ? "\uE718" : "\uE77A", pin == null ? "Garder dans le dock du bas" : "Retirer du dock du bas", () => { if (pin == null) MainDocks.Pin(a.ToFavorite()); else MainDocks.Unpin(pin); Back(); }),
                    Ui.Row(side ? "\uE77A" : "\uE718", side ? "Retirer du dock de droite" : "Garder dans le dock de droite", () => { if (side) dock.RemoveFavorite(a.ToFavorite()); else dock.AddFavorite(a.ToFavorite()); Back(); }), Ui.Line(),
                    Ui.Row(Kinds.Glyph(Kinds.Of(a)), "Catégorie", () => Choose(a), new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Text(Kinds.Of(a), 13, false, "Fg2"), Ui.Glyph("\uE76C", 10, "Fg2").With(g => g.Margin = new Thickness(8, 1, 0, 0)) } }), a.Path == Explorer.App ? null : Ui.Line(),
                    a.Path == Explorer.App ? null : Ui.Row("\uE74D", "Désinstaller…", () => { w.Dismiss(); Shell.Open("ms-settings:appsfeatures"); }));
            });
            void Choose(AppInfo a) => w.Navigate(x => ControlCenter.Page(x, a.Name, () => Choices(a), y =>
            {
                var now = Kinds.Of(a); void Put(string kind) { Kinds.Put(a, kind); Back(); }
                var list = Ui.Stack(Ui.Title("Catégorie")); foreach (var k in Kinds.All) list.Children.Add(Ui.Row(Kinds.Glyph(k), k, () => Put(k), Ui.Tick(k == now)).With(r => AutomationProperties.SetItemStatus(r, k == now ? "activé" : "désactivé")));
                var name = new TextBox { Style = (Style)Application.Current.Resources["Field"], MaxLength = 18 }; AutomationProperties.SetName(name, "Nouvelle catégorie"); void New() { var n = name.Text.Trim(); if (n != "") Put(char.ToUpper(n[0]) + n.Substring(1)); } name.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; New(); } };
                var add = Ui.Pill("Ajouter", New); add.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(add, Dock.Right); list.Children.Add(Ui.Line()); list.Children.Add(Ui.Text("Nouvelle catégorie", 12, false, "Fg2").With(t => t.Margin = new Thickness(8, 0, 0, 6))); list.Children.Add(new DockPanel { Margin = new Thickness(8, 0, 8, 4), Children = { add, name } });
                if (Kinds.Moved(a)) { list.Children.Add(Ui.Line()); list.Children.Add(Ui.Row("\uE72C", "Ranger automatiquement", () => Put(null))); }
                list.Width = 330; list.HorizontalAlignment = HorizontalAlignment.Left; return list;
            }));
            UIElement Foot()
            {
                var who = Environment.UserName; var dot = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 10, 0), Child = Ui.Text(who.Substring(0, 1).ToUpper(), 13, true).With(t => { t.Foreground = Brushes.White; t.HorizontalAlignment = HorizontalAlignment.Center; }) }; dot.SetResourceReference(Border.BackgroundProperty, "Accent");
                var me = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, Ui.Text(who) } }, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(me, "Mon compte"); me.Click += (s, e) => { w.Dismiss(); Shell.Open("ms-settings:yourinfo"); };
                var off = Ui.Icon("\uE7E8", "Veille et arrêt", () => Under("Applications", x => Panels.PowerMenu(x, dock.Handle)), 17); AutomationProperties.SetAutomationId(off, "start-power"); var set = Ui.Icon("\uE713", "Paramètres de Windows", () => { w.Dismiss(); Shell.Open("ms-settings:"); }, 17);
                DockPanel.SetDock(off, Dock.Right); DockPanel.SetDock(set, Dock.Right); return new DockPanel { Children = { off, set, me } };
            }
        }
    }
}
