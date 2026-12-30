using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>
    /// Les applis en arrière-plan (la flèche ^ de Windows), dans une fenêtre de verre comme les autres.
    /// Celle de Windows reste ouverte juste au-dessus, presque invisible : c'est elle qui reçoit les clics, donc chaque appli répond comme d'habitude.
    /// </summary>
    class HiddenApps : Card
    {
        /// <summary>Une icône de la fenêtre de Windows : son nom, et sa place en pixels de l'écran.</summary>
        class Spot { public string Name; public RECT At; public BitmapSource Image; }

        const double Room = 8, Big = 24;
        static HiddenApps open; static (List<Spot> spots, RECT over) last; readonly IntPtr real; readonly Canvas board = new Canvas(); readonly List<Border> cells = new List<Border>(); List<Spot> spots; RECT over; int beat, looking; bool front;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };

        /// <summary>Tout de suite comme la dernière fois, si la fenêtre de Windows a la même taille : on n'attend pas de l'avoir relue.</summary>
        public static bool Again(IntPtr real)
        {
            Native.GetWindowRect(real, out var r); if (last.spots == null || r.Width != last.over.Width || r.Height != last.over.Height) return false; int x = r.Left - last.over.Left, y = r.Top - last.over.Top;
            Show(real, last.spots.Select(s => (object)new Spot { Name = s.Name, Image = s.Image, At = new RECT { Left = s.At.Left + x, Top = s.At.Top + y, Right = s.At.Right + x, Bottom = s.At.Bottom + y } }).ToList()); return open != null;
        }
        public static void Show(IntPtr real, List<object> found)
        {
            if (open != null && !open.closing && open.real == real && open.Update(found.Cast<Spot>().ToList())) return; var was = open; open = Native.IsWindowVisible(real) ? new HiddenApps(real) : null; if (open != null) open.Come(found.Cast<Spot>().ToList()); else WindowsBar.Unveil(real); was?.Dismiss(false);
        }
        HiddenApps(IntPtr real) : base("hidden", "Applis en arrière-plan", new Thickness(0)) { this.real = real; board.UseLayoutRounding = true; /* une petite image tombe pile sur les points de l'écran */ Body = board; timer.Tick += (s, e) => Follow(); }
        protected override bool Slides => false; protected override bool Fades => true; protected override int Leaving => 90;
        /// <summary>La referme tout de suite, sans attendre celle de Windows. Faux si elle n'était pas ouverte.</summary>
        public static bool Shut() { if (open == null || open.closing) return false; open.Dismiss(true); return true; }
        protected override void Gone() { timer.Stop(); if (open != this) return; open = null; WindowsBar.Veil(real); }

        void Come(List<Spot> list)
        {
            Native.GetWindowRect(real, out over); double z = Native.GetDpiForWindow(real) / 96.0; int m = (int)(Room * z);
            board.Width = (over.Width + 2 * m) / z - 4; board.Height = (over.Height + 2 * m) / z - 4; Fill(list, z);
            Appear(over.Right + m, over.Top - m, () => MoveTo(over.Right + m, over.Top - m));
            Above(); timer.Start();
        }
        /// <summary>Déjà ouverte : seules les icônes qui ont changé bougent. Faux si elle doit changer de taille.</summary>
        bool Update(List<Spot> list)
        {
            Native.GetWindowRect(real, out var r); if (r.Width != over.Width || r.Height != over.Height) return false; int m = (int)(Room * Native.GetDpiForWindow(real) / 96.0);
            if (r.Left != over.Left || r.Top != over.Top) MoveTo(r.Right + m, r.Top - m); bool same = Same(list, r) && list.Zip(spots, (a, b) => a.Image == b.Image).All(x => x); over = r; if (!same) Fill(list, Native.GetDpiForWindow(real) / 96.0); return true;
        }
        bool Same(List<Spot> now, RECT r) => r.Left == over.Left && r.Top == over.Top && r.Right == over.Right && r.Bottom == over.Bottom && Alike(now, spots);
        static bool Alike(List<Spot> a, List<Spot> b) => a.Count == b.Count && a.Zip(b, (x, y) => x.Name == y.Name && x.At.Left == y.At.Left && x.At.Top == y.At.Top).All(x => x);
        /// <summary>Celle de Windows repasse au-dessus de la nôtre, pour recevoir les clics.</summary>
        void Above() => Native.SetWindowPos(real, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 2 /*SWP_NOMOVE*/);

        void Fill(List<Spot> list, double z)
        {
            spots = list; last = (list, over); cells.Clear(); board.Children.Clear();
            foreach (var s in list)
            {
                // Une petite image garde sa taille exacte : agrandie, elle serait floue.
                double own = (s.Image?.PixelWidth ?? 0) / z, side = own >= Big ? Big : Math.Max(16, own); bool exact = Math.Abs(own - side) < .01 && own < Big;
                FrameworkElement pic = s.Image == null ? Ui.Glyph("\uECAA", 20) : new Image { Source = s.Image, Width = side, Height = side }; pic.HorizontalAlignment = HorizontalAlignment.Center; pic.VerticalAlignment = VerticalAlignment.Center; RenderOptions.SetBitmapScalingMode(pic, exact ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
                var c = new Border { Width = s.At.Width / z, Height = s.At.Height / z, CornerRadius = new CornerRadius(9), Child = pic }; AutomationProperties.SetAutomationId(c, "hidden-app"); AutomationProperties.SetName(c, s.Name);
                Canvas.SetLeft(c, (s.At.Left - over.Left) / z + Room - 2); Canvas.SetTop(c, (s.At.Top - over.Top) / z + Room - 2); board.Children.Add(c); cells.Add(c);
            }
        }

        void Follow()
        {
            var fg = Native.GetForegroundWindow(); if (fg == real) front = true;
            // Dès qu'on clique ailleurs, elle part : celle de Windows reste encore là un moment. Le menu d'une appli, lui, la laisse ouverte.
            if (!Native.IsWindowVisible(real) || front && fg != real && fg != IntPtr.Zero && !Native.IsWindowVisible(Native.FindWindow("#32768", null))) { Dismiss(true); return; }
            Native.GetCursorPos(out var p);
            for (int i = 0; i < cells.Count; i++)
            {
                var r = spots[i].At; bool on = p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
                if (on) cells[i].SetResourceReference(Border.BackgroundProperty, Native.GetAsyncKeyState(1) < 0 ? "FillHover" : "Fill"); else cells[i].ClearValue(Border.BackgroundProperty);
            }
            if (++beat % 16 == 0 && looking == 0) Look();
        }
        /// <summary>Une appli est arrivée ou partie pendant qu'elle est ouverte.</summary>
        async void Look()
        {
            looking = 1;
            try
            {
                var now = await Task.Run(() => Spots(real)); if (closing) return; Native.GetWindowRect(real, out var r);
                if (now.Count == 0 || Same(now, r)) return;
                var all = now; await Task.Run(() => { all = Settled(real, null); Dress(all, Entries()); }); now = all; if (!closing && now.Count > 0) Show(real, now.Cast<object>().ToList());
            }
            catch (Exception e) { Log.Write("Applis en arrière-plan", e); }
            finally { looking = 0; }
        }

        // ---- Ce que montre la fenêtre de Windows
        /// <summary>À appeler hors du fil de l'affichage.</summary>
        public static List<object> Read(IntPtr real, Action place) { var known = Task.Run(Entries); var l = Settled(real, place); Dress(l, known.Result); Warm(1500); return l.Cast<object>().ToList(); }
        /// <summary>Windows range ses icônes en plusieurs fois à l'ouverture : on attend qu'elles ne bougent plus.</summary>
        static List<Spot> Settled(IntPtr real, Action place)
        {
            List<Spot> was = null; RECT at = default; int calm = 0;
            for (int i = 0; ; i++, System.Threading.Thread.Sleep(30))
            {
                place?.Invoke(); Native.GetWindowRect(real, out var r); var l = Spots(real); bool inside = l.Count > 0 && l.All(s => s.At.Left >= r.Left && s.At.Right <= r.Right && s.At.Top >= r.Top && s.At.Bottom <= r.Bottom) && l.Select(s => (s.At.Left, s.At.Top)).Distinct().Count() == l.Count;
                calm = inside && was != null && Alike(l, was) && at.Left == r.Left && at.Top == r.Top && at.Right == r.Right && at.Bottom == r.Bottom ? calm + 1 : 0; was = l; at = r;
                if (calm == 2 || i > (l.Count == 0 ? 12 : 30) || !Native.IsWindowVisible(real)) return l;
            }
        }
        static List<Spot> Spots(IntPtr real)
        {
            var list = new List<Spot>();
            try
            {
                // Tout en une seule demande : une par icône prenait une seconde quand il y en a beaucoup.
                var ask = new CacheRequest { AutomationElementMode = AutomationElementMode.None }; ask.Add(AutomationElement.NameProperty); ask.Add(AutomationElement.BoundingRectangleProperty); AutomationElementCollection all; var root = AutomationElement.FromHandle(real);
                using (ask.Activate()) all = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "NotifyItemIcon"));
                foreach (AutomationElement e in all)
                {
                    var r = e.Cached.BoundingRectangle; if (r.IsEmpty || r.Width < 4) continue;
                    list.Add(new Spot { Name = e.Cached.Name ?? "", At = new RECT { Left = (int)Math.Round(r.Left), Top = (int)Math.Round(r.Top), Right = (int)Math.Round(r.Right), Bottom = (int)Math.Round(r.Bottom) } });
                }
            }
            catch (Exception e) when (e is ElementNotAvailableException || e is COMException) { /* refermée entre-temps */ }
            // Une icône qu'on a glissée garde un cadre bien trop grand, même une fois lâchée : elle n'a pas bougé, sa place est le coin en haut à gauche.
            if (list.Count > 0) { int w = list.Min(s => s.At.Width), h = list.Min(s => s.At.Height); foreach (var s in list) { var r = s.At; r.Right = r.Left + w; r.Bottom = r.Top + h; s.At = r; } }
            return list;
        }

        /// <summary>Une icône que Windows connaît, et l'appli qui la montre.</summary>
        class Known { public string Exe, Tip; public uint Id; public Guid Guid; public byte[] Shot; public List<IntPtr> Windows; }

        /// <summary>Donne à chacune son image : Windows dit où est l'icône de chaque appli ; à défaut, on se fie au nom.</summary>
        static void Dress(List<Spot> spots, List<Known> known)
        {
            // Un nom qui ne va qu'à une seule appli suffit : demander à Windows sa place, fenêtre par fenêtre, est bien plus long.
            var left = new List<Spot>(spots); var sure = spots.SelectMany(s => known.Select(k => (s, k))).Where(t => Alike(t.s.Name, t.k) >= 80).ToList();
            foreach (var (s, k) in sure) if (sure.Count(t => t.s == s) == 1 && sure.Count(t => t.k == k) == 1) { s.Image = Picture(k); left.Remove(s); known.Remove(k); }
            foreach (var k in known.ToList())
            {
                if (left.Count == 0) return; if (Where(k) is POINT c && left.FirstOrDefault(s => c.X >= s.At.Left && c.X < s.At.Right && c.Y >= s.At.Top && c.Y < s.At.Bottom) is Spot s0) { s0.Image = Picture(k); left.Remove(s0); known.Remove(k); }
            }
            foreach (var (s, k, n) in left.SelectMany(s => known.Select(k => (s, k, n: Alike(s.Name, k)))).Where(t => t.n > 0).OrderByDescending(t => t.n).ToList())
                if (left.Contains(s) && known.Contains(k)) { s.Image = Picture(k); left.Remove(s); known.Remove(k); }
        }
        static List<Known> Entries()
        {
            var list = new List<Known>(); var running = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) using (p) if (Running.ExeOf((uint)p.Id) is string exe) { if (!running.TryGetValue(exe, out var l)) running[exe] = l = new List<uint>(); l.Add((uint)p.Id); }
            var windows = new Dictionary<uint, List<IntPtr>>(); void Add(IntPtr h) { Native.GetWindowThreadProcessId(h, out var pid); if (!windows.TryGetValue(pid, out var l)) windows[pid] = l = new List<IntPtr>(); l.Add(h); }
            Native.EnumWindows((h, _) => { Add(h); return true; }, IntPtr.Zero); for (var h = IntPtr.Zero; (h = Native.FindWindowEx(new IntPtr(-3) /*HWND_MESSAGE*/, h, null, null)) != IntPtr.Zero;) Add(h);
            try
            {
                using (var all = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                    foreach (var n in all?.GetSubKeyNames() ?? new string[0]) using (var k = all.OpenSubKey(n))
                    {
                        var exe = Full(k?.GetValue("ExecutablePath") as string); if (exe == null || !running.TryGetValue(exe, out var pids)) continue;
                        Guid.TryParse(k.GetValue("IconGuid") as string ?? "", out var g);
                        list.Add(new Known { Exe = exe, Tip = k.GetValue("InitialTooltip") as string ?? "", Id = k.GetValue("UID") is int id ? unchecked((uint)id) : 0, Guid = g, Shot = k.GetValue("IconSnapshot") as byte[], Windows = pids.SelectMany(p => windows.TryGetValue(p, out var w) ? w : new List<IntPtr>()).ToList() });
                    }
            }
            catch (Exception e) when (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is IOException) { /* on se passe des images */ }
            return list;
        }
        /// <summary>Windows note certains chemins à partir d'un dossier connu : {6D809377-…}\Appli\appli.exe.</summary>
        static string Full(string path)
        {
            if (string.IsNullOrEmpty(path) || path[0] != '{') return path; int i = path.IndexOf('\\'); if (i < 0 || !Guid.TryParse(path.Substring(0, i), out var g)) return null;
            try { Native.SHGetKnownFolderPath(g, 0, IntPtr.Zero, out var dir); return dir + path.Substring(i); } catch (Exception) { return null; }
        }

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IntPtr> homes = new System.Collections.Concurrent.ConcurrentDictionary<string, IntPtr>(); // la fenêtre qui avait répondu
        /// <summary>Le milieu de l'icône à l'écran, si l'appli la montre en ce moment.</summary>
        static POINT? Where(Known k)
        {
            RECT r; var q = new NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf<NOTIFYICONIDENTIFIER>() }; POINT Mid() => new POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
            if (k.Guid != Guid.Empty) { q.guid = k.Guid; return Shell_NotifyIconGetRect(ref q, out r) == 0 ? Mid() : (POINT?)null; }
            q.id = k.Id; var key = k.Exe + "|" + k.Id; homes.TryGetValue(key, out var home); foreach (var h in k.Windows.OrderByDescending(w => w == home)) { q.hWnd = h; if (Shell_NotifyIconGetRect(ref q, out r) == 0) { homes[key] = h; return Mid(); } }
            return null;
        }
        [StructLayout(LayoutKind.Sequential)] struct NOTIFYICONIDENTIFIER { public int cbSize; public IntPtr hWnd; public uint id; public Guid guid; }
        [DllImport("shell32")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out RECT r);

        /// <summary>À quel point ce nom peut être celui de cette appli ; 0 : rien en commun.</summary>
        static int Alike(string name, Known k)
        {
            string n = Plain(name), t = Plain(k.Tip), d = Plain(Apps.Describe(k.Exe) ?? ""), f = Plain(Path.GetFileNameWithoutExtension(k.Exe)); if (n == "") return 0;
            if (t != "" && n == t) return 100; if (d != "" && n == d) return 90; if (t.Length > 3 && (n.StartsWith(t) || t.StartsWith(n))) return 80;
            if (d.Length > 3 && (n.Contains(d) || d.Contains(n))) return 70; if (f.Length > 3 && n.Contains(f)) return 60; int same = n.Zip(t, (a, b) => a == b).TakeWhile(x => x).Count(); return same > 3 ? same : 0;
        }
        static string Plain(string s) => s.Split('\r', '\n')[0].Trim().ToLowerInvariant();

        static BitmapSource Picture(Known k, bool deep = false)
        {
            BitmapSource f = null; if (k.Shot != null && k.Shot.Length > 0) try { f = BitmapFrame.Create(new MemoryStream(k.Shot), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); f.Freeze(); } catch (Exception e) when (e is NotSupportedException || e is IOException || e is FileFormatException) { /* image illisible */ }
            if (f != null && Icons.Larger(k.Exe, k.Shot, f, deep, k.Windows) is BitmapSource big) return big;
            var own = Icons.Get(k.Exe, 48) as BitmapSource; return f == null || own != null && own.PixelWidth > f.PixelWidth && Twins(own, f) ? own : f;
        }
        static int warming;
        /// <summary>Cherche d'avance les grandes images, sans se presser : la fenêtre s'ouvre avec elles, rien ne change sous les yeux.</summary>
        public static void Warm(int wait)
        {
            if (System.Threading.Interlocked.Exchange(ref warming, 1) == 1) return;
            new System.Threading.Thread(() =>
            {
                try
                {
                    System.Threading.Thread.Sleep(wait); bool news = false; foreach (var k in Entries()) { var had = Picture(k)?.PixelWidth; news |= Picture(k, true)?.PixelWidth != had; }
                    if (news) Application.Current?.Dispatcher.BeginInvoke(new Action(() => last = default));
                }
                catch (Exception e) { Log.Write("Images des applis en arrière-plan", e); }
                finally { warming = 0; }
            }) { IsBackground = true, Name = "Icônes", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }
        /// <summary>Le même dessin, en grand et en petit ? L'image que Windows garde est minuscule : celle du programme, bien plus nette, la remplace si rien ne les distingue (pastille, état…).</summary>
        static bool Twins(BitmapSource big, BitmapSource small)
        {
            var (mean, off) = Icons.Far(big, small); return mean < 26 && off < .1 * small.PixelWidth * small.PixelHeight;
        }
        /// <summary>Pour les essais : ce que Windows sait de chaque icône.</summary>
        public static string Describe()
        {
            var b = new StringBuilder(); foreach (var k in Entries()) { var i = Picture(k, true); var w = Where(k); b.AppendLine($"{Path.GetFileName(k.Exe)} ; « {Plain(k.Tip)} » ; n° {k.Id} {(k.Guid == Guid.Empty ? "" : k.Guid.ToString())} ; {k.Windows.Count} fenêtres ; {(w is POINT p ? p.X + "," + p.Y : "place inconnue")} ; image {k.Shot?.Length ?? 0} o, {(k.Shot == null ? 0 : k.Shot.Aggregate(17, (h, x) => unchecked(h * 31 + x))):X}, {i?.PixelWidth}x{i?.PixelHeight}"); }
            return b.ToString();
        }
    }
}
