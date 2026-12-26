using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Docks
{
    /// <summary>
    /// Le petit assistant administrateur (assistant/assistant.c), en option : les raccourcis et les fenêtres du dock marchent alors aussi devant une application lancée en administrateur.
    /// Il est rangé dans Program Files, où aucun programme normal ne peut le remplacer, et une tâche de Windows le lance : l'accord n'est demandé qu'une fois.
    /// </summary>
    static class Assistant
    {
        /// <summary>Change avec ce que l'assistant sait faire : celui d'avant ne convient plus, et l'accord est redemandé.</summary>
        const string Level = "1", Class = "DocksAssistant" + Level; public const string On_ = "--assistant", Off_ = "--sans-assistant"; public const int Key = 0x8000 + 4;
        static readonly string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docks"), exe = Path.Combine(dir, Class + ".exe"), tasks = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        static string Job(string sid) => "Docks Assistant " + sid; static string Me { get { using (var i = WindowsIdentity.GetCurrent()) return i.User.Value; } }
        public static bool Wanted => Settings.Current.Assistant && File.Exists(exe);
        static IntPtr Window => FindWindow(Class, null);
        /// <summary>Faux si cette version a été compilée sans lui.</summary>
        public static bool Offered { get { using (var s = Blob()) return s != null; } }
        static Stream Blob() => typeof(Assistant).Assembly.GetManifestResourceStream("assistant.exe");

        // ---- Côté dock
        /// <summary>Le lance s'il est installé, puis lui dit quoi écouter.</summary>
        public static async Task Begin()
        {
            if (!Wanted) return; try { await Task.Run(() => { if (Window == IntPtr.Zero) Run("/run", "/tn", Job(Me)); for (int i = 0; i < 100 && Window == IntPtr.Zero; i++) Thread.Sleep(100); }); } catch (Exception e) { Log.Write("Assistant", e); }
            if (Window == IntPtr.Zero) Log.Write("L'assistant ne s'est pas lancé"); else Tell();
        }
        /// <summary>Les raccourcis du moment, et les touches changées. À rappeler dès qu'ils changent.</summary>
        public static void Tell()
        {
            if (!Settings.Current.Assistant || DockWindow.Here == null) return; var w = Window; if (w == IntPtr.Zero) return; bool game = Shortcuts.Game;
            int what = (Shortcuts.StartOn ? 1 : 0) | (game ? 0 : (Shortcuts.SnipOn ? 2 : 0) | (Shortcuts.ClipsOn ? 4 : 0) | (Shortcuts.MissionOn ? 8 : 0) | (Shortcuts.FilesOn ? 16 : 0)) | (Shortcuts.Snipping ? 32 : 0);
            Native.PostMessage(w, 0x8001, new IntPtr(what), DockWindow.Here.Handle); foreach (var r in Keymap.Rules.Where(r => !Keymap.Types(r) && r.App == null && r.Mods < 16)) Native.PostMessage(w, 0x8002, new IntPtr(r.Key | r.Mods << 8), IntPtr.Zero);
        }
        /// <summary>L'assistant a vu une de ces touches.</summary>
        public static void Pressed(int chord, bool again)
        {
            int key = chord & 255, mods = chord >> 8; if (mods == 0 && Shortcuts.Snipping && (key == 0x1B || key == 0x0D)) { if (key == 0x1B) Shortcuts.Cancel?.Invoke(); else Shortcuts.Whole?.Invoke(); return; } Keymap.Fire(key, mods, again);
        }

        public const int Shut = 1, Minimize = 2, Show = 3, Pin = 4, Unpin = 5;
        /// <summary>Le demande à l'assistant si cette fenêtre est à une application administrateur. Faux : au dock de le faire.</summary>
        public static bool Do(int what, IntPtr h)
        {
            if (!Settings.Current.Assistant || !Taskbar.High(h)) return false; var w = Window; return w != IntPtr.Zero && SendMessageTimeout(w, 0x8003, new IntPtr(what), h, 2 /*ABORTIFHUNG*/, 1500, out var ok) != IntPtr.Zero && ok != IntPtr.Zero;
        }
        public static void Close(IntPtr h) { if (!Do(Shut, h)) Native.PostMessage(h, 0x10 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero); }

        /// <summary>Demande l'accord de Windows, puis l'installe ou l'enlève. Faux si rien n'a changé.</summary>
        public static async Task<bool> Set(bool on)
        {
            try
            {
                bool done = await Task.Run(() => { using (var p = Process.Start(new ProcessStartInfo(typeof(App).Assembly.Location, (on ? On_ : Off_) + " " + Me) { UseShellExecute = true, Verb = "runas" })) return p.WaitForExit(60000) && p.ExitCode == 0; });
                if (!done) return false; Settings.Current.Assistant = on; Settings.Save(); DockWindow.Here?.Listen(); await Begin(); return true;
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return false; } // « Non »
            catch (Exception e) { Log.Write("Assistant", e); return false; }
        }

        // ---- Côté administrateur : un court passage de Docks.exe, qui ne fait que ça
        public static int Admin(string[] args)
        {
            try
            {
                bool on = args.Contains(On_); var sid = new SecurityIdentifier(args.Last()).Value; // lève une erreur si ce n'en est pas un
                Run("/end", "/tn", Job(sid)); foreach (var p in Process.GetProcessesByName(Class)) using (p) { try { if (!p.HasExited) p.Kill(); p.WaitForExit(3000); } catch (Exception e) { Log.Write("Assistant à arrêter", e); } }
                if (!on) { Run("/delete", "/f", "/tn", Job(sid)); foreach (var f in Directory.Exists(dir) ? Directory.GetFiles(dir, "DocksAssistant*") : new string[0]) File.Delete(f); if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); return 0; }
                Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir, "DocksAssistant*")) File.Delete(f); using (var s = Blob()) using (var f = File.Create(exe)) s.CopyTo(f);
                // Le modèle de la tâche passe par le même dossier protégé : personne ne peut le changer entre-temps.
                var xml = Path.Combine(dir, "DocksAssistant.xml"); File.WriteAllText(xml, Plan(sid), Encoding.Unicode); try { return Run("/create", "/f", "/tn", Job(sid), "/xml", xml); } finally { File.Delete(xml); }
            }
            catch (Exception e) { Log.Write("Installation de l'assistant", e); return 1; }
        }
        static string Plan(string sid) => $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>Raccourcis et fenêtres du dock devant les applications administrateur.</Description></RegistrationInfo>
  <Principals><Principal id=""A""><UserId>{sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowStartOnDemand>true</AllowStartOnDemand><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>
  <Actions Context=""A""><Exec><Command>{SecurityElement.Escape(exe)}</Command></Exec></Actions>
</Task>";
        static int Run(params string[] args)
        {
            using (var p = Process.Start(new ProcessStartInfo(tasks, string.Join(" ", args.Select(a => a.StartsWith("/") ? a : "\"" + a + "\""))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true }))
            { var said = p.StandardError.ReadToEnd(); p.WaitForExit(20000); if (p.ExitCode != 0 && args[0] != "/end") Log.Write("Tâche de l'assistant " + args[0] + " : " + said.Trim()); return p.ExitCode; }
        }

        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint how, uint ms, out IntPtr got);
    }
}
