using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Toutes les fenêtres ouvertes étalées sur leur écran, en direct. Un clic en choisit une ; Échap ou un clic à côté ne change rien.</summary>
    static class Mission
    {
        static readonly List<Stage> open = new List<Stage>(); static bool closing; static DockWindow dock; static IntPtr before;
        static readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        static Mission() => watch.Tick += (s, e) => { foreach (var x in open) x.Check(); };

        public static bool On => open.Count > 0;
        public static void Toggle(DockWindow d) { if (On) Close(IntPtr.Zero); else Open(d); }

        static void Open(DockWindow d)
        {
            dock = d; before = Native.GetForegroundWindow(); Glance.Close();
            try
            {
                var all = Running.Windows(); var own = Moves.Shown.Select(h => new AppWindow { Hwnd = h, Exe = typeof(App).Assembly.Location });
                all = own.Concat(all).ToList();
                foreach (var s in WinForms.Screen.AllScreens) open.Add(new Stage(s, all.Where(w => WinForms.Screen.FromHandle(w.Hwnd).DeviceName == s.DeviceName).ToList()));
                foreach (var s in open) { s.Appear(); s.Activated += (x, e) => s.Dispatcher.BeginInvoke(new Action(() => { if (On) dock.Raise(); })); }
                Native.GetCursorPos(out var p); (open.FirstOrDefault(s => s.Screen.Bounds.Contains(p.X, p.Y)) ?? open[0]).Take(); dock.Raise(); watch.Start();
            }
            catch (Exception e) { Log.Write("Mission Control", e); End(); }
        }

        /// <param name="choice">La fenêtre choisie ; aucune : tout reprend sa place.</param>
        public static void Close(IntPtr choice)
        {
            if (!On || closing) return; closing = true; watch.Stop();
            if (choice != IntPtr.Zero) Running.Activate(choice); else if (open.Any(s => s.Handle == Native.GetForegroundWindow()) && Native.IsWindowVisible(before)) Native.SetForegroundWindow(before);
            int left = open.Count; foreach (var s in open) s.Leave(choice, () => { if (--left == 0) End(); });
        }
        static void End() { watch.Stop(); var l = open.ToList(); open.Clear(); foreach (var s in l) s.Close(); closing = false; }

        /// <summary>Une autre fenêtre est passée devant : une appli ouverte depuis le dock, par exemple.</summary>
        public static void Front()
        {
            if (!On || closing) return; var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero || h == before || open.Any(s => s.Handle == h)) return; Close(IntPtr.Zero);
        }

        // ------------------------------------------------------------------ Le fond d'écran, flou

        static readonly Dictionary<string, (string stamp, BitmapSource img)> walls = new Dictionary<string, (string, BitmapSource)>();
        /// <summary>Lu en petit et flouté une fois pour toutes : l'agrandir ensuite ne coûte rien. Null s'il n'y en a pas.</summary>
        public static BitmapSource Wall(WinForms.Screen s)
        {
            foreach (var f in new[] { Paper(s), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper") })
                try
                {
                    if (string.IsNullOrEmpty(f) || !File.Exists(f)) continue; var stamp = f + File.GetLastWriteTimeUtc(f).Ticks;
                    if (walls.TryGetValue(s.DeviceName, out var had) && had.stamp == stamp) return had.img;
                    var img = Soft(Shots.Load(f, 240)); walls[s.DeviceName] = (stamp, img); return img;
                }
                catch (Exception) { } // un format que Windows sait lire et pas nous
            return null;
        }
        /// <summary>Le même, net, assez grand pour un petit aperçu.</summary>
        public static BitmapSource Sharp(WinForms.Screen s, int size)
        {
            foreach (var f in new[] { Paper(s), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper") }) try { if (!string.IsNullOrEmpty(f) && File.Exists(f)) return Shots.Load(f, size); } catch (Exception) { } // un format que Windows sait lire et pas nous
            return null;
        }
        /// <summary>Un fond animé, sans les icônes ; null s'il n'y en a pas.</summary>
        public static BitmapSource Alive(WinForms.Screen s) => Desk(s, s.Bounds.Width, true);
        /// <summary>Le bureau tel qu'il se voit en ce moment sur cet écran, fond animé compris, même caché par des fenêtres. Null si Windows ne le donne pas.</summary>
        public static BitmapSource Desk(WinForms.Screen s, int size, bool alive = false)
        {
            // Un fond animé vit parfois dans une fenêtre à part, derrière celle des icônes.
            var from = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null); for (var w = IntPtr.Zero; (w = Native.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero;) if (Native.IsWindowVisible(w) && Native.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero && Native.FindWindowEx(w, IntPtr.Zero, null, null) != IntPtr.Zero) from = w;
            if (alive && Native.Class(from) == "Progman") return null;
            if (from == IntPtr.Zero || !Native.GetWindowRect(from, out var r) || r.Left > s.Bounds.Left || r.Top > s.Bounds.Top || r.Right < s.Bounds.Right || r.Bottom < s.Bounds.Bottom) return null;
            using (var all = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) using (var b = new System.Drawing.Bitmap(size, Math.Max(1, size * s.Bounds.Height / s.Bounds.Width), System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(all)) { var dc = g.GetHdc(); bool got; try { got = PrintWindow(from, dc, 2 /*tout, même dessiné par la carte graphique*/); } finally { g.ReleaseHdc(dc); } if (!got) return null; }
                using (var g = System.Drawing.Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.DrawImage(all, new System.Drawing.Rectangle(0, 0, b.Width, b.Height), new System.Drawing.Rectangle(s.Bounds.Left - r.Left, s.Bounds.Top - r.Top, s.Bounds.Width, s.Bounds.Height), System.Drawing.GraphicsUnit.Pixel); }
                var d = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); var px = new byte[d.Stride * b.Height]; int row = d.Stride; Marshal.Copy(d.Scan0, px, 0, px.Length); b.UnlockBits(d);
                int dark = 0, seen = 0; for (int i = 0; i + 2 < px.Length; i += 4 * 97) { seen++; if (px[i] + px[i + 1] + px[i + 2] < 6) dark++; } if (dark > seen * .97) return null; // tout noir : il n'a rien donné
                var img = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr32, null, px, row); img.Freeze(); return img;
            }
        }
        [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint how);
        static BitmapSource Soft(BitmapSource b)
        {
            const double Edge = 20; int w = b.PixelWidth, h = b.PixelHeight; var v = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 14, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality } };
            using (var d = v.RenderOpen()) d.DrawImage(b, new Rect(-Edge, -Edge, w + 2 * Edge, h + 2 * Edge)); // plus grande que le cadre : sinon les bords pâlissent
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
        static string Paper(WinForms.Screen s)
        {
            try
            {
                var d = (IDesktopWallpaper)new DesktopWallpaper(); d.GetMonitorDevicePathCount(out uint n);
                for (uint i = 0; i < n; i++) { d.GetMonitorDevicePathAt(i, out var id); if (d.GetMonitorRECT(id, out var r) == 0 && r.Left == s.Bounds.Left && r.Top == s.Bounds.Top && d.GetWallpaper(id, out var f) == 0) return f; }
            }
            catch (Exception) { }
            return null;
        }
        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper { }
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string file);
            [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] out string file);
            void GetMonitorDevicePathAt(uint i, [MarshalAs(UnmanagedType.LPWStr)] out string id);
            void GetMonitorDevicePathCount(out uint n);
            [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out RECT r);
        }
    }

    /// <summary>Un écran de Mission Control. Windows y dessine lui-même les fenêtres, par-dessus tout ce que WPF affiche.</summary>
    class Stage : Window
    {
        class Item
        {
            public AppWindow W; public IntPtr Thumb; public SIZE Size; public bool Small; // réduite : elle n'a pas de place d'où partir
            public Rect Home, From, Now, To; public Button Face;
        }

        const int Ms = 320;
        public readonly WinForms.Screen Screen; public IntPtr Handle { get; private set; }
        readonly List<Item> items = new List<Item>(); readonly Canvas canvas = new Canvas { Background = Brushes.Transparent }; readonly Border dim = new Border { Background = Brushes.Black, Opacity = .12 };
        readonly Stopwatch clock = new Stopwatch(); double k = 1; byte from = 255, to = 255; bool moving, leaving; Action done;

        public Stage(WinForms.Screen s, List<AppWindow> windows)
        {
            Screen = s; Title = "Mission Control"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = new SolidColorBrush(Color.FromRgb(28, 28, 30));
            SetResourceReference(FontFamilyProperty, "Font"); AutomationProperties.SetAutomationId(this, "stage");
            var g = new Grid(); if (Mission.Wall(s) is BitmapSource w) { var i = new Image { Source = w, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); g.Children.Add(i); }
            g.Children.Add(dim); g.Children.Add(canvas); Content = g;
            foreach (var x in windows) items.Add(new Item { W = x, Small = Native.IsIconic(x.Hwnd) });
            KeyboardNavigation.SetDirectionalNavigation(canvas, KeyboardNavigationMode.Contained); KeyboardNavigation.SetTabNavigation(canvas, KeyboardNavigationMode.Cycle);
            canvas.MouseLeftButtonUp += (a, e) => { if (!e.Handled) Mission.Close(IntPtr.Zero); };
            PreviewKeyDown += (a, e) => { if (e.Key == Key.Escape) { e.Handled = true; Mission.Close(IntPtr.Zero); } };
            Closed += (a, e) => { Still(); foreach (var i in items) Free(i); };
        }

        public void Appear()
        {
            Handle = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, Native.GetWindowLong(Handle, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
            int square = 1; Native.DwmSetWindowAttribute(Handle, 33 /*coins*/, ref square, 4); int off = 1; Native.DwmSetWindowAttribute(Handle, 3 /*sans l'animation de Windows*/, ref off, 4);
            var b = Screen.Bounds; void Fill() => Native.SetWindowPos(Handle, Native.HWND_TOPMOST, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOACTIVATE);
            Fill(); Fill(); k = Native.GetDpiForWindow(Handle) / 96.0; // la deuxième fois, à l'échelle de cet écran
            // Celle de devant est inscrite en dernier : Windows la dessine par-dessus les autres.
            foreach (var i in Enumerable.Reverse(items)) Hook(i);
            Show(); Fill(); Arrange(true);
            if (Anim.On) { dim.BeginAnimation(OpacityProperty, new DoubleAnimation(.38, TimeSpan.FromMilliseconds(Ms))); canvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Ms))); } else dim.Opacity = .38;
        }
        /// <summary>Prend le clavier.</summary>
        public void Take() { Native.SetForegroundWindow(Handle); Activate(); items.FirstOrDefault()?.Face?.Focus(); }

        void Hook(Item i)
        {
            if (Peek.DwmRegisterThumbnail(Handle, i.W.Hwnd, out i.Thumb) != 0) i.Thumb = IntPtr.Zero;
            if (i.Thumb != IntPtr.Zero && (Peek.DwmQueryThumbnailSourceSize(i.Thumb, out i.Size) != 0 || i.Size.cx < 40 || i.Size.cy < 60)) Free(i);
            if (i.Thumb == IntPtr.Zero) { i.Size = new SIZE { cx = (int)(340 * k), cy = (int)(210 * k) }; i.Small = true; } // réduite depuis toujours, elle n'a pas d'image : on montre son icône
            i.Home = Home(i);
        }
        static void Free(Item i) { if (i.Thumb != IntPtr.Zero) Peek.DwmUnregisterThumbnail(i.Thumb); i.Thumb = IntPtr.Zero; }
        Rect Home(Item i)
        {
            if (i.Small || !Native.GetWindowRect(i.W.Hwnd, out var r)) return Rect.Empty;
            if (Native.DwmGetWindowRect(i.W.Hwnd, 9 /*bords visibles*/, out var v, 16) == 0 && Math.Abs(v.Width - i.Size.cx) < Math.Abs(r.Width - i.Size.cx)) r = v;
            return new Rect(r.Left - Screen.Bounds.Left, r.Top - Screen.Bounds.Top, Math.Max(1, r.Width), Math.Max(1, r.Height));
        }

        // ------------------------------------------------------------------ La place de chacune

        void Arrange(bool first)
        {
            canvas.Children.Clear(); int n = items.Count;
            if (n == 0) { var t = Ui.Text("Aucune fenêtre ouverte", 22); t.Foreground = Brushes.White; canvas.Children.Add(t); t.Measure(new Size(9999, 9999)); Canvas.SetLeft(t, (Screen.Bounds.Width / k - t.DesiredSize.Width) / 2); Canvas.SetTop(t, Screen.Bounds.Height / k / 2 - 14); return; }
            var a = Screen.WorkingArea; double margin = 36 * k, gap = 34 * k, cap = 34 * k, W = a.Width - 2 * margin, H = a.Height - 2 * margin, x0 = a.Left - Screen.Bounds.Left + margin, y0 = a.Top - Screen.Bounds.Top + margin;
            // Les petites fenêtres sont un peu moins réduites que les grandes : elles restent lisibles.
            double mean = items.Average(i => (double)i.Size.cx * i.Size.cy); double F(Item i) => Math.Pow(mean / ((double)i.Size.cx * i.Size.cy), .2);
            // Chacune reste à peu près où elle est : en haut, en bas, à gauche, à droite.
            var down = items.OrderBy(i => i.Home.IsEmpty ? 1e6 : i.Home.Top + i.Home.Height / 2).ToList(); List<List<Item>> best = null; double scale = 0;
            for (int count = 1; count <= n; count++)
            {
                var rows = Enumerable.Range(0, count).Select(r => down.Skip(r * n / count).Take((r + 1) * n / count - r * n / count).OrderBy(i => i.Home.IsEmpty ? 1e6 : i.Home.Left + i.Home.Width / 2).ToList()).ToList();
                double s = Math.Min(rows.Min(r => (W - gap * (r.Count - 1)) / r.Sum(i => i.Size.cx * F(i))), (H - count * cap - gap * (count - 1)) / rows.Sum(r => r.Max(i => i.Size.cy * F(i))));
                if (s > scale) { scale = s; best = rows; }
            }
            double Of(Item i) => Math.Min(1, scale * F(i)); double tall = best.Sum(r => r.Max(i => i.Size.cy * Of(i)) + cap) + gap * (best.Count - 1), y = y0 + (H - tall) / 2;
            foreach (var row in best)
            {
                double high = row.Max(i => i.Size.cy * Of(i)), x = x0 + (W - row.Sum(i => i.Size.cx * Of(i)) - gap * (row.Count - 1)) / 2;
                foreach (var i in row)
                {
                    double s = Of(i), w = i.Size.cx * s, h = i.Size.cy * s; i.To = new Rect(x, y + (high - h) / 2, w, h); x += w + gap;
                    if (first) i.Now = i.Home.IsEmpty || !Anim.On ? i.To : i.Home;
                }
                y += high + cap + gap;
            }
            foreach (var i in items.OrderBy(i => i.To.Top).ThenBy(i => i.To.Left)) canvas.Children.Add(i.Face = Face(i)); // l'ordre du clavier
            Move(255);
        }

        static readonly ControlTemplate Bare = Naked();
        /// <summary>Un bouton sans fond au survol : le cadre bleu suffit.</summary>
        static ControlTemplate Naked()
        {
            var back = new FrameworkElementFactory(typeof(Border)); back.SetValue(Border.BackgroundProperty, Brushes.Transparent); back.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var t = new ControlTemplate(typeof(Button)) { VisualTree = back }; t.Seal(); return t;
        }

        Button Face(Item i)
        {
            const double Edge = 7; double w = i.To.Width / k, h = i.To.Height / k, room = Math.Max(w, 150);
            var ring = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(3), Width = w + 2 * Edge, Height = h + 2 * Edge, Opacity = 0 }; ring.SetResourceReference(Border.BorderBrushProperty, "Accent");
            var place = new Grid { Width = w + 2 * Edge, Height = h + 2 * Edge };
            if (i.Thumb == IntPtr.Zero) { var big = new Image { Width = 72, Height = 72 }; Draw(big, i.W); place.Children.Add(new Border { Margin = new Thickness(Edge), CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), Child = big }); }
            else if (Moves.Picture(i.W.Hwnd) is ImageSource still) place.Children.Add(new Image { Source = still, Stretch = Stretch.Fill, Margin = new Thickness(Edge) });
            place.Children.Add(ring);
            var icon = new Image { Width = 18, Height = 18, Margin = new Thickness(0, 0, 7, 0) }; Draw(icon, i.W); var title = Ui.Text(i.W.Title, 13); title.Foreground = Brushes.White;
            var x = new Button { Content = Ui.Glyph("\uE711", 10).With(t => t.Foreground = Brushes.White), Style = (Style)Application.Current.Resources["Row"], Width = 24, MinHeight = 24, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, Focusable = false, Opacity = 0, Margin = new Thickness(5, 0, 0, 0) };
            AutomationProperties.SetName(x, "Fermer la fenêtre"); AutomationProperties.SetAutomationId(x, "stage-close"); x.Click += (s, e) => { e.Handled = true; Shut(i); };
            var line = new Grid { Height = 26, MaxWidth = room + 24, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(29, 0, 0, 0) }; foreach (var c in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) line.ColumnDefinitions.Add(new ColumnDefinition { Width = c });
            Grid.SetColumn(title, 1); Grid.SetColumn(x, 2); line.Children.Add(icon); line.Children.Add(title); line.Children.Add(x);
            var b = new Button { Template = Bare, Content = Ui.Stack(place, line), Background = Brushes.Transparent, FocusVisualStyle = null }; Anim.SetPress(b, 1);
            AutomationProperties.SetName(b, i.W.Title); AutomationProperties.SetAutomationId(b, "stage-window");
            void Lit() { bool on = b.IsMouseOver || b.IsKeyboardFocused; ring.Opacity = on ? 1 : 0; x.Opacity = b.IsMouseOver ? 1 : 0; }
            b.MouseEnter += (s, e) => { b.Focus(); Lit(); }; b.MouseLeave += (s, e) => Lit(); b.IsKeyboardFocusedChanged += (s, e) => Lit();
            b.Click += (s, e) => { if (!e.Handled) Mission.Close(i.W.Hwnd); }; b.MouseLeftButtonUp += (s, e) => e.Handled = true; b.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) Shut(i); };
            b.Width = Math.Max(place.Width, 150); Canvas.SetLeft(b, (i.To.Left + i.To.Width / 2) / k - b.Width / 2); Canvas.SetTop(b, i.To.Top / k - Edge); return b;
        }
        static async void Draw(Image i, AppWindow w) => await Tint.Into(i, Task.Run(() => (w.Aumid != null ? Icons.Get(Apps.AppsFolder + w.Aumid) : null) ?? Icons.Get(w.Exe)));
        static void Shut(Item i) => Assistant.Close(i.W.Hwnd);

        /// <summary>Les fenêtres fermées entre-temps s'en vont, et les autres prennent leur place.</summary>
        public void Check()
        {
            var gone = items.Where(i => !Native.IsWindowVisible(i.W.Hwnd)).ToList(); if (gone.Count == 0 || leaving) return;
            foreach (var i in gone) { Free(i); items.Remove(i); } Arrange(false); if (IsActive) items.FirstOrDefault()?.Face?.Focus();
        }

        // ------------------------------------------------------------------ Le mouvement

        void Move(byte opacity)
        {
            foreach (var i in items) i.From = i.Now; from = clock.IsRunning ? to : (byte)255; to = opacity; clock.Restart(); if (!moving) { moving = true; CompositionTarget.Rendering += Frame; } Frame(null, null);
        }
        void Still() { if (moving) { moving = false; CompositionTarget.Rendering -= Frame; } }
        void Frame(object s, EventArgs e)
        {
            double t = Anim.On ? Math.Min(1, clock.Elapsed.TotalMilliseconds / Ms) : 1, p = 1 - Math.Pow(1 - t, 4); double At(double a, double b) => a + (b - a) * p;
            foreach (var i in items)
            {
                i.Now = new Rect(At(i.From.Left, i.To.Left), At(i.From.Top, i.To.Top), At(i.From.Width, i.To.Width), At(i.From.Height, i.To.Height)); if (i.Thumb == IntPtr.Zero) continue;
                byte o = i.Small && !leaving ? (byte)(255 * p) : i.Small ? (byte)(255 * (1 - p)) : (byte)At(from, to);
                var d = new Peek.Props { flags = 1 | 4 | 8, dest = new RECT { Left = (int)Math.Round(i.Now.Left), Top = (int)Math.Round(i.Now.Top), Right = (int)Math.Round(i.Now.Right), Bottom = (int)Math.Round(i.Now.Bottom) }, opacity = o, visible = true };
                Peek.DwmUpdateThumbnailProperties(i.Thumb, ref d);
            }
            if (t >= 1) { Still(); var f = done; done = null; f?.Invoke(); }
        }
        /// <summary>Chaque fenêtre retourne à sa place, la choisie par-dessus.</summary>
        public void Leave(IntPtr choice, Action then)
        {
            leaving = true; IsHitTestVisible = false; done = then;
            if (items.FirstOrDefault(i => i.W.Hwnd == choice) is Item c && c.Thumb != IntPtr.Zero) { Free(c); if (Peek.DwmRegisterThumbnail(Handle, choice, out c.Thumb) != 0) c.Thumb = IntPtr.Zero; }
            foreach (var i in items) if (!i.Home.IsEmpty) i.To = i.Home;
            if (Anim.On) { canvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120))); dim.BeginAnimation(OpacityProperty, new DoubleAnimation(.12, TimeSpan.FromMilliseconds(Ms))); }
            Move(255);
        }
    }
}
