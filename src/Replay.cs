using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>L'encodeur rend chaque image compressée par ici.</summary>
    [ComImport, Guid("8C7B80BF-EE42-4b59-B1DF-55668E1BDCA8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGrabber
    {
        [PreserveSig] int OnClockStart(long system, long offset); [PreserveSig] int OnClockStop(long system); [PreserveSig] int OnClockPause(long system); [PreserveSig] int OnClockRestart(long system); [PreserveSig] int OnClockSetRate(long system, float rate);
        [PreserveSig] int OnSetPresentationClock(IntPtr clock); [PreserveSig] int OnProcessSample(IntPtr major, uint flags, long time, long duration, IntPtr data, uint size); [PreserveSig] int OnShutdown();
    }

    static unsafe partial class Recorder
    {
        /// <summary>
        /// Les dernières secondes de tous les écrans, toujours prêtes à être gardées. La carte graphique copie et compresse l'image elle-même ; seuls les morceaux récents
        /// restent, dans un dossier temporaire vidé au fur et à mesure. Garder les assemble en MP4, sans rien recompresser : un fichier par écran, avec le son du PC.
        /// </summary>
        public static class Replay
        {
            static readonly List<Eye> eyes = new List<Eye>(); static Track sound, voice; static Thread ear, mouth; static volatile bool quit, mic; static int saving;
            static string Dir => Path.Combine(Path.GetTempPath(), "Docks-dernieres-secondes");
            public static bool On { get; private set; } public static bool Busy => saving != 0;
            /// <summary>Combien de secondes garder.</summary>
            public static volatile int Seconds = 30;
            /// <summary>L'écran où l'on joue : lui seul est filmé à 60 images par seconde, les autres à 30.</summary>
            public static volatile string Fast;
            /// <summary>Un écran immobile n'est repris que douze fois par seconde ; une image complète toutes les 36, trois secondes au plus, pour pouvoir y commencer une vidéo.</summary>
            const int Calm = 12, Whole = 36;
            /// <summary>Un écran ne peut pas être filmé.</summary>
            public static Action Failed;
            /// <summary>Windows refuse le micro.</summary>
            public static Action Mute;

            /// <summary>Met l'enregistrement en accord avec les réglages et les écrans branchés.</summary>
            public static void Sync(bool on, int seconds, bool voices)
            {
                Seconds = Math.Max(10, seconds); if (!on) { Stop(); return; }
                try
                {
                    var screens = System.Windows.Forms.Screen.AllScreens.Select((s, i) => (s.DeviceName, s.Bounds, i + 1)).ToList(); if (Environment.GetEnvironmentVariable("DOCKS_ECRANS") == "2") screens.Add((screens[0].DeviceName, screens[0].Bounds, 2)); // la variable sert aux essais
                    if (On && eyes.Select(e => e.What).SequenceEqual(screens)) { Speak(voices); return; } Stop();
                    try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch (Exception e) { Log.Write("Restes des dernières secondes", e); }
                    Directory.CreateDirectory(Dir); quit = false; On = true; sound = new Track("son");
                    foreach (var s in screens) eyes.Add(new Eye(s)); ear = new Thread(() => Hear(false, sound)) { IsBackground = true, Name = "Dernières secondes, son" }; ear.Start(); Speak(voices);
                }
                catch (Exception e) { Log.Write("Dernières secondes", e); Stop(); }
            }
            public static void Stop()
            {
                if (!On) return; Speak(false); On = false; quit = true; foreach (var e in eyes) e.Join(); ear?.Join(3000); eyes.Clear(); ear = null; sound = null;
                try { Directory.Delete(Dir, true); } catch (Exception e) { Log.Write("Dernières secondes : dossier temporaire", e); }
            }

            /// <summary>Commence ou arrête d'écouter le micro, sans toucher au reste.</summary>
            static void Speak(bool on)
            {
                if (mic == on) return; mic = on; if (!on) { mouth?.Join(3000); voice?.Clear(); voice = null; mouth = null; return; }
                var to = voice = new Track("micro"); mouth = new Thread(() => Hear(true, to)) { IsBackground = true, Name = "Dernières secondes, micro" }; mouth.Start();
            }

            /// <summary>Écrit les dernières secondes : une vidéo par écran. Vide si rien n'a pu l'être.</summary>
            /// <param name="dir">Le dossier où elles vont.</param>
            public static Task<List<Movie>> Keep(string dir, DateTime at)
            {
                var got = new List<Movie>(); if (!On || Interlocked.CompareExchange(ref saving, 1, 0) != 0) return Task.FromResult(got); long now = Now(); var all = eyes.ToList(); var pcm = new[] { (track: sound, gain: Settings.Current.ReplayPc), (track: voice, gain: Settings.Current.ReplayVoice) }.Where(t => t.track != null).ToList(); // réglés ici : le volume vaut aussi pour ce qui est déjà en réserve
                return Task.Run(() =>
                {
                    try
                    {
                        Thread.Sleep(300); // les dernières images sortent de l'encodeur
                        var name = at.ToString("yyyy-MM-dd à HH.mm.ss");
                        foreach (var e in all) try { var m = e.Save(now, pcm, dir, all.Count > 1 ? $"Écran {e.What.Item3}, {name}" : "Dernières secondes " + name); if (m != null) got.Add(m); } catch (Exception x) { Log.Write("Dernières secondes de l'écran " + e.What.Item3, x); }
                    }
                    finally { saving = 0; }
                    return got;
                });
            }

            /// <summary>Le son du PC, sans compression : un quart de Mo par seconde.</summary>
            static void Hear(bool talk, Track to)
            {
                string told = null; bool Over() => quit || talk && !mic;
                while (!Over())
                {
                    Loop loop = null;
                    try
                    {
                        loop = Loop.Open(talk); if (loop == null) { Wait(3000); continue; }
                        long start = Now(); loop.Out = (data, n, at) => to.Add(data, n * Block, start + at * Second / Rate, n * Second / Rate, true);
                        var device = Audio.DefaultId(talk); loop.Start(start); told = null; for (int i = 1; !Over() && !loop.Lost; i++) { loop.Pump(IntPtr.Zero, 0, Now() - start); if (i % 100 == 0 && Audio.DefaultId(talk) != device) break; Thread.Sleep(20); }
                    }
                    catch (Exception e) { if (told != e.Message) { told = e.Message; Log.Write(talk ? "Dernières secondes, micro" : "Dernières secondes, son", e); if (e is UnauthorizedAccessException) Mute?.Invoke(); } Wait(3000); }
                    finally { loop?.Dispose(); }
                }
                void Wait(int ms) { for (int i = 0; i < ms && !Over(); i += 50) Thread.Sleep(50); }
            }
            static void Rest(int ms) { for (int i = 0; i < ms && !quit; i += 50) Thread.Sleep(50); }

            // ------------------------------------------------------------------ Les morceaux récents

            struct Piece { public int From, Size; public long At, Length; public bool Key; }
            class Chunk { public string File; public long From, To; public List<Piece> Pieces = new List<Piece>(); }
            /// <summary>Une piste compressée, en petits fichiers d'une ou deux secondes ; les plus vieux sont effacés.</summary>
            class Track
            {
                readonly string name; readonly List<Chunk> chunks = new List<Chunk>(); Chunk cur; readonly MemoryStream mem = new MemoryStream(); byte[] copy = new byte[0]; int n;
                public Track(string name) { this.name = name; }
                public void Clear() { lock (chunks) { cur = null; mem.SetLength(0); foreach (var c in chunks) Delete(c); chunks.Clear(); } }
                public void Add(IntPtr data, int size, long at, long length, bool key)
                {
                    lock (chunks)
                    {
                        if (cur != null && key && at - cur.From >= Second) Seal();
                        if (cur == null) { if (!key && chunks.Count == 0) return; cur = new Chunk { From = at }; }
                        if (copy.Length < size) copy = new byte[size * 3 / 2]; if (data != IntPtr.Zero) Marshal.Copy(data, copy, 0, size); else Array.Clear(copy, 0, size);
                        cur.Pieces.Add(new Piece { From = (int)mem.Length, Size = size, At = at, Length = length, Key = key }); cur.To = at + length; mem.Write(copy, 0, size);
                    }
                }
                void Seal()
                {
                    if (cur == null) return; cur.File = Path.Combine(Dir, $"{name}-{n++}"); File.WriteAllBytes(cur.File, new byte[0]); File.SetAttributes(cur.File, FileAttributes.Temporary); // Windows le garde en mémoire tant qu'il a de la place, sans user le disque
                    using (var f = new FileStream(cur.File, FileMode.Open, FileAccess.Write, FileShare.Read, 1)) f.Write(mem.GetBuffer(), 0, (int)mem.Length);
                    chunks.Add(cur); cur = null; mem.SetLength(0); long old = Now() - (Seconds + 4) * Second; if (saving == 0) while (chunks.Count > 1 && chunks[0].To < old) { Delete(chunks[0]); chunks.RemoveAt(0); }
                }
                static void Delete(Chunk c) { try { File.Delete(c.File); } catch (Exception e) { Log.Write("Dernières secondes : morceau", e); } }
                /// <summary>Les morceaux depuis cet instant, à partir d'une image complète.</summary>
                public List<Chunk> Since(long from)
                {
                    lock (chunks) { Seal(); int i = chunks.FindLastIndex(c => c.Pieces[0].Key && c.From <= from); if (i < 0) i = chunks.FindIndex(c => c.Pieces[0].Key); return i < 0 ? new List<Chunk>() : chunks.Skip(i).ToList(); }
                }
                public static IEnumerable<(byte[] all, Piece piece)> Read(List<Chunk> chunks) { foreach (var c in chunks) { var all = File.ReadAllBytes(c.File); foreach (var p in c.Pieces) yield return (all, p); } }
            }

            /// <summary>Relit une piste de son dans l'ordre, et l'ajoute au mélange.</summary>
            class Ear
            {
                readonly IEnumerator<(byte[] all, Piece piece)> it; readonly long from; readonly double gain; bool more; long next = long.MinValue;
                public Ear(List<Chunk> chunks, long from, double gain) { this.gain = gain; it = Track.Read(chunks).GetEnumerator(); this.from = from; more = it.MoveNext(); }
                public void Add(int[] mix, long first, int n)
                {
                    for (; more; more = it.MoveNext())
                    {
                        var (all, piece) = it.Current; long at = (long)Math.Round((piece.At - from) * (double)Rate / Second), len = piece.Size / Block; if (Math.Abs(at - next) <= 2) at = next; // l'arrondi des heures ne doit pas décaler le son
                        if (at >= first + n) return;
                        for (long f = Math.Max(at, first), end = Math.Min(at + len, first + n); f < end; f++) { int x = piece.From + (int)(f - at) * Block, o = (int)(f - first) * 2; mix[o] += (int)((short)(all[x] | all[x + 1] << 8) * gain); mix[o + 1] += (int)((short)(all[x + 2] | all[x + 3] << 8) * gain); }
                        if (at + len > first + n) return; next = at + len;
                    }
                }
            }

            // ------------------------------------------------------------------ Un écran

            class Eye
            {
                public readonly (string DeviceName, System.Drawing.Rectangle Bounds, int) What; readonly Track film; readonly Thread thread; int w, h, fps; byte[] head;
                public Eye((string, System.Drawing.Rectangle, int) what) { What = what; film = new Track("image-" + what.Item3); thread = new Thread(Run) { IsBackground = true, Name = "Dernières secondes, écran " + what.Item3, Priority = ThreadPriority.AboveNormal }; thread.Start(); }
                public void Join() { if (!thread.Join(4000)) Log.Write("Dernières secondes : l'écran " + What.Item3 + " tarde à s'arrêter"); }

                /// <summary>La carte graphique fait tout ; sinon le processeur copie l'image ; sinon il la compresse aussi.</summary>
                void Run()
                {
                    int way = 0, falls = 0; string[] ways = { "carte graphique", "copie par le processeur", "processeur seul" };
                    while (!quit)
                    {
                        long start = Now(); Check(MFStartup(0x00020070, 0)); timeBeginPeriod(1);
                        try { film.Clear(); head = null; Watch(way, () => Log.Write($"Dernières secondes, écran {What.Item3} : {ways[way]}, {w} × {h}, {fps} images par seconde")); }
                        catch (Exception e)
                        {
                            // Tant qu'il reste une autre façon de filmer, ce n'est pas une erreur : la raison suffit.
                            if (Now() - start > 20 * Second) falls = 0; if (way < 2) { if (falls == 0) Log.Write($"Dernières secondes, écran {What.Item3}, sans « {ways[way]} » : {e.Message.Split('\r', '\n')[0]} (0x{e.HResult:X8})"); } else Log.Write($"Dernières secondes, écran {What.Item3} ({ways[way]})", e);
                            // Pendant qu'un jeu change la définition, la carte graphique refuse l'écran quelques secondes : on insiste avant de s'en passer.
                            if (++falls > (way == 0 ? 10 : 1) || e is NotSupportedException) { falls = 0; if (++way > 2) { Failed?.Invoke(); return; } }
                        }
                        finally { timeEndPeriod(1); MFShutdown(); }
                        Rest(500);
                    }
                }

                void Watch(int way, Action ready)
                {
                    var area = What.Bounds; int sw = area.Width & ~1, sh = area.Height & ~1; double fit = Math.Min(1, Math.Min(4096.0 / sw, 2304.0 / sh)); if (way == 0 && fit < 1) throw new NotSupportedException("Écran trop grand pour être confié à la carte graphique");
                    w = (int)(sw * fit) & ~1; h = (int)(sh * fit) & ~1; bool chip = Chip(); fps = way == 0 && chip ? 60 : 30; if (way == 1 && !chip) throw new NotSupportedException("Pas d'encodeur dans la carte graphique");
                    Gpu gpu = null; Plain plain = null; Encoder to = null; long start = 0, shown = 0, sent = -Second, due = 0, moved = 0; Exception wrong = null;
                    try
                    {
                        if (way == 0) gpu = new Gpu(What.DeviceName, w, h); else plain = new Plain(area, w, h, fit);
                        to = new Encoder(w, h, fps, way < 2, gpu?.Manager ?? IntPtr.Zero, (data, size, at, length) => { try { bool key = Look((byte*)data, size); if (head != null) { film.Add(data, size, start + at, length, key); shown = Now(); } } catch (Exception e) { wrong = e; } });
                        gpu?.Prepare(to.Input); start = shown = Now(); bool said = false; long begun = start;
                        while (!quit)
                        {
                            long at = Now() - start; bool must = at - sent >= Second / Calm; if (gpu != null ? gpu.Send(to.Writer, at, Second / fps, area, must) : plain.Send(to.Writer, at, Second / fps, must)) sent = at; if (gpu != null || plain.Moved) moved = at;
                            if (wrong != null) throw wrong; if (!said && head != null) { said = true; ready(); } if (Now() - shown > 8 * Second && (gpu == null || gpu.Sees)) throw new TimeoutException("L'encodeur ne rend plus d'images");
                            due = Math.Max(due + Second / (at - moved > Second ? Calm : What.DeviceName == Fast ? fps : Math.Min(fps, 30)) /*copier l'écran pour voir que rien n'a bougé coûte aussi*/, Now() - start); long wait = due - (Now() - start); if (wait > 0) Thread.Sleep((int)(wait / 10000)); // en retard, on saute des images
                        }
                    }
                    finally { to?.Dispose(); gpu?.Dispose(); plain?.Dispose(); }
                }
                /// <summary>Une image complète ? Et retient l'en-tête de la vidéo, donné avec elle.</summary>
                bool Look(byte* d, int size)
                {
                    bool key = false; int sps = -1, end = 0;
                    for (int i = 0; i + 3 < size; i++)
                    {
                        if (d[i] != 0 || d[i + 1] != 0 || d[i + 2] != 1) continue; int kind = d[i + 3] & 31, at = i > 0 && d[i - 1] == 0 ? i - 1 : i;
                        if (kind == 7 && sps < 0) sps = at; else if (sps >= 0 && end == 0 && kind != 8 && kind != 7) end = at;
                        if (kind == 5) { key = true; break; } if (kind == 1) break; i += 3;
                    }
                    if (sps >= 0 && end > sps && head == null) { var b = new byte[end - sps]; Marshal.Copy((IntPtr)(d + sps), b, 0, b.Length); head = b; }
                    return key;
                }

                public Movie Save(long now, List<(Track track, double gain)> pcm, string dir, string name)
                {
                    var parts = film.Since(now - Seconds * Second); if (parts.Count == 0 || head == null) return null; long from = parts[0].From, to = Math.Min(now, parts[parts.Count - 1].To); var noise = pcm.Select(t => (chunks: t.track.Since(from), t.gain)).Where(c => c.chunks.Count > 0).ToList();
                    var path = Path.Combine(dir, name + ".mp4");
                    Check(MFStartup(0x00020070, 0)); IntPtr a = IntPtr.Zero, writer = IntPtr.Zero, t = IntPtr.Zero; bool done = false;
                    try
                    {
                        Check(MFCreateAttributes(out a, 1)); Set(a, "08b845d8-2b74-4afe-9d53-be16d2d5ae4f", 1); Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, a, out writer)); // sans attendre une piste pour écrire l'autre
                        t = Film(w, h, fps); fixed (byte* p = head) { var k = new Guid("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3"); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, byte*, uint, int>)Slot(t, 26))(t, &k, p, (uint)head.Length)); } // l'en-tête
                        int video = Plug(writer, t, t), audio = noise.Count > 0 ? Voice(writer) : -1; Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(writer, 5))(writer));
                        // Le son du PC et le micro, mélangés par dixièmes de seconde, en même temps que les images.
                        var ears = noise.Select(c => new Ear(c.chunks, from, c.gain)).ToList(); long ended = noise.Select(c => c.chunks[c.chunks.Count - 1].To).Where(x => x > to - Second).DefaultIfEmpty(to).Min(), heard = 0, last = (Math.Min(to, ended) - from) * Rate / Second; var mix = new int[Rate / 10 * 2]; var wave = new short[mix.Length];
                        // Chaque image dure jusqu'à la suivante : un écran immobile en a donné moins.
                        (byte[] all, Piece piece) was = default; foreach (var it in Track.Read(parts)) { if (it.piece.At >= to) break; /* arrivée après l'appui, pendant qu'un autre écran s'écrivait */ Show(it.piece.At); was = it; } Show(to);
                        void Show(long until) { if (was.all == null) return; var i = was.piece; Listen((i.At - from) * Rate / Second + Rate / 2); fixed (byte* p = was.all) Write(writer, video, (IntPtr)(p + i.From), i.Size, i.At - from, Math.Max(1, until - i.At), i.Key); }
                        Listen(last); if (audio >= 0) Write(writer, audio, IntPtr.Zero, 4096 * Block, heard * Second / Rate, 4096L * Second / Rate); // un peu de silence vide l'encodeur
                        void Listen(long until)
                        {
                            while (audio >= 0 && heard < Math.Min(until, last))
                            {
                                int n = (int)Math.Min(mix.Length / 2, last - heard); Array.Clear(mix, 0, mix.Length); foreach (var e in ears) e.Add(mix, heard, n);
                                // Coupé net, le son finirait par un grésillement : il s'éteint en un centième de seconde.
                                for (int i = 0; i < n * 2; i++) { long left = last - heard - i / 2 - 1; int v = Math.Max(-32768, Math.Min(32767, mix[i])); wave[i] = (short)(left < Rate / 100 ? v * left * 100 / Rate : v); }
                                fixed (short* p = wave) Write(writer, audio, (IntPtr)p, n * Block, heard * Second / Rate, (long)n * Second / Rate); heard += n;
                            }
                        }
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(writer, 11))(writer)); done = true; // Finalize
                        Log.Write($"Dernières secondes, écran {What.Item3} : {parts.Sum(c => c.Pieces.Count)} images pour {(to - from) / Second} s");
                        return new Movie { Path = path, Poster = Poster(), Length = TimeSpan.FromTicks(to - from) };
                    }
                    finally { Free(t); Free(writer); Free(a); MFShutdown(); if (!done) try { File.Delete(path); } catch (Exception e) { Log.Write("Dernières secondes : fichier incomplet", e); } }
                }
                BitmapSource Poster()
                {
                    using (var bmp = new System.Drawing.Bitmap(What.Bounds.Width, What.Bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(What.Bounds.Location, System.Drawing.Point.Empty, bmp.Size);
                        var d = bmp.LockBits(new System.Drawing.Rectangle(System.Drawing.Point.Empty, bmp.Size), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
                        BitmapSource s; try { s = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * d.Height, d.Stride); } finally { bmp.UnlockBits(d); }
                        double z = Math.Min(1, 408.0 / bmp.Width); s = new WriteableBitmap(new TransformedBitmap(s, new ScaleTransform(z, z))); s.Freeze(); return s;
                    }
                }
            }

            // ------------------------------------------------------------------ L'encodeur, qui rend l'image au lieu de l'écrire

            const string H264 = "34363248-0000-0010-8000-00AA00389B71", VideoType = "73646976-0000-0010-8000-00AA00389B71", AudioType = "73647561-0000-0010-8000-00AA00389B71";
            static IntPtr Film(int w, int h, int fps)
            {
                var t = Type(VideoType, H264); Frame(t, w, h, fps); Set(t, "20332624-fb0d-4d9e-bd0d-cbf6786c102e", (uint)Math.Max(2500000, Math.Min(30000000, (double)w * h * fps * .07))); Set(t, "ad76a80b-2d5c-4e0b-b375-64e520137036", 100); Set(t, "c16eb52b-73a1-476f-8d62-839d6a020652", Whole); return t;
            }
            static void Frame(IntPtr t, int w, int h, int fps) { Set(t, "e2724bb8-e676-4806-b4b2-a8d6efb44ccd", 2); Pair(t, "1652c33d-d6b2-4012-b834-72030849a37d", (uint)w, (uint)h); Pair(t, "c459a2e8-3d2c-4e44-b132-fee5156c7bb0", (uint)fps, 1); Pair(t, "c6376a1e-8d0a-4027-be45-6d9a0ad39bb6", 1, 1); }
            static int Plug(IntPtr writer, IntPtr to, IntPtr from)
            {
                uint n; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint*, int>)Slot(writer, 3))(writer, to, &n)); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Slot(writer, 4))(writer, n, from, IntPtr.Zero)); return (int)n;
            }
            static int Voice(IntPtr writer)
            {
                IntPtr o = IntPtr.Zero, i = IntPtr.Zero;
                try
                {
                    o = Type(AudioType, "00001610-0000-0010-8000-00AA00389B71"); Wave(o, 20000); i = Type(AudioType, "00000001-0000-0010-8000-00AA00389B71"); Wave(i, Rate * Block); Set(i, "322de230-9eeb-43bd-ab7a-ff412251541d", Block); return Plug(writer, o, i);
                }
                finally { Free(o); Free(i); }
                void Wave(IntPtr t, uint bytes) { Set(t, "37e48bf5-645e-4c5b-89de-ada9e29b696a", 2); Set(t, "5faeeae7-0290-4c31-9e8a-c534f68d9dba", Rate); Set(t, "f2deb57f-40fa-4764-aa33-ed4f2d1ff669", 16); Set(t, "1aab75c8-cfef-451c-ab95-ac034b8e1731", bytes); }
            }
            /// <summary>La carte graphique sait-elle compresser en H.264 ?</summary>
            static bool Chip()
            {
                var want = stackalloc Guid[2] { new Guid(VideoType), new Guid(H264) }; if (MFTEnumEx(new Guid("f79eac7d-e545-4387-bdee-d647d7bde42a"), 0x44, null, want, out var list, out uint n) < 0) return false;
                for (int i = 0; i < n; i++) Free(((IntPtr*)list)[i]); Marshal.FreeCoTaskMem(list); return n > 0;
            }

            [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
            public class Grab : IGrabber
            {
                internal Action<IntPtr, int, long, long> Got;
                public int OnClockStart(long system, long offset) => 0; public int OnClockStop(long system) => 0; public int OnClockPause(long system) => 0; public int OnClockRestart(long system) => 0; public int OnClockSetRate(long system, float rate) => 0; public int OnSetPresentationClock(IntPtr clock) => 0; public int OnShutdown() => 0;
                public int OnProcessSample(IntPtr major, uint flags, long time, long duration, IntPtr data, uint size) { Got?.Invoke(data, (int)size, time, duration); return 0; }
            }

            class Encoder : IDisposable
            {
                public IntPtr Writer, Input; IntPtr activate, sink; readonly Grab grab;
                public Encoder(int w, int h, int fps, bool hardware, IntPtr manager, Action<IntPtr, int, long, long> got)
                {
                    grab = new Grab { Got = got }; IntPtr o = IntPtr.Zero, a = IntPtr.Zero, how = IntPtr.Zero, call = IntPtr.Zero;
                    try
                    {
                        o = Film(w, h, fps); call = Marshal.GetComInterfaceForObject(grab, typeof(IGrabber)); Check(MFCreateSampleGrabberSinkActivate(o, call, out activate)); Set(activate, "0efda2c0-2b69-4e2e-ab8d-46dcbff7d25d", 1); // sans attendre l'horloge
                        var iid = new Guid("6ef2a660-47c0-4666-b13d-cbb717f2fa2c"); IntPtr s; Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(activate, 33))(activate, &iid, &s)); sink = s;
                        Check(MFCreateAttributes(out a, 4)); Set(a, "a634a91c-822b-41b9-a494-4de4643612b0", hardware ? 1u : 0);
                        if (manager != IntPtr.Zero) { var k = new Guid("ec822da2-e1e9-4b29-a0d8-563c719f5269"); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr, int>)Slot(a, 27))(a, &k, manager)); Set(a, "08b845d8-2b74-4afe-9d53-be16d2d5ae4f", 1); }
                        Check(MFCreateSinkWriterFromMediaSink(sink, a, out Writer));
                        Input = Type(VideoType, manager != IntPtr.Zero ? "00000015-0000-0010-8000-00AA00389B71" /*ARGB32*/ : "00000016-0000-0010-8000-00AA00389B71" /*RGB32*/); Frame(Input, w, h, fps); if (manager == IntPtr.Zero) Set(Input, "644b4e48-1e02-4516-b0eb-c01ca9d49ac6", (uint)w * 4);
                        // Une image complète assez souvent, et jamais d'images dans le désordre.
                        Check(MFCreateAttributes(out how, 2)); Set(how, "95f31b26-95a4-41aa-9303-246a7fc6eef1", Whole); Set(how, "8d390aac-dc5c-4200-b57f-814d04babab2", 0);
                        var plug = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)Slot(Writer, 4); int hr = plug(Writer, 0, Input, how); if (hr < 0) { Log.Write($"Dernières secondes : réglages de l'encodeur refusés (0x{hr:X8})"); Check(plug(Writer, 0, Input, IntPtr.Zero)); }
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(Writer, 5))(Writer)); // BeginWriting
                    }
                    catch { Dispose(); throw; }
                    finally { Free(o); Free(a); Free(how); Free(call); }
                }
                public void Dispose()
                {
                    grab.Got = null; Free(Writer); Free(Input); Writer = Input = IntPtr.Zero; if (sink != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(sink, 11))(sink); Free(sink);
                    if (activate != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(activate, 34))(activate); Free(activate); sink = activate = IntPtr.Zero;
                }
            }

            // ------------------------------------------------------------------ L'image de l'écran, par le processeur

            class Plain : IDisposable
            {
                IntPtr dc, screen, dib, old, px; byte[] was; public bool Moved; readonly RECT area; readonly int w, h, sw, sh; readonly double fit;
                public Plain(System.Drawing.Rectangle r, int w, int h, double fit)
                {
                    area = new RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom }; this.w = w; this.h = h; this.fit = fit; sw = r.Width & ~1; sh = r.Height & ~1; screen = GetDC(IntPtr.Zero); dc = CreateCompatibleDC(screen);
                    var info = new BITMAPINFO { size = 40, w = w, h = -h, planes = 1, bits = 32 }; dib = CreateDIBSection(dc, ref info, 0, out px, IntPtr.Zero, 0); if (dib == IntPtr.Zero) { Dispose(); throw new System.ComponentModel.Win32Exception(); }
                    old = SelectObject(dc, dib); if (fit < 1) SetStretchBltMode(dc, 4);
                }
                /// <summary>Faux si l'image, la même que la précédente, n'a pas été envoyée.</summary>
                public bool Send(IntPtr writer, long at, long length, bool must)
                {
                    if (fit < 1) StretchBlt(dc, 0, 0, w, h, screen, area.Left, area.Top, sw, sh, 0xCC0020); else BitBlt(dc, 0, 0, w, h, screen, area.Left, area.Top, 0xCC0020); Cursor(dc, area, fit); GdiFlush();
                    int size = w * h * 4; was = was ?? new byte[size]; fixed (byte* p = was) Moved = memcmp((IntPtr)p, px, (UIntPtr)size) != 0; if (Moved || must) { Marshal.Copy(px, was, 0, size); Write(writer, 0, px, size, at, length); return true; } return false;
                }
                [DllImport("msvcrt", CallingConvention = CallingConvention.Cdecl)] static extern int memcmp(IntPtr a, IntPtr b, UIntPtr n);
                public void Dispose() { if (old != IntPtr.Zero) SelectObject(dc, old); if (dib != IntPtr.Zero) Native.DeleteObject(dib); if (dc != IntPtr.Zero) DeleteDC(dc); if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen); old = dib = dc = screen = IntPtr.Zero; }
            }

            // ------------------------------------------------------------------ L'image de l'écran, sans quitter la carte graphique

            class Gpu : IDisposable
            {
                IntPtr output, device, context, copies, desk, pic, surface, pool; public IntPtr Manager; readonly int w, h; bool seen, fresh; long again; POINT mouse;
                /// <summary>L'écran se laisse voir : ni écran de verrouillage, ni changement d'affichage en cours.</summary>
                public bool Sees => copies != IntPtr.Zero && seen;

                public Gpu(string name, int w, int h)
                {
                    this.w = w; this.h = h; IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero, lk = IntPtr.Zero;
                    try
                    {
                        Check(CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out factory));
                        for (uint i = 0; output == IntPtr.Zero; i++)
                        {
                            IntPtr ad; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(factory, 12))(factory, i, &ad) < 0) throw new NotSupportedException("Écran sans carte graphique : " + name);
                            for (uint j = 0; output == IntPtr.Zero; j++)
                            {
                                IntPtr o; if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(ad, 7))(ad, j, &o) < 0) break;
                                var d = stackalloc byte[128]; Check(((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Slot(o, 7))(o, d)); int turn = *(int*)(d + 84);
                                if (new string((char*)d) == name) { if (turn > 1) { Free(o); Free(ad); throw new NotSupportedException("Écran tourné"); } output = Ask(o, "00cddea8-939b-4b83-a340-a685226666cc"); adapter = ad; }
                                Free(o);
                            }
                            if (output == IntPtr.Zero) Free(ad);
                        }
                        int hr = D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x820, IntPtr.Zero, 0, 7, out device, out _, out context); if (hr < 0) Check(D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out device, out _, out context));
                        lk = Ask(device, "9b7e4e00-342c-4106-a19f-4f2704f689f0"); ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(lk, 5))(lk, 1); // l'encodeur s'en sert aussi, sur ses fils
                        Check(MFCreateDXGIDeviceManager(out uint token, out Manager)); Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int>)Slot(Manager, 7))(Manager, device, token));
                        desk = Texture(0); pic = Texture(0x200 /*le curseur s'y dessine*/); surface = Ask(pic, "4ae63092-6327-4c1b-80ae-bfe12ea32b86"); Check(Look());
                    }
                    catch { Dispose(); throw; }
                    finally { Free(factory); Free(adapter); Free(lk); }
                }
                IntPtr Texture(int misc)
                {
                    var d = stackalloc int[11] { w, h, 1, 1, 87 /*BGRA*/, 1, 0, 0, 0x20 | 8, 0, misc }; IntPtr t; Check(((delegate* unmanaged[Stdcall]<IntPtr, int*, IntPtr, IntPtr*, int>)Slot(device, 5))(device, d, IntPtr.Zero, &t)); return t;
                }
                int Look() { Free(copies); copies = IntPtr.Zero; IntPtr c; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(output, 22))(output, device, &c); if (hr >= 0) copies = c; return hr; }

                public void Prepare(IntPtr input)
                {
                    IntPtr a = IntPtr.Zero; try
                    {
                        Check(MFCreateVideoSampleAllocatorEx(new Guid("545b3a48-3283-4f62-866f-a62d8f598f9f"), out pool)); Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(pool, 3))(pool, Manager));
                        Check(MFCreateAttributes(out a, 1)); Set(a, "eacf97ad-065c-4408-bee3-fdcbfd128be2", 0x20 | 8); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr, IntPtr, int>)Slot(pool, 7))(pool, 4, 12, a, input));
                    }
                    finally { Free(a); }
                }

                /// <summary>Faux si rien n'a été envoyé : l'écran n'a pas bougé, ne se voit pas, ou l'encodeur est en retard.</summary>
                public bool Send(IntPtr writer, long at, long length, System.Drawing.Rectangle area, bool must)
                {
                    Fetch(); if (!seen || !Point(area) && !must) return false;
                    IntPtr sample; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(pool, 6))(pool, &sample); if (hr == unchecked((int)0xC00D4A3E)) { fresh = true; return false; } Check(hr); // l'encodeur est en retard : cette image est sautée
                    IntPtr buffer = IntPtr.Zero, dx = IntPtr.Zero, to = IntPtr.Zero;
                    try
                    {
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(sample, 40))(sample, 0, &buffer)); dx = Ask(buffer, "e7174cfa-1c9e-48b1-8866-626226bfc258");
                        var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); uint part; Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(dx, 3))(dx, &iid, &to)); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Slot(dx, 4))(dx, &part));
                        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, IntPtr, void>)Slot(context, 46))(context, to, part, 0, 0, 0, pic, 0, IntPtr.Zero); // CopySubresourceRegion
                        uint most; Check(((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Slot(buffer, 7))(buffer, &most)); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(buffer, 6))(buffer, most));
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(sample, 36))(sample, at)); Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(sample, 38))(sample, length)); Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)Slot(writer, 6))(writer, 0, sample)); return true;
                    }
                    finally { Free(to); Free(dx); Free(buffer); Free(sample); }
                }
                /// <summary>La dernière image de l'écran, s'il a changé. Perdu (plein écran, verrouillage), il est redemandé ; en attendant, la dernière image reste.</summary>
                void Fetch()
                {
                    if (copies == IntPtr.Zero) { if (Now() < again) return; again = Now() + Second / 2; if (Look() < 0) return; }
                    var info = stackalloc long[6]; IntPtr got; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, long*, IntPtr*, int>)Slot(copies, 8))(copies, 0, info, &got);
                    if (hr == unchecked((int)0x887A0027)) return; if (hr < 0) { int gone = ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(device, 39))(device); Check(gone); Free(copies); copies = IntPtr.Zero; again = 0; return; }
                    try
                    {
                        if (info[0] == 0 && seen) return; // la souris seule a bougé
                        var t = Ask(got, "6f15aaf2-d208-4e89-9ab4-489535d34f9c"); try { var d = stackalloc int[11]; ((delegate* unmanaged[Stdcall]<IntPtr, int*, void>)Slot(t, 10))(t, d); if ((d[0] & ~1) != w || (d[1] & ~1) != h) throw new InvalidOperationException($"L'écran a changé de taille : {d[0]} × {d[1]}"); Copy(desk, t); } finally { Free(t); }
                        seen = fresh = true;
                    }
                    finally { Free(got); ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(copies, 14))(copies); }
                }
                void Copy(IntPtr to, IntPtr from) { var box = stackalloc int[6] { 0, 0, 0, w, h, 1 }; ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, int*, void>)Slot(context, 46))(context, to, 0, 0, 0, 0, from, 0, box); }
                bool drawn;
                /// <summary>L'image de l'écran n'a pas le curseur : il est ajouté, quand il est là. Dans un jeu qui le cache, ça ne coûte rien.</summary>
                /// <returns>Vrai si l'image a changé.</returns>
                bool Point(System.Drawing.Rectangle area)
                {
                    var c = new CURSORINFO { size = Marshal.SizeOf<CURSORINFO>() }; bool there = GetCursorInfo(ref c) && (c.flags & 1) != 0 && area.Contains(c.at.X, c.at.Y); bool moved = there && (c.at.X != mouse.X || c.at.Y != mouse.Y); if (!fresh && !moved && there == drawn) return false;
                    Copy(pic, desk); fresh = false; mouse = c.at; drawn = there; if (!there) return true;
                    IntPtr dc; if (((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(surface, 11))(surface, 0, &dc) < 0) return true;
                    Cursor(dc, new RECT { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom }, 1); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(surface, 12))(surface, IntPtr.Zero); return true;
                }
                public void Dispose()
                {
                    foreach (var o in new[] { copies, surface, pic, desk }) Free(o); if (pool != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(pool, 4))(pool); foreach (var o in new[] { pool, Manager, context, device, output }) Free(o); copies = surface = pic = desk = pool = Manager = context = device = output = IntPtr.Zero;
                }
            }
            static IntPtr Ask(IntPtr o, string iid) { var g = new Guid(iid); Check(Marshal.QueryInterface(o, ref g, out var r)); return r; }

            [DllImport("mf")] static extern int MFCreateSampleGrabberSinkActivate(IntPtr type, IntPtr callback, out IntPtr activate);
            [DllImport("mfreadwrite")] static extern int MFCreateSinkWriterFromMediaSink(IntPtr sink, IntPtr attributes, out IntPtr writer);
            [DllImport("mfplat")] static extern int MFTEnumEx(Guid category, uint flags, Guid* input, Guid* output, out IntPtr list, out uint n);
            [DllImport("mfplat")] static extern int MFCreateDXGIDeviceManager(out uint token, out IntPtr manager);
            [DllImport("mfplat")] static extern int MFCreateVideoSampleAllocatorEx([In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IntPtr pool);
            [DllImport("dxgi")] static extern int CreateDXGIFactory1([In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IntPtr factory);
            [DllImport("d3d11")] static extern int D3D11CreateDevice(IntPtr adapter, int kind, IntPtr software, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr device, out int level, out IntPtr context);
        }
    }
}
