using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using global::Windows.Devices.WiFi;
using global::Windows.Networking.Connectivity;
using RadioKind = global::Windows.Devices.Radios.RadioKind;

namespace Docks
{
    static class Panels
    {
        const string Settings_ = "\uE713", Check = "\uE73E";

        // ------------------------------------------------------------------ Son

        public static UIElement Sound(PanelWindow w)
        {
            var root = new StackPanel { Width = Ui.Wide };
            var pct = Ui.Text("", 13, false, "Fg2"); pct.Margin = new Thickness(0, 0, 8, 0);
            var head = new DockPanel(); DockPanel.SetDock(pct, Dock.Right); head.Children.Add(pct); head.Children.Add(Ui.Title("Son"));
            root.Children.Add(head);

            bool self = false;
            Slider vol = null; CheckBox mute = null, mic = null; var outs = new StackPanel(); string outKey = null;
            if (Audio.Volume < 0) root.Children.Add(Ui.Wrap("Aucune sortie audio détectée."));
            else
            {
                vol = Ui.Slider("Volume", 0, 1, Audio.Volume, v => { if (self) return; Audio.Volume = (float)v; if (Audio.Muted && v > 0) Audio.Muted = false; Update(); });
                mute = Ui.Switch("Couper le son", Audio.Muted, on => { Audio.Muted = on; });
                root.Children.Add(vol); root.Children.Add(mute);
            }
            if (Audio.HasMic) root.Children.Add(mic = Ui.Switch("Couper le micro", Audio.MicMuted, on => Audio.MicMuted = on));

            root.Children.Add(outs);
            var media = new StackPanel(); root.Children.Add(media);
            root.Children.Add(Ui.Line());
            root.Children.Add(Ui.Row(Settings_, "Réglages du son…", () => { w.Dismiss(); Shell.Open("ms-settings:sound"); }));

            void Update()
            {
                self = true;
                float v = Audio.Volume;
                if (vol != null && v >= 0) { if (!vol.IsMouseCaptureWithin) vol.Value = v; pct.Text = Math.Round(v * 100) + " %"; mute.IsChecked = Audio.Muted; }
                if (mic != null) mic.IsChecked = Audio.MicMuted;
                self = false;
                var list = Audio.Outputs(); var key = string.Join("|", list.Select(o => o.Id + o.Default));
                if (key == outKey) return;
                outKey = key; outs.Children.Clear();
                if (list.Count > 0) outs.Children.Add(Ui.Head("Sortie"));
                foreach (var o in list)
                    outs.Children.Add(Ui.Row(o.Default ? Check : "\uE7F5", o.Name, () => { Audio.SetOutput(o.Id); Update(); }, null, o.Default ? "Accent" : "Fg"));
            }
            Update(); w.Refresh += Update; NowPlaying(w, media);
            return root;
        }

        /// <param name="card">Carte du panneau principal : présentation sur une ligne, cachée quand rien ne joue.</param>
        public static void NowPlaying(PanelWindow w, StackPanel host, FrameworkElement card = null)
        {
            Track shown = null;
            async void Update()
            {
                var t = await Docks.Music.Read(); if (t == shown) return; shown = t; host.Children.Clear();
                if (card != null) card.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
                if (t == null) return;
                var pic = Docks.Music.Picture(t, card != null ? 40 : 48, 8); pic.Margin = new Thickness(0, 0, 10, 0); var bar = Docks.Music.Buttons(t);
                var texts = Ui.Stack(Ui.Text(t.Title, 13, true), Ui.Text(t.Artist, 12, false, "Fg2")); texts.VerticalAlignment = VerticalAlignment.Center;
                var top = new DockPanel(); if (card != null) { DockPanel.SetDock(bar, Dock.Right); top.Children.Add(bar); } else top.Margin = new Thickness(8, 8, 8, 4);
                top.Children.Add(pic); top.Children.Add(texts);
                if (card == null) host.Children.Add(Ui.Head("À l'écoute")); host.Children.Add(top); if (card == null) host.Children.Add(bar);
            }
            Update(); w.Refresh += Update;
        }

        // ------------------------------------------------------------------ Internet

        public static UIElement Network(PanelWindow w)
        {
            var root = new StackPanel { Width = Ui.Wide };
            root.Children.Add(Ui.Title("Internet"));
            var status = new StackPanel(); root.Children.Add(status);
            var wifi = new StackPanel(); root.Children.Add(wifi);
            root.Children.Add(Ui.Line());
            root.Children.Add(Ui.Row(Settings_, "Réglages réseau…", () => { w.Dismiss(); Shell.Open("ms-settings:network"); }));

            string key = null;
            void Status()
            {
                Net.Refresh();
                if (key == Net.Label + Net.Glyph) return; key = Net.Label + Net.Glyph;
                status.Children.Clear();
                var ip = Net.Type == Net.Kind.None ? null : NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString();
                var tx = Ui.Stack(Ui.Text(Net.Type == Net.Kind.None ? "Non connecté" : Net.Name, 13, true),
                    Ui.Text(Net.Type == Net.Kind.None ? "Aucun réseau" : (Net.Type == Net.Kind.Wifi ? "Wi-Fi" : "Ethernet") + (Net.Internet ? "" : ", sans internet") + (ip != null ? "  ·  " + ip : ""), 12, false, "Fg2"));
                var g = Ui.Glyph(Net.Glyph, 20, Net.Internet ? "Accent" : "Fg2"); g.Margin = new Thickness(0, 0, 12, 0);
                status.Children.Add(new DockPanel { Margin = new Thickness(8, 2, 8, 6) }.With(d => { d.Children.Add(g); d.Children.Add(tx); }));
            }
            Status(); int n_ = 0; w.Refresh += () => { if (n_++ % 4 == 0) Status(); };
            Wifi(w, wifi);
            return root;
        }

        static async void Wifi(PanelWindow w, StackPanel host)
        {
            var on = await Radio.Get(RadioKind.WiFi);
            if (on == null) return; // PC sans Wi-Fi
            var sw = Ui.Switch("Wi-Fi", on.Value, null_ => { }, true); var list = new StackPanel();
            host.Children.Add(Ui.Line()); host.Children.Add(sw); host.Children.Add(list);
            sw.Click += async (s, e) =>
            {
                bool want = sw.IsChecked == true; sw.IsEnabled = false;
                if (!await Radio.Set(RadioKind.WiFi, want)) { sw.IsChecked = !want; Fail(list, "Windows a refusé le changement."); }
                sw.IsEnabled = true;
                if (sw.IsChecked == true) { await Task.Delay(1500); await Scan(); } else list.Children.Clear();
            };
            if (on == true) await Scan();

            async Task Scan()
            {
                list.Children.Clear(); list.Children.Add(Ui.Wrap("Recherche des réseaux…"));
                try
                {
                    if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed) { Fallback("Windows bloque la liste des réseaux (Confidentialité › Localisation)."); return; }
                    var ad = (await WiFiAdapter.FindAllAdaptersAsync()).FirstOrDefault();
                    if (ad == null) { Fallback("Carte Wi-Fi introuvable."); return; }
                    await ad.ScanAsync();
                    var current = (await ad.NetworkAdapter.GetConnectedProfileAsync())?.ProfileName;
                    var saved = new HashSet<string>((await NetworkInformation.FindConnectionProfilesAsync(new ConnectionProfileFilter { IsWlanConnectionProfile = true })).Select(p => p.ProfileName));
                    var nets = ad.NetworkReport.AvailableNetworks.Where(n => !string.IsNullOrEmpty(n.Ssid)).GroupBy(n => n.Ssid)
                        .Select(g => g.OrderByDescending(n => n.NetworkRssiInDecibelMilliwatts).First())
                        .OrderByDescending(n => n.Ssid == current).ThenByDescending(n => saved.Contains(n.Ssid)).ThenByDescending(n => n.NetworkRssiInDecibelMilliwatts).Take(8).ToList();
                    list.Children.Clear();
                    foreach (var n in nets)
                    {
                        bool open = n.SecuritySettings.NetworkAuthenticationType == NetworkAuthenticationType.Open80211, cur = n.Ssid == current;
                        var slot = new StackPanel();
                        var tail = open ? null : Ui.Glyph("\uE72E", 11, "Fg2");
                        slot.Children.Add(Ui.Row(cur ? Check : n.SignalBars >= 4 ? "\uE701" : n.SignalBars == 3 ? "\uE874" : n.SignalBars == 2 ? "\uE873" : "\uE872", n.Ssid, () =>
                        {
                            if (cur) return;
                            // Un nom de réseau vient de l'extérieur : jamais de guillemet dans une ligne de commande.
                            if (saved.Contains(n.Ssid) && !n.Ssid.Contains("\"")) { Shell.Hidden("netsh", $"wlan connect name=\"{n.Ssid}\""); w.Dismiss(); }
                            else if (open) Join(ad, n, null, slot);
                            else AskPassword(ad, n, slot);
                        }, tail, cur ? "Accent" : "Fg"));
                        list.Children.Add(slot);
                    }
                    if (nets.Count == 0) list.Children.Add(Ui.Wrap("Aucun réseau à portée."));
                }
                catch (Exception e) { Log.Write("Réseaux Wi-Fi", e); Fallback("Liste des réseaux indisponible."); }
            }
            void Fallback(string why)
            {
                list.Children.Clear(); list.Children.Add(Ui.Wrap(why));
                list.Children.Add(Ui.Row("\uE701", "Ouvrir la liste de Windows…", () => { w.Dismiss(); Shell.Open("ms-availablenetworks:"); }));
            }
            void AskPassword(WiFiAdapter ad, WiFiAvailableNetwork n, StackPanel slot)
            {
                if (slot.Children.Count > 1) return;
                var box = new PasswordBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(8, 4, 8, 4) };
                AutomationProperties.SetName(box, "Mot de passe de " + n.Ssid);
                void Go() { if (box.Password.Length > 0) Join(ad, n, box.Password, slot); }
                box.KeyDown += (s, e) => { if (e.Key == Key.Enter) Go(); };
                slot.Children.Add(Ui.Wrap("Mot de passe du réseau")); slot.Children.Add(box);
                slot.Children.Add(Ui.Pill("Se connecter", Go, "Accent").With(b => b.Margin = new Thickness(8, 2, 8, 8)));
                box.Focus();
            }
            async void Join(WiFiAdapter ad, WiFiAvailableNetwork n, string pass, StackPanel slot)
            {
                slot.IsEnabled = false;
                try
                {
                    var r = pass == null ? await ad.ConnectAsync(n, WiFiReconnectionKind.Automatic)
                        : await ad.ConnectAsync(n, WiFiReconnectionKind.Automatic, new global::Windows.Security.Credentials.PasswordCredential { Password = pass });
                    if (r.ConnectionStatus == WiFiConnectionStatus.Success) { await Scan(); return; }
                    Fail(slot, r.ConnectionStatus == WiFiConnectionStatus.InvalidCredential ? "Mot de passe incorrect." : "Connexion impossible. Réessaie plus près de la box.");
                }
                catch (Exception e) { Log.Write("Connexion Wi-Fi", e); Fail(slot, "Connexion impossible."); }
                slot.IsEnabled = true;
            }
        }
        static void Fail(Panel p, string msg)
        {
            foreach (var old in p.Children.OfType<TextBlock>().Where(t => (string)t.Tag == "err").ToList()) p.Children.Remove(old);
            p.Children.Add(Ui.Wrap(msg, "Red").With(t => t.Tag = "err"));
        }

        // ------------------------------------------------------------------ Bluetooth

        public static UIElement Bluetooth(PanelWindow w)
        {
            var root = new StackPanel { Width = Ui.Wide }; var body = new StackPanel(); root.Children.Add(body);
            root.Children.Add(Ui.Line());
            root.Children.Add(Ui.Row(Settings_, "Réglages Bluetooth…", () => { w.Dismiss(); Shell.Open("ms-settings:bluetooth"); }));
            Fill(); return root;

            async void Fill()
            {
                var on = await Radio.Get(RadioKind.Bluetooth);
                body.Children.Clear();
                if (on == null) { body.Children.Add(Ui.Title("Bluetooth")); body.Children.Add(Ui.Wrap("Ce PC n'a pas de Bluetooth, ou il est désactivé dans le BIOS.")); return; }
                var sw = Ui.Switch("Bluetooth", on.Value, x => { }, true); var list = new StackPanel();
                sw.Click += async (s, e) =>
                {
                    bool want = sw.IsChecked == true; sw.IsEnabled = false;
                    if (!await Radio.Set(RadioKind.Bluetooth, want)) { sw.IsChecked = !want; Fail(list, "Windows a refusé le changement."); }
                    else if (want) await Load(); else list.Children.Clear();
                    sw.IsEnabled = true;
                };
                body.Children.Add(sw); body.Children.Add(list);
                if (on == true) { Show(); await Load(); }

                async Task Load() { await Docks.Bluetooth.Refresh(); Show(); }
                void Show()
                {
                    list.Children.Clear(); list.Children.Add(Ui.Head("Mes appareils"));
                    foreach (var d in Docks.Bluetooth.Devices)
                    {
                        var tail = Ui.Text(d.Battery >= 0 ? d.Battery + " %" : d.Connected ? "Connecté" : "", 12, false, d.Battery >= 0 && d.Battery <= 20 ? "Red" : "Fg2");
                        list.Children.Add(Ui.Row(d.IsMouse ? "\uE962" : "\uE702", d.Name, () => { w.Dismiss(); Shell.Open("ms-settings:bluetooth"); }, tail, d.Connected ? "Accent" : "Fg2"));
                    }
                    if (Docks.Bluetooth.Devices.Count == 0) list.Children.Add(Ui.Wrap("Aucun appareil associé."));
                }
            }
        }

        // ------------------------------------------------------------------ Écran

        public static UIElement Screen(PanelWindow w)
        {
            var bright = new StackPanel(); bright.Children.Add(Ui.Wrap("Lecture de la luminosité…"));
            var root = Ui.Stack(Ui.Title("Écran"), bright,
                Ui.Switch("Mode sombre", Theme.Dark, on => Task.Run(() => Theme.SetDark(on))),
                Ui.Line(),
                Ui.Row("\uE722", "Capture d'écran…", async () => { w.Dismiss(); await Task.Delay(200); Shell.Open("ms-screenclip:"); }),
                Ui.Row("\uE793", "Éclairage nocturne…", () => { w.Dismiss(); Shell.Open("ms-settings:nightlight"); }),
                Ui.Row(Settings_, "Réglages de l'écran…", () => { w.Dismiss(); Shell.Open("ms-settings:display"); }));
            root.Width = Ui.Wide; Load(); return root;

            async void Load()
            {
                List<Screen_> l;
                try { l = await Brightness.Read(); } catch (Exception e) { Log.Write("Lecture de la luminosité", e); l = new List<Screen_>(); }
                bright.Children.Clear();
                foreach (var s in l)
                {
                    bright.Children.Add(Ui.Head(l.Count == 1 ? "Luminosité" : "Luminosité : " + s.Name));
                    bright.Children.Add(Ui.Slider("Luminosité " + s.Name, s.Min, s.Max, s.Value, v => Brightness.Set(s, (int)Math.Round(v))));
                }
                if (l.Count == 0) bright.Children.Add(Ui.Wrap("La luminosité de cet écran ne se règle pas depuis Windows. Vérifie que « DDC/CI » est activé dans le menu de l'écran."));
            }
        }

        // ------------------------------------------------------------------ Souris

        public static UIElement Mouse(PanelWindow w)
        {
            var ring = new BatteryRing(92) { Margin = new Thickness(0, 8, 0, 8) };
            var name = Ui.Text("", 15, true); var st = Ui.Text("", 12, false, "Fg2");
            name.HorizontalAlignment = st.HorizontalAlignment = HorizontalAlignment.Center;
            var help = Ui.Wrap("Bouge la souris pour la réveiller et vérifie que son récepteur USB est branché.");
            help.TextAlignment = TextAlignment.Center;
            void Update()
            {
                ring.Update(); name.Text = MouseBattery.Name;
                bool ok = MouseBattery.Percent >= 0;
                st.Text = !ok ? "Batterie non détectée" : MouseBattery.Charging ? "En charge" : MouseBattery.Online ? (MouseBattery.Millivolts > 0 ? $"Sur batterie  ·  {MouseBattery.Millivolts / 1000.0:0.00} V" : "Sur batterie") : "En veille, dernière valeur connue";
                help.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            }
            Update(); w.Refresh += Update;
            return Ui.Stack(ring, name, st, help, Ui.Line(),
                Ui.Row("\uE72C", "Actualiser", MouseBattery.Refresh),
                Ui.Row("\uE9D9", "Diagnostic…", () => { w.Dismiss(); Shell.Open(System.Reflection.Assembly.GetExecutingAssembly().Location, "--diagnostic"); }),
                Ui.Row(Settings_, "Réglages de la souris…", () => { w.Dismiss(); Shell.Open("ms-settings:mousetouchpad"); })).With(s => s.Width = 240);
        }

        // ------------------------------------------------------------------ Veille et arrêt

        public static UIElement PowerMenu(PanelWindow w, IntPtr dock)
        {
            Action Do(Action a) => () => { w.Dismiss(); a(); };
            Action Ask(string t, string yes, Action a) => () => w.Replace(Ui.Confirm(w, t, "Les documents non enregistrés seront perdus.", yes, a));
            return Ui.Stack(
                Ui.Row("\uE708", "Mettre en veille", Do(Power.Sleep)),
                Ui.Row("\uE7F4", "Éteindre l'écran", Do(async () => { await Task.Delay(400); Power.ScreenOff(dock); })),
                Ui.Row("\uE72E", "Verrouiller", Do(Power.Lock)),
                Ui.Line(),
                Ui.Row("\uF3B1", "Fermer la session…", Ask("Fermer la session ?", "Fermer", Power.SignOut)),
                Ui.Row("\uE72C", "Redémarrer…", Ask("Redémarrer le PC ?", "Redémarrer", Power.Restart)),
                Ui.Row("\uE7E8", "Éteindre…", Ask("Éteindre le PC ?", "Éteindre", Power.Shutdown))).With(s => s.Width = 230);
        }

        // ------------------------------------------------------------------ Applications

        public static UIElement AllApps(PanelWindow w)
        {
            var root = new DockPanel { Width = 330, Height = 520 };
            var box = new TextBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(0, 0, 0, 8) };
            AutomationProperties.SetName(box, "Rechercher une application");
            var hint = Ui.Text("Rechercher", 13, false, "Fg2").With(t => { t.IsHitTestVisible = false; t.Margin = new Thickness(12, 0, 0, 8); });
            var top = new Grid(); top.Children.Add(box); top.Children.Add(hint); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            var foot = Ui.Wrap("Clique pour ouvrir. Le bouton + garde l'application dans le dock."); DockPanel.SetDock(foot, Dock.Bottom); foot.Margin = new Thickness(8, 8, 8, 0); root.Children.Add(foot);
            var list = new ListBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), ItemTemplate = (DataTemplate)Application.Current.Resources["AppTemplate"],
                ItemContainerStyle = (Style)Application.Current.Resources["AppItem"], FocusVisualStyle = null, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
            root.Children.Add(list);
            var dock = Application.Current.Windows.OfType<DockWindow>().First();
            List<AppInfo> all = new List<AppInfo>();

            void Filter()
            {
                hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
                var cmp = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
                list.ItemsSource = all.Where(a => box.Text == "" || cmp.IndexOf(a.Name, box.Text.Trim(), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0).ToList();
                if (box.Text != "" && list.Items.Count > 0) list.SelectedIndex = 0;
            }
            void Run(AppInfo a) { if (a == null) return; w.Dismiss(); Shell.Open(a.Path); }
            box.TextChanged += (s, e) => Filter();
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { Run(list.SelectedItem as AppInfo); e.Handled = true; }
                int d = e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0;
                if (d != 0 && list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + d)); list.ScrollIntoView(list.SelectedItem); e.Handled = true; }
            };
            list.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                if (!((e.OriginalSource as FrameworkElement)?.DataContext is AppInfo a)) return;
                if (a.Pinned) dock.RemoveFavorite(a.Path); else dock.AddFavorite(a.ToFavorite());
                var sel = list.SelectedIndex; list.Items.Refresh(); list.SelectedIndex = sel;
            }));
            list.PreviewMouseLeftButtonUp += (s, e) =>
            {
                // Les clics sur le bouton + sont traités au-dessus.
                for (var o = e.OriginalSource as DependencyObject; o != null && o != list; o = VisualTreeHelper.GetParent(o))
                {
                    if (o is Button || o is System.Windows.Controls.Primitives.ScrollBar) return;
                    if (o is ListBoxItem i) { Run(i.DataContext as AppInfo); return; }
                }
            };
            box.Loaded += (s, e) => box.Focus();
            Load(); return root;
            async void Load() { all = await Apps.All(); Filter(); all = await Apps.All(true); Filter(); }
        }

        public static UIElement AppMenu(PanelWindow w, DockWindow dock, Tile t)
        {
            var items = new List<(string, Action)>();
            foreach (var win in t.Windows.Take(10)) { var h = win.Hwnd; items.Add((win.Title, () => Running.Activate(h))); }
            if (items.Count > 0) items.Add((null, null));
            items.Add((t.Windows.Count > 0 ? "Nouvelle fenêtre" : "Ouvrir", () => dock.Launch(t)));
            if (t.Fav == null) items.Add(("Garder dans le dock", () => dock.Pin(t)));
            items.Add(("Retirer du dock", () => dock.Remove(t)));
            var file = t.Fav?.Exe ?? (t.Fav == null ? t.Windows.FirstOrDefault()?.Exe : File.Exists(t.Fav.Path) || Directory.Exists(t.Fav.Path) ? t.Fav.Path : null);
            if (file != null) items.Add(("Afficher dans l'Explorateur", () => Shell.Open("explorer.exe", "/select,\"" + file + "\"")));
            if (t.Windows.Count > 0) { items.Add((null, null)); items.Add((t.Windows.Count > 1 ? "Fermer toutes les fenêtres" : "Quitter", () => { foreach (var x in t.Windows) Native.PostMessage(x.Hwnd, 0x10, IntPtr.Zero, IntPtr.Zero); })); }
            return Ui.Menu(w, items.ToArray());
        }

        /// <summary>Les douze téléchargements les plus récents, en grandes vignettes ; un clic ouvre, et on peut les glisser ailleurs.</summary>
        public static UIElement Downloads(PanelWindow w, string dir)
        {
            const int Side = 104; var root = new StackPanel { Width = 4 * Side };
            root.Children.Add(Ui.Title("Téléchargements"));
            try
            {
                var files = new DirectoryInfo(dir).GetFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).OrderByDescending(f => f.LastWriteTime).Take(12).ToList();
                var grid = new WrapPanel { ItemWidth = Side }; root.Children.Add(grid); foreach (var f in files) { Button b = null; b = FileCard(w, f.FullName, _ => { if (!File.Exists(f.FullName) && !Directory.Exists(f.FullName)) b.Visibility = Visibility.Collapsed; }); grid.Children.Add(b); }
                if (files.Count == 0) root.Children.Add(Ui.Wrap("Aucun fichier pour l'instant."));
            }
            catch (Exception e) { Log.Write("Téléchargements", e); root.Children.Add(Ui.Wrap("Dossier inaccessible.")); }
            root.Children.Add(Ui.Line()); root.Children.Add(Ui.Row("\uE8B7", "Ouvrir le dossier", () => { w.Dismiss(); Shell.Open(dir); }));
            return root;
        }

        /// <summary>Un fichier en grande vignette : un clic l'ouvre, et on le glisse où on veut.</summary>
        static Button FileCard(PanelWindow w, string path, Action<DragDropEffects> dropped)
        {
            var img = new Image { Width = 80, Height = 72, Margin = new Thickness(0, 4, 0, 6), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var title = Path.GetFileName(path.TrimEnd('\\')); if (title == "") title = path;
            var name = Ui.Text(title, 12).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxHeight = 34; });
            var b = new Button { Content = Ui.Stack(img, name), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(6, 4, 6, 6), VerticalAlignment = VerticalAlignment.Top, ToolTip = title }; AutomationProperties.SetName(b, title);
            b.Click += (s, e) => { w?.Dismiss(); Shell.Open(path); };
            Draggable(w, b, () => new[] { path }, () => img.Source, dropped); Show(); return b;
            async void Show() => img.Source = await Task.Run(() => Icons.Preview(path, 160));
        }
        static void Draggable(PanelWindow w, Button b, Func<string[]> paths, Func<ImageSource> image, Action<DragDropEffects> dropped)
        {
            Point? press = null;
            b.PreviewMouseLeftButtonDown += (s, e) => press = e.GetPosition(b);
            b.PreviewMouseLeftButtonUp += (s, e) => press = null;
            b.PreviewMouseMove += (s, e) =>
            {
                if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(b) - press.Value).Length < 6) return;
                press = null; b.ReleaseMouseCapture(); e.Handled = true; var done = DragDropEffects.None;
                // Comme dans l'Explorateur : déplacé sur le même disque, copié ailleurs (Ctrl : toujours copier).
                if (w != null) w.Hold = true; try { done = Dragging.Files(b, paths(), image(), DragDropEffects.Copy | DragDropEffects.Move); dropped(done); } finally { if (w != null) w.Hold = false; }
            };
        }

        /// <summary>Tous les petits outils réunis, et les dernières couleurs de la pipette.</summary>
        public static UIElement Tools(PanelWindow w, DockWindow dock)
        {
            const int Side = 100; var S = Settings.Current; var root = new StackPanel { Width = 3 * Side }; var grid = new WrapPanel { ItemWidth = Side };
            void Go(Func<PanelWindow, UIElement> page) => w.Navigate(x => ControlCenter.Page(x, "Outils", () => x.Navigate(y => Tools(y, dock)), page));
            void Shelf_() => Go(x => Tray(x, dock));
            Button Add(string id, string glyph, string name, Action click, bool lit = false)
            {
                var dot = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Center }; dot.SetResourceReference(Border.BackgroundProperty, lit ? "Accent" : "Fill");
                var g = Ui.Glyph(glyph, 19); g.HorizontalAlignment = HorizontalAlignment.Center; if (lit) g.Foreground = Brushes.White; dot.Child = g;
                var t = Ui.Text(name, 12); t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = new Button { Content = Ui.Stack(dot, t), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(0, 8, 0, 7) };
                AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, "tool-" + id); b.Click += (s, e) => click(); grid.Children.Add(b); return b;
            }
            Add("pick", "\uEF3C", "Pipette", () => { w.Dismiss(); dock.PickColor(); }).MouseRightButtonUp += (s, e) => { e.Handled = true; Go(x => Colors(x, dock)); };
            if (S.Clips) Add("clips", "\uE77F", "Presse-papiers", () => Go(x => Clipboard(x, dock)));
            Add("tray", "\uE7B8", S.Tray.Count > 0 ? $"Étagère ({S.Tray.Count})" : "Étagère", () => { if (S.TrayLoose) { w.Dismiss(); Loose.Toggle(); } else Shelf_(); }, S.Tray.Count > 0);
            Add("memory", "\uE950", "Mémoire", () => Go(x => Memory_(x, dock)));
            Add("widgets", "\uF246", "Widgets", () => Go(Widgets.Gallery));
            Add("find", "\uE721", "Rechercher", () => { w.Dismiss(); dock.Find(); });
            root.Children.Add(Ui.Title("Outils")); root.Children.Add(grid); var catcher = Catch(w, root, dock, () => { if (S.TrayLoose) { w.Dismiss(); Loose.Open(); } else Shelf_(); }); if (S.Colors.Count == 0) return catcher;
            var row = new WrapPanel { ItemWidth = 3 * Side / 12.0 }; root.Children.Add(Ui.Line()); root.Children.Add(row);
            foreach (var code in S.Colors)
            {
                var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(code)), HorizontalAlignment = HorizontalAlignment.Center }; dot.SetResourceReference(Border.BorderBrushProperty, "Stroke");
                var b = new Button { Content = dot, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(0), MinHeight = 30, ToolTip = code };
                AutomationProperties.SetName(b, code); AutomationProperties.SetAutomationId(b, "color"); b.Click += (s, e) => { w.Dismiss(); dock.CopyColor(code); }; row.Children.Add(b);
            }
            return catcher;
        }
        /// <summary>Ce qu'on dépose sur cette page va sur l'étagère.</summary>
        static UIElement Catch(PanelWindow w, UIElement page, DockWindow dock, Action then)
        {
            var b = new Border { Child = page, Background = Brushes.Transparent, AllowDrop = true };
            b.DragOver += (s, e) => { e.Handled = true; e.Effects = DockWindow.Offer(e); };
            b.Drop += (s, e) => { e.Handled = true; w.Caught = true; if (dock.Shelve(e)) then(); };
            return b;
        }

        /// <summary>La mémoire utilisée, un bouton pour en rendre, et les applications qui en prennent le plus.</summary>
        static UIElement Memory_(PanelWindow w, DockWindow dock)
        {
            var root = new StackPanel { Width = 340 }; var list = new StackPanel { Margin = new Thickness(0, 0, 6, 0) }; var rows = new Dictionary<string, (Eater e, TextBlock size, Grid row, Action<bool> turn)>(StringComparer.OrdinalIgnoreCase);
            var used = Ui.Text("", 15, true); AutomationProperties.SetAutomationId(used, "mem-used"); var said = Ui.Text("", 12, false, "Fg2"); AutomationProperties.SetAutomationId(said, "mem-said"); bool busy = false; int beats = 0;
            var fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left }; var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(8, 8, 8, 6), Child = fill }; track.SetResourceReference(Border.BackgroundProperty, "Fill");
            Button free = null; free = Ui.Pill("Libérer", Free, "Accent"); AutomationProperties.SetAutomationId(free, "mem-free"); DockPanel.SetDock(free, Dock.Right);
            var head = new DockPanel { Margin = new Thickness(8, 0, 8, 0) }; head.Children.Add(free); head.Children.Add(Ui.Stack(used, said).With(s => s.VerticalAlignment = VerticalAlignment.Center));
            foreach (var x in new UIElement[] { Ui.Title("Mémoire"), head, track, Ui.Head("Ce qui en prend le plus"), new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 380 } }) root.Children.Add(x);
            Gauge(); Update(true); w.Refresh += () => { if (beats++ % 2 == 1) Update(false); }; return root;

            HashSet<string> Open() => new HashSet<string>(Running.Windows().Select(x => x.Exe).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
            void Gauge()
            {
                if (!Perf.ReadRam()) return; double part = Perf.RamUsed / Perf.RamTotal; used.Text = $"{Perf.RamUsed:0.0} sur {Math.Round(Perf.RamTotal)} Go"; fill.Width = 324 * part;
                fill.SetResourceReference(Border.BackgroundProperty, part > .85 ? "Red" : part > .7 ? "Orange" : "Green");
            }
            // Les lignes ne changent pas de place sous la souris : l'ordre n'est fait qu'à l'ouverture.
            async void Update(bool sort)
            {
                if (busy) return; busy = true;
                try
                {
                    var open = Open(); var l = await Task.Run(() => { var r = Memory.Read(open); foreach (var e in r.Take(10)) e.Name = Apps.Describe(e.Exe) ?? Path.GetFileNameWithoutExtension(e.Exe); return r; }); Gauge();
                    if (sort) { rows.Clear(); list.Children.Clear(); foreach (var e in l.Take(10).Where(x => x.Bytes >= 20 << 20)) Line(e); return; }
                    foreach (var k in rows.Keys.ToList())
                    {
                        var e = l.FirstOrDefault(x => string.Equals(x.Exe, k, StringComparison.OrdinalIgnoreCase)); var r = rows[k];
                        if (e == null) { list.Children.Remove(r.row); rows.Remove(k); } else { r.size.Text = Memory.Say(e.Bytes); rows[k] = (e, r.size, r.row, r.turn); }
                    }
                }
                catch (Exception e) { Log.Write("Mémoire des applications", e); }
                finally { busy = false; }
            }
            async void Free()
            {
                free.IsEnabled = false; said.Text = "…"; Perf.ReadRam(); double before = Perf.RamUsed; var front = dock.Front;
                await Task.Run(() => Memory.Trim(front)); await Task.Delay(1500); Gauge(); // Windows met un instant à reprendre ce qui est rendu
                double got = before - Perf.RamUsed; said.Text = got > .05 ? Memory.Say(got * (1 << 30)) + " libérés" : "Rien de plus à libérer"; free.IsEnabled = true; Update(false);
            }
            void Line(Eater e)
            {
                var g = new Grid { MinHeight = 38, Margin = new Thickness(8, 0, 0, 0) }; foreach (var width in new[] { new GridLength(34), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
                void Put(FrameworkElement c, int col) { Grid.SetColumn(c, col); g.Children.Add(c); }
                var icon = new Image { Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Left }; RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality); Load(); async void Load() => icon.Source = await Task.Run(() => Icons.Get(e.Exe));
                var size = Ui.Text(Memory.Say(e.Bytes), 12, false, "Fg2"); size.Margin = new Thickness(8, 0, 4, 0); AutomationProperties.SetAutomationId(size, "mem-size");
                Button close = null, force = null; close = Ui.Icon("\uE711", "Fermer " + e.Name, Close, 10); close.Width = 30; AutomationProperties.SetAutomationId(close, "mem-close");
                force = Ui.Pill("Forcer", Force, "Red"); force.MinHeight = 26; force.Padding = new Thickness(10, 2, 10, 2); force.ToolTip = "Ce qui n'est pas enregistré sera perdu"; force.Visibility = Visibility.Collapsed; AutomationProperties.SetName(force, "Forcer " + e.Name); AutomationProperties.SetAutomationId(force, "mem-force");
                Put(icon, 0); Put(Ui.Text(e.Name), 1); Put(size, 2); Put(close, 3); Put(force, 3); list.Children.Add(g); rows[e.Exe] = (e, size, g, Turn);
                void Turn(bool hard) { close.Visibility = hard ? Visibility.Collapsed : Visibility.Visible; force.Visibility = hard ? Visibility.Visible : Visibility.Collapsed; close.IsEnabled = true; }
                // D'abord poliment : l'application peut proposer d'enregistrer. Si elle reste cachée en mémoire, on propose de forcer.
                async void Close()
                {
                    var mine = Running.Windows().Where(x => string.Equals(x.Exe, e.Exe, StringComparison.OrdinalIgnoreCase)).ToList(); if (mine.Count == 0) { Turn(true); return; }
                    close.IsEnabled = false; foreach (var x in mine) Native.PostMessage(x.Hwnd, 0x10 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
                    await Task.Delay(3000); Turn(!Open().Contains(e.Exe)); Update(false);
                }
                async void Force()
                {
                    force.IsEnabled = false; var open = Open(); var ok = await Task.Run(() => { var now = Memory.Read(open).FirstOrDefault(x => string.Equals(x.Exe, e.Exe, StringComparison.OrdinalIgnoreCase)); return now == null || Memory.Kill(now); });
                    if (!ok) said.Text = e.Name + " est protégé par Windows"; await Task.Delay(500); force.IsEnabled = true; Turn(false); Update(false);
                }
            }
        }

        /// <summary>L'étagère : des fichiers posés là en attendant, à ressortir un par un ou tous ensemble. Ils ne bougent pas de leur dossier.</summary>
        public static UIElement Tray(PanelWindow w, DockWindow dock)
        {
            var title = Ui.Title("Étagère"); var off = Ui.Icon("\uE8A7", "Détacher du dock", () => { w.Dismiss(); Loose.Open(); }, 13); off.Width = 30; off.MinHeight = 28; off.Margin = new Thickness(0, -4, 0, 0); AutomationProperties.SetAutomationId(off, "tray-off"); DockPanel.SetDock(off, Dock.Right);
            var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll }; head.Children.Add(off); head.Children.Add(title); Point? press = null;
            head.MouseLeftButtonDown += (s, e) => { press = e.GetPosition(head); head.CaptureMouse(); }; head.MouseLeftButtonUp += (s, e) => head.ReleaseMouseCapture(); head.LostMouseCapture += (s, e) => press = null; // tirée vite, la souris sort aussitôt du titre
            head.MouseMove += (s, e) => { if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(head) - press.Value).Length < 10) return; head.ReleaseMouseCapture(); w.Dismiss(); Loose.Pull(); };
            var (body, fill) = Shelved(w, dock, 4); return Catch(w, Ui.Stack(head, body), dock, fill);
        }

        /// <summary>Ce qui est sur l'étagère, dans son panneau ou dans sa fenêtre détachée (« w » est alors nul), et de quoi le remettre à jour.</summary>
        public static (UIElement body, Action fill) Shelved(PanelWindow w, DockWindow dock, int columns)
        {
            const int Side = 104; var root = new StackPanel { Width = columns * Side }; Fill(); return (root, Fill);
            bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
            void Fill()
            {
                root.Children.Clear(); var l = Settings.Current.Tray; if (l.RemoveAll(p => !Exists(p)) > 0) { Settings.Save(); dock.TrayFaces(); }
                if (l.Count == 0)
                {
                    var zone = new System.Windows.Shapes.Rectangle { RadiusX = 12, RadiusY = 12, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 } }; zone.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Fg2");
                    var g = new Grid { Height = 132, Margin = new Thickness(4, 0, 4, 2), Opacity = .6 }; g.Children.Add(zone); g.Children.Add(Ui.Glyph("\uE7B8", 30, "Fg2").With(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; })); root.Children.Add(g); return;
                }
                var grid = new WrapPanel { ItemWidth = Side };
                foreach (var p in l)
                {
                    var g = new Grid(); g.Children.Add(FileCard(w, p, done => { if (done != DragDropEffects.None || !Exists(p)) Out(new[] { p }); }));
                    var x = Ui.Icon("\uE711", "Retirer de l'étagère", () => Out(new[] { p }), 9); x.Width = 22; x.MinHeight = 22; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(x); grid.Children.Add(g);
                }
                root.Children.Add(new ScrollViewer { Content = grid, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); root.Children.Add(Ui.Line());
                if (l.Count > 1)
                {
                    var all = Ui.Row("\uE7C2", $"Glisser les {l.Count} ensemble", () => { }); AutomationProperties.SetAutomationId(all, "tray-all"); all.Cursor = Cursors.SizeAll; root.Children.Add(all);
                    Draggable(w, all, () => l.Where(Exists).ToArray(), () => null, done => { if (done != DragDropEffects.None) Out(l.ToArray()); else Out(l.Where(p => !Exists(p)).ToArray()); });
                }
                root.Children.Add(Ui.Row("\uE74D", "Vider l'étagère", () => Out(l.ToArray())));
            }
            void Out(string[] gone) { if (gone.Length == 0) return; Settings.Current.Tray.RemoveAll(gone.Contains); dock.TrayChanged(); if (w != null) Fill(); }
        }

        /// <summary>Les dernières couleurs de la pipette ; un clic recopie le code.</summary>
        public static UIElement Colors(PanelWindow w, DockWindow dock)
        {
            var root = new StackPanel { Width = 232 }; root.Children.Add(Ui.Title("Dernières couleurs")); var l = Settings.Current.Colors;
            if (l.Count == 0) root.Children.Add(Ui.Wrap("Aucune couleur pour l'instant."));
            var grid = new WrapPanel { ItemWidth = 77 }; root.Children.Add(grid);
            foreach (var code in l)
            {
                var dot = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(1), Margin = new Thickness(0, 3, 0, 5) }; dot.SetResourceReference(Border.BorderBrushProperty, "Stroke"); try { dot.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(code)); } catch (FormatException) { continue; }
                var t = Ui.Text(code, 12); t.HorizontalAlignment = HorizontalAlignment.Center; var b = new Button { Content = Ui.Stack(dot, t), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(4, 4, 4, 6), HorizontalContentAlignment = HorizontalAlignment.Center };
                AutomationProperties.SetName(b, code); AutomationProperties.SetAutomationId(b, "color"); b.Click += (s, e) => { w.Dismiss(); dock.CopyColor(code); }; grid.Children.Add(b);
            }
            if (l.Count > 0) { root.Children.Add(Ui.Line()); root.Children.Add(Ui.Row("\uE74D", "Tout effacer", () => { l.Clear(); Settings.Save(); w.Dismiss(); })); }
            return root;
        }

        // ------------------------------------------------------------------ Presse-papiers

        /// <summary>Ce qui a été copié : les copies épinglées, puis de la plus récente à la plus ancienne. Un clic, ou Entrée, colle ; Suppr retire ; écrire cherche.</summary>
        public static UIElement Clipboard(PanelWindow w, DockWindow dock)
        {
            var root = new StackPanel { Width = 340 }; var list = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Min(480, SystemParameters.WorkArea.Height - 210) };
            var box = new TextBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(0, 0, 0, 8) }; AutomationProperties.SetName(box, "Rechercher une copie"); AutomationProperties.SetAutomationId(box, "clip-search");
            var hint = Ui.Text("Rechercher", 13, false, "Fg2").With(t => { t.IsHitTestVisible = false; t.Margin = new Thickness(12, 0, 0, 8); }); var top = new Grid(); top.Children.Add(box); top.Children.Add(hint);
            var end = Ui.Stack(Ui.Line(), Ui.Row("\uE74D", "Tout effacer", () => w.Navigate(x => Ui.Confirm(x, "Tout effacer ?", "Les copies épinglées restent. Tes fichiers ne sont pas touchés.", "Effacer", () => _ = Clips.Clear()))));
            foreach (var x in new UIElement[] { Ui.Title("Presse-papiers"), top, scroll, end }) root.Children.Add(x);
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Down) { e.Handled = true; Focus(0); } else if (e.Key == Key.Enter && Rows().FirstOrDefault()?.Tag is Clip c) { e.Handled = true; dock.Paste(c); } };
            root.PreviewTextInput += (s, e) => { if (box.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return; e.Handled = true; box.Focus(); box.AppendText(e.Text); box.CaretIndex = box.Text.Length; };
            Fill(); w.Dispatcher.BeginInvoke(new Action(() => Focus(0)), System.Windows.Threading.DispatcherPriority.Loaded); return root;

            List<Button> Rows() => list.Children.OfType<Grid>().Select(g => (Button)g.Children[0]).ToList();
            void Focus(int i) { var r = Rows(); if (r.Count > 0) r[Math.Max(0, Math.Min(i, r.Count - 1))].Focus(); }
            void Fill()
            {
                var all = Clips.All; var cmp = System.Globalization.CultureInfo.CurrentCulture.CompareInfo; var find = box.Text.Trim();
                var found = all.Where(c => find == "" || cmp.IndexOf(c.Text, find, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0).ToList();
                // Les épinglées gardent toujours le même ordre : on les retrouve sans chercher.
                var kept = found.Where(c => c.Pinned).OrderBy(c => c.Text, StringComparer.CurrentCultureIgnoreCase).ToList(); var rest = found.Where(c => !c.Pinned).ToList();
                list.Children.Clear(); foreach (var c in kept) list.Children.Add(Line(c)); if (kept.Count > 0 && rest.Count > 0) list.Children.Add(Ui.Line()); foreach (var c in rest) list.Children.Add(Line(c));
                if (found.Count == 0) list.Children.Add(Ui.Wrap(all.Length > 0 ? "Aucune copie ne correspond." : "Rien pour l'instant. Ce que tu copies s'affichera ici, même après un redémarrage."));
                top.Visibility = all.Length > 0 ? Visibility.Visible : Visibility.Collapsed; end.Visibility = all.Any(c => !c.Pinned) ? Visibility.Visible : Visibility.Collapsed;
            }
            async void Change(Button b, Task work) { int i = Rows().IndexOf(b); await work; Fill(); Focus(i); }
            UIElement Line(Clip c)
            {
                UIElement look; var g = new Grid();
                if (c.Kind == 'i') look = new Image { Source = Clips.Decode(c.Thumb), MaxWidth = 230, MaxHeight = 100, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }.With(i => RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality));
                else
                {
                    var t = Ui.Text(c.Text == "" ? "Espaces" : c.Text.Length > 400 ? c.Text.Substring(0, 400) : c.Text).With(x => { x.TextWrapping = TextWrapping.Wrap; x.MaxHeight = 54; });
                    if (c.Kind == 't') look = t;
                    else
                    {
                        var icon = new Image { Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0) }; Show(icon, c.Path);
                        var d = new DockPanel(); d.Children.Add(icon); d.Children.Add(t); look = d;
                    }
                }
                var b = new Button { Content = look, Tag = c, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 7, 8, 7) }; AutomationProperties.SetName(b, c.Text); AutomationProperties.SetAutomationId(b, "clip");
                b.GotKeyboardFocus += (s, e) => b.SetResourceReference(Control.BackgroundProperty, "Fill"); b.LostKeyboardFocus += (s, e) => b.Background = Brushes.Transparent;
                b.Click += (s, e) => dock.Paste(c); b.KeyDown += (s, e) => { if (e.Key == Key.Delete) { e.Handled = true; Change(b, Clips.Remove(c)); } };
                foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = width }); g.Children.Add(b);
                Button Side(int col, string glyph, string name, double size, Func<Task> act) { var x = Ui.Icon(glyph, name, () => Change(b, act()), size); x.Width = 28; x.Focusable = false; Grid.SetColumn(x, col); g.Children.Add(x); return x; }
                var pin = Side(1, c.Pinned ? "\uE840" : "\uE718", c.Pinned ? "Ne plus épingler" : "Épingler", 12, () => Clips.Pin(c, !c.Pinned)); if (c.Pinned) ((TextBlock)pin.Content).SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                Side(2, "\uE711", "Retirer", 10, () => Clips.Remove(c)); return g;
            }
            async void Show(Image i, string path) => i.Source = await Task.Run(() => Icons.Preview(path, 64));
        }

        // ------------------------------------------------------------------ Le dock lui-même

        public static UIElement DockMenu(PanelWindow w, DockWindow dock) => Ui.Stack(
            Ui.Row(Settings_, "Réglages du dock…", () => w.Replace(DockSettings(w, dock))),
            Ui.Row("\uE721", "Rechercher…", () => { w.Dismiss(); dock.Find(); }),
            Ui.Row("\uE722", "Capture d'écran…", () => { w.Dismiss(); dock.TakeShot(); }),
            Settings.Current.Clips ? Ui.Row("\uE77F", "Presse-papiers…", () => w.Navigate(x => Clipboard(x, dock))) : null,
            Ui.Row("\uE9F9", "Gestionnaire des tâches", () => { w.Dismiss(); Shell.Open("taskmgr.exe"); }),
            Ui.Line(),
            Ui.Row("\uE711", "Quitter Docks", () => { w.Dismiss(); dock.Quit(); })).With(s => s.Width = 230);

        /// <summary>Ce que coûtent la barre de Windows et les applications lancées avec le PC, avec un interrupteur pour chacune.</summary>
        static UIElement Lighter(PanelWindow w)
        {
            var root = new StackPanel { Width = Ui.Wide, Margin = new Thickness(0, 0, 6, 0) }; var lines = new List<(TextBlock text, Func<Lighten.Cost> cost)>(); bool busy = false; int beats = 0;
            void Line(Func<Lighten.Cost> cost) { var t = Ui.Wrap("Mesure…"); t.Margin = new Thickness(8, -4, 60, 6); lines.Add((t, cost)); root.Children.Add(t); }
            void Page(string page) { w.Dismiss(); Shell.Open("ms-settings:" + page); }
            root.Children.Add(Ui.Title("Alléger Windows"));
            root.Children.Add(Ui.Head("Barre de Windows"));
            root.Children.Add(Ui.Switch("Widgets (météo, actualités)", Lighten.Widgets, v => { if (!Lighten.SetWidgets(v)) Page("taskbar"); }));
            Line(() => Lighten.Of("Widgets.exe", "WidgetBoard.exe", "WidgetService.exe"));
            root.Children.Add(Ui.Switch("Images et actus dans la recherche", Lighten.Highlights, v => { if (!Lighten.SetHighlights(v)) Page("search-permissions"); }));
            Line(() => Lighten.Of("SearchHost.exe"));
            root.Children.Add(Ui.Text("Barre, bureau et menu Démarrer").With(t => t.Margin = new Thickness(8, 6, 8, 6)));
            Line(() => Lighten.Only("explorer.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe", "ShellHost.exe"));
            root.Children.Add(Ui.Wrap("Indispensable à Windows : rien à couper ici."));

            root.Children.Add(Ui.Head("Lancées avec le PC"));
            var apps = Lighten.Startups();
            foreach (var a in apps) { root.Children.Add(Ui.Switch(a.Name, a.On, v => Lighten.Set(a, v))); Line(() => Lighten.Of(a.Exe)); }
            root.Children.Add(Ui.Wrap(apps.Count == 0 ? "Aucune application ajoutée à ta session." : "Une application coupée ne se lancera plus toute seule au prochain démarrage. Tu peux toujours l'ouvrir, ou la remettre ici."));
            root.Children.Add(Ui.Row(Settings_, "Toutes les applications au démarrage…", () => Page("startupapps")));

            async void Update()
            {
                if (busy || beats++ % 2 != 0) return; busy = true;
                try { var r = await Task.Run(() => { Lighten.Measure(); return lines.Select(l => Lighten.Say(l.cost())).ToList(); }); for (int i = 0; i < r.Count; i++) lines[i].text.Text = r[i]; }
                catch (Exception e) { Log.Write("Mesure des programmes", e); }
                finally { busy = false; }
            }
            Update(); w.Refresh += Update;
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        public static UIElement Notices(PanelWindow w, DockWindow dock)
        {
            var S = Settings.Current; var root = new StackPanel { Width = Ui.Wide };
            root.Children.Add(Ui.Title("Notifications"));
            foreach (var (id, name) in DockWindow.Notices)
                root.Children.Add(Ui.Switch(name, !S.Muted.Contains(id), v => { S.Muted.Remove(id); if (!v) S.Muted.Add(id); Settings.Save(); }));
            var rows = new StackPanel(); void Fill()
            {
                rows.Children.Clear(); rows.Children.Add(Ui.Head("Notifications de Windows"));
                foreach (var (mode, name) in new[] { (WindowsToasts.Restyle, "Dans le style du dock"), (WindowsToasts.Move, "Celles de Windows, en haut à droite"), (WindowsToasts.Leave, "Ne pas y toucher") })
                {
                    bool cur = S.WindowsToasts == mode;
                    rows.Children.Add(Ui.Row(cur ? Check : "\uEA8F", name, () => { S.WindowsToasts = mode; Settings.Save(); dock.WindowsToastsChanged(); Fill(); }, null, cur ? "Accent" : "Fg"));
                }
                if (S.WindowsToasts != WindowsToasts.Restyle || WindowsToasts.Allowed) return;
                rows.Children.Add(Ui.Wrap("Windows n'autorise pas le dock à lire les notifications ; elles sont seulement déplacées."));
                rows.Children.Add(Ui.Row(Settings_, "Autoriser dans Windows…", () => { w.Dismiss(); Shell.Open("ms-settings:privacy-notifications"); }));
            }
            Fill(); root.Children.Add(rows);
            root.Children.Add(Ui.Line());
            root.Children.Add(Ui.Row("\uEA8F", "Voir un exemple", () => dock.Notify(() => new BatteryRing(46).With(x => x.Update()), "Batterie de la souris faible", "Exemple : voilà à quoi ressemble l'alerte à 20 %.")));
            return root;
        }

        static readonly (int where, string glyph, string name)[] MusicPlaces =
        {
            (Docks.Music.InDock, "\uE90D", "Dans le dock"), (Docks.Music.InSettings, "\uE9E9", "Dans Paramètres"), (Docks.Music.Both, "\uE8D6", "Les deux"), (Docks.Music.Nowhere, "\uE711", "Nulle part"),
        };
        static UIElement MusicPlace(PanelWindow w, DockWindow dock)
        {
            var S = Settings.Current; var root = new StackPanel { Width = Ui.Wide };
            void Fill()
            {
                root.Children.Clear(); root.Children.Add(Ui.Title("Musique en cours"));
                foreach (var (where, glyph, name) in MusicPlaces) { bool cur = S.Music == where; root.Children.Add(Ui.Row(cur ? Check : glyph, name, () => { S.Music = where; Settings.Save(); dock.MusicChanged(); Fill(); }, null, cur ? "Accent" : "Fg")); }
                root.Children.Add(Ui.Wrap("Elle n'apparaît que si quelque chose joue. Dans le dock : clic pour le lecteur, clic molette pour la pause."));
            }
            Fill(); return root;
        }

        /// <summary>Ligne qui montre le raccourci clavier ; un clic, puis les touches voulues, le remplace.</summary>
        static UIElement Shortcut(DockWindow dock, string glyph, string title, Func<(int mods, int key)> get, Action<int, int> set, Func<bool> taken)
        {
            Button row = null; bool waiting = false;
            string Name()
            {
                if (get().key == 0) return "aucun";
                var m = (ModifierKeys)get().mods; var k = KeyInterop.KeyFromVirtualKey(get().key); string t = k == Key.Space ? "Espace" : k >= Key.D0 && k <= Key.D9 ? k.ToString().Substring(1) : k.ToString();
                return (m.HasFlag(ModifierKeys.Windows) ? "Win + " : "") + (m.HasFlag(ModifierKeys.Control) ? "Ctrl + " : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt + " : "") + (m.HasFlag(ModifierKeys.Shift) ? "Maj + " : "") + t;
            }
            void Show(string t) { ((TextBlock)((Grid)row.Content).Children[1]).Text = t; AutomationProperties.SetName(row, t); }
            void Rest() { waiting = false; dock.Hotkey(true); Show(title + " : " + Name() + (taken() && get().key != 0 ? " (déjà pris)" : "")); }
            row = Ui.Row(glyph, "", () => { waiting = true; dock.Hotkey(false); Keyboard.Focus(row); Show("Appuie sur les touches… (Suppr : aucun)"); });
            row.LostKeyboardFocus += (s, e) => { if (waiting) Rest(); };
            row.PreviewKeyDown += (s, e) =>
            {
                if (!waiting) return;
                e.Handled = true; var k = e.Key == Key.System ? e.SystemKey : e.Key; var m = Keyboard.Modifiers;
                if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) m |= ModifierKeys.Windows; // WPF ne le signale pas
                if (k == Key.Delete || k == Key.Back) { set(get().mods, 0); Settings.Save(); Rest(); return; }
                if (k >= Key.LeftShift && k <= Key.RightAlt || k == Key.LWin || k == Key.RWin || k == Key.ImeProcessed || k == Key.DeadCharProcessed || k == Key.None) return;
                // Sans Ctrl, Alt ou Win, la touche ne servirait plus à écrire ; seules F13 à F24 (Stream Deck) sont libres.
                if ((m & ~ModifierKeys.Shift) == 0 && !(k >= Key.F13 && k <= Key.F24)) return;
                set((int)m, KeyInterop.VirtualKeyFromKey(k)); Settings.Save(); Rest();
            };
            Rest(); return row;
        }

        static UIElement Items(PanelWindow w, DockWindow dock)
        {
            var S = Settings.Current; var root = new StackPanel { Width = Ui.Wide, Margin = new Thickness(0, 0, 6, 0) };
            foreach (var (head, items) in new[] { ("Dans le dock", DockWindow.Optional), ("Dans Paramètres", ControlCenter.Optional) })
            {
                root.Children.Add(Ui.Head(head));
                foreach (var (id, name) in items)
                    root.Children.Add(Ui.Switch(name, !S.Hidden.Contains(id), v => { S.Hidden.Remove(id); if (!v) S.Hidden.Add(id); dock.SettingsChanged(); }));
            }
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        /// <summary>Les applis retirées du dock : un clic les laisse de nouveau s'y afficher quand elles sont ouvertes.</summary>
        static UIElement HiddenApps(PanelWindow w, DockWindow dock)
        {
            var root = new StackPanel { Width = Ui.Wide };
            void Fill()
            {
                root.Children.Clear(); root.Children.Add(Ui.Title("Applications retirées"));
                var l = Settings.Current.HiddenApps;
                root.Children.Add(Ui.Wrap(l.Count > 0 ? "Clique sur une application pour qu'elle s'affiche de nouveau quand elle est ouverte." : "Aucune application retirée."));
                foreach (var f in l.ToList()) root.Children.Add(Ui.Row("\uE710", f.Name, () => { dock.Unhide(f); Fill(); }));
            }
            Fill();
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        public static UIElement DockSettings(PanelWindow w, DockWindow dock)
        {
            var S = Settings.Current;
            var root = new StackPanel { Width = Ui.Wide, Margin = new Thickness(0, 0, 6, 0) };
            root.Children.Add(Ui.Title("Réglages du dock"));
            root.Children.Add(Ui.Head("Taille")); root.Children.Add(Ui.Slider("Taille", 28, 80, S.IconSize, v => { S.IconSize = Math.Round(v); dock.SettingsChanged(); }));
            root.Children.Add(Ui.Head("Agrandissement au survol")); root.Children.Add(Ui.Slider("Agrandissement au survol", 1, 2.2, S.Zoom, v => { S.Zoom = Math.Round(v, 2); dock.SettingsChanged(); }));
            var op = Ui.Head(""); void Pct() => op.Text = $"Opacité du fond : {Math.Round(Theme.Opacity * 100)} %"; Pct();
            root.Children.Add(op); root.Children.Add(Ui.Slider("Opacité du fond", 0, 1, Theme.Opacity, v => { S.Opacity = Math.Round(v, 2); Theme.Glass(); dock.SettingsChanged(); Pct(); }));
            var bl = Ui.Head(""); void Blur() => bl.Text = Theme.CanBlur ? $"Flou : {Math.Round(S.Blur * 100)} %" : "Flou : indisponible"; Blur();
            root.Children.Add(bl); root.Children.Add(Ui.Slider("Flou", 0, 1, S.Blur, v => { S.Blur = Math.Round(v, 2); Theme.Glass(); dock.SettingsChanged(); Blur(); }).With(x => { x.IsEnabled = Theme.CanBlur; x.Opacity = x.IsEnabled ? 1 : .4; }));
            if (!Theme.CanBlur) root.Children.Add(Ui.Wrap(Theme.Transparency ? "La carte graphique de ce PC ne permet pas le flou." : "Active « Effets de transparence » dans Windows : Paramètres › Personnalisation › Couleurs."));
            root.Children.Add(Ui.Switch("Ouvrir au démarrage de Windows", Settings.AutoStart, v => Settings.AutoStart = v));
            root.Children.Add(Ui.Switch("Masquer automatiquement", S.AutoHide, v => { S.AutoHide = v; dock.SettingsChanged(); }));
            root.Children.Add(Ui.Switch("Garder l'espace libre sous le dock", S.Reserve, v => { S.Reserve = v; dock.SettingsChanged(); }));
            root.Children.Add(Ui.Switch("Montrer les applications ouvertes", S.ShowRunning, v => { S.ShowRunning = v; dock.SettingsChanged(); }));
            root.Children.Add(Ui.Switch("Aperçu des fenêtres au survol", S.Peek, v => { S.Peek = v; Settings.Save(); }));
            root.Children.Add(Ui.Switch("Pas de doublon dans la barre Windows", S.ClearTaskbar, v => { S.ClearTaskbar = v; Settings.Save(); dock.Listen(); dock.ClearTaskbar(); }));
            root.Children.Add(Ui.Switch("Fond derrière les icônes", S.Plates, v => { S.Plates = v; Settings.Save(); dock.IconsChanged(); }));
            root.Children.Add(Ui.Switch("Captures d'écran (Win + Maj + S)", S.Captures, v => { S.Captures = v; Settings.Save(); dock.Captures(); }));
            root.Children.Add(Ui.Switch("Garder ce que je copie (Win + V)", S.Clips, v => { S.Clips = v; Settings.Save(); dock.KeepClips(); }));
            if (S.HiddenApps.Count > 0) root.Children.Add(Ui.Row("\uED1A", $"Applications retirées ({S.HiddenApps.Count})…", () => Sub(x => HiddenApps(x, dock))));
            root.Children.Add(Shortcut(dock, "\uE765", "Raccourci Paramètres", () => (S.HotkeyMods, S.HotkeyKey), (m, k) => { S.HotkeyMods = m; S.HotkeyKey = k; }, () => dock.HotkeyTaken));
            root.Children.Add(Shortcut(dock, "\uE721", "Recherche", () => (S.SearchMods, S.SearchKey), (m, k) => { S.SearchMods = m; S.SearchKey = k; }, () => dock.SearchTaken));
            root.Children.Add(Ui.Row("\uEA8F", "Notifications…", () => Sub(x => Notices(x, dock))));
            root.Children.Add(Ui.Row("\uE8D6", "Musique : " + MusicPlaces.First(m => m.where == S.Music).name.ToLowerInvariant().Replace("paramètres", "Paramètres") + "…", () => Sub(x => MusicPlace(x, dock))));
            root.Children.Add(Ui.Row("\uE7FC", "Modes…", () => ModesPage(w)));
            root.Children.Add(Ui.Row("\uE7B3", "Éléments affichés…", () => Sub(x => Items(x, dock))));
            if (S.Order != null) { Button back = null; back = Ui.Row("\uE72C", "Remettre l'ordre de départ", () => { dock.ResetOrder(); root.Children.Remove(back); }); root.Children.Add(back); }
            root.Children.Add(Ui.Row("\uE945", "Alléger Windows…", () => Sub(Lighter)));
            root.Children.Add(Ui.Row("\uE896", $"Mise à jour… (version {Updater.Current.ToString(3)})", () => Task.Run(() => dock.LookForUpdate(true))));
            void ModesPage(PanelWindow x) => x.Navigate(y => ControlCenter.Page(y, "Réglages", () => y.Navigate(z => ControlCenter.Settings(z, dock)), z => Modes.List(z, page => z.Navigate(q => ControlCenter.Page(q, "Modes", () => ModesPage(q), page)))));
            void Sub(Func<PanelWindow, UIElement> page) => w.Navigate(x => ControlCenter.Page(x, "Réglages", () => x.Navigate(y => ControlCenter.Settings(y, dock)), page));
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length > 1)
            {
                root.Children.Add(Ui.Head("Afficher sur"));
                var rows = new StackPanel(); root.Children.Add(rows);
                void Fill()
                {
                    rows.Children.Clear();
                    for (int i = 0; i < screens.Length; i++)
                    {
                        var s = screens[i]; bool cur = s.DeviceName == dock.Screen.DeviceName;
                        rows.Children.Add(Ui.Row(cur ? Check : "\uE7F4", $"Écran {i + 1} ({s.Bounds.Width} × {s.Bounds.Height})" + (s.Primary ? ", principal" : ""), () => { S.Monitor = s.DeviceName; dock.SettingsChanged(); Fill(); }, null, cur ? "Accent" : "Fg"));
                    }
                }
                Fill();
            }
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
