using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Docks
{
    /// <summary>Les dossiers de Windows en bleu, façon Mac. Ce qui était là avant est retenu pour y revenir.</summary>
    static class FolderIcons
    {
        const string Version = "1"; // à changer avec le dessin : Windows garde les icônes en mémoire d'après leur nom
        static readonly string Dir = Path.Combine(Log.Dir, "dossiers");
        static string Ico(string dir, string name) => Path.Combine(dir, name + "-" + Version + ".ico");
        static Settings S => Settings.Current;

        /// <summary>Les dossiers qui ont leur propre icône dans Windows, et leur symbole, dessiné sur 256.</summary>
        static readonly (string name, string id, string clsid, string sign)[] known =
        {
            ("bureau", "B4BFCC3A-DB2C-424C-B029-7FE99A87C641", "B4BFCC3A-DB2C-424C-B029-7FE99A87C641", "M96,112 H160 A8,8 0 0 1 168,120 V160 A8,8 0 0 1 160,168 H96 A8,8 0 0 1 88,160 V120 A8,8 0 0 1 96,112 Z M128,168 V190 M106,190 H150"),
            ("documents", "FDD39AD0-238F-46AF-ADB4-6C85480369C7", "d3162b92-9365-467a-956b-92703aca08af", "M110,106 H136 L156,126 V188 A6,6 0 0 1 150,194 H106 A6,6 0 0 1 100,188 V112 A6,6 0 0 1 106,106 Z M118,148 H138 M118,168 H138"),
            ("telechargements", "374DE290-123F-4565-9164-39C4925E467B", "088e3905-0323-4b02-9826-5d99428e115f", "M128,108 V166 M104,144 L128,168 L152,144 M98,192 H158"),
            ("images", "33E28130-4E1E-4676-835A-98395C3BC3BB", "24ad3ad4-a569-4530-98e1-ab02f9417aa8", "M94,110 H162 A8,8 0 0 1 170,118 V182 A8,8 0 0 1 162,190 H94 A8,8 0 0 1 86,182 V118 A8,8 0 0 1 94,110 Z M92,180 L114,150 L130,170 L142,157 L163,180 M146,133 H146.1"),
            ("musique", "4BD8D571-6D19-48D3-BE97-422220080E43", "3dfdf296-dbec-4fb4-81d1-6a3438bcf4de", "M116,180 V118 L158,108 V170 M116,180 A12,11 0 1 1 92,180 A12,11 0 1 1 116,180 M158,170 A12,11 0 1 1 134,170 A12,11 0 1 1 158,170"),
            ("videos", "18989B1D-99B5-455B-841C-AB7C74E4DDFC", "f86fa3ab-70d2-4fc7-9c99-fcbf05467f3a", "M94,112 H162 A8,8 0 0 1 170,120 V180 A8,8 0 0 1 162,188 H94 A8,8 0 0 1 86,180 V120 A8,8 0 0 1 94,112 Z M119,134 L143,150 L119,166 Z"),
            // Contacts, Favoris, Liens, Jeux enregistrés, Recherches : un dossier tout simple
            ("dossier", "56784854-C6CB-462B-8169-88E350ACB882", null, null), ("dossier", "1777F761-68AD-4D8A-87BD-30B759FA33DD", "323CA680-C24D-4099-B94D-446DD2D7249E", null), ("dossier", "BFB9D5E0-C6A9-404C-B2B2-AE6DB6AF4968", null, null), ("dossier", "4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4", null, null), ("dossier", "7D1D3A04-DEBB-4115-95CF-2F29DA2920DA", null, null),
        };

        // ------------------------------------------------------------------ Poser, retirer

        static readonly object gate = new object();
        /// <summary>Les dossiers connus (Bureau, Documents…), pour cet utilisateur seul : sans rien demander. Vrai si quelque chose a changé.</summary>
        public static bool Sync()
        {
            lock (gate)
                try { return S.MacFolders ? Put() : Back(); }
                catch (Exception e) { Log.Write("Icônes des dossiers", e); return false; }
        }

        /// <summary>Un dossier connu a deux icônes : la sienne dans Windows (ouvert par son nom), et celle de son fichier desktop.ini (vu dans une liste).</summary>
        static string Key(string clsid) => @"Software\Classes\CLSID\{" + clsid + @"}\DefaultIcon";
        static bool Put()
        {
            if (known.Any(k => !File.Exists(Ico(Dir, k.name)))) Paint(Dir, known.Select(k => (k.name, k.sign)).Distinct());
            bool changed = false; var was = S.FoldersWas ?? new Dictionary<string, string>();
            foreach (var (name, id, clsid, _) in known)
            {
                string mine = Ico(Dir, name) + ",0";
                if (clsid != null) using (var k = Registry.CurrentUser.CreateSubKey(Key(clsid))) { var now = k.GetValue("") as string; if (now != mine) { Keep(was, clsid + "|", now); k.SetValue("", mine); changed = true; } }
                var dir = Place(id); if (dir == null || !Directory.Exists(dir)) continue; var icon = Read(dir);
                if (icon == mine || icon != null && !Ours(icon) && icon.IndexOf("imageres.dll", StringComparison.OrdinalIgnoreCase) < 0 && icon.IndexOf("shell32.dll", StringComparison.OrdinalIgnoreCase) < 0) continue; // une icône choisie à la main reste
                Keep(was, id, icon); if (Write(dir, mine)) changed = true;
            }
            if (changed) { S.FoldersWas = was; Save(); Tell(); }
            return changed;
        }
        static bool Back()
        {
            var was = S.FoldersWas; if (was == null) return false;
            foreach (var (_, id, clsid, _) in known)
            {
                string old = null; if (clsid != null && was.TryGetValue(clsid + "|", out old))
                {
                    bool empty = false; using (var k = Registry.CurrentUser.OpenSubKey(Key(clsid), true)) if (k != null && Ours(k.GetValue("") as string)) { if (old == null) k.DeleteValue("", false); else k.SetValue("", old); empty = k.ValueCount == 0 && k.SubKeyCount == 0; }
                    if (empty) Registry.CurrentUser.DeleteSubKey(Key(clsid), false);
                }
                if (was.TryGetValue(id, out old) && Place(id) is string dir && Ours(Read(dir))) Write(dir, old);
            }
            S.FoldersWas = null; Save(); Tell(); return true;
        }

        // ---- Tous les autres dossiers : réglage de l'ordinateur entier, donc avec l'accord d'un administrateur
        static readonly string Shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Docks");
        const string Stock = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons"; static readonly string[] shapes = { "3", "4" }; // dossier fermé, dossier ouvert
        public static bool Everywhere { get { try { using (var k = Registry.LocalMachine.OpenSubKey(Stock)) return k != null && shapes.All(n => k.GetValue(n) as string == Ico(Shared, "dossier") + ",0") && File.Exists(Ico(Shared, "dossier")); } catch (Exception) { return false; } } }
        public const string All = "--dossiers-mac", None = "--dossiers-windows";
        /// <summary>Demande l'accord de Windows, puis change (ou remet) tous les dossiers. Faux s'il est refusé.</summary>
        public static bool Ask(bool on)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(typeof(App).Assembly.Location, on ? All : None) { UseShellExecute = true, Verb = "runas" })) p.WaitForExit(30000);
                Tell(); return Everywhere == on;
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return false; } // « Non »
            catch (Exception e) { Log.Write("Icônes de tous les dossiers", e); return false; }
        }
        /// <summary>Le côté administrateur : un court passage de Docks.exe, qui ne fait que ça.</summary>
        public static void Admin(bool on)
        {
            try
            {
                if (on) Paint(Shared, new[] { ("dossier", (string)null) });
                using (var k = Registry.LocalMachine.CreateSubKey(Stock))
                    foreach (var n in shapes)
                    {
                        var now = k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; bool mine = now != null && now.StartsWith(Shared, StringComparison.OrdinalIgnoreCase);
                        if (on) { if (now != null && !mine) k.SetValue("avant Docks " + n, now, RegistryValueKind.ExpandString); k.SetValue(n, Ico(Shared, "dossier") + ",0", RegistryValueKind.ExpandString); } // Windows ne lit que ce type de valeur
                        else if (mine) { var old = k.GetValue("avant Docks " + n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; if (old == null) k.DeleteValue(n, false); else { k.SetValue(n, old, RegistryValueKind.ExpandString); k.DeleteValue("avant Docks " + n, false); } }
                    }
            }
            catch (Exception e) { Log.Write("Icônes de tous les dossiers", e); }
        }
        static void Keep(Dictionary<string, string> was, string at, string now) { if (!was.ContainsKey(at) && !Ours(now)) was[at] = now; }
        static bool Ours(string v) => v != null && v.StartsWith(Dir, StringComparison.OrdinalIgnoreCase);
        static void Save() => Application.Current?.Dispatcher.Invoke(new Action(Settings.Save));

        // ---- desktop.ini : l'icône propre à un dossier
        static string Place(string id) { try { Native.SHGetKnownFolderPath(new Guid(id), 0, IntPtr.Zero, out var p); return p; } catch (Exception) { return null; } }
        static string Read(string dir) { var b = new StringBuilder(600); GetPrivateProfileString(".ShellClassInfo", "IconResource", "", b, b.Capacity, Path.Combine(dir, "desktop.ini")); return b.Length > 0 ? b.ToString() : null; }
        static bool Write(string dir, string icon)
        {
            var f = Path.Combine(dir, "desktop.ini"); bool born = !File.Exists(f);
            if (!WritePrivateProfileString(".ShellClassInfo", "IconResource", icon, f)) { Log.Write("Icône du dossier " + Path.GetFileName(dir) + " : non écrite (" + Marshal.GetLastWin32Error() + ")"); return false; }
            WritePrivateProfileString(null, null, null, f);
            if (born) File.SetAttributes(f, FileAttributes.Hidden | FileAttributes.System); File.SetAttributes(dir, File.GetAttributes(dir) | FileAttributes.ReadOnly); // sans quoi Windows ne lit pas desktop.ini ; on peut toujours y écrire
            var p = Marshal.StringToHGlobalUni(dir); try { SHChangeNotify(0x2000 /*UPDATEITEM*/, 0x1005, p, IntPtr.Zero); } finally { Marshal.FreeHGlobal(p); }
            return true;
        }
        /// <summary>L'Explorateur relit les icônes. Le bureau, lui, garde les siennes jusqu'à ce que l'Explorateur redémarre : aucun signal n'y change rien.</summary>
        static void Tell() => SHChangeNotify(0x8000000 /*ASSOCCHANGED*/, 0x1000 /*FLUSH*/, IntPtr.Zero, IntPtr.Zero);

        [DllImport("shell32")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WritePrivateProfileString(string section, string key, string value, string file);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetPrivateProfileString(string section, string key, string none, StringBuilder to, int size, string file);

        // ------------------------------------------------------------------ Dessin

        static readonly int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
        static void Paint(string dir, IEnumerable<(string name, string sign)> icons)
        {
            Directory.CreateDirectory(dir); Exception bad = null;
            var t = new Thread(() => { try { foreach (var (name, sign) in icons) Ship(Ico(dir, name), sign); } catch (Exception e) { bad = e; } }); // WPF ne dessine que sur ce genre de fil
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); if (bad != null) throw bad;
        }
        static void Ship(string file, string sign)
        {
            var parts = sizes.Select(n => (n, data: n == 256 ? Png(Draw(n, sign)) : Bitmap(Draw(n, sign)))).ToList(); var tmp = file + ".tmp";
            using (var w = new BinaryWriter(File.Create(tmp)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)parts.Count); int at = 6 + 16 * parts.Count;
                foreach (var (n, data) in parts) { w.Write((byte)n); w.Write((byte)n); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(data.Length); w.Write(at); at += data.Length; } // 256 s'écrit 0
                foreach (var (_, data) in parts) w.Write(data);
            }
            if (File.Exists(file)) File.Delete(file); File.Move(tmp, file);
        }
        /// <summary>Pour la notification qui le propose.</summary>
        public static UIElement Picture() => new System.Windows.Controls.Image { Source = Draw(96, null), Width = 42, Height = 42 };
        static readonly Dictionary<string, BitmapSource> drawn = new Dictionary<string, BitmapSource>(); static Dictionary<string, string> signs;
        /// <summary>L'icône d'un dossier dans nos propres fenêtres, sans attendre celle de Windows. Null s'il a la sienne, ou si les dossiers restent ceux de Windows.</summary>
        public static BitmapSource For(string path, bool plain)
        {
            if (!S.MacFolders) return null; if (signs == null) { signs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var k in known) if (Place(k.id) is string p) signs[p.TrimEnd('\\')] = k.sign; }
            if (!signs.TryGetValue(path.TrimEnd('\\'), out var sign) && !plain) return null; if (!drawn.TryGetValue(sign ?? "", out var b)) { b = Draw(160, sign); b.Freeze(); drawn[sign ?? ""] = b; } return b;
        }
        static BitmapSource Draw(int n, string sign)
        {
            Brush Down(string a, string b) => new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), 90);
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.PushTransform(new ScaleTransform(n / 256.0, n / 256.0));
                d.DrawGeometry(Down("#4FB4EF", "#2E93DA"), null, Geometry.Parse("M12,62 A20,20 0 0 1 32,42 H88 C96,42 101,44 107,50 L112,55 C117,60 122,62 130,62 H224 A20,20 0 0 1 244,82 V190 A20,20 0 0 1 224,210 H32 A20,20 0 0 1 12,190 Z"));
                d.DrawGeometry(Down("#8AD6FD", "#56B8F4"), null, Geometry.Parse("M12,100 A18,18 0 0 1 30,82 H226 A18,18 0 0 1 244,100 V198 A20,20 0 0 1 224,218 H32 A20,20 0 0 1 12,198 Z"));
                if (n >= 48) d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(115, 255, 255, 255)), 2.5), Geometry.Parse("M13.5,101 A17,17 0 0 1 30,83.5 H226 A17,17 0 0 1 242.5,101"));
                if (sign != null) d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(0x25, 0x87, 0xCE)), n < 32 ? 16 : 11) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(sign));
            }
            var r = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32); r.Render(v); return new FormatConvertedBitmap(r, PixelFormats.Bgra32, null, 0);
        }
        static byte[] Png(BitmapSource b) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); } }
        /// <summary>Les petites tailles sans compression, que tous les programmes savent lire.</summary>
        static byte[] Bitmap(BitmapSource b)
        {
            int n = b.PixelWidth, line = n * 4, mask = (n + 31) / 32 * 4; var px = new byte[line * n]; b.CopyPixels(px, line, 0);
            using (var m = new MemoryStream()) using (var w = new BinaryWriter(m))
            {
                w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(line * n + mask * n); w.Write(0L); w.Write(0L);
                for (int y = n - 1; y >= 0; y--) w.Write(px, y * line, line);
                w.Write(new byte[mask * n]); w.Flush(); return m.ToArray();
            }
        }
    }
}
