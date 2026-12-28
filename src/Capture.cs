using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>
    /// Prend Win + Maj + S et Win + V avant Windows. Le crochet clavier vit sur son propre fil, pour ne jamais ralentir la frappe ;
    /// en jeu, il ne reste que pour la touche Windows seule et les touches changées : les autres raccourcis retrouvent leur effet normal.
    /// </summary>
    static class Shortcuts
    {
        static readonly HookProc proc = OnKey; static IntPtr hook; static uint thread; static int eaten;
        public static Action Snip, Cancel, Whole, Pasted, Glance; // appelés sur le fil d'affichage
        public static volatile bool Snipping, SnipOn, ClipsOn, StartOn, GlanceOn, MissionOn, FilesOn, LoudOn, LightOn, Game;
        /// <summary>Win + Maj + S, vu par l'assistant devant une application administrateur.</summary>
        public const byte Cut = 0x9A;
        /// <summary>Touche inutilisée, envoyée pendant que Win est tenue : le dock l'a comme raccourci, ce qui lui donne le droit de passer devant.</summary>
        public const byte Relay = 0xE8, Start = 0x97, Spread = 0x98, Folders = 0x99; static bool alone; static int typed, held; static readonly IntPtr Mine = new IntPtr(0xD0C5);

        public static bool Listening => hook != IntPtr.Zero && thread != 0;

        public static void Listen(bool on)
        {
            if (on == (thread != 0)) return;
            if (!on) { PostThreadMessage(thread, 0x12 /*WM_QUIT*/, IntPtr.Zero, IntPtr.Zero); thread = 0; return; }
            using (var ready = new ManualResetEventSlim())
            {
                new Thread(() =>
                {
                    thread = GetCurrentThreadId(); PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // crée la file de messages
                    var h = hook = SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, proc, GetModuleHandle(null), 0);
                    if (h == IntPtr.Zero) Log.Write("Raccourci de capture indisponible : " + Marshal.GetLastWin32Error());
                    ready.Set(); while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
                    if (h != IntPtr.Zero) UnhookWindowsHookEx(h);
                }) { IsBackground = true, Name = "Clavier", Priority = ThreadPriority.Highest }.Start();
                ready.Wait(2000);
            }
        }

        static IntPtr OnKey(int code, IntPtr msg, IntPtr data)
        {
            if (code == 0)
            {
                int key = Marshal.ReadInt32(data); bool down = msg == (IntPtr)0x100 || msg == (IntPtr)0x104;
                bool Held(int k) => (GetAsyncKeyState(k) & 0x8000) != 0;
                if (Marshal.ReadIntPtr(data, 16) != Keymap.Sent && Keymap.Take(key, down, Held, Game)) { if (down) alone = false; return (IntPtr)1; } // changée par l'utilisateur
                // La touche Windows seule ouvre le menu du dock, en jeu aussi : relâchée après une autre touche (celle du raccourci), elle n'ouvre pas celui de Windows.
                if (key == 0x5B || key == 0x5C)
                {
                    if (down) { if (!Held(key)) alone = StartOn && !Held(0x10) && !Held(0x11) && !Held(0x12); }
                    else if (alone && StartOn && Marshal.ReadIntPtr(data, 16) != Mine) { alone = false; keybd_event(Start, 0, 0, IntPtr.Zero); keybd_event(Start, 0, 2, IntPtr.Zero); keybd_event((byte)key, 0, 3, Mine); return (IntPtr)1; }
                }
                else if (down) alone = false;
                if (Game && !Snipping) return CallNextHookEx(IntPtr.Zero, code, msg, data); // en jeu, le reste ne change rien
                if (LightOn && (key == 0xAE || key == 0xAF) && Held(0x10) && !Held(0x11) && !Held(0x12)) { if (down) Run(() => Glow.Step(key == 0xAF)); return (IntPtr)1; } // Maj : l'écran au lieu du son
                if (LoudOn && key >= 0xAD && key <= 0xAF) { if (down) Run(() => LoudBubble.Key(key)); return (IntPtr)1; } // muet, moins, plus : la bulle de Windows ne vient pas
                if (down && eaten == 0 && (key == 0x56 && ClipsOn || key == 0x53 && SnipOn) && (Held(0x5B) || Held(0x5C)) && Held(0x10) == (key == 0x53) && !Held(0x11) && !Held(0x12))
                {
                    eaten = key; if (key == 0x56) { keybd_event(Relay, 0, 0, IntPtr.Zero); keybd_event(Relay, 0, 2, IntPtr.Zero); return (IntPtr)1; }
                    keybd_event(0xFF, 0, 0, IntPtr.Zero); keybd_event(0xFF, 0, 2, IntPtr.Zero); // sinon relâcher Win ouvrirait le menu Démarrer
                    Run(Snip); return (IntPtr)1;
                }
                bool repeat = down && held == key; held = down ? key : held == key ? 0 : held;
                bool plain = !Held(0x10) && !Held(0x11) && !Held(0x12), win = Held(0x5B) || Held(0x5C);
                if (down && eaten == 0 && key == 9 && MissionOn && win && plain) { eaten = key; keybd_event(Spread, 0, 0, IntPtr.Zero); keybd_event(Spread, 0, 2, IntPtr.Zero); return (IntPtr)1; }
                if (down && eaten == 0 && key == 0x45 && FilesOn && win && plain) { eaten = key; keybd_event(Folders, 0, 0, IntPtr.Zero); keybd_event(Folders, 0, 2, IntPtr.Zero); return (IntPtr)1; }
                // Espace montre le fichier choisi, sauf au milieu d'un mot : l'Explorateur cherche alors le nom qu'on tape.
                if (down && eaten == 0 && GlanceOn && plain && !win && !repeat && (Docks.Glance.On ? (key == 0x20 || key == 0x1B) && Docks.Glance.Mine() : key == 0x20 && Environment.TickCount - typed > 1000 && Docks.Glance.InFiles())) { eaten = key; Run(Glance); return (IntPtr)1; }
                if (down && !repeat && key == 0x42 && win && Held(0x10) && Held(0x11) && !Held(0x12)) Revive.Restart("Win + Ctrl + Maj + B"); // Windows, lui, redémarre la carte graphique
                if (down && key >= 0x30 && key <= 0x5A) typed = Environment.TickCount;
                if (down && (key == 0x56 && Held(0x11) || key == 0x2D && Held(0x10)) && !Held(0x12) && !Held(0x5B) && !Held(0x5C)) Run(Pasted);
                if (down && key == 9 && (msg == (IntPtr)0x104 || Held(0x12) || Held(0x5B) || Held(0x5C)) && Taskbar.BeforeSwitch() && Held(0x12) && !Held(0x10)) Again();
                if (!down && (key == 0x12 || key == 0xA4 || key == 0xA5)) lock (alt) if (again) { released = key; return (IntPtr)1; }
                if (key == eaten) { if (!down) eaten = 0; return (IntPtr)1; }
                if (Snipping && (key == 0x1B || key == 0x0D)) { if (down) Run(key == 0x1B ? Cancel : Whole); return (IntPtr)1; }
            }
            return CallNextHookEx(IntPtr.Zero, code, msg, data);
        }
        static readonly object alt = new object(); static bool again; static int released;
        /// <summary>Un Tab de plus dans Alt + Tab. Windows l'ignore tant que le choix n'est pas ouvert : si Alt est relâché avant, il ne l'apprend qu'après.</summary>
        static void Again()
        {
            lock (alt) { again = true; released = 0; }
            Task.Run(() =>
            {
                for (int i = 0; i < 40 && !Taskbar.Switcher; i++) Thread.Sleep(8);
                Thread.Sleep(15); keybd_event(9, 0, 0, IntPtr.Zero); keybd_event(9, 0, 2, IntPtr.Zero); Thread.Sleep(40);
                lock (alt) again = false;
                if (released != 0) keybd_event((byte)released, 0, released == 0xA5 ? 3u : 2u, IntPtr.Zero);
            });
        }
        static async Task Released() { for (int i = 0; i < 60 && new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0); i++) await Task.Delay(25); }
        /// <summary>Fait Ctrl + V dans la fenêtre de devant, une fois les touches du raccourci relâchées.</summary>
        public static async Task Paste()
        {
            await Released();
            keybd_event(0x11, 0, 0, IntPtr.Zero); keybd_event(0x56, 0, 0, IntPtr.Zero); keybd_event(0x56, 0, 2, IntPtr.Zero); keybd_event(0x11, 0, 2, IntPtr.Zero);
        }
        /// <summary>Windows + H : la dictée de Windows.</summary>
        public static async Task Dictate() { await Released(); keybd_event(0x5B, 0, 0, Mine); keybd_event(0x48, 0, 0, Mine); keybd_event(0x48, 0, 2, Mine); keybd_event(0x5B, 0, 2, Mine); }
        /// <summary>Demande le menu du dock comme si la touche Windows venait d'être tapée : c'est ce qui lui donne le droit de passer devant.</summary>
        public static async void AskStart() { await Released(); keybd_event(0x5B, 0, 0, Mine); keybd_event(Start, 0, 0, IntPtr.Zero); keybd_event(Start, 0, 2, IntPtr.Zero); keybd_event(0x5B, 0, 2, Mine); }
        static void Run(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; public uint x; }
        [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
        [DllImport("user32")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern short GetAsyncKeyState(int k);
        [DllImport("user32")] static extern void keybd_event(byte k, byte scan, uint flags, IntPtr extra);
        [DllImport("kernel32")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    }

    enum SnipMode { Image, Scroll, Video, Text, Color }
    /// <summary>Ce qui a été choisi : une image (à garder ou à lire), une zone de l'écran à filmer ou à faire défiler, ou la couleur d'un point.</summary>
    class Taken { public SnipMode Mode; public BitmapSource Image; public RECT Area; public System.Drawing.Rectangle Screen; public Color Color; }

    /// <summary>Écran figé et assombri : on glisse pour choisir une zone, on clique pour prendre une fenêtre. En haut, ce qu'on veut en faire.</summary>
    class Snip : Window
    {
        static readonly List<Snip> open = new List<Snip>(); static Action<Taken> done; static SnipMode mode; static bool alone;
        public static bool Open => open.Count > 0;
        public static Action Ended;

        /// <param name="only">Un seul usage, sans la barre du haut : la case Pipette et la fenêtre Outils.</param>
        public static void Begin(Action<Taken> then, SnipMode? only = null)
        {
            if (open.Count > 0) return;
            done = then; mode = only ?? SnipMode.Image; alone = only != null;
            try
            {
                var windows = Running.Windows().Where(a => !Native.IsIconic(a.Hwnd)).Select(a => Native.DwmGetWindowRect(a.Hwnd, 9 /*bords visibles*/, out var r, 16) == 0 ? r : default).Where(r => r.Width > 0).ToList();
                // Tout est photographié avant d'afficher quoi que ce soit.
                foreach (var (s, img) in WinForms.Screen.AllScreens.Select(s => (s, Grab(s.Bounds))).ToList()) open.Add(new Snip(s, img, windows));
                foreach (var s in open) s.Appear();
                Shortcuts.Snipping = true; Assistant.Tell();
            }
            catch (Exception e) { Log.Write("Capture d'écran", e); End(null); }
        }
        public static void Cancel() => End(null);
        /// <summary>Entrée : l'écran où se trouve la souris, en entier (ou la couleur sous la souris).</summary>
        public static void Whole() { Native.GetCursorPos(out var p); var s = open.FirstOrDefault(o => o.screen.Bounds.Contains(p.X, p.Y)) ?? open.FirstOrDefault(); if (s == null) return; if (mode == SnipMode.Color) s.Pick(new Point((p.X - s.screen.Bounds.Left) / s.k, (p.Y - s.screen.Bounds.Top) / s.k)); else s.Take(new Rect(0, 0, s.image.PixelWidth, s.image.PixelHeight)); }
        void Take(Rect r)
        {
            if (mode == SnipMode.Video || mode == SnipMode.Scroll)
            {
                // Sous 64 pixels, l'encodeur ne sait pas faire.
                var b = screen.Bounds; int w = Math.Max(64, (int)r.Width), h = Math.Max(64, (int)r.Height), x = Math.Min((int)r.X, b.Width - w), y = Math.Min((int)r.Y, b.Height - h);
                End(new Taken { Mode = mode, Area = new RECT { Left = b.Left + x, Top = b.Top + y, Right = b.Left + x + w, Bottom = b.Top + y + h }, Screen = screen.WorkingArea }); return;
            }
            var c = new CroppedBitmap(image, new Int32Rect((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height)); c.Freeze(); End(new Taken { Mode = mode, Image = c });
        }
        void Pick(Point p) => End(new Taken { Mode = mode, Color = At(p) });
        static void Switch(SnipMode m) { mode = m; foreach (var s in open) s.Mode(); }

        static void End(Taken result)
        {
            Shortcuts.Snipping = false; Assistant.Tell(); var l = open.ToList(); open.Clear(); foreach (var s in l) s.Close(); Ended?.Invoke(); Shots.Free();
            if (result != null) done?.Invoke(result);
        }

        static BitmapSource Grab(System.Drawing.Rectangle r)
        {
            using (var b = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
                var d = b.LockBits(new System.Drawing.Rectangle(0, 0, r.Width, r.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
                try { var i = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr24, null, d.Scan0, d.Stride * r.Height, d.Stride); i.Freeze(); return i; }
                finally { b.UnlockBits(d); }
            }
        }

        readonly WinForms.Screen screen; readonly BitmapSource image; readonly List<RECT> windows; double k = 1;
        readonly System.Windows.Shapes.Path dim = new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)) };
        readonly System.Windows.Shapes.Rectangle frame = new System.Windows.Shapes.Rectangle { Stroke = Brushes.White, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        readonly Border size, bar; Point? from; bool dragging;
        static readonly (SnipMode mode, string glyph, string name)[] Modes =
        {
            (SnipMode.Image, "\uE722", "Image"),
            (SnipMode.Scroll, "\uEC8F", "Défiler"),
            (SnipMode.Video, "\uE714", "Vidéo"),
            (SnipMode.Text, "\uE8D2", "Texte"),
            (SnipMode.Color, "\uEF3C", "Couleur"),
        };
        readonly List<Button> tabs = new List<Button>();
        // Loupe de la pipette : 15 × 15 points agrandis, et le code de celui du milieu.
        const int Near = 15; readonly Image zoom = new Image { Width = 120, Height = 120, Stretch = Stretch.Fill }; readonly TextBlock code = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 1) };
        readonly Border loupe;

        Snip(WinForms.Screen s, BitmapSource img, List<RECT> wins)
        {
            screen = s; image = img; windows = wins;
            Title = "Capture d'écran"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Cursor = Cursors.Cross;
            SetResourceReference(FontFamilyProperty, "Font"); AutomationProperties.SetAutomationId(this, "snip");
            Border Bubble(string t, double fs) { var x = Ui.Text(t, fs); x.Foreground = Brushes.White; return new Border { Background = new SolidColorBrush(Color.FromArgb(225, 28, 28, 30)), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 7, 14, 7), Child = x, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; }
            size = Bubble("", 12); size.Padding = new Thickness(8, 3, 8, 3); size.CornerRadius = new CornerRadius(8); size.Visibility = Visibility.Hidden;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var m in Modes)
            {
                var c = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in new[] { Ui.Glyph(m.glyph, 15), Ui.Text(m.name) }) { x.Foreground = Brushes.White; c.Children.Add(x); }
                ((TextBlock)c.Children[1]).Margin = new Thickness(8, 0, 0, 0); var b = new Button { Content = c, Style = (Style)Application.Current.Resources["Row"], Focusable = false, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(2), Cursor = Cursors.Arrow };
                AutomationProperties.SetName(b, m.name); AutomationProperties.SetAutomationId(b, "snip-" + m.mode.ToString().ToLowerInvariant()); b.Click += (o, e) => Switch(m.mode); tabs.Add(b); row.Children.Add(b);
            }
            bar = new Border { Background = new SolidColorBrush(Color.FromArgb(225, 28, 28, 30)), CornerRadius = new CornerRadius(14), Padding = new Thickness(5), Child = row, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 28, 0, 0), Cursor = Cursors.Arrow };
            bar.MouseLeftButtonDown += (o, e) => e.Handled = true; // un clic à côté d'un bouton ne prend pas la fenêtre dessous
            RenderOptions.SetBitmapScalingMode(zoom, BitmapScalingMode.NearestNeighbor);
            var lens = new Grid(); lens.Children.Add(zoom); lens.Children.Add(new System.Windows.Shapes.Rectangle { Width = 10, Height = 10, Stroke = Brushes.White, StrokeThickness = 1 }); lens.Children.Add(new System.Windows.Shapes.Rectangle { Width = 12, Height = 12, Stroke = Brushes.Black, StrokeThickness = 1 });
            loupe = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 28, 28, 30)), CornerRadius = new CornerRadius(12), Padding = new Thickness(7), Child = Ui.Stack(lens, code), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden };
            var g = new Grid(); g.Children.Add(new Image { Source = img, Stretch = Stretch.Fill }); g.Children.Add(dim); g.Children.Add(frame); g.Children.Add(size); g.Children.Add(bar); g.Children.Add(loupe); Content = g; Mode();
            MouseLeftButtonDown += (a, e) => { from = e.GetPosition(this); dragging = false; CaptureMouse(); };
            MouseMove += (a, e) => { var p = e.GetPosition(this); if (from != null && (p - from.Value).Length > 4) dragging = true; Draw(p); };
            MouseLeftButtonUp += (a, e) =>
            {
                if (from == null) return;
                var p = e.GetPosition(this); var r = Target(p); ReleaseMouseCapture(); from = null; if (mode == SnipMode.Color) { Pick(p); return; }
                if (r.Width < 2 || r.Height < 2) return;
                Take(r);
            };
            MouseRightButtonUp += (a, e) => Cancel();
            MouseLeave += (a, e) => { if (from == null) Draw(null); };
        }

        void Mode()
        {
            for (int i = 0; i < tabs.Count; i++) tabs[i].Background = Modes[i].mode == mode ? new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) : Brushes.Transparent;
            dim.Visibility = mode == SnipMode.Color ? Visibility.Hidden : Visibility.Visible; Draw(null);
        }
        Color At(Point p)
        {
            var c = new byte[4]; image.CopyPixels(new Int32Rect(Clamp(p.X * k, image.PixelWidth), Clamp(p.Y * k, image.PixelHeight), 1, 1), c, 4, 0); return Color.FromRgb(c[2], c[1], c[0]);
        }
        static int Clamp(double v, int n) => Math.Max(0, Math.Min(n - 1, (int)v));
        public static string Code(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        void Lens(Point p)
        {
            // Les bords de l'écran sont complétés en noir.
            int x = Clamp(p.X * k, image.PixelWidth), y = Clamp(p.Y * k, image.PixelHeight), half = Near / 2; var px = new byte[Near * Near * 3];
            int l = Math.Max(0, x - half), t = Math.Max(0, y - half), r = Math.Min(image.PixelWidth, x + half + 1), b = Math.Min(image.PixelHeight, y + half + 1);
            image.CopyPixels(new Int32Rect(l, t, r - l, b - t), px, Near * 3, ((t - (y - half)) * Near + (l - (x - half))) * 3);
            zoom.Source = BitmapSource.Create(Near, Near, 96, 96, PixelFormats.Bgr24, null, px, Near * 3); code.Text = Code(At(p)); loupe.Visibility = Visibility.Visible;
            double w = ActualWidth, h = ActualHeight; loupe.Margin = new Thickness(p.X + 170 > w ? p.X - 154 : p.X + 20, p.Y + 190 > h ? p.Y - 175 : p.Y + 20, 0, 0);
        }

        void Appear()
        {
            var h = new WindowInteropHelper(this).EnsureHandle(); var b = screen.Bounds;
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            Native.SetWindowPos(h, IntPtr.Zero, b.Left, b.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); k = Native.GetDpiForWindow(h) / 96.0; // prend l'échelle de cet écran
            Native.SetWindowPos(h, Native.HWND_TOPMOST, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOACTIVATE); Show();
            Native.SetWindowPos(h, Native.HWND_TOPMOST, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOACTIVATE); UpdateLayout();
            Native.GetCursorPos(out var p); Draw(b.Contains(p.X, p.Y) ? new Point((p.X - b.Left) / k, (p.Y - b.Top) / k) : (Point?)null);
        }

        /// <summary>La zone visée, en pixels de l'image : le rectangle tracé, sinon la fenêtre sous la souris, sinon tout l'écran.</summary>
        Rect Target(Point p)
        {
            var all = new Rect(0, 0, image.PixelWidth, image.PixelHeight); Rect r = all;
            if (from != null && dragging) r = new Rect(new Point(Math.Round(from.Value.X * k), Math.Round(from.Value.Y * k)), new Point(Math.Round(p.X * k), Math.Round(p.Y * k)));
            else
            {
                var b = screen.Bounds; int x = b.Left + (int)(p.X * k), y = b.Top + (int)(p.Y * k);
                var w = windows.FirstOrDefault(o => x >= o.Left && x < o.Right && y >= o.Top && y < o.Bottom); if (w.Width > 0) r = new Rect(w.Left - b.Left, w.Top - b.Top, w.Width, w.Height);
            }
            r.Intersect(all); return r.IsEmpty ? new Rect() : r;
        }
        void Draw(Point? at)
        {
            bar.Visibility = alone || dragging && from != null && mode != SnipMode.Color ? Visibility.Hidden : Visibility.Visible;
            loupe.Visibility = Visibility.Hidden; if (mode == SnipMode.Color) { frame.Visibility = size.Visibility = Visibility.Hidden; if (at != null && !bar.IsMouseOver) Lens(at.Value); return; }
            var full = new RectangleGeometry(new Rect(0, 0, image.PixelWidth / k, image.PixelHeight / k));
            var t = at == null ? new Rect() : Target(at.Value); var r = new Rect(t.X / k, t.Y / k, t.Width / k, t.Height / k); bool on = t.Width > 0 && t.Height > 0;
            dim.Data = on ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(r)) : (Geometry)full;
            frame.Visibility = on ? Visibility.Visible : Visibility.Hidden; frame.Margin = new Thickness(r.X, r.Y, 0, 0); frame.Width = r.Width; frame.Height = r.Height;
            size.Visibility = on && dragging ? Visibility.Visible : Visibility.Hidden; ((TextBlock)size.Child).Text = $"{t.Width} × {t.Height}"; size.Margin = new Thickness(r.X, r.Y > 32 ? r.Y - 28 : r.Y + 6, 0, 0);
        }
    }

    /// <summary>Les fichiers des captures : dans Images › Captures d'écran, comme celles de Windows.</summary>
    static class Shots
    {
        /// <summary>Un écran entier pèse des dizaines de Mo : rendus peu après, sans attendre que .NET y pense.</summary>
        public static async void Free() { await Task.Delay(3000); if (!Snip.Open) await Task.Run(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }); }

        static string dir; static FileSystemWatcher watcher; static readonly HashSet<string> mine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static string Dir
        {
            get
            {
                if (dir == null)
                {
                    try { Native.SHGetKnownFolderPath(new Guid("b7bede81-df94-4682-a7d8-57a52620b86f"), 0, IntPtr.Zero, out dir); } catch (Exception) { } // absent tant qu'aucune capture n'a été faite
                    dir = dir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
                }
                Directory.CreateDirectory(dir); return dir;
            }
        }

        public static async Task<string> Save(BitmapSource img, string path = null)
        {
            if (path == null) { var n = Path.Combine(Dir, "Capture " + DateTime.Now.ToString("yyyy-MM-dd à HH.mm.ss")); path = n + ".png"; for (int i = 2; File.Exists(path); i++) path = $"{n} ({i}).png"; }
            lock (mine) mine.Add(path);
            await Task.Run(() => { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(img)); using (var m = new MemoryStream()) { e.Save(m); File.WriteAllBytes(path, m.ToArray()); } });
            return path;
        }

        /// <summary>Copie l'image : le format classique pour les vieux logiciels, et PNG pour les navigateurs et Discord.</summary>
        public static bool Copy(BitmapSource img)
        {
            try
            {
                var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(img)); var m = new MemoryStream(); e.Save(m);
                var d = new DataObject(); d.SetData("PNG", m, false); d.SetImage(img); Clipboard.SetDataObject(d, true); return true;
            }
            catch (Exception x) { Log.Write("Copie de la capture", x); return false; } // presse-papiers occupé par un autre programme
        }
        public static bool Copy(string text)
        {
            try { Clipboard.SetDataObject(text, true); return true; } catch (Exception x) { Log.Write("Copie du texte", x); return false; }
        }
        public static void CopyFile(params string[] paths)
        {
            try { var l = new System.Collections.Specialized.StringCollection(); l.AddRange(paths); Clipboard.SetFileDropList(l); } catch (Exception x) { Log.Write("Copie du fichier", x); }
        }
        /// <summary>L'image du fichier, sans le garder ouvert.</summary>
        public static BitmapSource Load(string path, int width = 0)
        {
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.IgnoreColorProfile; if (width > 0) b.DecodePixelWidth = width;
            b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); return b;
        }

        /// <summary>Suit aussi les captures faites autrement (Impr. écran, outil Capture de Windows, ou pendant un jeu).</summary>
        public static void Watch(Action<string> found)
        {
            watcher?.Dispose(); watcher = null; if (found == null) return;
            try
            {
                watcher = new FileSystemWatcher(Dir) { NotifyFilter = NotifyFilters.FileName };
                watcher.Created += async (s, e) =>
                {
                    lock (mine) if (mine.Contains(e.FullPath)) return;
                    if (!new[] { ".png", ".jpg", ".jpeg" }.Contains(Path.GetExtension(e.FullPath).ToLowerInvariant())) return;
                    for (int i = 0; i < 20; i++)
                    {
                        await Task.Delay(200);
                        try { using (var f = File.Open(e.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read)) if (f.Length > 0) break; } catch (FileNotFoundException) { return; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                    _ = Application.Current?.Dispatcher.BeginInvoke(new Action(() => found(e.FullPath)));
                };
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) { Log.Write("Surveillance des captures", e); }
        }
    }
}
