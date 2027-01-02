using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Les réglages, dans une vraie grande fenêtre : les rubriques à gauche, tout l'espace à droite. Elle reste ouverte quand on clique ailleurs.</summary>
    partial class Prefs : Pane
    {
        static readonly (string id, string name, string glyph, string color, Func<Prefs, UIElement> page)[] sections =
        {
            ("look", "Apparence", "\uE790", "#0088FF", p => p.Look()), ("dock", "Dock", "\uE90D", "#6155F5", p => p.TheDock()), ("main", "Docks principaux", "\uE75B", "#00A6B2", p => p.Mains()), ("items", "Éléments affichés", "\uE7B3", "#8E8E93", p => p.Items()),
            ("widgets", "Widgets", "\uF246", "#FF8D28", p => Widgets.Gallery(p)), ("weather", "Météo", "\uE753", "#00B0E0", p => p.Town()), ("music", "Musique", "\uE8D6", "#FF2D55", p => p.Tune()), ("notifs", "Notifications", "\uEA8F", "#FF383C", p => p.Notices()),
            ("modes", "Modes", "\uE708", "#6155F5", p => p.TheModes()), ("keys", "Raccourcis et captures", "\uE765", "#8E8E93", p => p.Keyboard_()), ("remap", "Touches et raccourcis", "\uE92E", "#FF8D28", p => p.Remap()), ("light", "Alléger Windows", "\uE945", "#34C759", p => p.Lighter()), ("share", "Partage", "\uE72D", "#0088FF", p => p.Shared()), ("backup", "Sauvegarde", "\uE74E", "#00A6B2", p => p.Saves()), ("update", "Mise à jour", "\uE896", "#0088FF", p => p.Update()),
        };

        static Prefs open; static string last = "look";
        /// <summary>Ouvre la fenêtre, ou la ramène devant, sur cette rubrique ou la dernière consultée.</summary>
        public static void Open(DockWindow dock, string section = null)
        {
            if (open == null) { open = new Prefs(dock); open.Go(section ?? last); open.Appear(1120, 780); return; }
            if (section != null) open.Go(section); open.Come();
        }
        public static IEnumerable<(string id, string name, string glyph)> Sections => sections.Select(s => (s.id, s.name, s.glyph));
        /// <summary>L'ouvre sur un réglage précis : la page descend jusqu'à lui, et sa ligne s'éclaire un instant.</summary>
        public static void Point(DockWindow dock, string section, string label)
        {
            Open(dock, section); if (label == null) return; var p = open;
            p.Dispatcher.BeginInvoke(new Action(() =>
            {
                TextBlock Find(DependencyObject o) { if (o is TextBlock t && t.Text == label && t.IsVisible) return t; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) if (Find(VisualTreeHelper.GetChild(o, i)) is TextBlock f) return f; return null; }
                var at = Find(p.body); if (at == null) return; FrameworkElement row = at; while (VisualTreeHelper.GetParent(row) is FrameworkElement up && !(up is StackPanel s && s.Children.Count > 0 && s.Children.Contains(row) && s.Orientation == Orientation.Vertical && row.ActualWidth > 300)) row = up;
                row.BringIntoView(); if (System.Windows.Documents.AdornerLayer.GetAdornerLayer(row) is System.Windows.Documents.AdornerLayer l) { var shine = new Shine(row); l.Add(shine); var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(900) }; fade.Completed += (s, e) => l.Remove(shine); shine.BeginAnimation(OpacityProperty, fade); }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
        class Shine : System.Windows.Documents.Adorner
        {
            public Shine(UIElement on) : base(on) { IsHitTestVisible = false; }
            protected override void OnRender(DrawingContext d) { var c = ((SolidColorBrush)Application.Current.Resources["Accent"]).Color; d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(46, c.R, c.G, c.B)), null, new Rect(AdornedElement.RenderSize), Metric.Row, Metric.Row); }
        }
        /// <summary>L'ouvre sur ce mode.</summary>
        public static void Mode_(DockWindow dock, Mode m) { if (open == null) Open(dock, "modes"); open.mode = Math.Max(0, S.Modes.IndexOf(m)); Open(dock, "modes"); }
        /// <summary>La rubrique affichée, si la fenêtre se voit.</summary>
        public static string Seen => open != null && open.WindowState != WindowState.Minimized ? last : null;
        /// <summary>Un réglage a changé ailleurs : la page est refaite.</summary>
        public static void Again(string section) { if (Seen == section) { open.still = true; open.Go(section); open.still = false; } }

        static Settings S => Settings.Current;
        readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>(); readonly TextBlock title = Ui.Text("", 22, true); readonly ScrollViewer body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        bool still; protected override bool Full { get => S.PrefsFull; set => S.PrefsFull = value; }
        /// <summary>La rubrique choisie : un seul fond, qui glisse de l'une à l'autre.</summary>
        readonly Border glow = new Border { CornerRadius = new CornerRadius(Metric.Row), Height = 34, VerticalAlignment = VerticalAlignment.Top, RenderTransform = new TranslateTransform() };

        Prefs(DockWindow dock) : base(dock, "Réglages du dock", "prefs", "set-", 236)
        {
            MinWidth = 860; MinHeight = 520; Icon = AppIcon.Of("reglages");
            var list = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            foreach (var (id, name, glyph, color, _) in sections)
            {
                var badge = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), Child = Ui.Glyph(glyph, 12).With(g => g.Foreground = Brushes.White), Margin = new Thickness(0, 0, 10, 0) };
                var d = new DockPanel(); d.Children.Add(badge); d.Children.Add(Ui.Text(name, 13));
                var b = new Button { Content = d, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 8, 5), MinHeight = 34, Margin = new Thickness(0, 0, 0, 2) }; AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, "set-" + id);
                b.Click += (s, e) => Go(id); tabs[id] = b; list.Children.Add(b);
            }
            glow.SetResourceReference(Border.BackgroundProperty, "FillHover"); glow.Margin = new Thickness(8, 0, 8, 0); var both = new Grid(); both.Children.Add(glow); both.Children.Add(list);
            // Écrire dans le champ montre les réglages qui correspondent, à la place des rubriques.
            var found = new StackPanel { Margin = new Thickness(8, 0, 8, 8), Visibility = Visibility.Collapsed }; both.Children.Add(found);
            var seek = new TextBox { Style = (Style)Application.Current.Resources["Field"], Padding = new Thickness(18, 0, 0, 0) }; AutomationProperties.SetName(seek, "Rechercher un réglage"); AutomationProperties.SetAutomationId(seek, "set-find");
            var hint = Ui.Text("Rechercher", 13, false, "Fg2"); hint.Margin = new Thickness(30, 0, 0, 0); hint.IsHitTestVisible = false; var sign = Ui.Glyph("\uE721", 12, "Fg2"); sign.Margin = new Thickness(10, 0, 0, 0); sign.HorizontalAlignment = HorizontalAlignment.Left; sign.IsHitTestVisible = false;
            var field = new Grid { Margin = new Thickness(8, 0, 8, 10), Children = { seek, hint, sign } }; List<Place> hits = null;
            seek.TextChanged += (s, e) =>
            {
                hint.Visibility = seek.Text == "" ? Visibility.Visible : Visibility.Collapsed; bool on = seek.Text.Trim().Length > 1; found.Visibility = on ? Visibility.Visible : Visibility.Collapsed; list.Visibility = glow.Visibility = on ? Visibility.Hidden : Visibility.Visible; found.Children.Clear(); hits = null; if (!on) return;
                hits = Place.Find(Place.Docks, seek.Text, 12); if (hits.Count == 0) found.Children.Add(Ui.Text("Aucun réglage", 13, false, "Fg2").With(t => t.Margin = new Thickness(8, 6, 0, 0)));
                foreach (var h in hits)
                {
                    var g = Ui.Glyph(h.Glyph, 15, "Accent"); g.Width = 22; g.TextAlignment = TextAlignment.Center; g.Margin = new Thickness(0, 0, 10, 0); var words = Ui.Stack(Ui.Text(h.Name, 13).With(t => t.TextWrapping = TextWrapping.Wrap), h.Label == null ? null : Ui.Text(h.Part, 11, false, "Fg2"));
                    var b = new Button { Content = new DockPanel { Children = { g, words } }, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 8, 5), MinHeight = 34, Margin = new Thickness(0, 0, 0, 2) }; AutomationProperties.SetName(b, h.Name); AutomationProperties.SetAutomationId(b, "set-hit"); b.Click += (o, a) => Point(dock, h.To, h.Label); found.Children.Add(b);
                }
            };
            seek.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && seek.Text != "") { e.Handled = true; seek.Text = ""; } else if (e.Key == Key.Enter && hits?.Count > 0) { e.Handled = true; Point(dock, hits[0].To, hits[0].Label); } };
            var scroll = new ScrollViewer { Content = both, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; DockPanel.SetDock(field, System.Windows.Controls.Dock.Top); var bar = new Border { Padding = new Thickness(0, 46, 0, 0), Child = new DockPanel { Children = { field, scroll } } };
            Loaded += (s, e) => { Glow(false); Anim.Cascade(list, -14, 0); };

            title.Margin = new Thickness(30, 16, 30, 12); AutomationProperties.SetAutomationId(title, "set-title"); var main = new DockPanel(); DockPanel.SetDock(title, System.Windows.Controls.Dock.Top); main.Children.Add(title); main.Children.Add(body); Frame(bar, main); Closed += (s, e) => { open = null; Keymap.Quit(); }; Deactivated += (s, e) => Keymap.Quit();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && !(seek.IsKeyboardFocused && seek.Text != "")) { e.Handled = true; Close(); } };
        }

        void Go(string id)
        {
            var it = sections.First(x => x.id == id); bool other = last != id; last = id; title.Text = it.name; if (other && IsLoaded) Anim.Enter(title, 0, 8);
            foreach (var t in tabs)
            {
                bool on = t.Key == id;
                ((TextBlock)((DockPanel)t.Value.Content).Children[1]).FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal; AutomationProperties.SetItemStatus(t.Value, on ? "affiché" : "");
            }
            if (IsLoaded) Glow(true); Navigate(_ => it.page(this));
        }
        void Glow(bool slide)
        {
            var b = tabs[last]; double y = b.TranslatePoint(new Point(), (UIElement)glow.Parent).Y; glow.Height = Math.Max(34, b.ActualHeight); var at = (TranslateTransform)glow.RenderTransform;
            if (slide && Anim.On) at.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(y, TimeSpan.FromMilliseconds(320)) { EasingFunction = Anim.Out }); else { at.BeginAnimation(TranslateTransform.YProperty, null); at.Y = y; }
        }
        // Les pages partagées avec les panneaux se servent de ceci ; ici, rien ne se ferme quand on ouvre autre chose.
        public override void Navigate(Func<PanelWindow, UIElement> build) { Forget(); Replace(build(this)); body.ScrollToTop(); }
        public override void Replace(UIElement content) { var page = new Border { Child = content, MaxWidth = 860, Margin = new Thickness(30, 6, 24, 24), HorizontalAlignment = HorizontalAlignment.Stretch }; body.Content = page; if (!still) Anim.Enter(page, 0, 14); }

        // ------------------------------------------------------------------ Briques

        static UIElement Group(string head, params UIElement[] rows)
        {
            var s = new StackPanel(); foreach (var r in rows.Where(r => r != null)) { if (s.Children.Count > 0) s.Children.Add(Ui.Line().With(l => { l.Margin = new Thickness(16, 0, 16, 0); l.Opacity = .55; })); s.Children.Add(r); }
            var card = new Border { CornerRadius = new CornerRadius(Metric.Card), Child = s, Padding = new Thickness(4) }; card.SetResourceReference(Border.BackgroundProperty, "Card");
            var g = Ui.Stack(head == null ? null : Ui.Text(head, 13, true).With(t => t.Margin = new Thickness(16, 0, 16, 8)), card); g.Margin = new Thickness(0, 0, 0, 24); return g;
        }
        static UIElement Twin(UIElement a, UIElement b)
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) }); g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b); return g;
        }
        static readonly Thickness Pad = new Thickness(8, 0, 8, 0);
        static CheckBox Toggle(string text, bool on, Action<bool> set, TextBlock under = null)
        {
            var c = Ui.Switch(text, on, set); c.MinHeight = under == null ? 42 : 54; c.Margin = new Thickness(4, 0, 4, 0); var t = Ui.Text(text, 13); c.Content = under == null ? t : (UIElement)Ui.Stack(t, under.With(u => { u.FontSize = 12; u.Margin = new Thickness(0, 2, 0, 0); })); return c;
        }
        static Grid Line3(string text, UIElement middle, UIElement end)
        {
            var g = new Grid { MinHeight = 46, Margin = new Thickness(12, 0, 12, 0) }; foreach (var w in new[] { new GridLength(230), new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            g.Children.Add(Ui.Text(text, 13)); if (middle != null) { Grid.SetColumn(middle, 1); g.Children.Add(middle); } if (end != null) { Grid.SetColumn(end, 2); g.Children.Add(end); } return g;
        }
        /// <summary>Le nom, un long curseur, et sa valeur.</summary>
        static Grid Slide(string text, double min, double max, double v, Action<double> set, Func<string> say, bool can = true)
        {
            var value = Ui.Text(say(), 13, true); value.Width = 64; value.TextAlignment = TextAlignment.Right; var s = Ui.Slider(text, min, max, v, x => { set(x); value.Text = say(); }); s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(0); s.IsEnabled = can; s.Opacity = can ? 1 : .4; return Line3(text, s, value);
        }
        static Button Way(string glyph, string text, Action click, UIElement tail = null, string color = "Fg") { var b = Ui.Row(glyph, text, click, tail, color); b.MinHeight = 42; b.Padding = new Thickness(12, 4, 12, 4); return b; }
        static UIElement Arrow() => Ui.Glyph("\uE76C", 11, "Fg2");
        /// <summary>Une liste où un seul choix est coché.</summary>
        static UIElement Choose<T>(string head, IEnumerable<(T value, string glyph, string name)> all, Func<T> get, Action<T> set)
        {
            var host = new Border(); void Fill() => host.Child = Group(head, all.Select(x => { bool on = Equals(get(), x.value); return (UIElement)Way(x.glyph, x.name, () => { set(x.value); Fill(); }, on ? Ui.Glyph("\uE73E", 15, "Accent") : null).With(b => AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé")); }).ToArray()); Fill(); return host;
        }
        /// <summary>Un choix parmi quelques mots, sur une seule ligne.</summary>
        static UIElement Among<T>(string text, (T value, string name)[] all, Func<T> get, Action<T> set)
        {
            return Line3(text, new Segments(all.Select(x => x.name), Array.FindIndex(all, x => Equals(x.value, get())), i => set(all[i].value), n => (text + " : " + n, null)) { HorizontalAlignment = HorizontalAlignment.Right }, null);
        }

        // ------------------------------------------------------------------ Rubriques

        /// <summary>La couleur de toutes les icônes : une pastille, puis au besoin n'importe quelle teinte.</summary>
        UIElement Icons_()
        {
            var host = new Border(); Border dots = null; System.Windows.Threading.DispatcherTimer soon = null;
            void Set(string hex) { S.Tint = hex; Settings.Save(); dots.Child = Tint.Dots(Pick); soon?.Stop(); dock.IconsChanged(); Widgets.Redraw(); }
            void Pick(string hex) { Set(hex); Fill(); }
            // En glissant, les icônes suivent quelques fois par seconde : les repeindre toutes à chaque pas ferait des à-coups.
            void Turn(double h) { S.Tint = Tint.FromHue(h); dots.Child = Tint.Dots(Pick); if (soon == null) { soon = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; soon.Tick += (s, e) => Set(S.Tint); } if (!soon.IsEnabled) soon.Start(); }
            void Fill() { dots = new Border { Child = Tint.Dots(Pick) }; host.Child = Group("Icônes", Line3("Couleur", null, dots), Tint.Now != null ? Slide("Teinte", 0, 359, Tint.Hue, Turn, () => Math.Round(Tint.Hue) + "°") : null, Tint.On ? null : Toggle("Fond derrière les icônes", S.Plates, v => { S.Plates = v; Settings.Save(); dock.IconsChanged(); })); }
            Fill(); return host;
        }

        GlassView mini;
        UIElement Look() => Ui.Stack(
            Group(null,
                Slide("Taille des icônes", 28, 80, S.IconSize, v => { S.IconSize = Math.Round(v); dock.SettingsChanged(); }, () => S.IconSize + " px"),
                Slide("Agrandissement au survol", 1, 2.2, S.Zoom, v => { S.Zoom = Math.Round(v, 2); dock.SettingsChanged(); }, () => "× " + S.Zoom.ToString("0.0", Day.French))),
            Icons_(),
            Group("Verre", mini = new GlassView(dock.Screen),
                Among("Style du verre", new[] { (false, "Classique"), (true, "Liquid Glass") }, () => S.Liquid, v => { if (v == S.Liquid) return; S.Liquid = v; Theme.Glass(); dock.SettingsChanged(); Backdrop.Follow(); dock.IconsChanged(); Go("look"); }),
                S.Liquid ? null : Slide("Opacité du fond", 0, 1, Theme.Opacity, v => { Theme.Opacity = Math.Round(v, 2); Theme.Glass(); mini?.Update(); dock.SettingsChanged(); Backdrop.Follow(); }, () => Math.Round(Theme.Opacity * 100) + " %"),
                S.Liquid ? null : Slide("Flou", 0, 1, Theme.Blur, v => { Theme.Blur = Math.Round(v, 2); Theme.Glass(); mini?.Update(); dock.SettingsChanged(); Backdrop.Follow(); }, () => Theme.CanBlur ? Math.Round(Theme.Blur * 100) + " %" : "–", Theme.CanBlur),
                Theme.CanBlur ? null : Theme.Transparency ? (UIElement)Ui.Text("Flou indisponible avec cette carte graphique", 13, false, "Fg2").With(t => t.Margin = new Thickness(12, 14, 12, 14)) : Way("\uE790", "Le flou demande les « Effets de transparence » de Windows", () => Shell.Open("ms-settings:colors"), Arrow())),
            Group("Calendrier", Among("Premier jour de la semaine", new[] { (1, "Lun"), (2, "Mar"), (3, "Mer"), (4, "Jeu"), (5, "Ven"), (6, "Sam"), (0, "Dim") }, () => S.FirstDay, v => { S.FirstDay = v; Settings.Save(); Widgets.Tick(); })),
            Group("Style",
                Toggle("Mode sombre", Theme.Dark, v => Theme.SetDark(v)),
                Toggle("Dossiers de Windows façon Mac", S.MacFolders, async v => { S.MacFolders = v; Settings.Save(); await dock.Folders(true); if (last == "look" && IsVisible) Go("look"); }),
                S.MacFolders != FolderIcons.Everywhere ? Way("\uE8B7", S.MacFolders ? "Changer aussi tous les autres dossiers…" : "Remettre aussi tous les autres dossiers…", async () => { await dock.Folders(true); if (last == "look" && IsVisible) Go("look"); }, Arrow()) : null));

        UIElement TheDock()
        {
            var root = new StackPanel(); void Apply() => dock.SettingsChanged();
            root.Children.Add(Group("Comportement", Toggle("Ouvrir au démarrage de Windows", Settings.AutoStart, v => Settings.AutoStart = v), Toggle("Masquer automatiquement", S.AutoHide, v => { S.AutoHide = v; Apply(); }), Toggle("Garder l'espace libre sous le dock", S.Reserve, v => { S.Reserve = v; Apply(); }), Toggle("Bloquer les emplacements", S.Locked, v => { S.Locked = v; Settings.Save(); })));
            root.Children.Add(Group("Applications", Toggle("Montrer les applications ouvertes", S.ShowRunning, v => { S.ShowRunning = v; Apply(); }), Toggle("Aperçu des fenêtres au survol", S.Peek, v => { S.Peek = v; Settings.Save(); }), Toggle("Pas de doublon entre les barres", S.ClearTaskbar, v => { S.ClearTaskbar = v; Settings.Save(); dock.Listen(); dock.ClearTaskbar(); dock.Rescan(); })));
            var screens = WinForms.Screen.AllScreens;
            if (screens.Length > 1) root.Children.Add(Choose("Afficher sur", screens.Select((s, i) => (s.DeviceName, "\uE7F4", $"Écran {i + 1} ({s.Bounds.Width} × {s.Bounds.Height})" + (s.Primary ? ", principal" : ""))).ToList(), () => dock.Screen.DeviceName, v => { S.Monitor = v; Apply(); }));
            if (S.HiddenApps.Count > 0) root.Children.Add(Group("Applications retirées du dock", S.HiddenApps.Select(f => (UIElement)Line3(f.Name, null, Ui.Pill("Remettre", () => { dock.Unhide(f); Go("dock"); }).With(b => { b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(b, "Remettre " + f.Name); }))).ToArray()));
            if (S.Order != null) root.Children.Add(Group(null, Way("\uE72C", "Remettre l'ordre de départ", () => { dock.ResetOrder(); Go("dock"); })));
            return root;
        }

        UIElement Mains() => Ui.Stack(
            Group(null, Toggle("Remplacer la barre de Windows", MainDocks.Wanted, MainDocks.Set), !MainDocks.Wanted ? null : Toggle("Menu Démarrer façon Apple", S.AppleStart, v => { S.AppleStart = v; Settings.Save(); dock.Listen(); })),
            !MainDocks.Wanted ? null : Group(null,
                Slide("Hauteur de la barre", 24, 80, S.MainSize, v => { S.MainSize = Math.Round(v); Settings.Save(); MainDocks.Sync(); }, () => MainDock.High(S.MainSize) + " px"),
                Slide("Espace autour", 0, 16, S.MainGap, v => { S.MainGap = Math.Round(v); Settings.Save(); MainDocks.Sync(); }, () => S.MainGap + " px"),
                Toggle("Masquer automatiquement", S.MainHide, v => { S.MainHide = v; Settings.Save(); MainDocks.Sync(); MainDocks.Rest(); })),
            !MainDocks.Wanted || MainDocks.Pins.Count == 0 ? null : Group("Applications épinglées", MainDocks.Pins.Select(f => (UIElement)Line3(f.Name, null, Ui.Pill("Retirer", () => { MainDocks.Unpin(f); Go("main"); }).With(b => { b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(b, "Retirer " + f.Name); }))).ToArray()));

        UIElement Items()
        {
            UIElement List(string head, (string id, string name)[] all, Func<string, bool> has, Action<string, bool> set) => Group(head, all.Select(x => (UIElement)Toggle(x.name, has(x.id), v => set(x.id, v))).ToArray());
            return Twin(List("Dans le dock", DockWindow.Optional.Where(x => x.id != "clock" || !MainDocks.Wanted).ToArray(), id => !S.Hidden.Contains(id), (id, on) => { S.Hidden.Remove(id); if (!on) S.Hidden.Add(id); dock.SettingsChanged(); }), List("Dans Paramètres", ControlCenter.Optional, ControlCenter.Has, ControlCenter.Set));
        }

        UIElement Town()
        {
            var c = (StackPanel)Day.Cities(this, _ => Town()); c.Width = double.NaN; c.Margin = new Thickness(12, 8, 12, 8); var now = Ui.Text("", 15, true); void Show() => now.Text = Weather.Now == null ? "" : Weather.Degrees(Weather.Now.Temp); Show(); Refresh += Show;
            return Ui.Stack(S.City == null ? null : Group("Ma ville", Line3(S.City.Name, null, now), Way("\uE711", "Ne plus afficher la météo", () => { S.City = null; Settings.Save(); _ = Weather.Refresh(); Go("weather"); })), Group(S.City == null ? null : "Changer", c));
        }

        UIElement Tune() => Ui.Stack(Choose("Musique en cours", new[] { (Music.InDock, "\uE90D", "Dans le dock"), (Music.InSettings, "\uE9E9", "Dans Paramètres"), (Music.Both, "\uE8D6", "Les deux"), (Music.Nowhere, "\uE711", "Nulle part") }, () => S.Music, v => { S.Music = v; Settings.Save(); dock.MusicChanged(); }),
            Group("Paroles", Among("Animations", Modes.LyricsStyles, () => S.LyricsStyle, v => { S.LyricsStyle = v; Settings.Save(); })),
            Group("Paroles sur le bureau", OnDesk(), Among("Animation des mots", Act.All, () => S.StageStyle, v => { S.StageStyle = v; Settings.Save(); Concert.Restyle(); })),
            Account());
        UIElement OnDesk()
        {
            CheckBox c = null; c = Toggle("Afficher maintenant", Concert.On, v => { if (v != Concert.On) Concert.Toggle(dock); }); void Now() { if (c.IsChecked != Concert.On) c.IsChecked = Concert.On; } Concert.Changed += Now; c.Unloaded += (s, e) => Concert.Changed -= Now; return c;
        }
        /// <summary>Relier Spotify, pour voir les prochains titres.</summary>
        UIElement Account()
        {
            var host = new Border(); string said = null; void Soon() { if (host.IsLoaded) Fill(); }
            Button Small(string text, Action click, string id) => Ui.Pill(text, click).With(b => { b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(b, id); });
            void Fill()
            {
                var bad = said ?? (Spotify.Linked ? Spotify.Trouble : null); var state = Ui.Text(bad ?? (Spotify.Linked ? "Relié" : Spotify.Waiting ? "À accepter dans le navigateur" : ""), 13, false, bad == null ? "Fg2" : "Red"); AutomationProperties.SetAutomationId(state, "spotify-state");
                if (Spotify.Linked) { host.Child = Group("Spotify", Line3("Compte Spotify", state, Small("Délier", () => { Spotify.Unlink(); said = null; Fill(); Concert.Relist(); }, "spotify-off"))); return; }
                var id = new TextBox { Style = (Style)Application.Current.Resources["Field"], Text = S.SpotifyId ?? "", MaxLength = 64, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(id, "Identifiant client"); AutomationProperties.SetAutomationId(id, "spotify-id");
                async void Link() { said = null; var go = Spotify.Link(id.Text); state.Text = "À accepter dans le navigateur"; state.SetResourceReference(TextBlock.ForegroundProperty, "Fg2"); said = await go; Concert.Relist(); Soon(); }
                host.Child = Group("Spotify", Way("\uE774", "Créer l'accès sur le site de Spotify", () => Shell.Open(Spotify.Site), Arrow()), Line3("Adresse de retour", Ui.Text(Spotify.Return, 13, false, "Fg2"), Small("Copier", () => Shots.Copy(Spotify.Return), "spotify-copy")), Line3("Identifiant client", id, Small("Relier", Link, "spotify-link")), state.Text == "" ? null : Line3("Compte Spotify", state, null));
            }
            Fill(); return host;
        }

        UIElement Notices()
        {
            var windows = new Border(); void Fill() => windows.Child = Ui.Stack(Choose("Notifications de Windows", new[] { (WindowsToasts.Restyle, "\uE790", "Dans le style du dock"), (WindowsToasts.Move, "\uE8AD", "Celles de Windows, en haut à droite"), (WindowsToasts.Leave, "\uE711", "Ne pas y toucher") }, () => S.WindowsToasts, v => { S.WindowsToasts = v; Settings.Save(); dock.WindowsToastsChanged(); Fill(); }),
                S.WindowsToasts == WindowsToasts.Restyle && !WindowsToasts.Allowed ? Group(null, Way("\uE72E", "Autoriser le dock à lire les notifications", () => Shell.Open("ms-settings:privacy-notifications"), Arrow())) : null); Fill();
            return Ui.Stack(Group(null, Slide("Durée d'affichage", 2, 30, S.ToastTime, v => { S.ToastTime = Math.Round(v); Settings.Save(); }, () => S.ToastTime + " s"),
                Way("\uEA8F", "Voir un exemple", () => dock.Notify(() => new BatteryRing(46).With(x => x.Update()), "Batterie de la souris faible", "Exemple : voilà à quoi ressemble l'alerte à 20 %."))), Group(null, Toggle("Île en haut de l'écran pendant un appel", S.IslandCalls, v => { S.IslandCalls = v; Settings.Save(); }), Toggle("Pastilles rouges sur les icônes", S.Badges, v => { S.Badges = v; Settings.Save(); dock.SettingsChanged(); })), Group("Alertes du dock", DockWindow.Notices.Select(x => (UIElement)Toggle(x.name, !S.Muted.Contains(x.id), v => { S.Muted.Remove(x.id); if (!v) S.Muted.Add(x.id); Settings.Save(); })).ToArray()), windows);
        }

        int mode;
        UIElement TheModes()
        {
            var root = new StackPanel(); var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 20) }; root.Children.Add(row); var page = new Border(); root.Children.Add(page); mode = Math.Min(mode, S.Modes.Count - 1); Fill(); return root;
            void Fill()
            {
                row.Children.Clear(); int i = 0;
                foreach (var m in S.Modes)
                {
                    int me = i++; bool on = me == mode; var g = Ui.Glyph(m.Glyph, 22); var t = Ui.Text(m.Name, 13, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); if (on) g.Foreground = t.Foreground = Brushes.White;
                    var b = Ui.Pill("", () => { mode = me; Fill(); }, on ? "Accent" : null); b.Content = Ui.Stack(g, t); b.MinHeight = 84; b.Margin = new Thickness(me == 0 ? 0 : 6, 0, i == S.Modes.Count ? 0 : 6, 0); AutomationProperties.SetName(b, m.Name); AutomationProperties.SetAutomationId(b, "set-mode-" + me); row.Children.Add(b);
                }
                var cur = S.Modes[mode]; page.Child = Edit(cur, () => ((TextBlock)((StackPanel)((Button)row.Children[mode]).Content).Children[1]).Text = cur.Name);
            }
        }
        static UIElement Edit(Mode m, Action renamed)
        {
            var name = new TextBox { Style = (Style)Application.Current.Resources["Field"], Text = m.Name, MaxLength = 14, Width = 240, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(name, "Nom du mode"); name.TextChanged += (s, e) => { if (name.Text.Trim() == "") return; m.Name = name.Text.Trim(); Settings.Save(); renamed(); };
            var yes = new (bool?, string)[] { (null, "Ne pas changer"), (true, "Oui"), (false, "Non") };
            var outs = Audio.Devices().Select(o => (o.Id, o.Glyph, o.Name)).ToList(); if (m.Output != null && outs.All(o => o.Id != m.Output)) outs.Add((m.Output, "\uE767", m.OutputName + " (débranché)")); outs.Insert(0, (null, "\uE711", "Ne pas changer"));
            return Ui.Stack(Group(null, Line3("Nom", name, null), Among("Ne pas déranger", yes, () => m.Dnd, v => { m.Dnd = v; Settings.Save(); }), Among("Écran toujours allumé", yes, () => m.Awake, v => { m.Awake = v; Settings.Save(); }), Among("Mode sombre", yes, () => m.Dark, v => { m.Dark = v; Settings.Save(); }), Amount("Volume", () => m.Volume, v => m.Volume = v), Amount("Luminosité", () => m.Light, v => m.Light = v),
                    Among("Animations des paroles", new[] { (-1, "Ne pas changer") }.Concat(Modes.LyricsStyles).ToArray(), () => m.LyricsNow, v => { m.Lyrics = v; Settings.Save(); })),
                m.IsGame ? Group(null, Toggle("S'active dès qu'un jeu est ouvert", m.ForGames, v => { m.Games = v; Settings.Save(); })) : null,
                Daily(),
                Choose("Sortie du son", outs, () => m.Output, v => { m.Output = v; m.OutputName = outs.First(o => o.Id == v).Item3; Settings.Save(); }));
            UIElement Daily()
            {
                Grid Hour(string text, int at, Action<int> set) { int now = at; var g = Slide(text, 0, 95, at / 15.0, v => { int x = (int)Math.Round(v) * 15; if (x == now) return; now = x; set(x); Modes.Edited(); }, () => Mode.Clock(now)); g.Visibility = m.From == null ? Visibility.Collapsed : Visibility.Visible; g.Children.OfType<Slider>().First().SmallChange = 1; return g; }
                var from = Hour("À partir de", m.Start, v => m.From = v); var until = Hour("Jusqu'à", m.End, v => m.Until = v); int kept_ = m.Start;
                return Group("Tous les jours", Ui.Stack(Toggle("S'active tout seul", m.From != null, on => { if (!on) kept_ = m.Start; m.From = on ? kept_ : (int?)null; m.Until = m.End; m.Left = null; Modes.Edited(); from.Visibility = until.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }), from, until));
            }
            UIElement Amount(string text, Func<int?> get, Action<int?> set)
            {
                double kept = get() ?? 50; var slide = Slide("Niveau", 0, 100, kept, v => { kept = v; if (get() == null) return; set((int)Math.Round(v)); Settings.Save(); }, () => Math.Round(kept) + " %"); slide.Visibility = get() == null ? Visibility.Collapsed : Visibility.Visible;
                return Ui.Stack(Toggle(text, get() != null, on => { set(on ? (int)Math.Round(kept) : (int?)null); Settings.Save(); slide.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }), slide);
            }
        }

        UIElement Keyboard_()
        {
            UIElement Key_(string glyph, string name, Func<(int, int)> get, Action<int, int> set, Func<bool> taken) { var b = (Button)Panels.Shortcut(dock, glyph, name, get, set, taken); b.MinHeight = 42; b.Padding = new Thickness(12, 4, 12, 4); return b; }
            var talk = Slide("Volume du micro", 0, 2, S.ReplayVoice, v => { S.ReplayVoice = Math.Round(v, 2); Settings.Save(); }, () => Math.Round(S.ReplayVoice * 100) + " %"); talk.Visibility = S.ReplayMic ? Visibility.Visible : Visibility.Collapsed;
            return Ui.Stack(
                Group("Raccourcis clavier", Key_("\uE713", "Raccourci Paramètres", () => (S.HotkeyMods, S.HotkeyKey), (m, k) => { S.HotkeyMods = m; S.HotkeyKey = k; }, () => dock.HotkeyTaken), Key_("\uE721", "Recherche", () => (S.SearchMods, S.SearchKey), (m, k) => { S.SearchMods = m; S.SearchKey = k; }, () => dock.SearchTaken)),
                Group("Derniers instants", Toggle("Enregistrer en continu", S.Replay, v => { S.Replay = v; Settings.Save(); dock.Rewind(); dock.SettingsChanged(); }), Toggle("Seulement pendant un jeu", S.ReplayGames, v => { S.ReplayGames = v; Settings.Save(); dock.Rewind(); }), Among("Durée", new[] { (30, "30 s"), (60, "1 min"), (120, "2 min"), (300, "5 min") }, () => S.ReplaySeconds, v => { S.ReplaySeconds = v; Settings.Save(); dock.Rewind(); }), Slide("Volume du PC", 0, 2, S.ReplayPc, v => { S.ReplayPc = Math.Round(v, 2); Settings.Save(); }, () => Math.Round(S.ReplayPc * 100) + " %"), Ui.Stack(Toggle("Avec mon micro", S.ReplayMic, v => { S.ReplayMic = v; talk.Visibility = v ? Visibility.Visible : Visibility.Collapsed; Settings.Save(); dock.Rewind(); }), talk), Toggle("Montrer la vidéo pendant un jeu", S.ReplayShow, v => { S.ReplayShow = v; Settings.Save(); }), Key_("\uE81C", "Garder", () => (S.ReplayMods, S.ReplayKey), (m, k) => { S.ReplayMods = m; S.ReplayKey = k; }, () => dock.ReplayTaken)),
                Group("Fenêtres et fichiers", Toggle("Voir toutes les fenêtres (Win + Tab)", S.Mission, v => { S.Mission = v; Settings.Save(); dock.Listen(); }), Toggle("Finder à la place de l'Explorateur (Win + E)", S.MacFinder, v => { S.MacFinder = v; Explorer.Settle(S); Settings.Save(); Explorer.Watch(); _ = Apps.All(true); dock.Listen(); dock.Rescan(); dock.SettingsChanged(); }), Toggle("Voir un fichier en grand (Espace)", S.Glance, v => { S.Glance = v; Settings.Save(); dock.Listen(); })),
                !Assistant.Offered ? null : Group("Applications lancées en administrateur", Toggle("Assistant administrateur", Assistant.Wanted, async v => { await Assistant.Set(v); if (last == "keys" && IsVisible && Assistant.Wanted != v) Go("keys"); })),
                Group("Son", Toggle("Bulle du volume façon Mac", S.Loud, v => { S.Loud = v; Settings.Save(); dock.Listen(); }), Among("Son symbole", new[] { (0, "Auto"), (1, "Casque"), (2, "Haut-parleur") }, () => S.LoudIcon, v => { S.LoudIcon = v; Settings.Save(); })),
                Group("Écrans", Toggle("Luminosité (Maj + touches du volume)", S.LightKeys, v => { S.LightKeys = v; Settings.Save(); dock.Listen(); })),
                Group("Captures et copies", Toggle("Captures d'écran (Win + Maj + S)", S.Captures, v => { S.Captures = v; Settings.Save(); dock.Captures(); }),
                    Slide("Captures et vidéos affichées", 5, 60, S.ShotTime, v => { S.ShotTime = Math.Round(v); Settings.Save(); }, () => S.ShotTime + " s"), Toggle("Garder ce que je copie (Win + V)", S.Clips, v => { S.Clips = v; Settings.Save(); dock.KeepClips(); })));
        }

        /// <summary>Ce que coûtent la barre de Windows et les applications lancées avec le PC, avec un interrupteur pour chacune.</summary>
        UIElement Lighter()
        {
            var lines = new List<(TextBlock text, Func<Lighten.Cost> cost)>(); bool busy = false; int beats = 0;
            TextBlock Cost(Func<Lighten.Cost> cost) { var t = Ui.Text("Mesure…", 12, false, "Fg2"); lines.Add((t, cost)); return t; }
            var apps = Lighten.Startups(); var bar = Cost(() => Lighten.Only("explorer.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe", "ShellHost.exe"));
            var root = Ui.Stack(
                Group("Barre de Windows",
                    Toggle("Widgets (météo, actualités)", Lighten.Widgets, v => { if (!Lighten.SetWidgets(v)) Shell.Open("ms-settings:taskbar"); }, Cost(() => Lighten.Of("Widgets.exe", "WidgetBoard.exe", "WidgetService.exe"))),
                    Toggle("Images et actus dans la recherche", Lighten.Highlights, v => { if (!Lighten.SetHighlights(v)) Shell.Open("ms-settings:search-permissions"); }, Cost(() => Lighten.Of("SearchHost.exe"))),
                    Ui.Stack(Ui.Text("Barre, bureau et menu Démarrer", 13), bar.With(t => t.Margin = new Thickness(0, 2, 0, 0))).With(s => s.Margin = new Thickness(12, 11, 12, 11))),
                Group("Lancées avec le PC", apps.Select(a => (UIElement)Toggle(a.Name, a.On, v => Lighten.Set(a, v), Cost(() => Lighten.Of(a.Exe)))).Concat(new UIElement[] { Way("\uE713", "Toutes les applications au démarrage…", () => Shell.Open("ms-settings:startupapps"), Arrow()) }).ToArray()));
            async void Measure()
            {
                if (busy || beats++ % 2 != 0) return; busy = true;
                try { var r = await Task.Run(() => { Lighten.Measure(); return lines.Select(l => Lighten.Say(l.cost())).ToList(); }); for (int i = 0; i < r.Count; i++) lines[i].text.Text = r[i]; }
                catch (Exception e) { Log.Write("Mesure des programmes", e); }
                finally { busy = false; }
            }
            Measure(); Refresh += Measure; return root;
        }

        UIElement Saves()
        {
            void Ask(string path, string which) => Navigate(_ => Group("Remettre " + which + " ?", Line3("Le dock se relance avec ces réglages", null, new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Pill("Annuler", () => Go("backup")).With(b => b.Margin = new Thickness(0, 0, 8, 0)), Ui.Pill("Remettre", () => Backup.Restore(dock, path), "Accent").With(b => AutomationProperties.SetAutomationId(b, "set-restore")) } })));
            List<(string path, DateTime when)> kept; try { kept = Backup.Kept(); } catch (Exception e) { Log.Write("Copies des réglages", e); kept = new List<(string, DateTime)>(); }
            return Ui.Stack(Group(null, Way("\uE74E", "Enregistrer dans un fichier…", () => Backup.Save(dock, this), Arrow()), Way("\uE8E5", "Remettre depuis un fichier…", () => { if (Backup.Choose(this) is string f) Ask(f, "« " + System.IO.Path.GetFileNameWithoutExtension(f) + " »"); }, Arrow())),
                kept.Count == 0 ? null : Group("Copies automatiques", kept.Select(k => { var say = When.Say(k.when, DateTime.Now); return (UIElement)Line3(say, null, Ui.Pill("Remettre", () => Ask(k.path, "la copie : " + say.ToLower())).With(b => { b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(b, "Remettre " + say); })); }).ToArray()));
        }

        UIElement Update()
        {
            var b = Ui.Pill("Rechercher une mise à jour", () => Task.Run(() => dock.LookForUpdate(true)), "Accent"); b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(b, "set-check");             // En remplaçant l'autre, chacune garde les mêmes réglages.
            var which = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Focusable = false }; void Show() => which.Content = new Segments(new[] { "Normale", "Essai" }, Updater.Trial ? 1 : 0, async i => { if (i == 1 == Updater.Trial) return; IsEnabled = false; if (!await dock.Switch(i == 1)) { IsEnabled = true; Show(); } }, n => (n, "set-" + n.ToLower())); Show();
            return Group(null, Line3("Docks " + Updater.Say(Updater.Current), null, b), Line3("Version", null, which));
        }
    }
}
