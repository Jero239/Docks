using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>
    /// Les paroles sur le bureau de l'écran principal, à la place des icônes et des widgets : un fond qui bat avec la musique, l'heure en grand, les titres à gauche, la barre de lecture en bas.
    /// Une simple fenêtre posée tout en bas de la pile, derrière toutes les autres. Dès qu'une fenêtre ou un jeu la cache en entier, plus rien n'est calculé ni dessiné.
    /// </summary>
    class Concert : Window
    {
        static Concert open; public static bool On => open != null && !open.leaving; /// <summary>Posée ou retirée.</summary>
        public static event Action Changed;
        public static void Toggle(DockWindow dock) { if (On) open.Leave(); else if (open == null) { open = new Concert(dock); open.Appear(); Changed?.Invoke(); } }
        /// <summary>Chaque seconde : le titre, ce qui vient, et si on voit encore la scène.</summary>
        public static void Tick() => open?.Beat();
        public static void Place() => open?.Put();
        /// <summary>L'animation choisie a changé.</summary>
        public static void Restyle() => open?.Style_();
        /// <summary>La pochette en cours et ses couleurs, pour les montrer dans les réglages.</summary>
        public static (BitmapSource, Hues) Colours => (open?.painted as BitmapSource, open?.hues ?? Plain_); static readonly Hues Plain_ = new Hues(.05, .9, .7, .72);
        Look look; double idle;
        /// <summary>Le compte Spotify vient d'être relié, ou retiré.</summary>
        public static void Relist() { if (open != null) { open.asked = DateTime.MinValue; open.coming = open.gone = null; open.Beat(); } }
        public static string Word => On ? "Retirer du bureau" : "Sur le bureau";

        readonly DockWindow dock; readonly Grid root = new Grid(), all = new Grid { Opacity = 0 }; readonly Scenery back = new Scenery(); readonly Canvas words = new Canvas { IsHitTestVisible = false }; readonly StackPanel side = new StackPanel { VerticalAlignment = VerticalAlignment.Center }, note = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly System.Windows.Shapes.Path clock = new System.Windows.Shapes.Path { Fill = Brushes.White, Opacity = .94, Stretch = Stretch.Uniform }; readonly TextBlock date = Ui.Text("", 16, true); readonly StackPanel top = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top }; readonly Grid mid = new Grid(); string told;
        readonly Border board = new Border { Background = Brushes.Transparent, Padding = new Thickness(Rim) }; const double Rim = 6; // rien ne touche le bord du panneau : la carte graphique le ferait réapparaître de l'autre côté. Et un fond, même invisible : sans lui le panneau prend la taille de son contenu et l'étire
        readonly Viewport2DVisual3D turned = new Viewport2DVisual3D(); readonly Viewport3D view = new Viewport3D { HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = false };
        readonly StackPanel keys = new StackPanel { Orientation = Orientation.Horizontal }; readonly TextBlock past = Ui.Text("", 12, true, "Fg2"), rest = Ui.Text("", 12, true, "Fg2"); readonly Slider seek, sound; readonly Button mute, looks; readonly Capsule bar; readonly DispatcherTimer let = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }, slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        readonly Playhead head = new Playhead(); Track track; string key; Song song; int[] part = new int[0]; Act act; int now = -2, load, shownPart = -1; Hues hues = Hues.Plain; ImageSource painted; Origin from; List<Tune> coming, gone; DateTime asked = DateTime.MinValue, retry = DateTime.MaxValue, empty = DateTime.MaxValue; string listed; double flow; DateTime flowAt;
        bool leaving, asleep, dark, running, moving, hearing; TimeSpan drawn; double unit = 1;
        public IntPtr Hwnd { get; private set; } double K = 1;
        static Settings S => Settings.Current;
        static bool Still => !Anim.On || Modes.LyricsStyle == 2;

        Concert(DockWindow dock)
        {
            this.dock = dock; Title = "Paroles sur le bureau"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Background = Brushes.Black; UseLayoutRounding = true; FontSize = 13; AutomationProperties.SetAutomationId(this, "stage"); SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg");
            foreach (var (k, c) in new (string, uint)[] { ("Fg", 0xFFFFFFFF), ("Fg2", 0xB8FFFFFF), ("Fill", 0x2EFFFFFF), ("FillHover", 0x42FFFFFF), ("Card", 0x1FFFFFFF), ("Track", 0x38FFFFFF), ("Accent", 0xFFFFFFFF) }) { var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); Resources[k] = b; }
            top.Children.Add(date); top.Children.Add(clock); date.HorizontalAlignment = HorizontalAlignment.Center; AutomationProperties.SetAutomationId(date, "stage-date");

            seek = Ui.Level("Position dans le titre", 0, 1, 0, v => { if (moving) return; let.Stop(); let.Start(); }); seek.SmallChange = 5; seek.LargeChange = 10; let.Tick += (s, e) => { let.Stop(); if (track != null) head.Seek(track, seek.Value); };
            sound = Ui.Level("Volume de la musique", 0, 1, 0, v => { if (hearing) return; var a = from?.Sound(); if (a != null) Audio.SetApp(a.Exe, (float)v, false); else Audio.Set((float)v); Sign(v, false); }); foreach (var x in new[] { seek, sound }) { x.Style = (Style)Application.Current.Resources["Slim"]; x.VerticalAlignment = VerticalAlignment.Center; } seek.Width = 300; sound.Width = 92;
            mute = Ui.Icon("\uE995", "Couper la musique", () => { var a = from?.Sound(); if (a != null) Audio.SetApp(a.Exe, a.Volume, !a.Muted); else Audio.Muted = !Audio.Muted; Hear(); }, 14); looks = Ui.Icon("\uE790", "Ambiance", () => Menu(looks), 15); AutomationProperties.SetAutomationId(looks, "stage-looks"); var off = Ui.Icon("\uE711", "Retirer du bureau", Leave, 12); AutomationProperties.SetAutomationId(off, "stage-off");
            foreach (var t in new[] { past, rest }) { t.MinWidth = 36; System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); } rest.TextAlignment = TextAlignment.Right; seek.Margin = new Thickness(4, 0, 4, 0); past.Margin = new Thickness(8, 0, 0, 0); rest.Margin = new Thickness(0, 0, 10, 0); AutomationProperties.SetAutomationId(past, "stage-at");
            var line = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in new UIElement[] { keys, past, seek, rest, Gap(), mute, sound, Gap(), looks, off }) line.Children.Add(x); foreach (var b in new[] { mute, looks, off }) b.Focusable = false;
            bar = new Capsule { Most = 40, Child = line, Padding = new Thickness(8, 6, 8, 6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(150, 22, 22, 26)), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) };

            mid.Children.Add(words); mid.Children.Add(note); mid.Children.Add(top); mid.Children.Add(bar); all.Children.Add(mid); all.Children.Add(view);
            // La liste est un vrai panneau dans l'espace, tourné : son bord gauche est près de nous, le droit s'éloigne. On y clique comme à plat.
            board.Child = side; var skin = new DiffuseMaterial(Brushes.White); Viewport2DVisual3D.SetIsVisualHostMaterial(skin, true); turned.Material = skin; turned.Visual = board; view.Children.Add(new ModelVisual3D { Content = new AmbientLight(Colors.White) }); view.Children.Add(turned); root.Children.Add(back); root.Children.Add(all); Content = root;
            MouseRightButtonUp += (s, e) => { e.Handled = true; Menu(null); }; slow.Tick += (s, e) => Step(0);
            FrameworkElement Gap() => new Border { Width = 1, Height = 18, Margin = new Thickness(8, 0, 8, 0), Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)) };
        }

        // ------------------------------------------------------------------ Sa place : tout en bas, à la place du bureau

        async void Appear()
        {
            var s = WinForms.Screen.PrimaryScreen; var paper = await Task.Run(() => { try { return Mission.Alive(s) ?? Mission.Sharp(s, s.Bounds.Width); } catch (Exception e) { Log.Write("Fond des paroles", e); return null; } }); if (open != this || leaving) return; back.Open(paper);
            Hwnd = new WindowInteropHelper(this).EnsureHandle(); int on = 1; Native.DwmSetWindowAttribute(Hwnd, 12 /*reste visible quand on survole « Afficher le bureau »*/, ref on, 4); SetProp(Hwnd, "NonRudeHWND", new IntPtr(1)); // pas une appli en plein écran : la barre de Windows n'a pas à s'effacer
            Native.SetWindowLong(Hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(Hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW); HwndSource.FromHwnd(Hwnd).AddHook(Hook); var display = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); RegisterPowerSettingNotification(Hwnd, ref display, 0);
            if (World.On) try { Thin.Clear(this); back.Ground(new World.Floor(Hwnd)); Background = Brushes.Transparent; } catch (Exception e) { Log.Write("Fonds animés", e); }
            look = Looks.Now; Looks.Changed += Restyle; Put(); Show(); Put(); Widgets.Away(s.Bounds); Widgets.Settle(); Time(); back.Wake(); Anim.Glide(all, OpacityProperty, 1, 700, 150); Pulse.Listen(true); Beat();
        }
        async void Leave()
        {
            if (leaving) return; leaving = true; load++; let.Stop(); Anim.Glide(all, OpacityProperty, 0, 380); back.Calm(); Changed?.Invoke(); Pulse.Listen(false); await Task.Delay(Anim.On ? 620 : 1); Run(false); slow.Stop(); Widgets.Away(null); Looks.Changed -= Restyle; open = null; Close(); back.End(); Changed?.Invoke();
        }
        public bool Low; (System.Drawing.Rectangle b, System.Drawing.Rectangle w, double k) set;
        void Put()
        {
            if (Hwnd == IntPtr.Zero) return; var s = WinForms.Screen.PrimaryScreen; var b = s.Bounds; Native.SetWindowPos(Hwnd, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, Native.SWP_NOACTIVATE | 4 /*NOZORDER*/); K = Native.GetDpiForWindow(Hwnd) / 96.0; var w = s.WorkingArea; if (set == (b, w, K)) return; if (set.b != default && set.b != b) Widgets.Away(b); set = (b, w, K); back.Room(b.Width, b.Height);
            // Rien sous les docks : la place libre de l'écran, sauf pour le fond.
            all.Margin = new Thickness((w.Left - b.Left) / K, (w.Top - b.Top) / K, (b.Right - w.Right) / K, (b.Bottom - w.Bottom) / K); double wide = w.Width / K, high = w.Height / K; unit = Math.Max(.62, Math.Min(high / 980, wide / 1750)); double left = 64 * unit + 300 * unit;
            Tilt(366 * unit + 2 * Rim, high); view.Margin = new Thickness(44 * unit - Rim, 0, 0, 0); mid.Margin = new Thickness(left + 24 * unit, 0, 40 * unit, 0); double free = wide - left - 64 * unit;
            top.Margin = new Thickness(0, 34 * unit, 0, 0); date.FontSize = Math.Round(Math.Max(13, 19 * unit)); clock.Height = 168 * unit; clock.Margin = new Thickness(0, 10 * unit, 0, 0); bar.Margin = new Thickness(0, 0, 0, 26 * unit); seek.Width = Math.Max(120, Math.Min(320, free - 560));
            double from = 256 * unit, to = high - 110 * unit; words.Width = free; words.Height = Math.Max(160, to - from); words.HorizontalAlignment = HorizontalAlignment.Left; words.VerticalAlignment = VerticalAlignment.Top; words.Margin = new Thickness(0, from, 0, 0); shownPart = -1; now = -2; listed = null; act = null; words.Children.Clear();
        }
        /// <summary>Tourne la liste autour de son bord gauche, qui garde sa place et sa taille exactes.</summary>
        void Tilt(double w, double h)
        {
            const double Turn = 32 * Math.PI / 180; double far = 950 * unit, x = w * Math.Cos(Turn), z = -w * Math.Sin(Turn); board.Width = view.Width = w; board.Height = view.Height = h;
            turned.Geometry = new MeshGeometry3D { Positions = new Point3DCollection { new Point3D(0, -h / 2, 0), new Point3D(x, -h / 2, z), new Point3D(x, h / 2, z), new Point3D(0, h / 2, 0) }, TextureCoordinates = new PointCollection { new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0) }, TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 } };
            turned.CacheMode = new BitmapCache(Math.Max(1, K * 1.15)); view.Camera = new PerspectiveCamera(new Point3D(w / 2, 0, far), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(w / 2 / far) * 180 / Math.PI) { NearPlaneDistance = far / 20, FarPlaneDistance = far * 4 };
        }
        /// <summary>L'écran vient d'être éteint ou rallumé.</summary>
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m == 0x218 && w.ToInt64() == 0x8013 && l != IntPtr.Zero) { dark = Marshal.ReadInt32(l, 20) == 0; Beat(); } if (m == 0x47 /*a changé de place*/) back.Follow(); return IntPtr.Zero; }
        /// <summary>Cachée en entier par des fenêtres : on regarde qui se trouve en soixante-dix points de l'écran.</summary>
        bool Hidden()
        {
            var w = WinForms.Screen.PrimaryScreen.WorkingArea; for (int i = 0; i < 10; i++) for (int j = 0; j < 7; j++) if (Native.GetAncestor(Native.WindowFromPoint(new POINT { X = w.Left + w.Width * (2 * i + 1) / 20, Y = w.Top + w.Height * (2 * j + 1) / 14 }), 2) == Hwnd) return false; return true;
        }

        // ------------------------------------------------------------------ Le titre en cours

        async void Beat()
        {
            if (leaving || Hwnd == IntPtr.Zero) return; back.Follow(); bool sleep = dark || Hidden(); if (sleep != asleep) { asleep = sleep; Pulse.Listen(!sleep); } if (asleep) { Run(false); slow.Stop(); return; }
            Time(); var t = await Music.Read(); if (leaving || open != this) return;
            if (t != track)
            {
                var k = t == null ? null : t.Artist + "\n" + t.Title; bool other = k != key, mover = t?.App != track?.App; track = t; key = k; if (other) { Looks.Play(t?.Artist); look = Looks.Now; } if (mover) Source(); keys.Children.Clear(); if (t != null) { var b = Music.Buttons(t, 34, 17); foreach (Button x in b.Children) { x.Margin = new Thickness(1, 0, 1, 0); x.Focusable = false; } keys.Children.Add(b); }
                if (other) { asked = DateTime.MinValue; Load(); } if (other || t?.Art != painted) Paint(t?.Art as BitmapSource, other);
            }
            // Le lecteur est fermé depuis un moment : le bureau revient.
            if (t != null) empty = DateTime.MaxValue; else if (empty == DateTime.MaxValue) empty = DateTime.UtcNow.AddSeconds(60); else if (DateTime.UtcNow > empty) { Leave(); return; }
            if (!ReferenceEquals(look, Looks.Now)) Style_(); if (track != null && DateTime.UtcNow > retry) Load(); Times(); Hear(); Ask(); List(); bool plays = track?.Playing == true; Run(plays && !Still); if (plays && Still) slow.Start(); else slow.Stop(); if (!plays) Step(0);
        }
        async void Source() { var id = track?.App; from = null; if (id == null) return; var o = await Origin.Find(id); if (track?.App != id) return; from = o; Audio.ForgetApps(); Hear(); }
        void Hear()
        {
            var a = from?.Sound(); float v = a?.Volume ?? Audio.Volume; if (v < 0) { mute.Visibility = sound.Visibility = Visibility.Collapsed; return; } mute.Visibility = sound.Visibility = Visibility.Visible; if (!sound.IsMouseCaptureWithin) { hearing = true; sound.Value = v; hearing = false; } Sign(v, a?.Muted ?? Audio.Muted);
        }
        void Sign(double v, bool cut) { ((TextBlock)mute.Content).Text = cut || v <= 0 ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995"; sound.Opacity = cut ? .4 : 1; }
        void Times()
        {
            var (at, end) = track == null ? (0, 0) : head.Read(track); bool some = end > 0; past.Visibility = seek.Visibility = rest.Visibility = some ? Visibility.Visible : Visibility.Collapsed; if (!some || let.IsEnabled || seek.IsMouseCaptureWithin) return;
            moving = true; seek.Maximum = end; seek.Value = at; moving = false; past.Text = Clock(at); rest.Text = Clock(end); string Clock(double s) => TimeSpan.FromSeconds(Math.Floor(s)).ToString(s >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
        }
        /// <summary>L'heure en très grand : des chiffres étroits, étirés vers le haut.</summary>
        void Time()
        {
            var t = DateTime.Now; var s = t.ToString("H:mm"); if (s == told) return; told = s; date.Text = t.ToString("dddd d MMMM", CultureInfo.GetCultureInfo("fr-FR")); AutomationProperties.SetName(clock, s);
            var f = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Condensed), 200, Brushes.White, 1); var g = f.BuildGeometry(new Point()).Clone(); g.Transform = new ScaleTransform(1, 1.55); g.Freeze(); clock.Data = g;
        }

        async void Load()
        {
            int mine = ++load; retry = DateTime.MaxValue; song = null; now = -2; shownPart = -1; Say(null); words.Children.Clear(); act = null; back.Plate(null); var t = track; if (t == null) { Say("Rien en lecture"); return; }
            try
            {
                await Task.Delay(500); if (mine != load) return; double length = head.Read(t).end; var s = await Task.Run(() => LyricBook.Get(t.Artist, t.Title, length)); if (mine != load) return;
                if (s?.Instrumental == true) Say("Instrumental"); else if (s == null || s.Lines.Count == 0) Say("Pas de paroles pour ce titre"); else if (!s.Timed) Say("Paroles sans rythme pour ce titre"); else { song = s; Parts(); }
            }
            catch (Exception e) { if (mine != load) return; if (!(e is WebException)) Log.Write("Paroles sur le bureau", e); retry = DateTime.UtcNow.AddSeconds(15); Say("Paroles injoignables"); }
        }
        void Say(string text) { note.Children.Clear(); if (text != null) { note.Children.Add(Ui.Text(text, Math.Round(22 * unit), true, "Fg2").With(x => AutomationProperties.SetAutomationId(x, "stage-note"))); Anim.Enter(note, 0, 10); } }
        /// <summary>Coupe le titre en passages : à chaque silence, et toutes les quatre lignes. Le fond (et l'animation, si elle est automatique) change avec eux.</summary>
        void Parts() { int n = 0, lines = 0; part = new int[song.Lines.Count]; for (int i = 0; i < part.Length; i++) { if (song.Lines[i].Text == "" && lines > 0 || lines >= 4) { n++; lines = 0; } if (song.Lines[i].Text != "") lines++; part[i] = n; } }
        async void Paint(BitmapSource art, bool other)
        {
            painted = art; (Hues h, float[] m) = art == null ? (Hues.Plain, null) : await Task.Run(() => { try { return (Hues.Read(art), Lyrics.Flow.Melt(art)); } catch (Exception e) { Log.Write("Couleurs des paroles", e); return (Hues.Plain, (float[])null); } }); if (art != painted || leaving) return;
            hues = h; listed = null; List(); now = -2; act = null; words.Children.Clear(); if (song == null) shownPart = -1;
            if (art == null && other) { await Task.Delay(2500); if (painted != null || leaving) return; } // la pochette arrive souvent après le titre : le fond d'avant reste en attendant
            back.Song(m == null ? null : art, m, h); back.Show(look.Back, Act.Seed(key) + Math.Max(0, shownPart));
        }

        // ------------------------------------------------------------------ Les titres, à gauche : avant, maintenant, ensuite

        async void Ask()
        {
            if (!Spotify.Linked || track == null || track.App.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) < 0 && !Spotify.Trial) { coming = null; return; } if ((DateTime.UtcNow - asked).TotalSeconds < 25) return; asked = DateTime.UtcNow; var k = key;
            await Task.Delay(700); var n = await Spotify.Next(); if (gone == null) gone = await Spotify.Recent(); if (k == key && n != null) { coming = n; List(); }
        }
        void List()
        {
            var t = track; var after = (coming ?? new List<Tune>()).Where(x => t == null || !x.Is(t.Title, t.Artist)).Take(4).ToList(); var before = Played.Before(t, 3, gone); var k = key + "|" + (t?.Art == null) + "|" + string.Join("|", before.Concat(after).Select(x => x.Title + (x.Art == null))) + "|" + before.Count + unit; if (k == listed) return; bool first = listed == null; listed = k; side.Children.Clear();
            for (int i = 0; i < before.Count; i++) side.Children.Add(Line(before[i], .34 + .14 * (i + 3 - before.Count), "stage-before-" + (before.Count - i)));
            if (t != null)
            {
                double big = 300 * unit, edge = 12 * unit; var pic = Music.Picture(t, big, 14 * unit); var name = Ui.Text(t.Title, Math.Round(Math.Max(16, 24 * unit)), true); var who = Ui.Text(t.Artist, Math.Round(Math.Max(13, 17 * unit)), false, "Fg2"); name.Margin = new Thickness(2, 12 * unit, 2, 0); who.Margin = new Thickness(2, 2, 2, 2); AutomationProperties.SetAutomationId(name, "stage-title"); AutomationProperties.SetAutomationId(who, "stage-artist");
                // Une tuile de verre, dont le bord prend la lumière en haut à gauche et en bas à droite.
                var light = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(200, 255, 255, 255), 0), new GradientStop(Color.FromArgb(50, 255, 255, 255), .35), new GradientStop(Color.FromArgb(40, 255, 255, 255), .7), new GradientStop(Color.FromArgb(170, 255, 255, 255), 1) }, 55); light.Freeze(); var glass = new LinearGradientBrush(Color.FromArgb(74, 255, 255, 255), Color.FromArgb(34, 255, 255, 255), 70); glass.Freeze();
                side.Children.Add(new Border { Width = big + 2 * edge + 3, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(24 * unit), Padding = new Thickness(edge), BorderThickness = new Thickness(1.5), BorderBrush = light, Background = glass, Child = Ui.Stack(Music.Keys(pic, t), name, who), Margin = new Thickness(0, before.Count > 0 ? 12 * unit : 0, 0, after.Count > 0 ? 12 * unit : 0) });
            }
            for (int i = 0; i < after.Count; i++) side.Children.Add(Line(after[i], .86 - .15 * i, "stage-next-" + (i + 1))); if (!first) Anim.Cascade(side, 0, 22);
        }
        UIElement Line(Tune t, double shown, string id)
        {
            double h = 46 * unit; var pic = Music.Picture(t.Art, h, 8 * unit); DockPanel.SetDock(pic, Dock.Left); var name = Ui.Text(t.Title, Math.Round(Math.Max(13, 15 * unit)), true); AutomationProperties.SetAutomationId(name, id); var s = Ui.Stack(name, Ui.Text(t.Artist, Math.Round(Math.Max(12, 13 * unit)), false, "Fg2")); s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(12 * unit, 0, 0, 0);
            return new DockPanel { Opacity = shown, Margin = new Thickness(13 * unit, 5 * unit, 0, 5 * unit), Children = { pic, s } };
        }

        // ------------------------------------------------------------------ Image par image, seulement pendant que la musique joue et que la scène se voit

        void Run(bool on) { if (on == running) return; running = on; drawn = TimeSpan.Zero; if (on) CompositionTarget.Rendering += Frame; else CompositionTarget.Rendering -= Frame; }
        void Frame(object s, EventArgs e) { var t = ((RenderingEventArgs)e).RenderingTime; double gap = (t - drawn).TotalSeconds; if (gap < .0145) return; bool first = drawn == TimeSpan.Zero; drawn = t; Step(first ? 0 : Math.Min(.1, gap)); }
        void Step(double dt)
        {
            if (track == null || leaving) return; var (at, end) = head.Read(track); double p = Smooth(at) + Lyrics.ShiftOf(key), kick = Still || track.Playing == false ? 0 : Pulse.Kick, high = Still || track.Playing == false ? 0 : Pulse.High; Verse v = null; bool still = Still;
            if (song != null && end > 0)
            {
                int i = song.Lines.FindLastIndex(x => x.At <= p + .1); v = i < 0 ? null : song.Lines[i]; int n = i < 0 ? 0 : part[i];
                if (n != shownPart || act == null) { bool other = shownPart >= 0 && n != shownPart; if (act == null || Kind(n) != act.Kind) { Swap(Kind(n)); now = -2; } shownPart = n; if (other) back.Show(look.Back, Act.Seed(key) + n); }
                if (i != now) { if (i >= 0) act.Say(v); now = i; back.Plate(act.Plate); AutomationProperties.SetItemStatus(words, v?.Text ?? ""); AutomationProperties.SetName(this, "Paroles sur le bureau"); }
                // Chaque mot donne aussi un petit coup ; un vrai quand le son ne s’entend pas (il sort ailleurs).
                if (!still && v != null) { var b = v.Beats.LastOrDefault(x => x.At <= p); if (b.Length > 0) kick = Math.Max(kick, (Pulse.Alive ? .22 : .6) * Math.Exp(-(p - b.At) / .16)); }
                act.Shine = look.Feel(Look.Light, kick, high); act.Draw(still ? 1e7 : p, look.Feel(Look.Words, kick, high), still ? 1 : dt);
            }
            // Sans paroles, le fond change quand même, toutes les demi-minutes.
            else if (!still && (idle += dt) > 30) { idle = 0; back.Show(look.Back, Act.Seed(key) + ++extra); }
            var sign = (v?.Text, act?.Kind ?? 0, back.AutomationId); if (sign != signed) { signed = sign; AutomationProperties.SetItemStatus(this, sign.Item1 + "|" + sign.Item2 + "|" + sign.Item3); }
            if (!still) back.Draw(dt, look.Feel(Look.Ground, kick, 0), look.Feel(Look.Ground, 0, high), look.Feel(Look.Light, kick, high));
        }
        /// <summary>Le lecteur se corrige parfois d'un rien : on le rattrape sans à-coup.</summary>
        double Smooth(double p) { var t = DateTime.UtcNow; double dt = (t - flowAt).TotalSeconds, next = flow + (track?.Playing == true ? dt : 0); flowAt = t; return flow = dt > .5 || Math.Abs(p - next) > .35 ? p : next + (p - next) * Math.Min(1, dt * 4); }
        static readonly int[] turns = { Act.Thread, Act.Mosaic, Act.Block, Act.Bulge, Act.Giant, Act.Press, Act.Thread, Act.Fall, Act.Wall };
        int Kind(int n) => Still ? Act.Thread : look.Style != Act.Auto ? look.Style : turns[(Act.Seed(key) + n) % turns.Length];
        void Swap(int kind)
        {
            foreach (Act x in words.Children.OfType<Act>().ToList()) { Anim.Glide(x, OpacityProperty, 0, 260); Drop(x); } act = Act.Of(kind, words.Width, words.Height, look.Write(hues), look.Font); words.Children.Add(act); Anim.Enter(act, 0, 0, 360); async void Drop(Act x) { await Task.Delay(280); words.Children.Remove(x); }
        }
        int extra; (string, int, int) signed;
        void Style_()
        {
            var was = look; look = Looks.Now; if (was.Back != look.Back) back.Show(look.Back, Act.Seed(key) + Math.Max(0, shownPart)); if (was.Style == look.Style && was.Font == look.Font && was.Ink == look.Ink && was.Sung == look.Sung && was.Small == look.Small) return;
            now = -2; shownPart = -1; act = null; words.Children.Clear(); back.Plate(null); if (!running) Step(0);
        }

        void Menu(FrameworkElement at)
        {
            var r = new System.Drawing.Rectangle(0, 0, 1, 1); if (at != null) { var p = at.PointToScreen(new Point()); r = new System.Drawing.Rectangle((int)p.X, (int)p.Y - (int)(120 * K), (int)(at.ActualWidth * K), (int)(at.ActualHeight * K)); } else { Native.GetCursorPos(out var c); r.X = c.X; r.Y = c.Y; }
            dock.OpenBeside(w =>
            {
                var s = new StackPanel { MinWidth = 200 }; if (Looks.Kept.Count > 0) { s.Children.Add(Ui.Head("Ambiances")); foreach (var l in Looks.Kept.Take(8)) s.Children.Add(Ui.Row(null, l.Name, () => { w.Dismiss(); Looks.Use(l); }, Ui.Tick(l.Same(look)))); s.Children.Add(Ui.Head("Mots")); }
                foreach (var (v, name) in Act.All) s.Children.Add(Ui.Row(null, name, () => { w.Dismiss(); Looks.Change(x => x.Style = v); }, Ui.Tick(look.Style == v)));
                s.Children.Add(Ui.Line()); s.Children.Add(Ui.Row(null, "Réglages…", () => { w.Dismiss(); Prefs.Open(dock, "stage"); })); if (!Looks.Kept.Any(l => l.Same(look))) s.Children.Add(Ui.Row(null, "Garder cette ambiance", () => { w.Dismiss(); Looks.Keep(); })); s.Children.Add(Ui.Row(null, "Retirer du bureau", () => { w.Dismiss(); Leave(); })); return Ui.AsMenu(s);
            }, r, K);
        }

        [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string name, IntPtr v);
        [DllImport("user32")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid what, int flags);

        /// <summary>Pour les widgets : tout en bas, comme eux.</summary>
        public static Concert Floor => open != null && open.Hwnd != IntPtr.Zero ? open : null;
    }
}
