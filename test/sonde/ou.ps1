param($Dossier)
Add-Type 'using System; using System.Text; using System.Runtime.InteropServices; public static class Ou {
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct FI { public IntPtr h; public int i; public uint a; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string n; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string t; }
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct SI { public int cb; public IntPtr h; public int s, i; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string p; }
[DllImport("shell32", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, uint a, ref FI f, int cb, uint fl); [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetStockIconInfo(int id, uint fl, ref SI s);
public static string Fichier(string p) { var f = new FI(); SHGetFileInfo(p, 0, ref f, Marshal.SizeOf(typeof(FI)), 0x1000); var g = new FI(); SHGetFileInfo(p, 0, ref g, Marshal.SizeOf(typeof(FI)), 0x4000); return f.n + " , " + f.i + " ; rang " + g.i; }
public static string Stock(int id) { var s = new SI(); s.cb = Marshal.SizeOf(typeof(SI)); int r = SHGetStockIconInfo(id, 0, ref s); return s.p + " , " + s.i + " (" + r.ToString("X") + ")"; } }'
"    dossier : $([Ou]::Fichier($Dossier))"; foreach ($i in 0, 1, 2, 3, 4) { "    stock $i : $([Ou]::Stock($i))" }
