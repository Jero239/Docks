using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>
    /// Les images des notes : chacune est copiée dans un dossier du dock, et la note n'en garde que le nom.
    /// Une image retirée reste là un mois, pour l'annulation et les copies de chaque jour, qui ne les contiennent pas.
    /// </summary>
    static class NotePics
    {
        public static readonly string Dir = Path.Combine(Log.Dir, "notes-images"); const long Heavy = 20_000_000; const int Days = 30;
        public static readonly string[] Kinds = { ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp", ".heic", ".tif", ".tiff" };
        public static bool Is(string path) => Kinds.Contains(Path.GetExtension(path).ToLowerInvariant());
        /// <summary>Le fichier d'une image. Seul le nom compte : une note venue d'ailleurs ne peut pas en désigner un autre.</summary>
        public static string At(string name) => Path.Combine(Dir, Path.GetFileName(name));
        public static bool Mine(string path) => string.Equals(Path.GetDirectoryName(path), Dir, StringComparison.OrdinalIgnoreCase);

        /// <summary>L'image à l'endroit ; null si elle manque ou ne se lit pas.</summary>
        public static Task<BitmapSource> Load(string name, int most) => Task.Run(() => { try { return File.Exists(At(name)) ? Viewer.Upright(At(name), most) : null; } catch (Exception e) { Log.Write("Image d'une note", e); return null; } });

        /// <summary>Copie une image, et rend son nom. Une image illisible est refusée ; une très lourde est allégée.</summary>
        public static string Keep(string path)
        {
            var kind = Path.GetExtension(path).ToLowerInvariant(); bool heavy = new FileInfo(path).Length > Heavy; var img = Viewer.Upright(path, heavy ? 4000 : 64); if (heavy) kind = ".jpg";
            Directory.CreateDirectory(Dir); var name = Guid.NewGuid().ToString("N") + kind; var to = At(name);
            if (heavy) { var e = new JpegBitmapEncoder { QualityLevel = 92 }; e.Frames.Add(BitmapFrame.Create(img)); using (var s = File.Create(to)) e.Save(s); }
            else using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var s = File.Create(to)) from.CopyTo(s);
            return name;
        }
        public static string Keep(byte[] png) { Directory.CreateDirectory(Dir); var name = Guid.NewGuid().ToString("N") + ".png"; File.WriteAllBytes(At(name), png); return name; }
        /// <summary>Remet une image d'une sauvegarde, si elle n'est plus là.</summary>
        public static void Put(string name, Stream from) { var to = At(name); if (File.Exists(to)) return; Directory.CreateDirectory(Dir); using (var s = File.Create(to)) from.CopyTo(s); }

        /// <summary>Le presse-papiers contient une image à coller. Du texte passe avant : une cellule copiée dans Excel est aussi une image.</summary>
        public static bool Waiting()
        {
            try { var d = Clipboard.GetDataObject(); return d != null && (d.GetDataPresent(DataFormats.FileDrop) ? d.GetData(DataFormats.FileDrop) is string[] f && f.Any(Is) : !d.GetDataPresent(DataFormats.UnicodeText) && (d.GetDataPresent("PNG", false) || d.GetDataPresent(DataFormats.Bitmap))); }
            catch (ExternalException) { return false; } // un autre programme tient le presse-papiers
        }

        /// <summary>Elles ne servent plus à cette note : le mois commence maintenant.</summary>
        public static void Leave(IEnumerable<string> names) { foreach (var n in names ?? new string[0]) try { if (File.Exists(At(n))) File.SetLastWriteTimeUtc(At(n), DateTime.UtcNow); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
        /// <summary>Efface celles qu'aucune note ne montre depuis un mois.</summary>
        public static void Clean(ICollection<string> used)
        {
            try { if (Directory.Exists(Dir)) foreach (var f in new DirectoryInfo(Dir).GetFiles()) if (!used.Contains(f.Name) && f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-Days)) f.Delete(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* la prochaine fois */ }
        }
    }
}
