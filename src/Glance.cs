using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>
    /// Coup d'œil : Espace montre en grand le fichier choisi, sans l'ouvrir. La fenêtre ne prend jamais le clavier :
    /// les flèches continuent de changer de fichier dans l'Explorateur, et l'aperçu suit.
    /// </summary>
    static class Glance
    {
        static Viewer open; static volatile bool on; static IntPtr source; static volatile int turn; static bool ours;
        public static bool On => on;

        /// <summary>Espace ou Échap, pris par le crochet clavier.</summary>
        public static void Key()
        {
            if (on) { Close(); return; }
            var h = Native.GetForegroundWindow(); int mine = ++turn; var ui = Dispatcher.CurrentDispatcher;
            // L'Explorateur répond parfois lentement : on l'interroge à part, puis on suit sa sélection.
            var t = new Thread(() =>
            {
                string had = null;
                try
                {
                    while (turn == mine)
                    {
                        var now = Picked.In(h); if (now == null && had == null) return; // rien de choisi
                        if (now != null && now != had) { had = now; ui.BeginInvoke(new Action(() => { if (turn == mine && Native.GetForegroundWindow() == h) { ours = false; Open(now, h); } })); }
                        Thread.Sleep(120);
                    }
                }
                catch (Exception e) { Log.Write("Coup d'œil : sélection", e); }
            }) { IsBackground = true, Name = "Coup d'œil" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        /// <summary>Un fichier d'un menu du dock.</summary>
        public static void Show(string path) { turn++; ours = true; Open(path, Native.GetForegroundWindow()); }

        static void Open(string path, IntPtr from) { source = from; if (open == null) { open = new Viewer(WinForms.Screen.FromHandle(from)); on = true; } open.Show(path); }
        public static void Close() { turn++; on = false; var w = open; open = null; w?.Leave(); }
        /// <summary>On est passé à autre chose.</summary>
        public static void Follow() { if (on && Native.GetForegroundWindow() != source) Close(); }

        // ------------------------------------------------------------------ Depuis le crochet clavier : très court

        /// <summary>Vrai si la touche revient à l'aperçu ouvert.</summary>
        public static bool Mine() => on && Native.GetForegroundWindow() == source && (ours || InFiles());
        /// <summary>Le clavier est dans une liste de fichiers : ni un nom qu'on change, ni la barre d'adresse, ni la recherche.</summary>
        public static bool InFiles()
        {
            var h = Native.GetForegroundWindow(); var c = Native.Class(h); if (c != "CabinetWClass" && c != "Progman" && c != "WorkerW") return false;
            var i = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() }; if (!GetGUIThreadInfo(Native.GetWindowThreadProcessId(h, out _), ref i) || i.hwndFocus == IntPtr.Zero) return false;
            return Native.Class(GetParent(i.hwndFocus)) == "SHELLDLL_DefView" && Native.Class(i.hwndFocus) != "Edit";
        }
        [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int cbSize, flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
        [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO i);
        [DllImport("user32")] static extern IntPtr GetParent(IntPtr h);

        /// <summary>Le fichier choisi dans une fenêtre de l'Explorateur (son onglet affiché) ou sur le bureau.</summary>
        static class Picked
        {
            static readonly Guid Browser = new Guid("000214E2-0000-0000-C000-000000000046");
            [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IServiceProvider { [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object got); }
            [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IShellBrowser { [PreserveSig] int GetWindow(out IntPtr h); }

            public static string In(IntPtr h)
            {
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")), windows = shell.Windows(), view = null;
                    if (Native.Class(h) == "CabinetWClass")
                    {
                        var tab = Native.FindWindowEx(h, IntPtr.Zero, "ShellTabWindowClass", null); int n = windows.Count;
                        for (int i = 0; i < n && view == null; i++) { dynamic w = windows.Item(i); if (w != null && (long)w.HWND == (long)h && (tab == IntPtr.Zero || Tab(w) == tab)) view = w; }
                    }
                    else { object at = 0, root = null; int found = 0; view = windows.FindWindowSW(ref at, ref root, 8 /*le bureau*/, ref found, 1); }
                    if (view == null) return null;
                    dynamic items = view.Document.SelectedItems(); if (items.Count == 0) return null;
                    string path = items.Item(0).Path; return File.Exists(path) || Directory.Exists(path) ? path : null;
                }
                catch (COMException) { return null; } // la fenêtre se ferme ou change de dossier
                catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
            }
            static IntPtr Tab(object w)
            {
                Guid s = Browser, i = Browser; if (!(w is IServiceProvider p) || p.QueryService(ref s, ref i, out var b) != 0) return IntPtr.Zero;
                return ((IShellBrowser)b).GetWindow(out var h) == 0 ? h : IntPtr.Zero;
            }
        }
    }

    /// <summary>La fenêtre de verre du Coup d'œil, au milieu de l'écran, à la taille de ce qu'elle montre.</summary>
    class Viewer : Window
    {
        const double Round = 16, Head = 46, Side = 10;
        readonly WinForms.Screen screen; readonly Backdrop drop = new Backdrop(); readonly Border page = new Border { Margin = new Thickness(Side, 0, Side, Side) }, inner; readonly TextBlock name = Ui.Text("", 14, true);
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        IntPtr hwnd; double k = 1; string path; bool leaving; Action stop;

        public Viewer(WinForms.Screen s)
        {
            screen = s; Title = "Coup d'œil"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; UseLayoutRounding = true;
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg"); AutomationProperties.SetAutomationId(this, "glance");
            name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(16, 0, 12, 0); AutomationProperties.SetAutomationId(name, "glance-name");
            var go = Ui.Pill("Ouvrir", () => { var p = path; Glance.Close(); Shell.Open(p); }); go.VerticalAlignment = VerticalAlignment.Center; go.Focusable = false; AutomationProperties.SetAutomationId(go, "glance-open");
            var x = Ui.Icon("\uE8BB", "Fermer", Glance.Close, 10); x.Focusable = false; x.Width = 34; x.Margin = new Thickness(6, 0, 8, 0); x.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(x, "glance-close");
            var head = new DockPanel { Height = Head, Background = Brushes.Transparent }; System.Windows.Controls.DockPanel.SetDock(x, System.Windows.Controls.Dock.Right); System.Windows.Controls.DockPanel.SetDock(go, System.Windows.Controls.Dock.Right); head.Children.Add(x); head.Children.Add(go); head.Children.Add(name);
            head.MouseLeftButtonDown += (a, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            var all = new DockPanel(); System.Windows.Controls.DockPanel.SetDock(head, System.Windows.Controls.Dock.Top); all.Children.Add(head); all.Children.Add(page);
            inner = new Border { CornerRadius = new CornerRadius(Round), BorderThickness = new Thickness(1), Child = all }; inner.SetResourceReference(Border.BackgroundProperty, "PageTint"); inner.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var outer = new Border { CornerRadius = new CornerRadius(Round + 1), BorderThickness = new Thickness(1), Child = inner }; outer.SetResourceReference(Border.BorderBrushProperty, "StrokeOuter"); Content = outer;
            new WindowInteropHelper(this).Owner = drop.Hwnd; watch.Tick += (a, e) => Glance.Follow();
            Closed += (a, e) => { watch.Stop(); stop?.Invoke(); stop = null; drop.Show(false); drop.Dispose(); };
        }

        public async void Show(string p)
        {
            if (p == path || leaving) return; path = p;
            try
            {
                var got = await Read(p); if (p != path || leaving) { got.stop?.Invoke(); return; }
                stop?.Invoke(); stop = got.stop; name.Text = Path.GetFileName(p.TrimEnd('\\')) is string n && n != "" ? n : p; name.Opacity = got.named ? 0 : 1; page.Child = got.view; Fit(got.size); got.start?.Invoke();
            }
            catch (Exception e) { Log.Write("Coup d'œil sur " + p, e); if (hwnd == IntPtr.Zero) Glance.Close(); }
        }

        Size Room => new Size(screen.WorkingArea.Width / k * .74 - 2 * Side, screen.WorkingArea.Height / k * .84 - Head - Side);

        /// <summary>Se met à la taille du contenu, toujours centrée.</summary>
        void Fit(Size s)
        {
            var a = screen.WorkingArea; bool first = hwnd == IntPtr.Zero;
            if (first)
            {
                hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
                HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) =>
                {
                    if (m == 0x47 /*WM_WINDOWPOSCHANGED*/) Under(); if (m == 0x21 /*WM_MOUSEACTIVATE*/) { done = true; return new IntPtr(3 /*MA_NOACTIVATE*/); } return IntPtr.Zero;
                });
                Native.SetWindowPos(hwnd, IntPtr.Zero, a.Left + 60, a.Top + 60, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); k = Native.GetDpiForWindow(hwnd) / 96.0;
            }
            int wide = (int)(Math.Max(380, Math.Min(Room.Width, s.Width) + 2 * Side + 4) * k), high = (int)((Math.Min(Room.Height, s.Height) + Head + Side + 4) * k);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, a.Left + (a.Width - wide) / 2, a.Top + (a.Height - high) / 2, wide, high, Native.SWP_NOACTIVATE);
            if (!first) return;
            Opacity = Anim.On ? 0 : 1; base.Show(); drop.Show(true); Under(); watch.Start(); if (!Anim.On) return;
            drop.FadeIn(160); BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160))); Anim.Grow(page, .94, 260, 0, false);
        }
        void Under()
        {
            if (!Native.GetWindowRect(hwnd, out var r)) return; drop.Place(r); drop.SetShape(k, k, r.Width - 2 * k, r.Height - 2 * k, Round * k);
        }
        public void Leave()
        {
            if (leaving) return; leaving = true; IsHitTestVisible = false; watch.Stop(); if (!Anim.On || !IsVisible) { Close(); return; }
            var o = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)); o.CurrentTimeInvalidated += (s, e) => drop.SetOpacity(Opacity); o.Completed += (s, e) => Close(); BeginAnimation(OpacityProperty, o);
        }

        // ------------------------------------------------------------------ Ce qu'elle montre

        struct Sight { public UIElement view; public Size size; public Action start, stop; public bool named; }

        static readonly HashSet<string> Photos = Set(".png .jpg .jpeg .jfif .gif .bmp .tif .tiff .webp .heic .heif .avif .ico .jxr .dng .cr2 .nef .arw"), Films = Set(".mp4 .m4v .mov .mkv .avi .wmv .webm .mpg .mpeg .3gp .ts"), Sounds = Set(".mp3 .wav .m4a .aac .flac .wma .ogg .opus"),
            Never = Set(".exe .dll .zip .7z .rar .iso .msi .lnk .url .docx .xlsx .pptx .doc .xls .ppt");
        static HashSet<string> Set(string l) => new HashSet<string>(l.Split(' '), StringComparer.OrdinalIgnoreCase);

        async Task<Sight> Read(string p)
        {
            if (hwnd == IntPtr.Zero) { var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero); k = g.DpiX / 96; g.Dispose(); } // la vraie échelle est prise juste avant de se montrer
            if (Directory.Exists(p) || Away(p)) return await Plain(p); var x = Path.GetExtension(p);
            try
            {
                if (Photos.Contains(x)) return await Photo(p);
                if (Films.Contains(x) || Sounds.Contains(x)) return await Film(p, Sounds.Contains(x));
                if (x.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return await Pages(p);
                if (!Never.Contains(x) && await Task.Run(() => Words(p)) is string text) return Text(text);
            }
            catch (Exception e) { Log.Write("Coup d'œil : " + Path.GetExtension(p) + " illisible, " + e.GetType().Name); } // abîmé, protégé, ou un format que Windows ne lit pas
            return await Plain(p);
        }
        /// <summary>Resté dans le nuage : le lire le téléchargerait en entier.</summary>
        static bool Away(string p) { try { return ((int)File.GetAttributes(p) & 0x401000) != 0; } catch (Exception) { return false; } }

        async Task<Sight> Photo(string p)
        {
            var room = Room; double scale = k;
            var img = await Task.Run(() =>
            {
                try { return Upright(p, (int)(Math.Max(room.Width, room.Height) * scale)); }
                catch (Exception) { return Icons.Look(p).real ? Icons.Preview(p, 1024) as BitmapSource : null; } // sans le module de Windows, sa vignette suffit
            });
            if (img == null) throw new NotSupportedException();
            double w = img.PixelWidth / k, h = img.PixelHeight / k, f = Math.Min(1, Math.Min(room.Width / w, room.Height / h)); if (w * f < 160 && h * f < 160) f *= Math.Min(4, 160 / Math.Max(w * f, h * f)); // une toute petite image est agrandie
            var size = new Size(w * f, h * f); return new Sight { view = Rounded(img, size), size = size };
        }
        static FrameworkElement Rounded(BitmapSource img, Size s)
        {
            var i = new Image { Source = img, Width = s.Width, Height = s.Height, Clip = new RectangleGeometry(new Rect(s), 9, 9), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); AutomationProperties.SetAutomationId(i, "glance-photo"); return i;
        }
        /// <summary>L'image dans le bon sens, lue à la taille utile : une photo de téléphone est souvent enregistrée couchée.</summary>
        static BitmapSource Upright(string p, int most)
        {
            int turn = 0, wide, high;
            using (var f = Reading(p))
            {
                var frame = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; wide = frame.PixelWidth; high = frame.PixelHeight;
                try { if ((frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") is ushort o) turn = o == 3 ? 180 : o == 6 ? 90 : o == 8 ? 270 : 0; } catch (Exception) { } // tous les formats n'ont pas de sens de lecture
            }
            var b = new BitmapImage(); using (var f = Reading(p))
            {
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.StreamSource = f;
                if (Math.Max(wide, high) > most) { if (wide >= high) b.DecodePixelWidth = most; else b.DecodePixelHeight = most; } b.EndInit();
            }
            b.Freeze(); if (turn == 0) return b; var t = new TransformedBitmap(b, new RotateTransform(turn)); t.Freeze(); return t;
        }
        /// <summary>Sans empêcher de le déplacer ou de le supprimer pendant qu'on le regarde.</summary>
        static FileStream Reading(string p) => new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        async Task<Sight> Film(string p, bool sound)
        {
            var still = await Task.Run(() => Icons.Look(p)); var room = Room; const double Bar = 46;
            Size For(double w, double h) { double f = Math.Min(1, Math.Min(room.Width / w, (room.Height - Bar) / h)); return new Size(Math.Max(420, w * f), h * f); }
            var size = sound ? new Size(420, 210) : still.real ? For(still.img.PixelWidth * 960.0 / Math.Max(still.img.PixelWidth, still.img.PixelHeight), still.img.PixelHeight * 960.0 / Math.Max(still.img.PixelWidth, still.img.PixelHeight)) : For(960, 540);
            var m = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true, Volume = 1, Stretch = Stretch.Uniform }; var stage = new Grid { Width = size.Width, Height = size.Height, Clip = new RectangleGeometry(new Rect(size), 9, 9) };
            if (sound || still.img != null) stage.Children.Add(new Image { Source = still.img, Stretch = Stretch.Uniform, MaxWidth = sound ? 150 : size.Width, MaxHeight = sound ? 150 : size.Height }); stage.Children.Add(m);
            bool playing = false, moved = false, inside = false; var glyph = Ui.Glyph("\uE769", 16); var play = Ui.Icon("\uE769", "Lecture ou pause", () => Play(!playing)); play.Content = glyph; play.Focusable = false; play.Width = 38; AutomationProperties.SetAutomationId(play, "glance-play");
            var time = Ui.Text("0:00", 12, false, "Fg2"); time.VerticalAlignment = VerticalAlignment.Center; time.Margin = new Thickness(10, 0, 6, 0); time.MinWidth = 82; time.TextAlignment = TextAlignment.Right; AutomationProperties.SetAutomationId(time, "glance-time");
            var line = Ui.Level("Position", 0, 1, 0, v => { if (inside || !m.NaturalDuration.HasTimeSpan) return; m.Position = TimeSpan.FromSeconds(v * m.NaturalDuration.TimeSpan.TotalSeconds); }); line.Focusable = false; line.VerticalAlignment = VerticalAlignment.Center;
            var bar = new DockPanel { Height = Bar }; System.Windows.Controls.DockPanel.SetDock(play, System.Windows.Controls.Dock.Left); System.Windows.Controls.DockPanel.SetDock(time, System.Windows.Controls.Dock.Right); bar.Children.Add(play); bar.Children.Add(time); bar.Children.Add(line);
            var root = Ui.Stack(stage, bar); var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            void Play(bool go) { playing = go; if (go) { if (m.NaturalDuration.HasTimeSpan && m.Position >= m.NaturalDuration.TimeSpan) m.Position = TimeSpan.Zero; m.Play(); } else m.Pause(); glyph.Text = go ? "\uE769" : "\uE768"; }
            string At(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
            tick.Tick += (s, e) => { if (!m.NaturalDuration.HasTimeSpan) return; var all = m.NaturalDuration.TimeSpan; inside = true; if (!line.IsMouseCaptureWithin) line.Value = all.TotalSeconds > 0 ? m.Position.TotalSeconds / all.TotalSeconds : 0; inside = false; time.Text = At(m.Position) + " / " + At(all); };
            m.MediaOpened += (s, e) =>
            {
                if (moved || sound || m.NaturalVideoWidth == 0) return; moved = true; size = For(m.NaturalVideoWidth / k, m.NaturalVideoHeight / k); stage.Width = size.Width; stage.Height = size.Height; stage.Clip = new RectangleGeometry(new Rect(size), 9, 9);
                while (stage.Children.Count > 1) stage.Children.RemoveAt(0); if (page.Child == root) Fit(new Size(size.Width, size.Height + Bar));
            };
            m.MediaEnded += (s, e) => { playing = false; m.Pause(); glyph.Text = "\uE768"; };
            m.MediaFailed += async (s, e) => { tick.Stop(); Log.Write("Coup d'œil : lecture impossible, " + e.ErrorException?.GetType().Name); if (page.Child != root) return; var plain = await Plain(p); if (page.Child == root && !leaving) { name.Opacity = 0; page.Child = plain.view; Fit(plain.size); } };
            return new Sight { view = root, size = new Size(size.Width, size.Height + Bar), start = () => { try { m.Source = new Uri(p); Play(true); tick.Start(); } catch (Exception e) { Log.Write("Lecture", e); } }, stop = () => { tick.Stop(); m.Close(); } };
        }

        async Task<Sight> Pages(string p)
        {
            var f = Reading(p); PdfDocument pdf; try { pdf = await PdfDocument.LoadFromStreamAsync(f.AsRandomAccessStream()).AsTask(); if (pdf.PageCount == 0) throw new InvalidDataException(); } catch (Exception) { f.Dispose(); throw; }
            double wide = Math.Min(Room.Width - 18, 820); var list = new StackPanel(); var pages = new List<(Border box, uint n)>(); var asked = new HashSet<uint>(); bool gone = false;
            for (uint n = 0; n < Math.Min(pdf.PageCount, 400); n++)
            {
                double ratio; using (var g = pdf.GetPage(n)) ratio = g.Size.Height / g.Size.Width;
                var b = new Border { Width = wide, Height = Math.Round(wide * ratio), Background = Brushes.White, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 10) }; AutomationProperties.SetAutomationId(b, "glance-page"); list.Children.Add(b); pages.Add((b, n));
            }
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; scroll.ScrollChanged += (s, e) => Fill();
            // Seules les pages qu'on voit, et celles d'à côté, sont dessinées.
            void Fill()
            {
                double y = 0, from = scroll.VerticalOffset - 600, to = scroll.VerticalOffset + Math.Max(scroll.ViewportHeight, 800) + 600;
                foreach (var (box, n) in pages) { double h = box.Height + 10; if (y + h > from && y < to && asked.Add(n)) Draw(box, n); else if ((y + h < from - 6000 || y > to + 6000) && box.Child != null) { box.Child = null; asked.Remove(n); } y += h; }
            }
            async void Draw(Border box, uint n)
            {
                try
                {
                    using (var g = pdf.GetPage(n)) using (var to = new InMemoryRandomAccessStream())
                    {
                        await g.RenderToStreamAsync(to, new PdfPageRenderOptions { DestinationWidth = (uint)(wide * k) }).AsTask(); if (gone) return;
                        to.Seek(0); var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = to.AsStreamForRead(); b.EndInit(); b.Freeze(); box.Child = new Image { Source = b, Stretch = Stretch.Fill };
                    }
                }
                catch (Exception e) { if (!gone) Log.Write("Page de PDF", e); }
            }
            double first = pages[0].box.Height; return new Sight { view = scroll, size = new Size(wide + 18, pages.Count > 1 ? Room.Height : first), start = Fill, stop = () => { gone = true; f.Dispose(); } };
        }

        /// <summary>Le début du fichier si c'est du texte ; null sinon.</summary>
        static string Words(string p)
        {
            const int Most = 48 * 1024; var b = new byte[Most]; int n = 0; long all; using (var f = Reading(p)) { all = f.Length; for (int g; n < Most && (g = f.Read(b, n, Most - n)) > 0;) n += g; }
            bool wide = n >= 2 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF); if (!wide && Array.IndexOf(b, (byte)0, 0, n) >= 0) return null;
            string s; if (wide) s = (b[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(b, 2, (n - 2) & ~1);
            else
            {
                // Coupé au milieu d'une lettre, le dernier morceau ne compte pas.
                int end = n; if (all > n) while (end > 0 && n - end < 4 && (b[end - 1] & 0x80) != 0) end--;
                try { s = new UTF8Encoding(false, true).GetString(b, 0, end); } catch (DecoderFallbackException) { s = Encoding.Default.GetString(b, 0, n); }
            }
            s = s.TrimStart('\uFEFF'); if (s.Take(4000).Count(c => c < 32 && c != '\t' && c != '\r' && c != '\n' && c != '\f' && c != 27) > 4) return null;
            return all > n ? s + "\n…" : s;
        }
        Sight Text(string s)
        {
            var t = new TextBlock { Text = s, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 12, 16, 12) }; t.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); AutomationProperties.SetAutomationId(t, "glance-text");
            var scroll = new ScrollViewer { Content = t, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; var box = new Border { CornerRadius = new CornerRadius(10), Child = scroll }; box.SetResourceReference(Border.BackgroundProperty, "Card");
            double wide = Math.Min(Room.Width, 820); t.Measure(new Size(wide - 18, double.PositiveInfinity)); return new Sight { view = box, size = new Size(wide, Math.Max(160, Math.Min(Room.Height, t.DesiredSize.Height + 4))) };
        }

        /// <summary>Un dossier, une archive, un programme : son image, sa taille et sa date.</summary>
        async Task<Sight> Plain(string p)
        {
            var (look, about, when) = await Task.Run(() =>
            {
                string a = "", d = "";
                try
                {
                    if (Directory.Exists(p)) { int n = Directory.EnumerateFileSystemEntries(p).Take(10000).Count(); a = n == 0 ? "Dossier vide" : n == 1 ? "1 élément" : n + " éléments"; d = Directory.GetLastWriteTime(p).ToString("d MMMM yyyy, HH:mm", French); }
                    else { var f = new FileInfo(p); a = Heavy(f.Length); d = f.LastWriteTime.ToString("d MMMM yyyy, HH:mm", French); }
                }
                catch (Exception) { } // dossier sans droit de lecture
                return (Icons.Look(p), a, d);
            });
            var img = look.img; var pic = new Image { Source = img, Width = 128, Height = 128, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            var title = Ui.Text(Path.GetFileName(p.TrimEnd('\\')) is string s && s != "" ? s : p, 18, true); title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 74;
            var weight = Ui.Text(about, 14, false, "Fg2"); weight.Margin = new Thickness(0, 6, 0, 0); AutomationProperties.SetAutomationId(weight, "glance-size"); var day = Ui.Text(when, 14, false, "Fg2"); day.Margin = new Thickness(0, 2, 0, 0);
            var words = Ui.Stack(title, weight, day); words.VerticalAlignment = VerticalAlignment.Center; words.Margin = new Thickness(22, 0, 16, 0); words.Width = 290;
            return new Sight { view = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { pic, words } }, size = new Size(480, 190), named = true };
        }
        static readonly System.Globalization.CultureInfo French = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        static string Heavy(long n) => n < 1024 ? n + " octets" : n < 1 << 20 ? n / 1024 + " Ko" : n < 1 << 30 ? (n / 1048576.0).ToString("0.#", French) + " Mo" : (n / 1073741824.0).ToString("0.##", French) + " Go";
    }
}
