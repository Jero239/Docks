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
