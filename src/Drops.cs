using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Ce qu'on dépose sur l'étagère : des fichiers, ou une image prise dans un navigateur ou une discussion, qu'il faut d'abord enregistrer.</summary>
    static class Drops
    {
        const string Names = "FileGroupDescriptorW", Contents = "FileContents";
        static readonly string dir = Path.Combine(Log.Dir, "etagere");

        public static bool Any(System.Windows.IDataObject d) => d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(Names) || d.GetDataPresent(DataFormats.Bitmap);

        public static string[] Files(System.Windows.IDataObject d)
        {
            if (d.GetData(DataFormats.FileDrop) is string[] files) return files;
            try
            {
                if (d.GetDataPresent(Names) && Virtual(d) is string[] v && v.Length > 0) return v;
                if (d.GetData(DataFormats.Bitmap) is BitmapSource b)
                {
                    var to = Free("Image.png"); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b)); using (var s = File.Create(to)) png.Save(s); return new[] { to };
                }
            }
            catch (Exception e) { Log.Write("Image déposée sur l'étagère", e); }
            return new string[0];
        }

        /// <summary>Efface les images enregistrées ici qui ne sont plus sur l'étagère depuis une semaine.</summary>
        public static void Clean(ICollection<string> kept)
        {
            try { if (Directory.Exists(dir)) foreach (var f in new DirectoryInfo(dir).GetFiles()) if (!kept.Contains(f.FullName, StringComparer.OrdinalIgnoreCase) && f.CreationTimeUtc < DateTime.UtcNow.AddDays(-7)) f.Delete(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* la prochaine fois */ }
        }

        static string Free(string name)
        {
            Directory.CreateDirectory(dir); name = Path.GetFileName(new string(name.Select(c => c != '\\' && c != '/' && Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray())).Trim(' ', '.'); if (name == "") name = "Image";
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name); if (stem.Length > 80) stem = stem.Substring(0, 80);
            var to = Path.Combine(dir, stem + ext); for (int i = 2; File.Exists(to); i++) to = Path.Combine(dir, $"{stem} ({i}){ext}"); return to;
        }

        /// <summary>Fichiers qui n'existent pas encore sur le disque : leur nom, puis leur contenu.</summary>
        static string[] Virtual(System.Windows.IDataObject d)
        {
            const int Head = 4, Size = 592, Name = 72; if (!(d.GetData(Names) is MemoryStream m) || !(d is System.Runtime.InteropServices.ComTypes.IDataObject com)) return null;
            var raw = m.ToArray(); if (raw.Length < Head) return null; int n = Math.Min(Math.Min(BitConverter.ToInt32(raw, 0), 50), (raw.Length - Head) / Size); var l = new List<string>();
            for (int i = 0; i < n; i++)
            {
                int at = Head + i * Size; if ((BitConverter.ToUInt32(raw, at) & 4) != 0 && (BitConverter.ToUInt32(raw, at + 36) & 0x10) != 0) continue; // un dossier
                var name = Encoding.Unicode.GetString(raw, at + Name, 520); int end = name.IndexOf('\0'); if (end >= 0) name = name.Substring(0, end);
                var bytes = Read(com, i); if (bytes == null || bytes.Length == 0) continue;
                var to = Free(name); File.WriteAllBytes(to, bytes); l.Add(to);
            }
            return l.ToArray();
        }

        static byte[] Read(System.Runtime.InteropServices.ComTypes.IDataObject com, int index)
        {
            var f = new FORMATETC { cfFormat = (short)DataFormats.GetDataFormat(Contents).Id, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = index, tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL };
            com.GetData(ref f, out var got);
            try
            {
                if (got.tymed == TYMED.TYMED_HGLOBAL)
                {
                    var p = GlobalLock(got.unionmember); if (p == IntPtr.Zero) return null;
                    try { var b = new byte[(int)GlobalSize(got.unionmember)]; Marshal.Copy(p, b, 0, b.Length); return b; } finally { GlobalUnlock(got.unionmember); }
                }
                if (got.tymed != TYMED.TYMED_ISTREAM) return null;
                var s = (IStream)Marshal.GetObjectForIUnknown(got.unionmember); var all = new MemoryStream(); var part = new byte[65536]; var read = Marshal.AllocCoTaskMem(4);
                try { while (true) { s.Read(part, part.Length, read); int k = Marshal.ReadInt32(read); if (k <= 0) return all.ToArray(); all.Write(part, 0, k); } }
                finally { Marshal.FreeCoTaskMem(read); Marshal.ReleaseComObject(s); }
            }
            finally { ReleaseStgMedium(ref got); }
        }

        [DllImport("kernel32")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32")] static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("ole32")] static extern void ReleaseStgMedium(ref STGMEDIUM m);
    }
}
