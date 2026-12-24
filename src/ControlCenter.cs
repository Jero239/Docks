using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using RadioKind = global::Windows.Devices.Radios.RadioKind;

namespace Docks
{
    /// <summary>« Paramètres » : tout en un seul panneau, comme le Centre de contrôle du Mac. Un clic sur un titre ouvre le détail.</summary>
    static class ControlCenter
    {
        const double Width = 340;

        /// <summary>Éléments qu'on peut masquer dans les réglages.</summary>
        public static readonly (string id, string name)[] Optional =
        {
            ("modes", "Modes"), ("net", "Internet"), ("bt", "Bluetooth"), ("dnd", "Ne pas déranger"), ("awake", "Garder l'écran allumé"), ("screen", "Écran"),
            ("sound", "Son"), ("mixer", "Volume par appli"), ("perf", "Performances"), ("power", "Veille et arrêt"),
        };

        // Derniers états connus : le panneau s'ouvre rempli, puis se met à jour.
        static bool? wifi, bt; static bool mixerOpen; static List<Screen_> screens;

        public static UIElement Build(PanelWindow w, DockWindow dock)
        {
            bool Has(string id) => !Docks.Settings.Current.Hidden.Contains(id);
            void Go(Func<PanelWindow, UIElement> page) => w.Navigate(x => Page(x, "Paramètres", () => x.Navigate(y => Build(y, dock)), page));
            var root = new StackPanel { Width = Width };

            root.Children.Add(Top(w, Has, Go));
            if (Has("modes")) root.Children.Add(Card(Modes.Row(w, Go), 8));
            if (Has("screen")) root.Children.Add(Screens(w, Go));
            if (Has("sound")) root.Children.Add(Sound(w, Go));
            if (Docks.Music.Paneled) root.Children.Add(Music(w));
            if (Has("mixer")) root.Children.Add(Mixer(w));
            if (Has("perf")) root.Children.Add(Performance(w));

            var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 2, 0, 0) };
            var set = Foot("\uE713", "Réglages", "cc-settings", () => { w.Dismiss(); Prefs.Open(dock); }); DockPanel.SetDock(set, Dock.Right); foot.Children.Add(set);
            if (Has("power")) foot.Children.Add(Foot("\uE7E8", "Veille et arrêt", "cc-power", () => Go(x => Panels.PowerMenu(x, dock.Handle))));
            root.Children.Add(foot);
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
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
            var b = new Border { CornerRadius = new CornerRadius(Metric.Card), Padding = new Thickness(pad), Margin = new Thickness(0, 0, 0, 8), Child = c };
            b.SetResourceReference(Border.BackgroundProperty, "Card"); return b;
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
                if (IsLoaded && color != was) Anim.Pop(glyph); was = color; SetResourceReference(BackgroundProperty, color ?? "Fill");
                if (color == null) glyph.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); else glyph.Foreground = Brushes.White;
                AutomationProperties.SetItemStatus(this, color == null ? "désactivé" : "activé");
            }
        }

        static Button Link(string glyph, string text, string id, Action click) => Plain(Ui.Text(text, 12, false, "Fg2"), text, id, click);
        /// <summary>Les boutons du bas, en gélule.</summary>
        static Button Foot(string glyph, string text, string id, Action click)
        {
            var b = Ui.Pill("", click); b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ui.Glyph(glyph, 13).With(x => x.Margin = new Thickness(0, 0, 7, 0)), Ui.Text(text, 12) } }; AutomationProperties.SetName(b, text); AutomationProperties.SetAutomationId(b, id); return b;
        }
        static Button Plain(UIElement content, string name, string id, Action click)
        {
            var b = new Button { Content = content, Style = (Style)Application.Current.Resources["Row"], MinHeight = 28, Padding = new Thickness(6, 3, 6, 3) };
            AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); b.Click += (s, e) => click(); return b;
        }

        /// <summary>Titre de carte cliquable, avec un élément à droite.</summary>
        static DockPanel Header(string title, string id, Action open, UIElement tail)
        {
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(Ui.Text(title, 13, true)); t.Children.Add(Ui.Glyph("\uE76C", 9, "Fg2").With(g => g.Margin = new Thickness(5, 1, 0, 0)));
            var d = new DockPanel { LastChildFill = false, Margin = new Thickness(-6, -4, 0, 4) }; d.Children.Add(Plain(t, title, id, open));
            if (tail != null) { DockPanel.SetDock(tail, Dock.Right); d.Children.Add(tail); }
            return d;
        }

        // ------------------------------------------------------------------ Connexions et boutons

        static UIElement Top(PanelWindow w, Func<string, bool> has, Action<Func<PanelWindow, UIElement>> go)
        {
            Round rNet = null, rBt = null, rDnd = null, rMic = null, rAwake = null, rDark = null; TextBlock tNet = null, sNet = null, sBt = null, sDnd = null;
            var left = new StackPanel();
            Round Line(string glyph, string title, string id, Action toggle, Action open, out TextBlock head, out TextBlock sub)
            {
                var r = new Round(glyph, title, "cc-" + id, toggle); head = Ui.Text(title, 13, true); sub = Ui.Text("", 11, false, "Fg2");
                var b = Plain(Ui.Stack(head, sub), title + ", détails", "cc-" + id + "-open", open);
                left.Children.Add(new DockPanel { Margin = new Thickness(0, left.Children.Count > 0 ? 6 : 0, 0, 0) }.With(d => { d.Children.Add(r); d.Children.Add(b); }));
                return r;
            }
            void Net_() => go(Panels.Network);
            void Bt_() => go(Panels.Bluetooth);
            if (has("net")) rNet = Line("\uE701", "Wi-Fi", "net", () => { if (wifi == null || Net.Type == Net.Kind.Ethernet) Net_(); else Radio_(RadioKind.WiFi, wifi != true, rNet, sNet); }, Net_, out tNet, out sNet);
            if (has("bt")) rBt = Line("\uE702", "Bluetooth", "bt", () => { if (bt == null) Bt_(); else Radio_(RadioKind.Bluetooth, bt != true, rBt, sBt); }, Bt_, out _, out sBt);
            if (has("dnd")) rDnd = Line("\uE708", "Ne pas déranger", "dnd", Dnd_, Dnd_, out _, out sDnd);

            async void Radio_(RadioKind k, bool on, Round r, TextBlock sub)
            {
                r.IsEnabled = false; sub.Text = on ? "Activation…" : "Désactivation…";
                bool ok = await Radio.Set(k, on);
                r.IsEnabled = true;
                if (ok) await Read(); else sub.Text = "Refusé par Windows";
            }
            async void Dnd_()
            {
                bool want = !Dnd.Now;
                if (await Task.Run(() => Dnd.Set(want))) Show();
                else { w.Dismiss(); Shell.Open("ms-settings:notifications"); }
            }

            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Center };
            Round Small(string glyph, string label, string name, string id, Action click)
            {
                var r = new Round(glyph, name, "cc-" + id, click) { HorizontalAlignment = HorizontalAlignment.Center };
                var t = Ui.Text(label, 11); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 4);
                grid.Children.Add(Ui.Stack(r, t)); return r;
            }
            if (has("awake"))
            {
                rAwake = Small("\uEC32", "Éveillé", "Garder l'écran allumé", "awake", () => { Awake.Set(!Awake.Active); Show(); });
                rAwake.MouseRightButtonUp += (s, e) => { e.Handled = true; go(Durations); };
            }
            rMic = Small("\uE720", "Micro", "Micro", "mic", () => { Audio.MicMuted = !Audio.MicMuted; Show(); });
            rDark = Small("\uE793", "Sombre", "Mode sombre", "dark", () => { bool on = !Theme.Dark; Task.Run(() => Theme.SetDark(on)); });
            Small("\uE72E", "Verrouiller", "Verrouiller", "lock", () => { w.Dismiss(); Power.Lock(); });

            void Show()
            {
                if (rNet != null)
                {
                    bool cable = Net.Type == Net.Kind.Ethernet, air = Net.Type == Net.Kind.Wifi;
                    // Par câble, on annonce Ethernet ; l'interrupteur du Wi-Fi reste dans le détail.
                    tNet.Text = cable ? "Ethernet" : wifi == null && !air ? "Internet" : "Wi-Fi"; rNet.Glyph = cable || wifi == null && !air ? "\uE839" : "\uE701";
                    AutomationProperties.SetName(rNet, tNet.Text);
                    if (rNet.IsEnabled) sNet.Text = air ? Net.Name : cable ? (Net.Internet ? "Connecté" : "Sans internet") : wifi == false ? "Désactivé" : "Non connecté";
                    rNet.Active(air || cable ? "Accent" : null);
                }
                if (rBt != null) { if (rBt.IsEnabled) sBt.Text = bt == null ? "Absent" : bt == true ? "Activé" : "Désactivé"; rBt.Active(bt == true ? "Accent" : null); }
                if (rDnd != null) { sDnd.Text = Dnd.Now ? "Activé" : "Désactivé"; rDnd.Active(Dnd.Now ? "Indigo" : null); }
                rAwake?.Active(Awake.Active ? "Orange" : null);
                rMic.IsEnabled = Audio.HasMic; bool mic = rMic.IsEnabled && !Audio.MicMuted; rMic.Glyph = mic || !rMic.IsEnabled ? "\uE720" : "\uF781"; rMic.Active(mic ? "Accent" : null);
                rDark.Active(Theme.Dark ? "Accent" : null);
            }
            async Task Read()
            {
                var s = await Task.Run(async () => { Net.Refresh(); Dnd.Get(); return (wifi: await Radio.Get(RadioKind.WiFi), bt: await Radio.Get(RadioKind.Bluetooth)); });
                wifi = s.wifi; bt = s.bt; Show();
            }
            Show(); _ = Read(); int n = 0; w.Refresh += () => { if (++n % 4 == 0) _ = Read(); else Show(); };

            var g = new Grid();
            var a = Card(left); var z = Card(grid, 8);
            if (left.Children.Count == 0) { grid.Columns = 4; g.Children.Add(z); return g; }
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(z, 2); g.Children.Add(a); g.Children.Add(z); return g;
        }

        static UIElement Durations(PanelWindow w)
        {
            Button For(string t, double h) => Ui.Row(null, t, () => { Awake.Set(true, h > 0 ? TimeSpan.FromHours(h) : (TimeSpan?)null); w.Dismiss(); });
            return Ui.Stack(Ui.Title("Garder l'écran allumé"), For("Pendant 30 minutes", .5), For("Pendant 1 heure", 1), For("Pendant 2 heures", 2), For("Pendant 5 heures", 5), For("Sans limite", 0),
                Ui.Line(), Ui.Row(null, "Désactiver", () => { Awake.Set(false); w.Dismiss(); })).With(s => s.Width = 240);
        }

        // ------------------------------------------------------------------ Écrans

        static UIElement Screens(PanelWindow w, Action<Func<PanelWindow, UIElement>> go)
        {
            var list = new StackPanel();
            void Show()
            {
                list.Children.Clear();
                if (screens == null) { list.Children.Add(Ui.Text("Lecture de la luminosité…", 12, false, "Fg2")); return; }
                if (screens.Count == 0) list.Children.Add(Ui.Wrap("Luminosité non réglable. Active « DDC/CI » dans le menu de l'écran.").With(t => t.Margin = new Thickness(0)));
                foreach (var s in screens)
                {
                    var pct = Ui.Text("", 12, false, "Fg"); void P() => pct.Text = Math.Round(100.0 * (s.Value - s.Min) / (s.Max - s.Min)) + " %"; P();
                    var h = new DockPanel { Margin = new Thickness(0, list.Children.Count > 0 ? 8 : 0, 0, 4) }; DockPanel.SetDock(pct, Dock.Right); h.Children.Add(pct); h.Children.Add(Ui.Text(s.Name, 12));
                    list.Children.Add(h);
                    list.Children.Add(Ui.Before(Ui.Glyph("\uE706", 15).With(g => g.TextAlignment = TextAlignment.Center), Ui.Level("Luminosité " + s.Name, s.Min, s.Max, s.Value, v => { s.Value = (int)Math.Round(v); P(); Brightness.Set(s, s.Value); })));
                }
            }
            async void Load()
            {
                List<Screen_> l;
                try { l = await Brightness.Read(); } catch (Exception e) { Log.Write("Lecture de la luminosité", e); l = new List<Screen_>(); }
                if (list.IsMouseCaptureWithin) return; // un curseur est en train de bouger
                screens = l; Show();
            }
            int stamp = Brightness.Stamp; w.Refresh += () => { if (stamp == Brightness.Stamp) return; stamp = Brightness.Stamp; Load(); };
            Show(); Load();
            return Card(Ui.Stack(Header("Écrans", "cc-screen", () => go(Panels.Screen), Link(null, "Éclairage nocturne", "cc-night", () => { w.Dismiss(); Shell.Open("ms-settings:nightlight"); })), list));
        }

        // ------------------------------------------------------------------ Son

        static UIElement Sound(PanelWindow w, Action<Func<PanelWindow, UIElement>> go)
        {
            var pct = Ui.Text("", 12); var outs = new StackPanel { Margin = new Thickness(-6, 6, -6, -4) }; string key = null; bool self = false, open = false; Slider vol = null; Button mute = null; var sign = Ui.Glyph("", 15);
            vol = Ui.Level("Volume", 0, 1, Math.Max(0, Audio.Volume), v => { if (self) return; Audio.Volume = (float)v; if (Audio.Muted && v > 0) Audio.Muted = false; Update(); });
            mute = new Button { Content = sign, Style = (Style)Application.Current.Resources["Row"], MinHeight = 24, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(mute, "Couper le son"); AutomationProperties.SetAutomationId(mute, "cc-mute"); mute.Click += (s, e) => { Audio.Muted = !Audio.Muted; Update(); };
            void Update()
            {
                float v = Audio.Volume; bool cut = v < 0 || Audio.Muted;
                self = true; if (v >= 0 && !vol.IsMouseCaptureWithin) vol.Value = v; self = false;
                vol.IsEnabled = mute.IsEnabled = v >= 0; sign.Text = cut ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995";
                pct.Text = v < 0 ? "Aucune sortie" : cut ? "Coupé" : Math.Round(v * 100) + " %";
                var l = Audio.Outputs(); var k = string.Join("|", l.Select(o => o.Id + o.Name + o.Default)); if (k == key) return;
                key = k; outs.Children.Clear();
                outs.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed; if (l.Count == 0) return;
                // Repliée, la liste ne montre que la sortie utilisée ; en choisir une la replie.
                var list = new StackPanel(); var arrow = Ui.Glyph("", 10, "Fg2"); var cur = l.Find(o => o.Default) ?? l[0];
                Button head = null; head = Ui.Row(cur.Glyph, cur.Name, () => { open = !open; Fold(); }, arrow);
                AutomationProperties.SetName(head, "Sortie du son : " + cur.Name); AutomationProperties.SetAutomationId(head, "cc-outs");
                foreach (var o in l) list.Children.Add(Ui.Row(o.Glyph, o.Name, () => { open = false; Fold(); if (!o.Default) { Audio.SetOutput(o.Id); Update(); } }, o.Default ? Ui.Glyph("\uE73E", 13, "Link") : null));
                outs.Children.Add(head); outs.Children.Add(list); Fold();
                void Fold()
                {
                    list.Visibility = open ? Visibility.Visible : Visibility.Collapsed; arrow.Text = open ? "\uE70E" : "\uE70D";
                    ((TextBlock)((Grid)head.Content).Children[1]).Text = open ? "Choisir la sortie" : cur.Name;
                }
            }
            Update(); w.Refresh += Update;
            return Card(Ui.Stack(Header("Son", "cc-sound", () => go(Panels.Sound), pct), Ui.Before(mute, vol), outs));
        }

        static UIElement Music(PanelWindow w)
        {
            var host = new StackPanel(); var card = Card(host); card.Visibility = Visibility.Collapsed; Panels.NowPlaying(w, host, card); return card;
        }

        // ------------------------------------------------------------------ Volume par appli

        static UIElement Mixer(PanelWindow w)
        {
            var icons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var list = new StackPanel(); var arrow = Ui.Glyph("\uE70D", 10, "Fg2"); arrow.Margin = new Thickness(6, 0, 0, 0);
            var head = new DockPanel(); foreach (var e in new FrameworkElement[] { arrow, icons }) { DockPanel.SetDock(e, Dock.Right); head.Children.Add(e); }
            head.Children.Add(Ui.Text("Volume par appli", 13, true));
            var open = Plain(head, "Volume par appli", "cc-mixer", () => { mixerOpen = !mixerOpen; Fold(); }); open.Margin = new Thickness(-6, -4, -6, -4);
            var card = Card(Ui.Stack(open, list)); string key = null; bool self = false; var rows = new List<(string exe, Slider s, Button b)>(); int n = 0;
            void Fold() { list.Visibility = mixerOpen ? Visibility.Visible : Visibility.Collapsed; arrow.Text = mixerOpen ? "\uE70E" : "\uE70D"; }
            void Update()
            {
                var apps = Audio.Apps(); var k = string.Join("|", apps.Select(a => a.Exe));
                if (k != key)
                {
                    key = k; icons.Children.Clear(); list.Children.Clear(); rows.Clear(); int i = 0;
                    foreach (var a in apps)
                    {
                        if (i++ < 5) icons.Children.Add(AppIcon(a.Exe, 18).With(x => x.Margin = new Thickness(5, 0, 0, 0)));
                        var name = Apps.Describe(a.Exe) ?? System.IO.Path.GetFileNameWithoutExtension(a.Exe);
                        var s = Ui.Level("Volume de " + name, 0, 1, a.Volume, v => { if (!self) Audio.SetApp(a.Exe, (float)v, false); });
                        var b = new Button { Content = AppIcon(a.Exe, 24), Style = (Style)Application.Current.Resources["Row"], Width = 34, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(-4, 0, 8, 0) };
                        AutomationProperties.SetName(b, "Couper " + name); b.Click += (o, e) => { var c = Audio.Apps().FirstOrDefault(x => x.Exe == a.Exe); if (c != null) Audio.SetApp(a.Exe, c.Volume, !c.Muted); Update(); };
                        list.Children.Add(new DockPanel { Margin = new Thickness(0, 10, 0, 0) }.With(d => { d.Children.Add(b); d.Children.Add(Ui.Stack(Ui.Text(name, 12).With(t => t.Margin = new Thickness(0, 0, 0, 4)), s)); }));
                        rows.Add((a.Exe, s, b));
                    }
                    card.Visibility = apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                self = true;
                foreach (var (exe, s, b) in rows)
                {
                    var a = apps.First(x => x.Exe == exe); if (!s.IsMouseCaptureWithin) s.Value = a.Volume;
                    b.Opacity = a.Muted ? .4 : 1;
                }
                self = false;
            }
            Audio.ForgetApps(); Update(); Fold(); w.Refresh += () => { if (++n % 2 == 0) Update(); }; return card;
        }
        static Image AppIcon(string exe, double size)
        {
            var i = new Image { Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            async void Load() => i.Source = await Task.Run(() => Icons.Get(exe, 64));
            Load(); return i;
        }

        // ------------------------------------------------------------------ Performances

        static UIElement Performance(PanelWindow w)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            (TextBlock, Graph) Col(string label)
            {
                var v = Ui.Text("–", 15, true); var gr = new Graph { Height = 24, Margin = new Thickness(0, 6, 0, 0) };
                g.Children.Add(Ui.Stack(v, Ui.Text(label, 11, false, "Fg2"), gr).With(s => s.Margin = new Thickness(0, 0, g.Children.Count < 2 ? 10 : 0, 0))); return (v, gr);
            }
            var (tc, gc) = Col("Processeur"); var (tg, gg) = Col("Graphique"); var (tm, gm) = Col("Mémoire"); int seen = -1;
            void Update()
            {
                if (seen == Perf.Version) return; seen = Perf.Version;
                string Last(float[] a) => a.Length == 0 ? "–" : Math.Round(a[a.Length - 1] * 100) + " %";
                tc.Text = Last(Perf.Cpu); tg.Text = Last(Perf.Gpu) + (Perf.GpuTemp > 0 ? $"  {Perf.GpuTemp}°" : "");
                if (Perf.RamTotal > 0) tm.Text = $"{Math.Round(Perf.RamUsed)} / {Math.Round(Perf.RamTotal)} Go";
                gc.Values = Perf.Cpu; gg.Values = Perf.Gpu; gm.Values = Perf.Ram;
            }
            Update(); w.Refresh += Update;
            var b = Plain(g, "Performances, ouvrir le Gestionnaire des tâches", "cc-perf", () => { w.Dismiss(); Shell.Open("taskmgr.exe"); }); b.Margin = new Thickness(-6, -3, -6, -3);
            return Card(b);
        }

        /// <summary>Petite courbe remplie : verte, orange au-delà de 70 %, rouge au-delà de 85 %.</summary>
        internal class Graph : FrameworkElement
        {
            float[] values = new float[0]; public string Color;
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
