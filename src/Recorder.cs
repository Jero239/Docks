using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Docks
{
    class Movie { public string Path; public BitmapSource Poster; public TimeSpan Length; }

    /// <summary>Filme une zone de l'écran, avec le son du PC, dans un MP4 (H.264 et AAC) écrit par Windows lui-même : rien à installer.</summary>
    static unsafe partial class Recorder
    {
        const int Fps = 30, Rate = 48000, Block = 4 /*16 bits, stéréo*/; const long Second = 10000000;
        static volatile bool stop, cancel; static Task<Movie> job;
        public static volatile bool Sound = true;
        public static bool On => job != null && !job.IsCompleted;
        static long began;
        /// <summary>Ce qui est déjà filmé : zéro tant que l'encodeur s'ouvre, ce qui peut prendre deux secondes la première fois.</summary>
        public static TimeSpan Elapsed { get { long b = Interlocked.Read(ref began); return b == 0 ? TimeSpan.Zero : TimeSpan.FromTicks(Now() - b); } }

        /// <summary>« failed » n'est appelé que si l'enregistrement n'a pas pu se faire. La tâche rend null dans ce cas, ou si on a annulé.</summary>
        public static Task<Movie> Start(RECT area, Action<Exception> failed)
        {
            stop = cancel = false; Sound = true; Interlocked.Exchange(ref began, 0); var t = new TaskCompletionSource<Movie>(); job = t.Task;
            new Thread(() =>
            {
                Movie m = null; string path = null; Exception error = null;
                try { path = Name(); m = Film(area, path); } catch (Exception e) { Log.Write("Enregistrement de l'écran", e); error = e; }
                if (m == null && path != null) try { File.Delete(path); } catch (Exception e) { Log.Write("Vidéo annulée", e); }
                t.SetResult(m); if (error != null) failed(error);
            }) { IsBackground = true, Name = "Vidéo", Priority = ThreadPriority.AboveNormal }.Start();
            return job;
        }
        public static void Stop(bool keep) { cancel = !keep; stop = true; }
        /// <summary>Le dock se ferme : la vidéo en cours est terminée proprement, et gardée.</summary>
        public static void Finish() { if (!On) return; Stop(true); job.Wait(8000); }

        static string Name()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Enregistrements"); Directory.CreateDirectory(dir);
            var n = Path.Combine(dir, "Vidéo " + DateTime.Now.ToString("yyyy-MM-dd à HH.mm.ss")); var p = n + ".mp4"; for (int i = 2; File.Exists(p); i++) p = $"{n} ({i}).mp4"; return p;
        }

        static Movie Film(RECT area, string path)
        {
            // L'encodeur veut des côtés pairs, et ne dépasse pas la 4K : au-delà, l'image est réduite.
            int sw = area.Width & ~1, sh = area.Height & ~1; double fit = Math.Min(1, Math.Min(4096.0 / sw, 2304.0 / sh)); int w = (int)(sw * fit) & ~1, h = (int)(sh * fit) & ~1;
            Check(MFStartup(0x00020070, 0)); timeBeginPeriod(1);
            IntPtr writer = IntPtr.Zero, dc = IntPtr.Zero, screen = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero; Loop loop = null;
            try
            {
                loop = Loop.Open();
                // La carte graphique d'abord ; si elle refuse cette taille, le processeur ; et sans le son si c'est lui qui gêne.
                int video = 0, audio = 0;
                foreach (var (hardware, sound) in new[] { (true, true), (false, true), (false, false) })
                    try { if (!sound) { loop?.Dispose(); loop = null; } writer = Writer(path, w, h, loop != null, hardware, out video, out audio); break; }
                    catch (Exception e) when (sound) { Log.Write($"Encodage refusé (carte graphique : {hardware})", e); }

                screen = GetDC(IntPtr.Zero); dc = CreateCompatibleDC(screen);
                var info = new BITMAPINFO { size = 40, w = w, h = -h, planes = 1, bits = 32 }; dib = CreateDIBSection(dc, ref info, 0, out var px, IntPtr.Zero, 0); if (dib == IntPtr.Zero) throw new Win32Exception();
                old = SelectObject(dc, dib); if (fit < 1) SetStretchBltMode(dc, 4 /*HALFTONE*/);

                BitmapSource poster = null; long start = Now(), last = 0; loop?.Start(start); Interlocked.Exchange(ref began, start);
                for (long n = 0; !stop; n++)
                {
                    long at = Now() - start; last = at;
                    if (fit < 1) StretchBlt(dc, 0, 0, w, h, screen, area.Left, area.Top, sw, sh, 0xCC0020); else BitBlt(dc, 0, 0, w, h, screen, area.Left, area.Top, 0xCC0020);
                    Cursor(dc, area, fit); GdiFlush();
                    if (poster == null) { poster = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * h * 4, w * 4); double z = Math.Min(1, 408.0 / w); poster = new TransformedBitmap(poster, new ScaleTransform(z, z)); poster = new WriteableBitmap(poster); poster.Freeze(); }
                    Write(writer, video, px, w * h * 4, at, Second / Fps);
                    loop?.Pump(writer, audio, at);
                    // En retard, on saute des images plutôt que de ralentir la vidéo.
                    n = Math.Max(n, (Now() - start) * Fps / Second); long wait = (n + 1) * Second / Fps - (Now() - start); if (wait > 0) Thread.Sleep((int)(wait / 10000));
                }
                if (cancel) return null;
                if (loop != null) { Thread.Sleep(30); loop.End(writer, audio, Now() - start); }
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(writer, 11))(writer)); // Finalize
                return new Movie { Path = path, Poster = poster, Length = TimeSpan.FromTicks(last + Second / Fps) };
            }
            finally
            {
                loop?.Dispose(); Free(writer); if (old != IntPtr.Zero) SelectObject(dc, old); if (dib != IntPtr.Zero) Native.DeleteObject(dib); if (dc != IntPtr.Zero) DeleteDC(dc); if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
                timeEndPeriod(1); MFShutdown();
            }
        }
        static long Now() => (long)(Stopwatch.GetTimestamp() * ((double)Second / Stopwatch.Frequency));

        static void Cursor(IntPtr dc, RECT area, double fit)
        {
            var c = new CURSORINFO { size = Marshal.SizeOf<CURSORINFO>() }; if (!GetCursorInfo(ref c) || (c.flags & 1) == 0 || !GetIconInfo(c.h, out var i)) return;
            int x = (int)((c.at.X - area.Left) * fit) - i.x, y = (int)((c.at.Y - area.Top) * fit) - i.y;
            DrawIconEx(dc, x, y, c.h, 0, 0, 0, IntPtr.Zero, 3); if (i.mask != IntPtr.Zero) Native.DeleteObject(i.mask); if (i.color != IntPtr.Zero) Native.DeleteObject(i.color);
        }

        // ------------------------------------------------------------------ Media Foundation

        static IntPtr Writer(string path, int w, int h, bool sound, bool hardware, out int video, out int audio)
        {
            IntPtr a = IntPtr.Zero, o = IntPtr.Zero, i = IntPtr.Zero, writer = IntPtr.Zero; video = audio = 0;
            try
            {
                Check(MFCreateAttributes(out a, 1)); Set(a, "a634a91c-822b-41b9-a494-4de4643612b0", hardware ? 1u : 0);
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, a, out writer));
                // Assez pour lire du texte à l'écran, sans dépasser trop vite la taille acceptée par Discord.
                uint bits = (uint)Math.Max(1500000, Math.Min(12000000, (double)w * h * Fps * .07));
                o = Type("73646976-0000-0010-8000-00AA00389B71", "34363248-0000-0010-8000-00AA00389B71" /*H.264*/); Picture(o); Set(o, "20332624-fb0d-4d9e-bd0d-cbf6786c102e", bits); Set(o, "ad76a80b-2d5c-4e0b-b375-64e520137036", 100); // profil High
                i = Type("73646976-0000-0010-8000-00AA00389B71", "00000016-0000-0010-8000-00AA00389B71" /*RGB32*/); Picture(i); Set(i, "644b4e48-1e02-4516-b0eb-c01ca9d49ac6", (uint)w * 4); // de haut en bas
                video = Stream(o, i);
                if (sound)
                {
                    Free(o); Free(i); o = i = IntPtr.Zero;
                    o = Type("73647561-0000-0010-8000-00AA00389B71", "00001610-0000-0010-8000-00AA00389B71" /*AAC*/); Wave(o, 20000);
                    i = Type("73647561-0000-0010-8000-00AA00389B71", "00000001-0000-0010-8000-00AA00389B71" /*PCM*/); Wave(i, Rate * Block); Set(i, "322de230-9eeb-43bd-ab7a-ff412251541d", Block);
                    audio = Stream(o, i);
                }
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(writer, 5))(writer)); var r = writer; writer = IntPtr.Zero; return r; // BeginWriting
            }
            finally { Free(a); Free(o); Free(i); Free(writer); }

            int Stream(IntPtr to, IntPtr from)
            {
                uint n; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint*, int>)Slot(writer, 3))(writer, to, &n)); // AddStream
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Slot(writer, 4))(writer, n, from, IntPtr.Zero)); return (int)n; // SetInputMediaType
            }
            void Picture(IntPtr t)
            {
                Set(t, "e2724bb8-e676-4806-b4b2-a8d6efb44ccd", 2); Pair(t, "1652c33d-d6b2-4012-b834-72030849a37d", (uint)w, (uint)h); Pair(t, "c459a2e8-3d2c-4e44-b132-fee5156c7bb0", Fps, 1); Pair(t, "c6376a1e-8d0a-4027-be45-6d9a0ad39bb6", 1, 1);
            }
            void Wave(IntPtr t, uint bytes)
            {
                Set(t, "37e48bf5-645e-4c5b-89de-ada9e29b696a", 2); Set(t, "5faeeae7-0290-4c31-9e8a-c534f68d9dba", Rate); Set(t, "f2deb57f-40fa-4764-aa33-ed4f2d1ff669", 16); Set(t, "1aab75c8-cfef-451c-ab95-ac034b8e1731", bytes);
            }
        }
        static IntPtr Type(string major, string sub)
        {
            Check(MFCreateMediaType(out var t)); Kind("48eba18e-f8c9-4687-bf11-0a74c9f96a8f", major); Kind("f7e34c9a-42e8-4714-b74b-cb29d72c35e5", sub); return t;
            void Kind(string key, string value) { Guid k = new Guid(key), v = new Guid(value); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Slot(t, 24))(t, &k, &v)); }
        }
        static void Set(IntPtr o, string key, uint v) { var k = new Guid(key); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Slot(o, 21))(o, &k, v)); }
        static void Pair(IntPtr o, string key, uint a, uint b) { var k = new Guid(key); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Slot(o, 22))(o, &k, (ulong)a << 32 | b)); }

        /// <summary>Confie un morceau d'image ou de son à l'encodeur. Sans données : du silence.</summary>
        static void Write(IntPtr writer, int stream, IntPtr data, int size, long at, long length, bool key = false)
        {
            IntPtr b = IntPtr.Zero, s = IntPtr.Zero;
            try
            {
                Check(MFCreateMemoryBuffer((uint)size, out b)); byte* to; Check(((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)Slot(b, 3))(b, &to, null, null)); // Lock
                if (data != IntPtr.Zero) Buffer.MemoryCopy((void*)data, to, size, size); else for (int i = 0; i < size; i++) to[i] = 0; // un tampon neuf n'est pas toujours vide
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(b, 4))(b)); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(b, 6))(b, (uint)size)); // Unlock, SetCurrentLength
                Check(MFCreateSample(out s)); Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(s, 42))(s, b)); // AddBuffer
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(s, 36))(s, at)); Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(s, 38))(s, length)); // SetSampleTime, SetSampleDuration
                if (key) Set(s, "9cdf01d8-a0f0-43ba-b077-eaa06cbd728a", 1); // on peut y sauter en lisant
                Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)Slot(writer, 6))(writer, (uint)stream, s)); // WriteSample
            }
            finally { Free(s); Free(b); }
        }

        /// <summary>Le son qui sort du PC. Windows ne donne rien quand tout est muet : les trous sont remplis de silence, pour rester calé sur l'image.</summary>
        sealed class Loop : IDisposable
        {
            IntPtr client, reader; long start, sent; int fade = -1;
            /// <summary>Reçoit le son à la place du fichier : données (ou rien : silence), nombre, place. « Lost » : la sortie a été débranchée.</summary>
            public Action<IntPtr, int, long> Out; public bool Lost;
            /// <param name="mic">Le micro plutôt que le son du PC ; lève une erreur s'il est refusé.</param>
            public static Loop Open(bool mic = false)
            {
                var l = new Loop();
                try
                {
                    l.client = Audio.Client(mic); if (l.client == IntPtr.Zero) return null;
                    var f = new WAVEFORMATEX { tag = 1, channels = 2, rate = Rate, bytes = Rate * Block, block = Block, bits = 16 };
                    // En écoute de la sortie, converti par Windows dans notre format, avec une demi-seconde d'avance.
                    Check(((delegate* unmanaged[Stdcall]<IntPtr, int, uint, long, long, WAVEFORMATEX*, Guid*, int>)Slot(l.client, 3))(l.client, 0, mic ? 0x88000000 : 0x88020000, Second / 2, 0, &f, null));
                    var iid = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"); IntPtr r; Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(l.client, 14))(l.client, &iid, &r)); l.reader = r; return l;
                }
                catch (Exception e) { if (mic) { l.Dispose(); throw; } Log.Write("Son du PC indisponible : vidéo sans son", e); l.Dispose(); return null; }
            }
            public void Start(long at) { start = at; ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(client, 10))(client); }

            public void Pump(IntPtr writer, int stream, long now)
            {
                while (true)
                {
                    uint frames, flags; byte* data; ulong place, time; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, ulong*, ulong*, int>)Slot(reader, 3))(reader, &data, &frames, &flags, &place, &time);
                    if (hr != 0) { Lost = hr < 0; break; } // rien de neuf, ou sortie débranchée
                    long at = ((long)time - start) * Rate / Second, gap = at - sent; int skip = 0;
                    if (gap > Rate / 20) Silence(writer, stream, gap); else if (gap < -Rate / 20) skip = (int)Math.Min(frames, -gap);
                    int n = (int)frames - skip; if (n > 0) Put(writer, stream, (Sound || Out != null) && (flags & 2) == 0 ? (IntPtr)(data + skip * Block) : IntPtr.Zero, n);
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(reader, 4))(reader, frames);
                }
                long late = now * Rate / Second - sent; if (late > Rate / 2) Silence(writer, stream, late - Rate / 4);
            }
            /// <summary>Coupé net, le son finirait par un grésillement : il s'éteint en un centième de seconde, puis un peu de silence vide l'encodeur.</summary>
            public void End(IntPtr writer, int stream, long now) { fade = Rate / 100; Pump(writer, stream, now); Silence(writer, stream, 4096); }
            void Silence(IntPtr writer, int stream, long n) { while (n > 0) { int k = (int)Math.Min(n, Rate / 10); Put(writer, stream, IntPtr.Zero, k); n -= k; } }
            void Put(IntPtr writer, int stream, IntPtr data, int n)
            {
                if (Out != null) { Out(data, n, sent); sent += n; return; }
                if (fade >= 0 && data != IntPtr.Zero)
                {
                    var c = new short[n * 2]; Marshal.Copy(data, c, 0, c.Length); for (int i = 0; i < n; i++) { c[2 * i] = (short)(c[2 * i] * fade * 100 / Rate); c[2 * i + 1] = (short)(c[2 * i + 1] * fade * 100 / Rate); if (fade > 0) fade--; }
                    fixed (short* q = c) Write(writer, stream, (IntPtr)q, n * Block, sent * Second / Rate, n * Second / Rate); sent += n; return;
                }
                Write(writer, stream, data, n * Block, sent * Second / Rate, n * Second / Rate); sent += n;
            }
            public void Dispose() { if (client != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(client, 11))(client); Free(reader); Free(client); reader = client = IntPtr.Zero; }
        }

        static void* Slot(IntPtr o, int n) => (*(void***)o)[n];
        static void Free(IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1)); }

        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WAVEFORMATEX { public ushort tag, channels; public uint rate, bytes; public ushort block, bits, extra; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int size, w, h; public short planes, bits; public int a, b, c, d, e, f, g; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int size, flags; public IntPtr h; public POINT at; }
        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public int icon, x, y; public IntPtr mask, color; }
        [DllImport("mfplat")] static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat")] static extern int MFShutdown();
        [DllImport("mfplat")] static extern int MFCreateAttributes(out IntPtr a, uint n);
        [DllImport("mfplat")] static extern int MFCreateMediaType(out IntPtr t);
        [DllImport("mfplat")] static extern int MFCreateSample(out IntPtr s);
        [DllImport("mfplat")] static extern int MFCreateMemoryBuffer(uint n, out IntPtr b);
        [DllImport("mfreadwrite", CharSet = CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attributes, out IntPtr writer);
        [DllImport("winmm")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm")] static extern int timeEndPeriod(int ms);
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32")] static extern bool GetCursorInfo(ref CURSORINFO c);
        [DllImport("user32")] static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
        [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32", SetLastError = true)] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO i, uint usage, out IntPtr px, IntPtr section, uint offset);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool GdiFlush();
        [DllImport("gdi32")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, uint op);
        [DllImport("gdi32")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int sx, int sy, int sw, int sh, uint op);
    }

    /// <summary>Pendant qu'une zone de l'écran est filmée ou défile : un cadre autour, et une petite barre pour arrêter. Rien de tout ça n'apparaît dans l'image.</summary>
    abstract class ZoneBar : Card
    {
        readonly Window frame; readonly RECT area; protected override bool Slides => false;

        protected ZoneBar(string id, string title, RECT area) : base(id, title, new Thickness(14, 8, 8, 8))
        {
            // Le cadre rouge est juste autour de la zone ; les clics le traversent.
            this.area = area; var line = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3) }; line.SetResourceReference(Border.BorderBrushProperty, "Red");
            frame = new Window { Title = title, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null, Topmost = true, ShowInTaskbar = false, ShowActivated = false, IsHitTestVisible = false, ResizeMode = ResizeMode.NoResize, Content = line };
            var f = new WindowInteropHelper(frame).EnsureHandle(); Native.SetWindowLong(f, Native.GWL_EXSTYLE, Native.GetWindowLong(f, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT);
            Native.SetWindowPos(f, IntPtr.Zero, area.Left, area.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); int edge = (int)Math.Ceiling(2 * Native.GetDpiForWindow(f) / 96.0); Hide(f); frame.Show();
            Native.SetWindowPos(f, Native.HWND_TOPMOST, area.Left - edge, area.Top - edge, area.Width + 2 * edge, area.Height + 2 * edge, Native.SWP_NOACTIVATE);
        }
        /// <summary>Montre la barre en bas de l'écran, ou en haut si elle couvrirait le milieu de la zone.</summary>
        protected void Fill(System.Drawing.Rectangle screen, params UIElement[] parts)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in parts) row.Children.Add(x); Body = row;
            int middle = screen.Left + screen.Width / 2; bool top = (area.Top + area.Bottom) / 2 > screen.Bottom - screen.Height / 5;
            Appear(middle + 150, top ? screen.Top + 20 : screen.Bottom - 100, () => MoveTo(middle + (int)(ActualWidth * k / 2), top ? screen.Top + (int)(14 * k) : screen.Bottom - High - (int)(14 * k)));
            Hide(new WindowInteropHelper(this).Handle); Hide(backdrop.Hwnd);
        }
        static void Hide(IntPtr h) { if (Environment.GetEnvironmentVariable("DOCKS_SHOW_BAR") == null) SetWindowDisplayAffinity(h, 0x11 /*absente des captures*/); } // la variable sert aux essais, pour la voir
        protected override void Gone() => frame.Close();
        [DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
    }

    /// <summary>Pendant l'enregistrement : la durée, le son, arrêter ou annuler, en bas de l'écran. Rien de tout ça n'apparaît dans la vidéo.</summary>
    class RecordBar : ZoneBar
    {
        readonly TextBlock time = Ui.Text("0:00", 13, true);
        readonly System.Windows.Threading.DispatcherTimer tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        public RecordBar(RECT area, System.Drawing.Rectangle screen) : base("record", "Enregistrement de l'écran", area)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 11, Height = 11, VerticalAlignment = VerticalAlignment.Center }; dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Red");
            if (Theme.Motion) dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .35, TimeSpan.FromSeconds(.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
            time.Width = 44; time.Margin = new Thickness(10, 0, 4, 0); AutomationProperties.SetAutomationId(time, "record-time");
            Button sound = null; sound = Ui.Icon("\uE767", "Son du PC", () => { Recorder.Sound = !Recorder.Sound; ((TextBlock)sound.Content).Text = Recorder.Sound ? "\uE767" : "\uE74F"; }, 14);
            var end = Ui.Pill("Arrêter", () => Recorder.Stop(true)); AutomationProperties.SetAutomationId(end, "record-stop"); end.Margin = new Thickness(6, 0, 2, 0);
            var no = Ui.Icon("\uE711", "Annuler l'enregistrement", () => Recorder.Stop(false), 12);
            Fill(screen, dot, time, sound, end, no);
            tick.Tick += (s, e) => time.Text = Length(Recorder.Elapsed); tick.Start();
        }
        public static string Length(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        protected override void Gone() { tick.Stop(); base.Gone(); }
    }
}
