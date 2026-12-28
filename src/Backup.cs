using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace Docks
{
    /// <summary>
    /// Tout ce qui est réglé dans le dock, et les notes, dans un seul fichier : un zip dont le nom finit par « .docks ».
    /// Une copie est aussi gardée chaque jour, sans les images des notes : elles sont encore dans leur dossier. Ce qui a été copié et les notifications n'y sont pas : Windows les chiffre pour ce PC seulement.
    /// </summary>
    static class Backup
    {
        const string Ext = ".docks", Filter = "Sauvegarde de Docks|*" + Ext; const int Most = 10;
        static readonly string Dir = Path.Combine(Log.Dir, "sauvegardes"), Links = Path.Combine(Log.Dir, "Raccourcis"), Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static DateTime day;

        /// <summary>Les copies faites toutes seules, de la plus récente à la plus ancienne.</summary>
        public static List<(string path, DateTime when)> Kept() => Directory.Exists(Dir) ? new DirectoryInfo(Dir).GetFiles("*" + Ext).Select(f => (f.FullName, f.LastWriteTime)).OrderByDescending(f => f.LastWriteTime).ToList() : new List<(string, DateTime)>();

        /// <summary>Une copie par jour, si celle d'aujourd'hui n'est pas faite.</summary>
        public static void Daily()
        {
            if (day == DateTime.Today) return; day = DateTime.Today;
            try { if (Kept().Any(k => k.when.Date == day)) return; } catch (Exception e) { Log.Write("Copies des réglages", e); return; }
            Settle(); Task.Run(() => { try { Copy(); } catch (Exception e) { Log.Write("Copie des réglages", e); } });
        }
        static void Copy()
        {
            Directory.CreateDirectory(Dir); Write(Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HHmmss") + Ext), false); foreach (var k in Kept().Skip(Most)) File.Delete(k.path);
        }
        /// <summary>Ce qui est en mémoire est d'abord enregistré.</summary>
        static void Settle() { Settings.Current.WithPc = Settings.AutoStart; Settings.Save(); Notes.Finish(); }
        static void Write(string path, bool pictures)
        {
            var tmp = path + ".tmp"; File.Delete(tmp);
            using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                foreach (var f in new[] { Settings.File_, Notes.File_ }) if (File.Exists(f)) z.CreateEntryFromFile(f, Path.GetFileName(f));
                if (Directory.Exists(Links)) foreach (var f in Directory.GetFiles(Links)) z.CreateEntryFromFile(f, "Raccourcis/" + Path.GetFileName(f));
                if (pictures) foreach (var f in Notes.All.Where(m => m.Images != null).SelectMany(m => m.Images).Distinct().Select(NotePics.At).Where(File.Exists)) z.CreateEntryFromFile(f, "Images/" + Path.GetFileName(f), CompressionLevel.NoCompression);
                using (var w = new StreamWriter(z.CreateEntry("profil.txt").Open(), new UTF8Encoding(false))) w.Write(Home);
            }
            File.Delete(path); File.Move(tmp, path);
        }

        public static void Save(DockWindow dock, Window owner)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Enregistrer une sauvegarde", Filter = Filter, DefaultExt = Ext, FileName = "Docks " + DateTime.Now.ToString("yyyy-MM-dd") + Ext, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) }; if (d.ShowDialog(owner) != true) return;
            try { Settle(); Write(d.FileName, true); dock.Notify(() => Toast.Badge("\uE73E", "Green"), "Sauvegarde enregistrée", Path.GetFileName(d.FileName), () => Explorer.Show(d.FileName), keep: false); }
            catch (Exception e) { Log.Write("Sauvegarde", e); dock.Notify(() => Toast.Badge("\uE783", "Red"), "Sauvegarde impossible", e.Message, keep: false); }
        }
        public static string Choose(Window owner) { var d = new Microsoft.Win32.OpenFileDialog { Title = "Choisir une sauvegarde", Filter = Filter, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) }; return d.ShowDialog(owner) == true ? d.FileName : null; }

        /// <summary>Remet tout comme dans ce fichier, puis relance le dock. L'état d'avant est d'abord copié : on peut toujours y revenir.</summary>
        public static void Restore(DockWindow dock, string path)
        {
            Settings then; List<Memo> notes; var links = new List<(string name, byte[] data)>();
            try
            {
                using (var z = ZipFile.OpenRead(path))
                {
                    byte[] Get(ZipArchiveEntry e) { if (e == null) return null; if (e.Length > 50_000_000) throw new InvalidDataException("Fichier trop gros"); using (var s = e.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } }
                    string Text(string n) { var b = Get(z.GetEntry(n)); return b == null ? null : Encoding.UTF8.GetString(b); }
                    var json = Text("settings.json") ?? throw new InvalidDataException("Ce n'est pas une sauvegarde de Docks"); var home = Text("profil.txt");
                    // Sur un autre PC, le dossier de l'utilisateur n'a pas le même nom : les favoris y sont cherchés quand même.
                    if (!string.IsNullOrEmpty(home) && !string.Equals(home, Home, StringComparison.OrdinalIgnoreCase)) json = Regex.Replace(json, Regex.Escape(home.Replace("\\", "\\\\") + "\\\\"), (Home.Replace("\\", "\\\\") + "\\\\").Replace("$", "$$"), RegexOptions.IgnoreCase);
                    then = Settings.Parse(json); notes = z.GetEntry("notes.json") == null ? new List<Memo>() : Notes.Parse(Get(z.GetEntry("notes.json")));
                    foreach (var e in z.Entries.Where(e => e.FullName.StartsWith("Raccourcis/") && e.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)).Take(200)) links.Add((e.Name, Get(e)));
                    foreach (var e in z.Entries.Where(e => e.FullName.StartsWith("Images/") && NotePics.Is(e.Name) && e.Length <= 50_000_000).Take(5000)) using (var s = e.Open()) NotePics.Put(e.Name, s);
                }
            }
            catch (Exception e) { Log.Write("Sauvegarde illisible", e); dock.Notify(() => Toast.Badge("\uE783", "Red"), "Sauvegarde illisible", Path.GetFileName(path), keep: false); return; }
            try
            {
                Settle(); Copy(); Notes.Merge(notes); Notes.Finish();
                foreach (var l in links) { Directory.CreateDirectory(Links); var f = Path.Combine(Links, Path.GetFileName(l.name)); if (!File.Exists(f)) File.WriteAllBytes(f, l.data); }
                Settings.Adopt(then); if (then.WithPc is bool on && on != Settings.AutoStart) Settings.AutoStart = on;
                Revive.Restart("réglages remis", true);
            }
            catch (Exception e) { Log.Write("Réglages non remis", e); dock.Notify(() => Toast.Badge("\uE783", "Red"), "Réglages non remis", e.Message, keep: false); }
        }
    }
}
