using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Une chose copiée : ce que la liste en montre. Le contenu entier reste dans son fichier.</summary>
    class Clip
    {
        public string File, Hash, Text, Path; // Path : le premier fichier copié, pour son aperçu
        public char Kind; // t : texte, i : image, f : fichiers
        public byte[] Thumb;
        public bool Pinned => File.EndsWith(".pin", StringComparison.Ordinal); // l'extension du fichier le dit
    }

    /// <summary>
    /// Historique du presse-papiers, gardé d'un démarrage à l'autre. Les fichiers sont chiffrés par Windows pour cette session
    /// d'utilisateur, et ce que les gestionnaires de mots de passe marquent comme secret n'est jamais lu.
    /// Tout se passe sur un fil à part : une application lente à livrer sa copie ne bloque pas le dock.
    /// </summary>
    static class Clips
    {
        const int Keep = 50, MaxText = 2000000; const long MaxItem = 60L << 20, Room = 200L << 20;
        static readonly string Dir = Path.Combine(Log.Dir, "clips");
        static readonly List<Clip> items = new List<Clip>(); static Dispatcher fil; static HwndSource window; static DispatcherTimer wait;
        static uint mine; static string current; static long last; static int tries; static bool on;

        /// <summary>Les plus récents d'abord.</summary>
        public static volatile Clip[] All = new Clip[0];

        public static void Listen(bool want)
        {
            if (fil == null)
            {
                if (!want) return;
                using (var ready = new ManualResetEventSlim())
                {
                    var t = new Thread(() =>
                    {
                        fil = Dispatcher.CurrentDispatcher; fil.UnhandledException += (s, e) => { Log.Write("Presse-papiers", e.Exception); e.Handled = true; };
                        ready.Set(); Dispatcher.Run();
                    }) { IsBackground = true, Name = "Presse-papiers" };
                    t.SetApartmentState(ApartmentState.STA); t.Start(); ready.Wait();
                }
                fil.BeginInvoke(new Action(() =>
                {
                    window = new HwndSource(new HwndSourceParameters("Docks.Clips") { ParentWindow = new IntPtr(-3) /*messages seulement*/, WindowStyle = 0 });
                    wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; wait.Tick += (s, e) => { wait.Stop(); Read(); };
                    // On laisse l'application finir sa copie ; certaines l'annoncent en plusieurs fois.
                    window.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x31D /*WM_CLIPBOARDUPDATE*/) { tries = 0; wait.Stop(); wait.Start(); } return IntPtr.Zero; });
                    Load();
                }));
            }
            fil.BeginInvoke(new Action(() =>
            {
                if (on == want) return;
                on = want; if (!on) { RemoveClipboardFormatListener(window.Handle); wait.Stop(); return; }
                // Après un redémarrage, le presse-papiers de Windows est vide : la dernière copie y revient, prête pour Ctrl + V.
                if (CountClipboardFormats() == 0 && items.Count > 0) Set(items[0]); else Read();
                if (!AddClipboardFormatListener(window.Handle)) Log.Write("Écoute du presse-papiers impossible : " + Marshal.GetLastWin32Error());
            }));
        }

        /// <summary>Remet cette copie dans le presse-papiers. Faux si elle n'existe plus ou si un autre programme le bloque.</summary>
        public static Task<bool> Put(Clip c) => fil.InvokeAsync(() => Set(c)).Task;
        public static Task Remove(Clip c) => fil.InvokeAsync(() => { items.Remove(c); Delete(c); if (c.Hash == current) Empty(); Publish(); }).Task;
        public static Task Clear() => fil.InvokeAsync(() => { foreach (var c in items.Where(x => !x.Pinned)) Delete(c); items.RemoveAll(x => !x.Pinned); Empty(); Publish(); }).Task;
        /// <summary>Une copie épinglée ne s'efface pas quand d'autres arrivent, ni avec « Tout effacer ».</summary>
        public static Task Pin(Clip c, bool pin) => fil.InvokeAsync(() => { try { var to = Path.ChangeExtension(c.File, pin ? ".pin" : ".clip"); System.IO.File.Move(c.File, to); c.File = to; Publish(); } catch (Exception e) { Log.Write("Épingle", e); } }).Task;

        // ---- Lecture

        static void Read()
        {
            if (GetClipboardSequenceNumber() == mine || CountClipboardFormats() == 0) return;
            if (Has("ExcludeClipboardContentFromMonitorProcessing") || Has("Clipboard Viewer Ignore")) { current = null; return; }
            try
            {
                var d = Clipboard.GetDataObject(); if (d == null) return;
                if (d.GetDataPresent("CanIncludeInClipboardHistory", false) && d.GetData("CanIncludeInClipboardHistory", false) is MemoryStream no && no.ReadByte() == 0) { current = null; return; }
                if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    var names = files.Select(f => Path.GetFileName(f.TrimEnd('\\')) is var n && n != "" ? n : f).ToList();
                    Add(new Clip { Kind = 'f', Path = files[0], Text = string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" et {names.Count - 3} autre" + (names.Count > 4 ? "s" : "") : "") }, Pack((DataFormats.FileDrop, Encoding.UTF8.GetBytes(string.Join("\n", files)))));
                }
                else if (d.GetDataPresent(DataFormats.UnicodeText) && d.GetData(DataFormats.UnicodeText) is string text && text.Length > 0)
                {
                    if (text.Length > MaxText) return;
                    var parts = new List<(string, byte[])> { (DataFormats.UnicodeText, Encoding.Unicode.GetBytes(text)) };
                    // La mise en forme (gras, liens, tableaux) suit le texte.
                    foreach (var f in new[] { DataFormats.Html, DataFormats.Rtf }) if (d.GetDataPresent(f, false) && d.GetData(f, false) is string rich && rich.Length <= MaxText) parts.Add((f, Encoding.UTF8.GetBytes(rich)));
                    var s = text.Trim(); Add(new Clip { Kind = 't', Text = s.Length > 4000 ? s.Substring(0, 4000) : s }, Pack(parts.ToArray()), parts[0].Item2);
                }
                else
                {
                    var (img, png) = Picture(d); if (img == null || png.Length > MaxItem) return;
                    double k = Math.Min(1, Math.Min(560.0 / img.PixelWidth, 240.0 / img.PixelHeight));
                    Add(new Clip { Kind = 'i', Text = $"Image {img.PixelWidth} × {img.PixelHeight}", Thumb = Encode(k < 1 ? new TransformedBitmap(img, new ScaleTransform(k, k)) : img) }, Pack(("PNG", png)));
                }
            }
            catch (Exception e) when (e is ExternalException || e is OutOfMemoryException || e is IOException || e is NotSupportedException || e is ArgumentException)
            {
                if (e is ExternalException && ++tries < 5) wait.Start(); // un autre programme tient le presse-papiers
                else Log.Write("Lecture du presse-papiers", e);
            }
        }

        static void Add(Clip c, byte[] body, byte[] key = null)
        {
            using (var sha = SHA256.Create()) c.Hash = c.Kind + Convert.ToBase64String(sha.ComputeHash(key ?? body));
            current = c.Hash; var old = items.FirstOrDefault(x => x.Hash == c.Hash); if (old != null) { items.Remove(old); Delete(old); } // copié de nouveau : repasse en tête
            var head = new MemoryStream();
            using (var w = new BinaryWriter(head)) { w.Write(c.Kind); w.Write(c.Hash); w.Write(c.Text); w.Write(c.Path ?? ""); w.Write(c.Thumb?.Length ?? 0); if (c.Thumb != null) w.Write(c.Thumb); }
            var h = Lock(head.ToArray()); var b = Lock(body);
            Directory.CreateDirectory(Dir); c.File = Next(old?.Pinned == true); var tmp = c.File + ".tmp";
            using (var w = new BinaryWriter(System.IO.File.Create(tmp))) { w.Write(h.Length); w.Write(h); w.Write(b); }
            System.IO.File.Move(tmp, c.File); items.Insert(0, c);
            long total = 0; int n = 0; foreach (var x in items.Where(x => !x.Pinned).ToList()) { total += Size(x); if (n++ > 0 && (n > Keep || total > Room)) { items.Remove(x); Delete(x); } }
            Publish();
        }

        static void Load()
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var t in Directory.GetFiles(Dir, "*.tmp")) try { System.IO.File.Delete(t); } catch { }
            foreach (var f in Directory.GetFiles(Dir).Where(x => x.EndsWith(".clip") || x.EndsWith(".pin")).OrderByDescending(Path.GetFileNameWithoutExtension, StringComparer.Ordinal))
                try
                {
                    if (long.TryParse(Path.GetFileNameWithoutExtension(f), out var at)) last = Math.Max(last, at);
                    using (var r = new BinaryReader(System.IO.File.OpenRead(f)))
                    using (var h = new BinaryReader(new MemoryStream(Unlock(r.ReadBytes(r.ReadInt32())))))
                    {
                        var c = new Clip { File = f, Kind = h.ReadChar(), Hash = h.ReadString(), Text = h.ReadString(), Path = h.ReadString() };
                        int n = h.ReadInt32(); if (n > 0) c.Thumb = h.ReadBytes(n); items.Add(c);
                    }
                }
                catch (Exception e) { Log.Write("Copie illisible : " + Path.GetFileName(f), e); }
            Publish();
        }

        // ---- Écriture

        static readonly string Out = Path.Combine(Log.Dir, "copies");
        /// <summary>Le contenu entier d'une copie ; null si ses fichiers n'existent plus.</summary>
        /// <param name="drag">Pour la glisser : une image devient un vrai fichier, seule chose que beaucoup d'applications acceptent.</param>
        public static DataObject Data(Clip c, bool drag)
        {
            byte[] body; using (var r = new BinaryReader(System.IO.File.OpenRead(c.File))) { r.ReadBytes(r.ReadInt32()); body = Unlock(r.ReadBytes((int)(r.BaseStream.Length - r.BaseStream.Position))); }
            var d = new DataObject();
            using (var r = new BinaryReader(new MemoryStream(body)))
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var f = r.ReadString(); var b = r.ReadBytes(r.ReadInt32());
                    if (f == "PNG" && drag) d.SetData(DataFormats.FileDrop, new[] { Loose(b, c.Text) });
                    else if (f == "PNG") { d.SetData(f, new MemoryStream(b), false); d.SetImage(Decode(b)); }
                    else if (f == DataFormats.FileDrop)
                    {
                        var there = Encoding.UTF8.GetString(b).Split('\n').Where(x => System.IO.File.Exists(x) || Directory.Exists(x)).ToArray(); if (there.Length == 0) return null;
                        d.SetData(f, there); d.SetData("Preferred DropEffect", new MemoryStream(new byte[] { 5, 0, 0, 0 }), false); // toujours copier, même s'ils avaient été coupés
                    }
                    else d.SetData(f, (f == DataFormats.UnicodeText ? Encoding.Unicode : Encoding.UTF8).GetString(b));
                }
            return d;
        }
        static string Loose(byte[] png, string name)
        {
            Directory.CreateDirectory(Out); foreach (var f in new DirectoryInfo(Out).GetFiles()) if (f.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)) try { f.Delete(); } catch (IOException) { } // encore lu ailleurs
            var to = Path.Combine(Out, name + ".png"); for (int i = 2; System.IO.File.Exists(to); i++) to = Path.Combine(Out, $"{name} ({i}).png"); System.IO.File.WriteAllBytes(to, png); return to;
        }

        static bool Set(Clip c)
        {
            try
            {
                var d = Data(c, false); if (d == null) return false;
                Clipboard.SetDataObject(d, true); mine = GetClipboardSequenceNumber(); current = c.Hash;
                if (items.Remove(c)) { items.Insert(0, c); var to = Next(c.Pinned); System.IO.File.Move(c.File, to); c.File = to; Publish(); }
                return true;
            }
            catch (Exception e) { Log.Write("Écriture du presse-papiers", e); return false; }
        }

        static void Empty() { current = null; try { Clipboard.Clear(); mine = GetClipboardSequenceNumber(); } catch (Exception e) { Log.Write("Presse-papiers non vidé", e); } }
        static void Publish() => All = items.ToArray();
        static void Delete(Clip c) { try { System.IO.File.Delete(c.File); } catch (Exception e) { Log.Write("Copie non effacée", e); } }
        static long Size(Clip c) { try { return new FileInfo(c.File).Length; } catch { return 0; } }
        static string Next(bool pin) => Path.Combine(Dir, (last = Math.Max(DateTime.UtcNow.Ticks, last + 1)).ToString("D19") + (pin ? ".pin" : ".clip"));
        static byte[] Lock(byte[] b) => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser);
        static byte[] Unlock(byte[] b) => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser);
        static byte[] Pack(params (string format, byte[] data)[] parts)
        {
            var m = new MemoryStream(); using (var w = new BinaryWriter(m)) { w.Write(parts.Length); foreach (var (f, b) in parts) { w.Write(f); w.Write(b.Length); w.Write(b); } }
            return m.ToArray();
        }
        static byte[] Encode(BitmapSource s) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(s)); var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
        /// <summary>L'image du presse-papiers, et le même contenu en PNG ; null s'il n'y en a pas.</summary>
        public static (BitmapSource img, byte[] png) Picture(IDataObject d)
        {
            if (d.GetDataPresent("PNG", false) && d.GetData("PNG", false) is MemoryStream m) try { var png = m.ToArray(); return (Decode(png), png); } catch { }
            // Sans PNG, l'image de Windows n'a pas de transparence fiable : elle est rendue opaque.
            if (!(Clipboard.GetImage() is BitmapSource b)) return (null, null); var img = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0); return (img, Encode(img));
        }
        public static BitmapSource Decode(byte[] b) { var f = BitmapFrame.Create(new MemoryStream(b), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad); f.Freeze(); return f; }
        static bool Has(string format) => IsClipboardFormatAvailable(RegisterClipboardFormat(format));

        [DllImport("user32", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
        [DllImport("user32")] static extern int CountClipboardFormats();
        [DllImport("user32")] static extern bool IsClipboardFormatAvailable(uint f);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string n);
    }
}
