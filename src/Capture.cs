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
    /// il est retiré en jeu, où le raccourci retrouve son effet normal.
    /// </summary>
    static class Shortcuts
    {
        static readonly HookProc proc = OnKey; static IntPtr hook; static uint thread; static int eaten;
        public static Action Snip, Cancel, Whole; // appelés sur le fil d'affichage
        public static volatile bool Snipping, SnipOn, ClipsOn;
        /// <summary>Touche inutilisée, envoyée pendant que Win est tenue : le dock l'a comme raccourci, ce qui lui donne le droit de passer devant.</summary>
        public const byte Relay = 0xE8;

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
                if (down && eaten == 0 && (key == 0x56 && ClipsOn || key == 0x53 && SnipOn) && (Held(0x5B) || Held(0x5C)) && Held(0x10) == (key == 0x53) && !Held(0x11) && !Held(0x12))
                {
                    eaten = key; if (key == 0x56) { keybd_event(Relay, 0, 0, IntPtr.Zero); keybd_event(Relay, 0, 2, IntPtr.Zero); return (IntPtr)1; }
                    keybd_event(0xFF, 0, 0, IntPtr.Zero); keybd_event(0xFF, 0, 2, IntPtr.Zero); // sinon relâcher Win ouvrirait le menu Démarrer
                    Run(Snip); return (IntPtr)1;
                }
                if (key == eaten) { if (!down) eaten = 0; return (IntPtr)1; }
                if (Snipping && (key == 0x1B || key == 0x0D)) { if (down) Run(key == 0x1B ? Cancel : Whole); return (IntPtr)1; }
            }
            return CallNextHookEx(IntPtr.Zero, code, msg, data);
        }
        /// <summary>Fait Ctrl + V dans la fenêtre de devant, une fois les touches du raccourci relâchées.</summary>
        public static async Task Paste()
        {
            for (int i = 0; i < 60 && new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0); i++) await Task.Delay(25);
            keybd_event(0x11, 0, 0, IntPtr.Zero); keybd_event(0x56, 0, 0, IntPtr.Zero); keybd_event(0x56, 0, 2, IntPtr.Zero); keybd_event(0x11, 0, 2, IntPtr.Zero);
        }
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

    /// <summary>Écran figé et assombri : on glisse pour choisir une zone, on clique pour prendre une fenêtre.</summary>
    class Snip : Window
    {
        static readonly List<Snip> open = new List<Snip>(); static Action<BitmapSource> done;
        public static bool Open => open.Count > 0;
        public static Action Ended;

        public static void Begin(Action<BitmapSource> then)
        {
            if (open.Count > 0) return;
            done = then;
            try
            {
                var windows = Running.Windows().Where(a => !Native.IsIconic(a.Hwnd)).Select(a => Native.DwmGetWindowRect(a.Hwnd, 9 /*bords visibles*/, out var r, 16) == 0 ? r : default).Where(r => r.Width > 0).ToList();
                // Tout est photographié avant d'afficher quoi que ce soit.
                foreach (var (s, img) in WinForms.Screen.AllScreens.Select(s => (s, Grab(s.Bounds))).ToList()) open.Add(new Snip(s, img, windows));
                foreach (var s in open) s.Appear();
                Shortcuts.Snipping = true;
            }
            catch (Exception e) { Log.Write("Capture d'écran", e); End(null); }
        }
        public static void Cancel() => End(null);
        /// <summary>Entrée : l'écran où se trouve la souris, en entier.</summary>
        public static void Whole() { Native.GetCursorPos(out var p); var s = open.FirstOrDefault(o => o.screen.Bounds.Contains(p.X, p.Y)) ?? open.FirstOrDefault(); if (s != null) End(s.image); }

        static void End(BitmapSource result)
        {
            Shortcuts.Snipping = false; var l = open.ToList(); open.Clear(); foreach (var s in l) s.Close(); Ended?.Invoke(); Shots.Free();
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
        readonly Border size, hint; Point? from; bool dragging;

        Snip(WinForms.Screen s, BitmapSource img, List<RECT> wins)
        {
            screen = s; image = img; windows = wins;
            Title = "Capture d'écran"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Cursor = Cursors.Cross;
            SetResourceReference(FontFamilyProperty, "Font"); AutomationProperties.SetAutomationId(this, "snip");
            Border Bubble(string t, double fs) { var x = Ui.Text(t, fs); x.Foreground = Brushes.White; return new Border { Background = new SolidColorBrush(Color.FromArgb(225, 28, 28, 30)), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 7, 14, 7), Child = x, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; }
            size = Bubble("", 12); size.Padding = new Thickness(8, 3, 8, 3); size.CornerRadius = new CornerRadius(8); size.Visibility = Visibility.Hidden;
            hint = Bubble("Glisse pour choisir une zone  ·  Clique sur une fenêtre  ·  Entrée : tout l'écran  ·  Échap : annuler", 13); hint.HorizontalAlignment = HorizontalAlignment.Center; hint.Margin = new Thickness(0, 28, 0, 0);
            var g = new Grid(); g.Children.Add(new Image { Source = img, Stretch = Stretch.Fill }); g.Children.Add(dim); g.Children.Add(frame); g.Children.Add(size); g.Children.Add(hint); Content = g;
            MouseLeftButtonDown += (a, e) => { from = e.GetPosition(this); dragging = false; CaptureMouse(); };
            MouseMove += (a, e) => { var p = e.GetPosition(this); if (from != null && (p - from.Value).Length > 4) dragging = true; Draw(p); };
            MouseLeftButtonUp += (a, e) =>
            {
                if (from == null) return;
                var r = Target(e.GetPosition(this)); ReleaseMouseCapture(); from = null;
                if (r.Width < 2 || r.Height < 2) return;
                var c = new CroppedBitmap(image, new Int32Rect((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height)); c.Freeze(); End(c);
            };
            MouseRightButtonUp += (a, e) => Cancel();
            MouseLeave += (a, e) => { if (from == null) Draw(null); };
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
            var full = new RectangleGeometry(new Rect(0, 0, image.PixelWidth / k, image.PixelHeight / k));
            var t = at == null ? new Rect() : Target(at.Value); var r = new Rect(t.X / k, t.Y / k, t.Width / k, t.Height / k); bool on = t.Width > 0 && t.Height > 0;
            dim.Data = on ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(r)) : (Geometry)full;
            frame.Visibility = on ? Visibility.Visible : Visibility.Hidden; frame.Margin = new Thickness(r.X, r.Y, 0, 0); frame.Width = r.Width; frame.Height = r.Height;
            hint.Visibility = dragging && from != null ? Visibility.Hidden : Visibility.Visible;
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
