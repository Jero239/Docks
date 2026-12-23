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
    class Prefs : PanelWindow
    {
        static readonly (string id, string name, string glyph, string color, Func<Prefs, UIElement> page)[] sections =
        {
            ("look", "Apparence", "\uE790", "#0A84FF", p => p.Look()), ("dock", "Dock", "\uE90D", "#5E5CE6", p => p.TheDock()), ("main", "Docks principaux", "\uE75B", "#1E8E9E", p => p.Mains()), ("items", "Éléments affichés", "\uE7B3", "#8E8E93", p => p.Items()),
            ("widgets", "Widgets", "\uF246", "#FF9F0A", p => Widgets.Gallery(p)), ("weather", "Météo", "\uE753", "#32ADE6", p => p.Town()), ("music", "Musique", "\uE8D6", "#FF375F", p => p.Tune()), ("notifs", "Notifications", "\uEA8F", "#FF453A", p => p.Notices()),
            ("modes", "Modes", "\uE708", "#5856D6", p => p.TheModes()), ("keys", "Raccourcis et captures", "\uE765", "#6E7681", p => p.Keyboard_()), ("light", "Alléger Windows", "\uE945", "#30B158", p => p.Lighter()), ("update", "Mise à jour", "\uE896", "#0A84FF", p => p.Update()),
        };

        static Prefs open; static string last = "look";
        /// <summary>Ouvre la fenêtre, ou la ramène devant, sur cette rubrique ou la dernière consultée.</summary>
        public static void Open(DockWindow dock, string section = null)
        {
            if (open == null) { open = new Prefs(dock); open.Go(section ?? last); open.Appear(); return; }
            if (section != null) open.Go(section); if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal; Native.SetForegroundWindow(open.hwnd); open.Activate();
        }
        /// <summary>La fenêtre, pour que les docks du bas la montrent comme une application.</summary>
        public static IntPtr Shown => open?.hwnd ?? IntPtr.Zero;
        /// <summary>La rubrique affichée, si la fenêtre se voit.</summary>
        public static string Seen => open != null && open.WindowState != WindowState.Minimized ? last : null;
        /// <summary>Un réglage a changé ailleurs : la page est refaite.</summary>
        public static void Again(string section) { if (Seen == section) { open.still = true; open.Go(section); open.still = false; } }

        const double Head = 44, Round = 14; static Settings S => Settings.Current;
        readonly DockWindow dock; readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>(); readonly TextBlock title = Ui.Text("", 24, true); readonly ScrollViewer body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        readonly Border outer = new Border { CornerRadius = new CornerRadius(Round + 1), BorderThickness = new Thickness(1) }, inner = new Border { CornerRadius = new CornerRadius(Round), BorderThickness = new Thickness(1) }, side = new Border { Width = 252, BorderThickness = new Thickness(0, 0, 1, 0), CornerRadius = new CornerRadius(Round, 0, 0, Round) };
        Backdrop drop; IntPtr hwnd; bool moving, still;
        /// <summary>La rubrique choisie : un seul fond, qui glisse de l'une à l'autre.</summary>
        readonly Border glow = new Border { CornerRadius = new CornerRadius(8), Height = 40, VerticalAlignment = VerticalAlignment.Top, RenderTransform = new TranslateTransform() };

        Prefs(DockWindow dock) : base(true)
        {
            this.dock = dock; Title = "Réglages du dock"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; MinWidth = 860; MinHeight = 520; UseLayoutRounding = true; FontSize = 14; AutomationProperties.SetAutomationId(this, "prefs");
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg");

            var list = new StackPanel { Margin = new Thickness(12, 0, 12, 12) };
            foreach (var (id, name, glyph, color, _) in sections)
            {
                var badge = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), Child = Ui.Glyph(glyph, 14).With(g => g.Foreground = Brushes.White), Margin = new Thickness(0, 0, 11, 0) };
                var d = new DockPanel(); d.Children.Add(badge); d.Children.Add(Ui.Text(name, 14));
                var b = new Button { Content = d, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 8, 5), MinHeight = 40, Margin = new Thickness(0, 0, 0, 2) }; AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, "set-" + id);
                b.Click += (s, e) => Go(id); tabs[id] = b; list.Children.Add(b);
            }
            glow.SetResourceReference(Border.BackgroundProperty, "FillHover"); glow.Margin = new Thickness(12, 0, 12, 0); var both = new Grid(); both.Children.Add(glow); both.Children.Add(list);
            var bar = new DockPanel(); var top = Ui.Text("Réglages", 17, true); top.Margin = new Thickness(22, 15, 12, 14); DockPanel.SetDock(top, System.Windows.Controls.Dock.Top); bar.Children.Add(top); bar.Children.Add(new ScrollViewer { Content = both, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            Loaded += (s, e) => Glow(false); side.Child = bar; side.SetResourceReference(Border.BackgroundProperty, "Card"); side.SetResourceReference(Border.BorderBrushProperty, "Sep");

            var win = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0) };
            foreach (var (glyph, what, id, act) in new (string, string, string, Action)[] { ("\uE921", "Réduire", "set-min", () => WindowState = WindowState.Minimized), ("\uE922", "Agrandir", "set-max", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), ("\uE8BB", "Fermer", "set-close", Close) })
            { var b = Ui.Icon(glyph, what, act, 10); b.Focusable = false; b.MinHeight = 28; b.Width = 38; AutomationProperties.SetAutomationId(b, id); WindowChrome.SetIsHitTestVisibleInChrome(b, true); win.Children.Add(b); }

            title.Margin = new Thickness(36, 26, 140, 10); AutomationProperties.SetAutomationId(title, "set-title"); var main = new DockPanel(); DockPanel.SetDock(title, System.Windows.Controls.Dock.Top); main.Children.Add(title); main.Children.Add(body);
            var root = new DockPanel(); root.Children.Add(side); var right = new Grid(); right.Children.Add(main); right.Children.Add(win); root.Children.Add(right);
            inner.Child = root; inner.SetResourceReference(Border.BackgroundProperty, "PageTint"); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke"); outer.Child = inner; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = Head, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
            StateChanged += (s, e) =>
            {
                bool full = WindowState == WindowState.Maximized; outer.CornerRadius = new CornerRadius(full ? 0 : Round + 1); inner.CornerRadius = new CornerRadius(full ? 0 : Round); side.CornerRadius = new CornerRadius(full ? 0 : Round, 0, 0, full ? 0 : Round);
                if (WindowState != WindowState.Minimized && S.PrefsFull != full) { S.PrefsFull = full; Settings.Save(); } Beat(WindowState != WindowState.Minimized); Under();
            };
            Closed += (s, e) => { Beat(false); open = null; Widgets.Cover(this, null); drop?.Show(false); drop?.Dispose(); drop = null; };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        }

        void Appear()
        {
            hwnd = new WindowInteropHelper(this).EnsureHandle(); int square = 1; Native.DwmSetWindowAttribute(hwnd, 33 /*coins : les nôtres*/, ref square, 4); HwndSource.FromHwnd(hwnd).AddHook(Hook);
            drop = new Backdrop(hwnd); new WindowInteropHelper(this).Owner = drop.Hwnd;
            var a = dock.Screen.WorkingArea; Native.SetWindowPos(hwnd, IntPtr.Zero, a.Left + 60, a.Top + 60, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); double k = Native.GetDpiForWindow(hwnd) / 96.0; // d'abord sur le bon écran, pour prendre sa mise à l'échelle
            int w = (int)Math.Min(a.Width * .92, 1120 * k), h = (int)Math.Min(a.Height * .92, 780 * k); Native.SetWindowPos(hwnd, IntPtr.Zero, a.Left + (a.Width - w) / 2, a.Top + (a.Height - h) / 2, w, h, Native.SWP_NOACTIVATE | 4);
            if (S.PrefsFull) WindowState = WindowState.Maximized; Opacity = Anim.On ? 0 : 1; Show(); Under(); Native.SetForegroundWindow(hwnd); Activate(); Beat(true);
            if (Anim.On) { drop.FadeIn(180); BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(180))); Anim.Cascade(((ScrollViewer)((DockPanel)side.Child).Children[1]).Content is Grid g ? g.Children[1] : null, -14, 0); }
        }
        /// <summary>Garde le flou juste sous la fenêtre, et efface les widgets qu'elle recouvre.</summary>
        void Under()
        {
            if (drop == null || moving) return; moving = true;
            try
            {
                bool seen = IsVisible && WindowState != WindowState.Minimized; drop.Show(seen); if (!seen) { Widgets.Cover(this, null); return; }
                Native.GetWindowRect(hwnd, out var r); double k = Native.GetDpiForWindow(hwnd) / 96.0, edge = WindowState == WindowState.Maximized ? 0 : k;
                drop.Place(r); drop.SetShape(edge, edge, r.Width - 2 * edge, r.Height - 2 * edge, edge == 0 ? 0 : Round * k); Widgets.Cover(this, new System.Drawing.Rectangle(r.Left, r.Top, r.Width, r.Height));
            }
            finally { moving = false; }
        }
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m == 0x47 /*WM_WINDOWPOSCHANGED*/) Under();
            if (m == 0x24 /*WM_GETMINMAXINFO*/)
            {
                // Sans bordure de Windows, une fenêtre agrandie couvrirait la barre des tâches et le dock.
                var s = WinForms.Screen.FromHandle(h); int[] v = { s.WorkingArea.Width, s.WorkingArea.Height, s.WorkingArea.Left - s.Bounds.Left, s.WorkingArea.Top - s.Bounds.Top };
                for (int i = 0; i < 4; i++) Marshal.WriteInt32(l, 8 + 4 * i, v[i]);
            }
            return IntPtr.Zero;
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
            var b = tabs[last]; double y = b.TranslatePoint(new Point(), (UIElement)glow.Parent).Y; glow.Height = Math.Max(40, b.ActualHeight); var at = (TranslateTransform)glow.RenderTransform;
            if (slide && Anim.On) at.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(y, TimeSpan.FromMilliseconds(320)) { EasingFunction = Anim.Out }); else { at.BeginAnimation(TranslateTransform.YProperty, null); at.Y = y; }
        }
        // Les pages partagées avec les panneaux se servent de ceci ; ici, rien ne se ferme quand on ouvre autre chose.
        public override void Navigate(Func<PanelWindow, UIElement> build) { Forget(); Replace(build(this)); body.ScrollToTop(); }
        public override void Replace(UIElement content) { var page = new Border { Child = content, MaxWidth = 860, Margin = new Thickness(36, 6, 30, 30), HorizontalAlignment = HorizontalAlignment.Stretch }; body.Content = page; if (!still) Anim.Enter(page, 0, 14); }
        public override void Dismiss() { }

        // ------------------------------------------------------------------ Briques

        static UIElement Group(string head, params UIElement[] rows)
        {
            var s = new StackPanel(); foreach (var r in rows.Where(r => r != null)) { if (s.Children.Count > 0) s.Children.Add(Ui.Line().With(l => { l.Margin = new Thickness(16, 0, 16, 0); l.Opacity = .55; })); s.Children.Add(r); }
            var card = new Border { CornerRadius = new CornerRadius(14), Child = s, Padding = new Thickness(4) }; card.SetResourceReference(Border.BackgroundProperty, "Card");
            var g = Ui.Stack(head == null ? null : Ui.Text(head, 14, true, "Fg2").With(t => t.Margin = new Thickness(16, 0, 16, 8)), card); g.Margin = new Thickness(0, 0, 0, 24); return g;
        }
        static UIElement Twin(UIElement a, UIElement b)
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) }); g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b); return g;
        }
        static readonly Thickness Pad = new Thickness(8, 0, 8, 0);
        static CheckBox Toggle(string text, bool on, Action<bool> set, TextBlock under = null)
        {
            var c = Ui.Switch(text, on, set); c.MinHeight = under == null ? 50 : 60; c.Margin = new Thickness(4, 0, 4, 0); var t = Ui.Text(text, 14); c.Content = under == null ? t : (UIElement)Ui.Stack(t, under.With(u => { u.FontSize = 12; u.Margin = new Thickness(0, 2, 0, 0); })); return c;
        }
        static Grid Line3(string text, UIElement middle, UIElement end)
        {
            var g = new Grid { MinHeight = 56, Margin = new Thickness(12, 0, 12, 0) }; foreach (var w in new[] { new GridLength(230), new GridLength(1, GridUnitType.Star), GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            g.Children.Add(Ui.Text(text, 14)); if (middle != null) { Grid.SetColumn(middle, 1); g.Children.Add(middle); } if (end != null) { Grid.SetColumn(end, 2); g.Children.Add(end); } return g;
        }
        /// <summary>Le nom, un long curseur, et sa valeur.</summary>
        static Grid Slide(string text, double min, double max, double v, Action<double> set, Func<string> say, bool can = true)
        {
            var value = Ui.Text(say(), 14, true); value.Width = 64; value.TextAlignment = TextAlignment.Right; var s = Ui.Slider(text, min, max, v, x => { set(x); value.Text = say(); }); s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(0); s.IsEnabled = can; s.Opacity = can ? 1 : .4; return Line3(text, s, value);
        }
        static Button Way(string glyph, string text, Action click, UIElement tail = null, string color = "Fg") { var b = Ui.Row(glyph, text, click, tail, color); b.MinHeight = 48; b.Padding = new Thickness(12, 4, 12, 4); ((TextBlock)((Grid)b.Content).Children[glyph == null ? 0 : 1]).FontSize = 14; return b; }
        static UIElement Arrow() => Ui.Glyph("\uE76C", 11, "Fg2");
        /// <summary>Une liste où un seul choix est coché.</summary>
        static UIElement Choose<T>(string head, IEnumerable<(T value, string glyph, string name)> all, Func<T> get, Action<T> set)
        {
            var host = new Border(); void Fill() => host.Child = Group(head, all.Select(x => { bool on = Equals(get(), x.value); return (UIElement)Way(x.glyph, x.name, () => { set(x.value); Fill(); }, on ? Ui.Glyph("\uE73E", 15, "Accent") : null).With(b => AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé")); }).ToArray()); Fill(); return host;
        }
        /// <summary>Un choix parmi quelques mots, sur une seule ligne.</summary>
        static UIElement Among<T>(string text, (T value, string name)[] all, Func<T> get, Action<T> set)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; Fill(); return Line3(text, row, null);
            void Fill() { row.Children.Clear(); foreach (var (v, name) in all) row.Children.Add(Ui.Pill(name, () => { set(v); Fill(); }, Equals(get(), v) ? "Accent" : null).With(b => { b.Margin = new Thickness(6, 0, 0, 0); b.MinWidth = 64; AutomationProperties.SetName(b, text + " : " + name); })); }
        }

        // ------------------------------------------------------------------ Rubriques

        UIElement Look() => Ui.Stack(
            Group(null,
                Slide("Taille des icônes", 28, 80, S.IconSize, v => { S.IconSize = Math.Round(v); dock.SettingsChanged(); }, () => S.IconSize + " px"),
                Slide("Agrandissement au survol", 1, 2.2, S.Zoom, v => { S.Zoom = Math.Round(v, 2); dock.SettingsChanged(); }, () => "× " + S.Zoom.ToString("0.0", Day.French))),
            Group("Verre",
                Slide("Opacité du fond", 0, 1, Theme.Opacity, v => { S.Opacity = Math.Round(v, 2); Theme.Glass(); dock.SettingsChanged(); }, () => Math.Round(Theme.Opacity * 100) + " %"),
                Slide("Flou", 0, 1, S.Blur, v => { S.Blur = Math.Round(v, 2); Theme.Glass(); dock.SettingsChanged(); Backdrop.Follow(); }, () => Theme.CanBlur ? Math.Round(S.Blur * 100) + " %" : "–", Theme.CanBlur),
                Theme.CanBlur ? null : Theme.Transparency ? (UIElement)Ui.Text("Flou indisponible avec cette carte graphique", 13, false, "Fg2").With(t => t.Margin = new Thickness(12, 14, 12, 14)) : Way("\uE790", "Le flou demande les « Effets de transparence » de Windows", () => Shell.Open("ms-settings:colors"), Arrow())),
            Group("Style",
                Toggle("Mode sombre", Theme.Dark, v => Theme.SetDark(v)),
                Toggle("Fond derrière les icônes", S.Plates, v => { S.Plates = v; Settings.Save(); dock.IconsChanged(); })));

        UIElement TheDock()
        {
            var root = new StackPanel(); void Apply() => dock.SettingsChanged();
            root.Children.Add(Group("Comportement", Toggle("Ouvrir au démarrage de Windows", Settings.AutoStart, v => Settings.AutoStart = v), Toggle("Masquer automatiquement", S.AutoHide, v => { S.AutoHide = v; Apply(); }), Toggle("Garder l'espace libre sous le dock", S.Reserve, v => { S.Reserve = v; Apply(); })));
            root.Children.Add(Group("Applications", Toggle("Montrer les applications ouvertes", S.ShowRunning, v => { S.ShowRunning = v; Apply(); }), Toggle("Aperçu des fenêtres au survol", S.Peek, v => { S.Peek = v; Settings.Save(); }), Toggle("Pas de doublon dans la barre Windows", S.ClearTaskbar, v => { S.ClearTaskbar = v; Settings.Save(); dock.Listen(); dock.ClearTaskbar(); })));
            var screens = WinForms.Screen.AllScreens;
            if (screens.Length > 1) root.Children.Add(Choose("Afficher sur", screens.Select((s, i) => (s.DeviceName, "\uE7F4", $"Écran {i + 1} ({s.Bounds.Width} × {s.Bounds.Height})" + (s.Primary ? ", principal" : ""))).ToList(), () => dock.Screen.DeviceName, v => { S.Monitor = v; Apply(); }));
            if (S.HiddenApps.Count > 0) root.Children.Add(Group("Applications retirées du dock", S.HiddenApps.Select(f => (UIElement)Line3(f.Name, null, Ui.Pill("Remettre", () => { dock.Unhide(f); Go("dock"); }).With(b => { b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(b, "Remettre " + f.Name); }))).ToArray()));
            if (S.Order != null) root.Children.Add(Group(null, Way("\uE72C", "Remettre l'ordre de départ", () => { dock.ResetOrder(); Go("dock"); })));
            return root;
        }

        UIElement Mains() => Ui.Stack(
            Group(null, Toggle("Remplacer la barre de Windows", MainDocks.Wanted, MainDocks.Set)),
            !MainDocks.Wanted ? null : Group(null,
                Slide("Taille des icônes", 28, 80, S.MainSize, v => { S.MainSize = Math.Round(v); Settings.Save(); MainDocks.Sync(); }, () => S.MainSize + " px"),
                Toggle("Masquer automatiquement", S.MainHide, v => { S.MainHide = v; Settings.Save(); MainDocks.Sync(); MainDocks.Rest(); })),
            !MainDocks.Wanted || !(S.MainPins?.Count > 0) ? null : Group("Applications épinglées", S.MainPins.Select(f => (UIElement)Line3(f.Name, null, Ui.Pill("Retirer", () => { MainDocks.Unpin(f); Go("main"); }).With(b => { b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(b, "Retirer " + f.Name); }))).ToArray()));

        UIElement Items()
        {
            UIElement List(string head, (string id, string name)[] all) => Group(head, all.Select(x => (UIElement)Toggle(x.name, !S.Hidden.Contains(x.id), v => { S.Hidden.Remove(x.id); if (!v) S.Hidden.Add(x.id); dock.SettingsChanged(); })).ToArray());
            return Twin(List("Dans le dock", DockWindow.Optional.Where(x => x.id != "clock" || !MainDocks.Wanted).ToArray()), List("Dans Paramètres", ControlCenter.Optional));
        }

        UIElement Town()
        {
            var c = (StackPanel)Day.Cities(this, _ => Town()); c.Width = double.NaN; c.Margin = new Thickness(12, 8, 12, 8); var now = Ui.Text("", 16, true); void Show() => now.Text = Weather.Now == null ? "" : Weather.Degrees(Weather.Now.Temp); Show(); Refresh += Show;
            return Ui.Stack(S.City == null ? null : Group("Ma ville", Line3(S.City.Name, null, now), Way("\uE711", "Ne plus afficher la météo", () => { S.City = null; Settings.Save(); _ = Weather.Refresh(); Go("weather"); })), Group(S.City == null ? null : "Changer", c));
        }

        UIElement Tune() => Choose("Musique en cours", new[] { (Music.InDock, "\uE90D", "Dans le dock"), (Music.InSettings, "\uE9E9", "Dans Paramètres"), (Music.Both, "\uE8D6", "Les deux"), (Music.Nowhere, "\uE711", "Nulle part") }, () => S.Music, v => { S.Music = v; Settings.Save(); dock.MusicChanged(); });

        UIElement Notices()
        {
            var windows = new Border(); void Fill() => windows.Child = Ui.Stack(Choose("Notifications de Windows", new[] { (WindowsToasts.Restyle, "\uE790", "Dans le style du dock"), (WindowsToasts.Move, "\uE8AD", "Celles de Windows, en haut à droite"), (WindowsToasts.Leave, "\uE711", "Ne pas y toucher") }, () => S.WindowsToasts, v => { S.WindowsToasts = v; Settings.Save(); dock.WindowsToastsChanged(); Fill(); }),
                S.WindowsToasts == WindowsToasts.Restyle && !WindowsToasts.Allowed ? Group(null, Way("\uE72E", "Autoriser le dock à lire les notifications", () => Shell.Open("ms-settings:privacy-notifications"), Arrow())) : null); Fill();
            return Ui.Stack(Group("Alertes du dock", DockWindow.Notices.Select(x => (UIElement)Toggle(x.name, !S.Muted.Contains(x.id), v => { S.Muted.Remove(x.id); if (!v) S.Muted.Add(x.id); Settings.Save(); })).ToArray()), windows,
                Group(null, Way("\uEA8F", "Voir un exemple", () => dock.Notify(() => new BatteryRing(46).With(x => x.Update()), "Batterie de la souris faible", "Exemple : voilà à quoi ressemble l'alerte à 20 %."))));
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
                    int me = i++; bool on = me == mode; var g = Ui.Glyph(m.Glyph, 22); var t = Ui.Text(m.Name, 14, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); if (on) g.Foreground = t.Foreground = Brushes.White;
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
            return Ui.Stack(Group(null, Line3("Nom", name, null), Among("Ne pas déranger", yes, () => m.Dnd, v => { m.Dnd = v; Settings.Save(); }), Among("Écran toujours allumé", yes, () => m.Awake, v => { m.Awake = v; Settings.Save(); }), Amount("Volume", () => m.Volume, v => m.Volume = v), Amount("Luminosité", () => m.Light, v => m.Light = v)),
                Choose("Sortie du son", outs, () => m.Output, v => { m.Output = v; m.OutputName = outs.First(o => o.Id == v).Item3; Settings.Save(); }));
            UIElement Amount(string text, Func<int?> get, Action<int?> set)
            {
                double kept = get() ?? 50; var slide = Slide("Niveau", 0, 100, kept, v => { kept = v; if (get() == null) return; set((int)Math.Round(v)); Settings.Save(); }, () => Math.Round(kept) + " %"); slide.Visibility = get() == null ? Visibility.Collapsed : Visibility.Visible;
                return Ui.Stack(Toggle(text, get() != null, on => { set(on ? (int)Math.Round(kept) : (int?)null); Settings.Save(); slide.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }), slide);
            }
        }

        UIElement Keyboard_()
        {
            UIElement Key_(string glyph, string name, Func<(int, int)> get, Action<int, int> set, Func<bool> taken) { var b = (Button)Panels.Shortcut(dock, glyph, name, get, set, taken); b.MinHeight = 48; b.Padding = new Thickness(12, 4, 12, 4); ((TextBlock)((Grid)b.Content).Children[1]).FontSize = 14; return b; }
            return Ui.Stack(
                Group("Raccourcis clavier", Key_("\uE713", "Raccourci Paramètres", () => (S.HotkeyMods, S.HotkeyKey), (m, k) => { S.HotkeyMods = m; S.HotkeyKey = k; }, () => dock.HotkeyTaken), Key_("\uE721", "Recherche", () => (S.SearchMods, S.SearchKey), (m, k) => { S.SearchMods = m; S.SearchKey = k; }, () => dock.SearchTaken)),
                Group("Captures et copies", Toggle("Captures d'écran (Win + Maj + S)", S.Captures, v => { S.Captures = v; Settings.Save(); dock.Captures(); }), Toggle("Garder ce que je copie (Win + V)", S.Clips, v => { S.Clips = v; Settings.Save(); dock.KeepClips(); })));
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
                    Ui.Stack(Ui.Text("Barre, bureau et menu Démarrer", 14), bar.With(t => t.Margin = new Thickness(0, 2, 0, 0))).With(s => s.Margin = new Thickness(12, 11, 12, 11))),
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

        UIElement Update()
        {
            var b = Ui.Pill("Rechercher une mise à jour", () => Task.Run(() => dock.LookForUpdate(true)), "Accent"); b.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(b, "set-check"); return Group(null, Line3("Docks " + Updater.Current.ToString(3), null, b));
        }
    }
}
