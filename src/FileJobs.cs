using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Docks
{
    /// <summary>Copier, déplacer, renommer, jeter : confié à Windows, avec sa fenêtre de progression, ses questions en cas de doublon et sa corbeille.</summary>
    static class FileJobs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Op { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; [MarshalAs(UnmanagedType.Bool)] public bool aborted; public IntPtr names; public string title; }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref Op o);
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(IntPtr h, uint kind, string name, string page);
        const uint MOVE = 1, COPY = 2, DELETE = 3, RENAME = 4; const ushort Undo = 0x40, NoAsk = 0x10, NoMkdir = 0x200, OnClash = 8, WarnNuke = 0x4000;

        static Task<bool> Run(IntPtr h, uint func, string[] from, string to, ushort flags)
        {
            var done = new TaskCompletionSource<bool>();
            var t = new Thread(() =>
            {
                try
                {
                    var o = new Op { hwnd = h, func = func, from = string.Join("\0", from) + "\0\0", to = to == null ? null : to + "\0\0", flags = flags }; int r = SHFileOperation(ref o);
                    if (r != 0 && r != 1223 && r != 0x75) Log.Write("Fichiers : opération " + func + " refusée (0x" + r.ToString("X") + ")"); done.SetResult(r == 0 && !o.aborted); // 0x75, 1223 : annulé
                }
                catch (Exception e) { Log.Write("Fichiers", e); done.SetResult(false); }
            }) { IsBackground = true, Name = "Fichiers" };
            t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
        }
        public static Task<bool> Bring(IntPtr h, string[] files, string to, bool move) => Run(h, move ? MOVE : COPY, files, to, (ushort)(Undo | NoMkdir | (!move && files.All(f => string.Equals(Path.GetDirectoryName(f), to, StringComparison.OrdinalIgnoreCase)) ? OnClash : 0))); // copié au même endroit : « - Copie »
        public static Task<bool> Trash(IntPtr h, string[] files) => Run(h, DELETE, files, null, Undo | NoAsk | WarnNuke); // la question n'est posée que si la corbeille ne peut pas le garder
        /// <summary>Pour de bon, sans passer par la corbeille.</summary>
        public static Task<bool> Erase(IntPtr h, string[] files) => Run(h, DELETE, files, null, NoAsk);
        /// <summary>Ce chemin, ou le même suivi d'un numéro s'il est pris.</summary>
        public static string Free(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path; string dir = Path.GetDirectoryName(path), ext = Path.GetExtension(path), name = Path.GetFileNameWithoutExtension(path); for (int i = 2; ; i++) { var p = Path.Combine(dir, name + " " + i + ext); if (!File.Exists(p) && !Directory.Exists(p)) return p; }
        }

        [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int AssocQueryString(uint flags, int what, string ext, string verb, System.Text.StringBuilder s, ref int n);
        /// <summary>Une archive que Windows ouvrirait dans l'Explorateur. Avec 7-Zip ou un autre logiciel, elle reste à lui.</summary>
        public static bool IsZip(string path)
        {
            if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false; var s = new System.Text.StringBuilder(260); int n = 260; return AssocQueryString(0, 20 /*PROGID*/, ".zip", null, s, ref n) != 0 || s.ToString().Equals("CompressedFolder", StringComparison.OrdinalIgnoreCase);
        }
        /// <summary>Déplie une archive à côté d'elle, comme sur Mac : dans un dossier à son nom, ou directement s'il n'y a qu'une chose dedans. Rend ce qui est arrivé.</summary>
        public static Task<string> Unzip(string zip) => Task.Run(() =>
        {
            var dir = Free(Path.Combine(Path.GetDirectoryName(zip), Path.GetFileNameWithoutExtension(zip)));
            try { System.IO.Compression.ZipFile.ExtractToDirectory(zip, dir, System.Text.Encoding.GetEncoding(850)); } catch (Exception) { if (Directory.Exists(dir)) Directory.Delete(dir, true); throw; }
            var all = new DirectoryInfo(dir).GetFileSystemInfos(); if (all.Length != 1) return dir; var one = all[0]; bool same = string.Equals(one.Name, Path.GetFileName(dir), StringComparison.OrdinalIgnoreCase); var from = dir;
            if (same) { from = Free(dir + " (zip)"); Directory.Move(dir, from); } var to = Free(Path.Combine(Path.GetDirectoryName(dir), one.Name)); if (one is DirectoryInfo) Directory.Move(Path.Combine(from, one.Name), to); else File.Move(Path.Combine(from, one.Name), to); Directory.Delete(from, true); return to;
        });
        public static Task<bool> Rename(IntPtr h, string file, string to) => Run(h, RENAME, new[] { file }, to, Undo);
        public static void Info(IntPtr h, string path) => SHObjectProperties(h, 2 /*un chemin*/, path, null);
        public static void With(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "openas" })?.Dispose(); } catch (Exception e) { Log.Write("Ouvrir avec", e); } }

        // ---- Le presse-papiers, compris aussi par l'Explorateur
        const string Effect = "Preferred DropEffect";
        public static bool ToClipboard(IEnumerable<string> files, bool move)
        {
            var d = new DataObject(); var l = new StringCollection(); l.AddRange(files.ToArray()); d.SetFileDropList(l); d.SetData(Effect, new MemoryStream(BitConverter.GetBytes(move ? 2 : 5)));
            try { Clipboard.SetDataObject(d, true); return true; } catch (ExternalException e) { Log.Write("Copier des fichiers", e); return false; }
        }
        public static bool CanPaste { get { try { return Clipboard.ContainsFileDropList(); } catch (ExternalException) { return false; } } }
        public static (string[] files, bool move) FromClipboard()
        {
            try
            {
                var d = Clipboard.GetDataObject(); if (!(d?.GetData(DataFormats.FileDrop) is string[] f)) return (new string[0], false);
                return (f, d.GetData(Effect) is MemoryStream m && m.Length >= 4 && (m.ReadByte() & 2) != 0);
            }
            catch (ExternalException e) { Log.Write("Coller des fichiers", e); return (new string[0], false); }
        }
        public static void EmptyClipboard() { try { Clipboard.Clear(); } catch (ExternalException) { } }
    }
}
