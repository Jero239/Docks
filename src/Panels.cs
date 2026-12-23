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
using global::Windows.Media.Control;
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
        public static async void NowPlaying(PanelWindow w, StackPanel host, FrameworkElement card = null)
        {
            try
            {
                var mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                string shown = null; bool busy = false;
                async void Update()
                {
                    if (busy) return; busy = true;
                    try
                    {
                        var s = mgr.GetCurrentSession();
                        if (s == null) { host.Children.Clear(); shown = null; if (card != null) card.Visibility = Visibility.Collapsed; return; }
                        var p = await s.TryGetMediaPropertiesAsync();
                        bool playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        var key = p.Title + "|" + p.Artist + "|" + playing + "|" + s.SourceAppUserModelId + (p.Thumbnail != null);
                        if (key == shown || string.IsNullOrEmpty(p.Title)) return;
                        shown = key;
                        ImageSource art = null;
                        if (p.Thumbnail != null)
                            using (var st = await p.Thumbnail.OpenReadAsync())
                            using (var ms = new MemoryStream())
                            {
                                await st.AsStreamForRead().CopyToAsync(ms); ms.Position = 0;
                                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 112; b.StreamSource = ms; b.EndInit(); b.Freeze(); art = b;
                            }
                        var pic = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 10, 0) };
                        if (art != null) pic.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
                        else { pic.SetResourceReference(Border.BackgroundProperty, "Fill"); pic.Child = Ui.Glyph("\uE8D6", 20); }
                        var texts = Ui.Stack(Ui.Text(p.Title, 13, true), Ui.Text(p.Artist ?? "", 12, false, "Fg2")); texts.VerticalAlignment = VerticalAlignment.Center;
                        var top = new DockPanel { Margin = new Thickness(8, 8, 8, 4) }; top.Children.Add(pic); top.Children.Add(texts);
                        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                        bar.Children.Add(Ui.Icon("\uE892", "Précédent", async () => await s.TrySkipPreviousAsync()));
                        bar.Children.Add(Ui.Icon(playing ? "\uE769" : "\uE768", playing ? "Pause" : "Lecture", async () => { await s.TryTogglePlayPauseAsync(); }, 19));
                        bar.Children.Add(Ui.Icon("\uE893", "Suivant", async () => await s.TrySkipNextAsync()));
                        if (card != null)
                        {
                            pic.Width = pic.Height = 40; top.Margin = new Thickness(0); top.Children.Clear();
                            DockPanel.SetDock(bar, Dock.Right); top.Children.Add(bar); top.Children.Add(pic); top.Children.Add(texts);
                            host.Children.Clear(); host.Children.Add(top); card.Visibility = Visibility.Visible; return;
                        }
                        host.Children.Clear(); host.Children.Add(Ui.Head("À l'écoute")); host.Children.Add(top); host.Children.Add(bar);
                    }
                    catch (Exception e) { Log.Write("Lecture en cours", e); }
                    finally { busy = false; }
                }
                Update(); w.Refresh += Update;
            }
            catch (Exception e) { Log.Write("Contrôle multimédia", e); }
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

        /// <summary>Les derniers téléchargements en grandes vignettes, rangés par jour ; un clic ouvre, et on peut les glisser ailleurs.</summary>
        public static UIElement Downloads(PanelWindow w, string dir)
        {
            const int Side = 104; var root = new DockPanel { Width = 4 * Side + 20, MaxHeight = 640 }; var list = new StackPanel(); var shown = new List<(Image img, string path)>();
            var title = Ui.Title("Téléchargements"); DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
            var foot = Ui.Stack(Ui.Line(), Ui.Row("\uE8B7", "Ouvrir le dossier", () => { w.Dismiss(); Shell.Open(dir); })); DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            try
            {
                var files = new DirectoryInfo(dir).GetFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).OrderByDescending(f => f.LastWriteTime).Take(28).ToList();
                foreach (var day in files.GroupBy(f => Day(f.LastWriteTime)))
                {
                    list.Children.Add(Ui.Head(day.Key)); var grid = new WrapPanel { ItemWidth = Side, HorizontalAlignment = HorizontalAlignment.Left }; list.Children.Add(grid);
                    foreach (var f in day) grid.Children.Add(Card(f));
                }
                if (files.Count == 0) list.Children.Add(Ui.Wrap("Aucun fichier pour l'instant."));
            }
            catch (Exception e) { Log.Write("Téléchargements", e); list.Children.Add(Ui.Wrap("Dossier inaccessible.")); }
            Load(); return root;

            string Day(DateTime t) { int d = (DateTime.Today - t.Date).Days; return d <= 0 ? "Aujourd'hui" : d == 1 ? "Hier" : d < 7 ? "Cette semaine" : d < 31 ? "Ce mois-ci" : "Plus ancien"; }
            Button Card(FileSystemInfo f)
            {
                var img = new Image { Width = 80, Height = 72, Margin = new Thickness(0, 4, 0, 6), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); shown.Add((img, f.FullName));
                var name = Ui.Text(f.Name, 12).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxHeight = 34; });
                var b = new Button { Content = Ui.Stack(img, name), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(6, 4, 6, 6), VerticalAlignment = VerticalAlignment.Top, ToolTip = f.Name }; AutomationProperties.SetName(b, f.Name);
                Point? press = null;
                b.Click += (s, e) => { w.Dismiss(); Shell.Open(f.FullName); };
                b.PreviewMouseLeftButtonDown += (s, e) => press = e.GetPosition(b);
                b.PreviewMouseLeftButtonUp += (s, e) => press = null;
                b.PreviewMouseMove += (s, e) =>
                {
                    if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(b) - press.Value).Length < 6) return;
                    press = null; b.ReleaseMouseCapture(); e.Handled = true;
                    // Comme dans l'Explorateur : déplacé sur le même disque, copié ailleurs (Ctrl : toujours copier).
                    w.Hold = true; try { Dragging.File(b, f.FullName, img.Source, DragDropEffects.Copy | DragDropEffects.Move); } finally { w.Hold = false; }
                    if (!File.Exists(f.FullName) && !Directory.Exists(f.FullName)) b.Visibility = Visibility.Collapsed;
                };
                return b;
            }
            async void Load() { foreach (var (img, path) in shown) { if (!w.IsVisible && w.IsLoaded) return; img.Source = await Task.Run(() => Icons.Preview(path, 160)); } }
        }

        // ------------------------------------------------------------------ Le dock lui-même

        public static UIElement DockMenu(PanelWindow w, DockWindow dock) => Ui.Stack(
            Ui.Row(Settings_, "Réglages du dock…", () => w.Replace(DockSettings(w, dock))),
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

        static UIElement Notices(PanelWindow w, DockWindow dock)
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

        /// <summary>Ligne qui montre le raccourci clavier ; un clic, puis les touches voulues, le remplace.</summary>
        static UIElement Shortcut(DockWindow dock)
        {
            var S = Settings.Current; Button row = null; bool waiting = false;
            string Name()
            {
                if (S.HotkeyKey == 0) return "aucun";
                var m = (ModifierKeys)S.HotkeyMods; var k = KeyInterop.KeyFromVirtualKey(S.HotkeyKey); string t = k >= Key.D0 && k <= Key.D9 ? k.ToString().Substring(1) : k.ToString();
                return (m.HasFlag(ModifierKeys.Windows) ? "Win + " : "") + (m.HasFlag(ModifierKeys.Control) ? "Ctrl + " : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt + " : "") + (m.HasFlag(ModifierKeys.Shift) ? "Maj + " : "") + t;
            }
            void Show(string t) { ((TextBlock)((Grid)row.Content).Children[1]).Text = t; AutomationProperties.SetName(row, t); }
            void Rest() { waiting = false; dock.Hotkey(true); Show("Raccourci : " + Name() + (dock.HotkeyTaken && S.HotkeyKey != 0 ? " (déjà pris)" : "")); }
            row = Ui.Row("\uE765", "", () => { waiting = true; dock.Hotkey(false); Keyboard.Focus(row); Show("Appuie sur les touches… (Suppr : aucun)"); });
            row.ToolTip = "Ouvre Paramètres depuis n'importe où. Clique pour le changer.";
            row.LostKeyboardFocus += (s, e) => { if (waiting) Rest(); };
            row.PreviewKeyDown += (s, e) =>
            {
                if (!waiting) return;
                e.Handled = true; var k = e.Key == Key.System ? e.SystemKey : e.Key; var m = Keyboard.Modifiers;
                if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) m |= ModifierKeys.Windows; // WPF ne le signale pas
                if (k == Key.Delete || k == Key.Back) { S.HotkeyKey = 0; Settings.Save(); Rest(); return; }
                if (k >= Key.LeftShift && k <= Key.RightAlt || k == Key.LWin || k == Key.RWin || k == Key.ImeProcessed || k == Key.DeadCharProcessed || k == Key.None) return;
                // Sans Ctrl, Alt ou Win, la touche ne servirait plus à écrire ; seules F13 à F24 (Stream Deck) sont libres.
                if ((m & ~ModifierKeys.Shift) == 0 && !(k >= Key.F13 && k <= Key.F24)) return;
                S.HotkeyMods = (int)m; S.HotkeyKey = KeyInterop.VirtualKeyFromKey(k); Settings.Save(); Rest();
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
            root.Children.Add(bl); root.Children.Add(Ui.Slider("Flou", 0, 1, S.Blur, v => { S.Blur = Math.Round(v, 2); dock.SettingsChanged(); Blur(); }).With(x => { x.IsEnabled = Theme.CanBlur; x.Opacity = x.IsEnabled ? 1 : .4; }));
            if (!Theme.CanBlur) root.Children.Add(Ui.Wrap(Theme.Transparency ? "La carte graphique de ce PC ne permet pas le flou." : "Active « Effets de transparence » dans Windows : Paramètres › Personnalisation › Couleurs."));
            root.Children.Add(Ui.Switch("Ouvrir au démarrage de Windows", Settings.AutoStart, v => Settings.AutoStart = v));
            root.Children.Add(Ui.Switch("Masquer automatiquement", S.AutoHide, v => { S.AutoHide = v; dock.SettingsChanged(); }));
            root.Children.Add(Ui.Switch("Garder l'espace libre sous le dock", S.Reserve, v => { S.Reserve = v; dock.SettingsChanged(); }));
            root.Children.Add(Ui.Switch("Montrer les applications ouvertes", S.ShowRunning, v => { S.ShowRunning = v; dock.SettingsChanged(); }));
            root.Children.Add(Ui.Switch("Fond derrière les icônes", S.Plates, v => { S.Plates = v; Settings.Save(); dock.IconsChanged(); }));
            root.Children.Add(Ui.Switch("Captures d'écran (Win + Maj + S)", S.Captures, v => { S.Captures = v; Settings.Save(); dock.Captures(); }).With(x => x.ToolTip = "La capture se range en bas à droite. Coupé : l'outil de Windows."));
            if (S.HiddenApps.Count > 0) root.Children.Add(Ui.Row("\uED1A", $"Applications retirées ({S.HiddenApps.Count})…", () => Sub(x => HiddenApps(x, dock))));
            root.Children.Add(Shortcut(dock));
            root.Children.Add(Ui.Row("\uEA8F", "Notifications…", () => Sub(x => Notices(x, dock))));
            root.Children.Add(Ui.Row("\uE7B3", "Éléments affichés…", () => Sub(x => Items(x, dock))));
            root.Children.Add(Ui.Row("\uE945", "Alléger Windows…", () => Sub(Lighter)));
            root.Children.Add(Ui.Row("\uE896", $"Mise à jour… (version {Updater.Current.ToString(3)})", () => Task.Run(() => dock.LookForUpdate(true))));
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
