using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Manager = global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = global::Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Docks
{
    /// <summary>Le titre en cours, quel que soit le lecteur (Spotify, navigateur…). Une nouvelle instance à chaque changement.</summary>
    class Track
    {
        public string Title, Artist, App; public bool Playing; public ImageSource Art; public Session Session;
        public string Label => string.IsNullOrEmpty(Artist) ? Title : Title + " – " + Artist;
        public async void Toggle() { try { await Session.TryTogglePlayPauseAsync(); } catch (Exception e) { Log.Write("Lecture ou pause", e); } }
        public async void Next() { try { await Session.TrySkipNextAsync(); } catch (Exception e) { Log.Write("Titre suivant", e); } }
        public async void Previous() { try { await Session.TrySkipPreviousAsync(); } catch (Exception e) { Log.Write("Titre précédent", e); } }
    }

    /// <summary>L'application qui joue le titre : son nom, son icône, sa fenêtre et son propre volume.</summary>
    class Origin
    {
        public string Id, Name, Path, Exe;
        static bool Eq(string a, string b) => !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        /// <summary>Windows la donne par son nom d'application (« MSEdge »), ou par celui de son fichier (« Spotify.exe »).</summary>
        static bool Its(string id, string exe)
        {
            if (exe == null) return false; if (Eq(System.IO.Path.GetFileName(exe), id) || Eq(System.IO.Path.GetFileNameWithoutExtension(exe), id)) return true;
            int cut = id.IndexOf('_'); return cut > 0 && id.IndexOf('!') > cut && exe.IndexOf("\\WindowsApps\\" + id.Substring(0, cut) + "_", StringComparison.OrdinalIgnoreCase) >= 0; // du Store : le dossier porte le même nom
        }
        List<AppWindow> Open() => Running.Windows().Where(w => Eq(w.Aumid, Id) || Its(Id, w.Exe)).ToList();

        public static async Task<Origin> Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null; var o = new Origin { Id = id }; o.Exe = o.Open().Select(w => w.Exe).FirstOrDefault(e => e != null && !e.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase));
            await Task.Run(() =>
            {
                // Sans fenêtre, rangée près de l'heure : son programme tourne quand même.
                if (o.Exe == null) foreach (var p in System.Diagnostics.Process.GetProcessesByName(id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? id.Substring(0, id.Length - 4) : id)) using (p) o.Exe = o.Exe ?? Running.ExeOf((uint)p.Id);
                var shown = id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? null : Icons.DisplayName(Apps.AppsFolder + id);
                o.Path = shown != null ? Apps.AppsFolder + id : o.Exe; o.Name = shown ?? (o.Exe == null ? null : Apps.Describe(o.Exe) ?? System.IO.Path.GetFileNameWithoutExtension(o.Exe));
            });
            return o;
        }
        /// <summary>Devant : dans un navigateur, la fenêtre qui montre le titre. Rangée ou fermée, elle se rouvre.</summary>
        public void Show(string title)
        {
            var l = Open(); var w = l.FirstOrDefault(x => !string.IsNullOrEmpty(title) && x.Title.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) ?? l.FirstOrDefault();
            if (w != null) Running.Activate(w.Hwnd); else if (Path != null) Task.Run(() => Shell.Open(Path));
        }
        /// <summary>Son volume à elle ; null si Windows ne le donne pas, par exemple quand elle joue sur une autre sortie.</summary>
        public AppSound Sound() => Audio.Apps().FirstOrDefault(a => Eq(a.Exe, Exe) || Its(Id, a.Exe));
    }

    static class Music
    {
        /// <summary>Où la musique apparaît (Settings.Music).</summary>
        public const int InSettings = 0, InDock = 1, Both = 2, Nowhere = 3;
        public static bool Docked => Settings.Current.Music == InDock || Settings.Current.Music == Both;
        public static bool Paneled => Settings.Current.Music == InSettings || Settings.Current.Music == Both;

        static Manager manager; static Track now; static Task<Track> reading; static int again; static ulong artSize; static bool failed;

        /// <summary>Le même objet tant que rien ne change ; null si rien n'est ouvert. À appeler depuis le fil d'affichage.</summary>
        public static Task<Track> Read() => reading != null && !reading.IsCompleted ? reading : reading = Get();

        static async Task<Track> Get()
        {
            try
            {
                manager = manager ?? await Manager.RequestAsync();
                var s = manager.GetCurrentSession(); if (s == null) return now = null;
                var p = await s.TryGetMediaPropertiesAsync(); if (string.IsNullOrEmpty(p?.Title)) return now != null && now.App == s.SourceAppUserModelId ? now : now = null; // vide un instant entre deux titres
                bool playing = s.GetPlaybackInfo()?.PlaybackStatus == Status.Playing, same = now != null && now.App == s.SourceAppUserModelId && now.Title == p.Title && now.Artist == p.Artist;
                // Les lecteurs envoient souvent la pochette après le titre : on la relit un peu ensuite.
                if (!same) again = 4; var art = same ? now.Art : null; bool changed = !same || now.Playing != playing;
                if (again > 0)
                {
                    again--; var size = artSize; var read = p.Thumbnail == null ? null : await Cover(p.Thumbnail, same ? artSize : 0);
                    if (read != null) { art = read; changed = true; } else if (!same || p.Thumbnail == null) artSize = 0;
                }
                failed = false; if (changed) { now = new Track { Title = p.Title, Artist = p.Artist ?? "", App = s.SourceAppUserModelId, Playing = playing, Art = art, Session = s }; Played.Note(now); } return now;
            }
            catch (Exception e) { if (!failed) Log.Write("Lecture en cours", e); failed = true; return now; }
        }

        /// <summary>null si l'image est illisible, ou la même que celle déjà affichée.</summary>
        static async Task<ImageSource> Cover(global::Windows.Storage.Streams.IRandomAccessStreamReference r, ulong known)
        {
            try
            {
                using (var st = await r.OpenReadAsync()) using (var ms = new MemoryStream())
                {
                    if (st.Size == 0 || st.Size == known) return null;
                    await st.AsStreamForRead().CopyToAsync(ms); ms.Position = 0;
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 440; b.StreamSource = ms; b.EndInit(); b.Freeze(); artSize = st.Size; return b;
                }
            }
            catch { return null; } // pochette pas encore prête : relue au prochain passage
        }

        public static Border Picture(Track t, double side, double radius) => Picture(t?.Art, side, radius);
        public static Border Picture(ImageSource art, double side, double radius)
        {
            var pic = new Border { Width = side, Height = side, CornerRadius = new CornerRadius(radius) }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            if (art != null) pic.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill }; else { pic.SetResourceReference(Border.BackgroundProperty, "Fill"); pic.Child = Ui.Glyph("\uE8D6", side * .4); }
            return pic;
        }

        /// <summary>Les raccourcis de la souris sur une pochette : clic molette pour la pause, molette pour le volume, boutons de côté pour changer de titre.</summary>
        public static T Keys<T>(T cover, Track t) where T : UIElement
        {
            cover.MouseDown += (s, e) => e.Handled = Press(t, e.ChangedButton); cover.MouseWheel += (s, e) => { Louder(e.Delta > 0); e.Handled = true; }; return cover;
        }
        public static bool Press(Track t, System.Windows.Input.MouseButton b)
        {
            if (t == null) return false;
            switch (b) { case System.Windows.Input.MouseButton.Middle: t.Toggle(); return true; case System.Windows.Input.MouseButton.XButton1: t.Previous(); return true; case System.Windows.Input.MouseButton.XButton2: t.Next(); return true; default: return false; }
        }
        public static void Louder(bool up)
        {
            float v = Audio.Volume; if (v < 0) return; v = Math.Max(0, Math.Min(1, (float)(Math.Round(v * 50) + (up ? 1 : -1)) / 50)); Audio.Set(v);
            if (Settings.Current.Loud) LoudBubble.Tell(v, Audio.Muted, Audio.Head, Audio.Set);
        }

        public static StackPanel Buttons(Track t, double size = 0, double sign = 19)
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            bar.Children.Add(Ui.Icon("\uE892", "Précédent", t.Previous)); bar.Children.Add(Ui.Icon(t.Playing ? "\uE769" : "\uE768", t.Playing ? "Pause" : "Lecture", t.Toggle, sign)); bar.Children.Add(Ui.Icon("\uE893", "Suivant", t.Next));
            if (size > 0) foreach (Button b in bar.Children) { b.Width = b.Height = size; b.Margin = new Thickness(6, 0, 6, 0); }
            return bar;
        }

        /// <summary>Petit lecteur ouvert depuis la pochette du dock.</summary>
        public static UIElement Player(PanelWindow w, DockWindow dock)
        {
            const double Side = 220; var root = new StackPanel { Width = Side }; Track shown = null; bool first = true;
            async void Update()
            {
                var t = await Read(); if (!first && t == shown) return; first = false; shown = t; root.Children.Clear();
                if (t == null) { root.Children.Add(Ui.Wrap("Rien en lecture.")); return; }
                root.Children.Add(Keys(Picture(t, Side, 14), t));
                var names = Ui.Stack(Ui.Text(t.Title, 15, true), Ui.Text(t.Artist, 13, false, "Fg2")); foreach (TextBlock x in names.Children) x.ToolTip = x.Text; var top = new DockPanel { Margin = new Thickness(2, 12, 2, 0) }; if (t.Playing) { var dance = new Dance { Margin = new Thickness(10, 0, 0, 0) }; DockPanel.SetDock(dance, Dock.Right); top.Children.Add(dance); } top.Children.Add(names); root.Children.Add(top);
                root.Children.Add(new Progress(t, w) { Margin = new Thickness(0, 10, 0, 0) }); root.Children.Add(Buttons(t, 44, 26).With(b => b.Margin = new Thickness(0, 4, 0, 0)));
                root.Children.Add(Ui.Pill("Paroles", () => { w.Dismiss(); Lyrics.Open(dock); }).With(b => { AutomationProperties.SetAutomationId(b, "player-lyrics"); b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 8, 0, 0); }));
            }
            Update(); w.Refresh += Update; return root;
        }
    }

    /// <summary>Où en est le titre : une barre à tirer, le temps écoulé et celui qui reste. Absente si le lecteur ne le dit pas.</summary>
    class Progress : StackPanel
    {
        readonly Playhead head = new Playhead(); readonly System.Windows.Threading.DispatcherTimer let = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; bool moving;
        public Progress(Track t, PanelWindow w)
        {
            Slider bar = Ui.Level("Position dans le titre", 0, 1, 0, v => { if (moving) return; let.Stop(); let.Start(); }); bar.SmallChange = 5; bar.LargeChange = 10; bar.Style = (Style)Application.Current.Resources["Slim"]; AutomationProperties.SetAutomationId(bar, "player-at");
            TextBlock gone = Ui.Text("", 11, false, "Fg2"), left = Ui.Text("", 11, false, "Fg2"); foreach (var x in new[] { gone, left }) System.Windows.Documents.Typography.SetNumeralAlignment(x, FontNumeralAlignment.Tabular); DockPanel.SetDock(left, Dock.Right);
            Children.Add(bar); Children.Add(new DockPanel { LastChildFill = false, Margin = new Thickness(1, 0, 1, 0), Children = { gone, left } }); let.Tick += (s, e) => { let.Stop(); head.Seek(t, bar.Value); Show(); };
            string Say(double s) => TimeSpan.FromSeconds(Math.Max(0, s)).ToString(s >= 3600 ? "h\\:mm\\:ss" : "m\\:ss");
            void Show()
            {
                if (let.IsEnabled || bar.IsMouseCaptureWithin) return; var (at, end) = head.Read(t); Visibility = end > 0 ? Visibility.Visible : Visibility.Collapsed; if (end <= 0) return;
                moving = true; bar.Maximum = end; bar.Value = at; moving = false; gone.Text = Say(at); left.Text = "-" + Say(end - at);
            }
            Show(); w.Refresh += Show; Unloaded += (s, e) => { let.Stop(); w.Refresh -= Show; };
        }
    }

    /// <summary>Quatre petites barres qui dansent : quelque chose joue. Elles s'arrêtent dès qu'on ne les voit plus.</summary>
    class Dance : StackPanel
    {
        public Dance(double high = 16)
        {
            Orientation = Orientation.Horizontal; Height = high; VerticalAlignment = VerticalAlignment.Center; var pace = new[] { 430, 560, 380, 510 }; var rest = new[] { .45, .8, .6, .35 };
            for (int i = 0; i < 4; i++)
            {
                var size = new ScaleTransform(1, rest[i]); var b = new Border { Width = 3, Height = high, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0), RenderTransform = size, RenderTransformOrigin = new Point(.5, .5) }; b.SetResourceReference(Border.BackgroundProperty, "Accent"); Children.Add(b); int n = i;
                IsVisibleChanged += (s, e) => { if (IsVisible && Anim.On) { var a = new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(pace[n])) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(-140 * n), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(a, 30); size.BeginAnimation(ScaleTransform.ScaleYProperty, a); } else size.BeginAnimation(ScaleTransform.ScaleYProperty, null); };
            }
        }
    }

    /// <summary>Case du dock : la pochette, assombrie avec un symbole de lecture quand c'est en pause.</summary>
    class CoverFace : Grid
    {
        public Track Track { get; private set; }
        public CoverFace() { Margin = new Thickness(5); }
        public void Set(Track t)
        {
            if (t == Track) return; Track = t; Children.Clear(); if (t == null) return;
            var pic = Music.Picture(t, 54, 13); Children.Add(pic); if (IsLoaded) Anim.Grow(pic as FrameworkElement, .8); if (t.Playing) return;
            var play = Ui.Glyph("\uE768", 22); play.Foreground = Brushes.White; Children.Add(new Border { CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), Child = play });
        }
    }
}
