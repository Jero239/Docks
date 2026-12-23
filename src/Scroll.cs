using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Une vue de la zone, avec une empreinte de chaque ligne découpée en bandes : deux morceaux de ligne identiques ont la même.</summary>
    unsafe class Sight
    {
        public const int Bands = 16; public readonly int W, H; public readonly byte[] Px; readonly ulong[] mark; readonly bool[] wild;
        /// <param name="px">Pixels de 4 octets, de haut en bas.</param>
        public Sight(byte[] px, int w, int h)
        {
            Px = px; W = w; H = h; mark = new ulong[h * Bands]; wild = new bool[h * Bands];
            fixed (byte* p = px)
                for (int y = 0; y < h; y++)
                    for (int b = 0; b < Bands; b++)
                    {
                        uint* q = (uint*)p + (long)y * w; int from = b * w / Bands, to = (b + 1) * w / Bands; ulong m = 14695981039346656037;
                        for (int x = from; x < to; x++) m = (m ^ (q[x] & 0xFFFFFF)) * 1099511628211;
                        mark[y * Bands + b] = m;
                    }
        }
        bool Same(int y, Sight o, int oy, int b) => mark[y * Bands + b] == o.mark[oy * Bands + b];
        /// <summary>Un morceau pareil à celui du dessus (fond uni, trait vertical, barre de défilement) ne renseigne sur rien, s'il l'est dans les deux vues.</summary>
        bool Tells(int y, Sight o, int oy, int b) => !wild[y * Bands + b] && !o.wild[oy * Bands + b] && (Edge(y, b) || o.Edge(oy, b));
        /// <summary>Écarte de la mesure ce qui change alors que rien ne défile : vidéo, image animée.</summary>
        public void Ignore(Sight just) { for (int i = 0; i < mark.Length; i++) wild[i] = mark[i] != just.mark[i]; }
        bool Edge(int y, int b) => y > 0 && mark[y * Bands + b] != mark[(y - 1) * Bands + b];

        public bool Still(Sight o) { int bad = 0; for (int i = 0; i < mark.Length; i++) if (mark[i] != o.mark[i]) bad++; return bad <= mark.Length / 50; }

        /// <summary>Lignes qui n'ont pas bougé en haut et en bas : barre d'outils, en-tête, barre d'état. Une bande peut différer : c'est la barre de défilement.</summary>
        public void Fixed(Sight o, out int top, out int bottom)
        {
            bool Row(int y) { int bad = 0; for (int b = 0; b < Bands; b++) if (!Same(y, o, y, b)) bad++; return bad <= 1; }
            top = 0; while (top < H && Row(top)) top++; bottom = 0; while (bottom < H - top && Row(H - 1 - bottom)) bottom++;
        }

        public const int Lost = -1;
        /// <summary>De combien de lignes le contenu est monté depuis « old », entre les parties fixes ; 0 : rien n'a bougé ; Lost : on ne s'y retrouve pas.</summary>
        /// <param name="guess">Déplacement attendu, pour départager un contenu qui se répète.</param>
        public int Shift(Sight old, int top, int bottom, int guess)
        {
            int end = H - bottom, high = end - top; if (high < 8) return 0;
            // Les bandes immobiles (une colonne à côté de ce qui défile) n'ont pas leur mot à dire.
            var live = new List<int>();
            for (int b = 0; b < Bands; b++) { int all = 0, same = 0; for (int y = top; y < end; y++) if (Tells(y, old, y, b)) { all++; if (Same(y, old, y, b)) same++; } if (all > 0 && same < all * .95) live.Add(b); }
            if (live.Count == 0) return 0;
            double best = 0; int at = Lost; bool blank = false; int proof = 0;
            for (int d = 0; d <= high - Math.Max(8, high / 10); d++)
            {
                int all = 0, same = 0; foreach (int b in live) for (int y = top; y < end - d; y++) if (Tells(y, old, y + d, b)) { all++; if (Same(y, old, y + d, b)) same++; }
                if (all < 24) { if (d == guess) blank = all - same <= 8; continue; } double s = (double)same / all; if (s < .6) continue;
                if (s > best + .02 || s > best - .02 && Math.Abs(d - guess) < Math.Abs(at - guess)) { best = Math.Max(s, best); at = d; proof = all; }
            }
            return blank && guess > 0 && proof < 120 ? guess : at; // rien à voir dans la partie commune, un grand blanc : on se fie à la molette
        }
    }

    /// <summary>Les vues collées bout à bout.</summary>
    class Strip
    {
        readonly int w, h; int top, bottom, at; byte[] px; Sight last; bool measured;
        public int Height { get; private set; }
        public Strip(Sight first) { w = first.W; h = first.H; last = first; px = new byte[(long)w * h * 4 * 2 > int.MaxValue ? first.Px.Length : first.Px.Length * 2]; Buffer.BlockCopy(first.Px, 0, px, 0, first.Px.Length); Height = h; }
        public Sight Last => last;
        public int Moving => h - top - bottom;

        /// <summary>Le déplacement depuis la dernière vue ajoutée ; Sight.Lost si les deux ne se recoupent pas.</summary>
        public int Measure(Sight s, int guess) { int t = top, b = bottom; if (!measured) s.Fixed(last, out t, out b); return s.Shift(last, t, b, guess); }
        public void Add(Sight s, int d)
        {
            if (!measured) { s.Fixed(last, out top, out bottom); measured = true; }
            // Chaque vue donne un peu plus que sa moitié basse : ce qui flotte en bas de la page (bouton, bulle) est ainsi recouvert par la suivante.
            at += d; int end = h - bottom, cut = Math.Max(top, end - Math.Max(d, Moving * 55 / 100)); Room(at + h);
            Buffer.BlockCopy(s.Px, cut * w * 4, px, (at + cut) * w * 4, (h - cut) * w * 4); Height = at + h; last = s;
        }
        void Room(int rows) { long n = (long)rows * w * 4; if (n > px.Length) Array.Resize(ref px, (int)Math.Min(int.MaxValue - 100, Math.Max(n, px.Length * 3L / 2))); }

        public BitmapSource Picture(bool flipped)
        {
            if (flipped) Flip(px, w, Height); var b = BitmapSource.Create(w, Height, 96, 96, PixelFormats.Bgr32, null, px, w * 4); var f = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0); var o = new WriteableBitmap(f); o.Freeze(); return o;
        }
        public static void Flip(byte[] px, int w, int h)
        {
            int n = w * 4; var t = new byte[n]; for (int a = 0, b = h - 1; a < b; a++, b--) { Buffer.BlockCopy(px, a * n, t, 0, n); Buffer.BlockCopy(px, b * n, px, a * n, n); Buffer.BlockCopy(t, 0, px, b * n, n); }
        }
    }

    enum Rolled { Done, Stuck, Lost, Cancelled }

    /// <summary>
    /// Capture d'une page plus haute que l'écran : la molette tourne toute seule dans la zone, et les vues sont collées.
    /// Vers le bas d'abord ; si on y est déjà (une conversation), vers le haut. Bouger la souris arrête, en gardant ce qui est fait.
    /// </summary>
    static unsafe class Scroller
    {
        const int MaxRows = 30000; const long MaxPixels = 30000000;
        static volatile bool stop, cancel; static Task<(BitmapSource, Rolled)> job;
        public static bool On => job != null && !job.IsCompleted;
        public static void Stop(bool keep) { cancel = !keep; stop = true; }

        public static Task<(BitmapSource image, Rolled how)> Start(RECT area, Action<int> tall)
        {
            stop = cancel = false; var t = new TaskCompletionSource<(BitmapSource, Rolled)>(); job = t.Task;
            new Thread(() => { try { t.SetResult(Roll(area, tall)); } catch (Exception e) { t.SetException(e); } }) { IsBackground = true, Name = "Défilement" }.Start();
            return job;
        }

        static (BitmapSource, Rolled) Roll(RECT a, Action<int> tall)
        {
            Native.GetCursorPos(out var home); int most = (int)Math.Min(MaxRows, Math.Max(a.Height * 2L, MaxPixels / a.Width));
            using (var eye = new Eye(a))
            {
                var first = eye.Look(false); POINT mine = default; bool Left() { Native.GetCursorPos(out var p); return Math.Abs(p.X - mine.X) > 40 || Math.Abs(p.Y - mine.Y) > 40; }
                foreach (bool up in new[] { false, true })
                {
                    // Pas au milieu : la ligne sous la souris change souvent de couleur, et la moitié qui arrive est celle qu'on garde.
                    mine = new POINT { X = a.Left + a.Width / 2, Y = a.Top + (int)(a.Height * (up ? .65 : .35)) }; SetCursorPos(mine.X, mine.Y); Thread.Sleep(60);
                    if (up) first = eye.Look(true); var strip = new Strip(first); double notch = 0; int n = 1, still = 0; var how = Rolled.Done;
                    while (!stop && strip.Height < most)
                    {
                        Wheel(up ? n : -n); var s = Settle(eye, strip.Last, up, Left); if (stop || Left()) break; int d = strip.Measure(s, (int)(notch * n));
                        for (int back = 0; d == Sight.Lost && back < 3 && !stop; back++)
                        {
                            // Allé trop loin, ou page en train de changer : on revient un peu en arrière et on regarde mieux.
                            int half = n > 1 ? n / 2 : 0; if (half > 0) { Wheel(up ? -half : half); n -= half; } else Thread.Sleep(300); s = Settle(eye, strip.Last, up, Left); d = strip.Measure(s, (int)(notch * n));
                        }
                        if (d == Sight.Lost) { how = Rolled.Lost; break; }
                        if (d == 0) { if (++still == 2) break; Thread.Sleep(notch > 0 ? 500 : 150); continue; } // le bout, ou la suite qui se charge
                        still = 0; strip.Add(s, d); tall(strip.Height); if (notch == 0) notch = (double)d / n; n = Math.Max(1, Math.Min(20, (int)(strip.Moving * .4 / notch)));
                    }
                    if (cancel) { Home(); return (null, Rolled.Cancelled); }
                    if (strip.Height == a.Height && !stop && !Left() && !up && how == Rolled.Done) continue; // rien vers le bas : on essaie vers le haut
                    if (strip.Height == a.Height && !stop && !Left() && how == Rolled.Done) how = Rolled.Stuck;
                    Home(); return (strip.Picture(up), how);
                }
                throw new InvalidOperationException();
                void Home() { if (!Left()) SetCursorPos(home.X, home.Y); }
            }
        }

        /// <summary>Attend la fin du défilement, souvent animé, et rend la vue immobile.</summary>
        static Sight Settle(Eye eye, Sight before, bool up, Func<bool> left)
        {
            var last = before; bool moved = false; int same = 0; var t = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                Thread.Sleep(45); var s = eye.Look(up); if (!s.Still(before)) moved = true; same = s.Still(last) ? same + 1 : 0; var just = last; last = s;
                if (stop || left() || t.ElapsedMilliseconds > 1600 || (moved ? same >= 2 : t.ElapsedMilliseconds > 450)) { if (just != before) s.Ignore(just); return s; }
            }
        }
        static void Wheel(int notches) { for (int i = 0; i < Math.Abs(notches); i++) mouse_event(0x800, 0, 0, notches > 0 ? 120 : -120, IntPtr.Zero); }

        /// <summary>Photographie toujours la même zone de l'écran.</summary>
        class Eye : IDisposable
        {
            readonly RECT a; readonly System.Drawing.Bitmap b; readonly System.Drawing.Graphics g;
            public Eye(RECT area) { a = area; b = new System.Drawing.Bitmap(a.Width, a.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb); g = System.Drawing.Graphics.FromImage(b); }
            public Sight Look(bool flip)
            {
                g.CopyFromScreen(a.Left, a.Top, 0, 0, b.Size); var px = new byte[a.Width * a.Height * 4]; var d = b.LockBits(new System.Drawing.Rectangle(0, 0, a.Width, a.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
                try { Marshal.Copy(d.Scan0, px, 0, px.Length); } finally { b.UnlockBits(d); }
                if (flip) Strip.Flip(px, a.Width, a.Height); return new Sight(px, a.Width, a.Height); // vers le haut, tout se passe comme vers le bas, à l'envers
            }
            public void Dispose() { g.Dispose(); b.Dispose(); }
        }
        [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32")] static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
    }

    /// <summary>Pendant le défilement : la hauteur atteinte, terminer ou annuler.</summary>
    class RollBar : ZoneBar
    {
        readonly TextBlock tall = Ui.Text("", 13, true);
        public RollBar(RECT area, System.Drawing.Rectangle screen) : base("scroll", "Capture qui défile", area)
        {
            var icon = Ui.Glyph("\uE74B", 15, "Accent"); tall.MinWidth = 76; tall.Margin = new System.Windows.Thickness(10, 0, 6, 0); Tall(area.Height);
            var end = Ui.Pill("Terminer", () => Scroller.Stop(true)); AutomationProperties.SetAutomationId(end, "scroll-stop"); end.Margin = new System.Windows.Thickness(6, 0, 2, 0);
            Fill(screen, icon, tall, end, Ui.Icon("\uE711", "Annuler la capture", () => Scroller.Stop(false), 12));
        }
        public void Tall(int px) => tall.Text = $"{px} px";
    }
}
