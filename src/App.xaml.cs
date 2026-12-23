using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Windows_RadioKind = global::Windows.Devices.Radios.RadioKind;

namespace Docks
{
    static class Chrono
    {
        static readonly string file = Environment.GetEnvironmentVariable("DOCKS_CHRONO"); static readonly StringBuilder b = new StringBuilder(); static readonly DateTime t0 = System.Diagnostics.Process.GetCurrentProcess().StartTime;
        public static void Step(string n) { if (file != null) b.Append($"{n} {(DateTime.Now - t0).TotalMilliseconds:0} | "); }
        public static void End() { if (file != null) File.AppendAllText(file, b + "\r\n"); }
    }
    public partial class App : Application
    {
        Mutex single;
        DockWindow dock;

        /// <summary>Retient ce qui sert au lancement : la fois suivante, Windows le prépare d'avance sur les autres coeurs.</summary>
        static App()
        {
            try { Directory.CreateDirectory(Log.Dir); System.Runtime.ProfileOptimization.SetProfileRoot(Log.Dir); System.Runtime.ProfileOptimization.StartProfile("lancement.bin"); } catch (Exception) { /* seulement plus lent */ }
        }

        protected override async void OnStartup(StartupEventArgs e)
        {
            Chrono.Step("entrée"); base.OnStartup(e);
            DispatcherUnhandledException += (s, a) => { Log.Write("Erreur", a.Exception); a.Handled = true; };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, a) => { Log.Write("Erreur de tâche", a.Exception); a.SetObserved(); };

            if (e.Args.Contains("--diagnostic")) { Diagnostic(); Shutdown(); return; }

            if (!e.Args.Contains("--updated") && Updater.Better() is string better)
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(better) { UseShellExecute = false }).Dispose(); Shutdown(); return; }
                catch (Exception x) { Log.Write("Lancement de la copie la plus récente", x); }

            Chrono.Step("copie"); single = new Mutex(true, "Docks.SingleInstance", out var first);
            bool updated = e.Args.Contains("--updated");
            if (!first && updated) try { first = single.WaitOne(15000); } catch (AbandonedMutexException) { first = true; } // l'ancienne version se ferme
            if (!first) { Shutdown(); return; }

            if (updated) Updater.Better(); // la retient comme la bonne copie
            Settings.Load();
            var S = Settings.Current;
            if (S.Favorites == null) { S.Favorites = Apps.Defaults(); S.HiddenApps = new List<Favorite>(); Settings.Save(); }
            // Venant d'une version sans cette liste : ce qui a été retiré des favoris de départ ne doit plus s'afficher.
            if (S.HiddenApps == null) { S.HiddenApps = Apps.Defaults().Where(d => !S.Favorites.Any(f => string.Equals(f.Path, d.Path, StringComparison.OrdinalIgnoreCase))).ToList(); Settings.Save(); }
            Chrono.Step("réglages"); Theme.Apply(); Chrono.Step("thème");
            if (Theme.Transparency) { await Backdrop.Probe(); Theme.Apply(); }
            Chrono.Step("flou"); dock = new DockWindow(); Chrono.Step("construit");
            dock.Show(); Chrono.Step("montré");
            int im = 0; EventHandler r = null; r = (s, a) => { if (im == 0) Chrono.Step("image 1"); if (++im == 3) { Chrono.Step("image 3"); Chrono.End(); System.Windows.Media.CompositionTarget.Rendering -= r; } }; System.Windows.Media.CompositionTarget.Rendering += r;
            Chrono.Step("souris"); _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(MouseBattery.Start));
            if (updated)
            {
                _ = System.Threading.Tasks.Task.Run(Updater.Clean);
                dock.Notify(() => Toast.Badge("\uE73E", "Green"), "Docks est à jour", $"La version {Updater.Current.ToString(3)} est installée.");
            }
            SystemEvents.UserPreferenceChanged += (s, a) =>
            {
                if (a.Category == UserPreferenceCategory.General || a.Category == UserPreferenceCategory.Accessibility || a.Category == UserPreferenceCategory.Color)
                    Dispatcher.BeginInvoke(new Action(() => { Theme.Apply(); dock.ThemeChanged(); }));
            };
        }

        /// <summary>Docks.exe --diagnostic : écrit ce que le dock voit de ce PC, pour comprendre une souris non reconnue.</summary>
        static void Diagnostic()
        {
            var o = new StringBuilder($"Docks {typeof(App).Assembly.GetName().Version} — {Environment.OSVersion} — {DateTime.Now}\r\n\r\n");
            void Try(string n, Func<object> f) { try { o.AppendLine($"{n} : {f()}"); } catch (Exception x) { o.AppendLine($"{n} : ERREUR {x.GetType().Name} {x.Message}"); } }
            Try("Volume", () => Audio.Volume);
            Try("Volume (écriture)", () => { var v = Audio.Volume; if (v < 0) return "pas de sortie"; Audio.Volume = v; return Math.Abs(Audio.Volume - v) < .02 ? "ok" : "ignorée"; });
            Try("Micro", () => Audio.HasMic);
            Try("Volume par appli", () => string.Join(" | ", Audio.Apps().Select(a => $"{Path.GetFileName(a.Exe)} {a.Volume:0.00}")));
            Try("Performances", () => { for (int i = 0; i < 3; i++) { Perf.Sample(); Thread.Sleep(700); } string L(float[] a) => a.Length > 0 ? (a[a.Length - 1] * 100).ToString("0") + " %" : "?"; return $"processeur {L(Perf.Cpu)}, graphique {L(Perf.Gpu)} {Perf.GpuTemp}°, mémoire {Perf.RamUsed:0.0} / {Perf.RamTotal:0.0} Go"; });
            Try("Accès aux radios", () => System.Threading.Tasks.Task.Run(async () => await global::Windows.Devices.Radios.Radio.RequestAccessAsync()).Result);
            Try("Mode du flou", () => { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return "transparence=" + k?.GetValue("EnableTransparency"); });
            Try("Sorties audio", () => string.Join(" | ", Audio.Outputs().Select(a => a.Name + (a.Default ? " *" : ""))));
            Try("Ne pas déranger", () => Dnd.Get());
            Try("Réseau", () => { Net.Refresh(); return Net.Label; });
            Try("Radio Wi-Fi", () => System.Threading.Tasks.Task.Run(() => Radio.Get(Windows_RadioKind.WiFi)).Result?.ToString() ?? "absente");
            Try("Radio Bluetooth", () => System.Threading.Tasks.Task.Run(() => Radio.Get(Windows_RadioKind.Bluetooth)).Result?.ToString() ?? "absente");
            Try("Appareils Bluetooth", () => { System.Threading.Tasks.Task.Run(Bluetooth.Refresh).Wait(); return string.Join(" | ", Bluetooth.Devices.Select(b => $"{b.Name} connecté={b.Connected} batterie={b.Battery}")); });
            Try("Écrans réglables", () => string.Join(" | ", Brightness.Read().Result.Select(b => $"{b.Name} {b.Value}/{b.Max}")));
            Try("Applications", () => Apps.All().Result.Count);
            Try("Fenêtres ouvertes", () => string.Join(" | ", Running.Windows().Select(w => w.Title)));
            Try("Notifications de Windows", () => "accès " + global::Windows.UI.Notifications.Management.UserNotificationListener.Current.GetAccessStatus() + ", fenêtres " + WindowsToasts.Windows());
            Try("Alléger Windows", () => { Lighten.Measure(); Thread.Sleep(500); Lighten.Measure(); return $"widgets {Lighten.Widgets} {Lighten.Say(Lighten.Of("Widgets.exe"))}, recherche {Lighten.Say(Lighten.Of("SearchHost.exe"))}, barre {Lighten.Say(Lighten.Only("explorer.exe"))}, démarrage : " + string.Join(" | ", Lighten.Startups().Select(s => $"{s.Name} ({s.Exe}) {s.On}")); });
            Try("Disques", () => string.Join(" | ", Disks.Read().Select(d => $"{d.name} {Disks.Size(d.free)} / {Disks.Size(d.total)}")));
            Try("Corbeille", () => Trash.Count());
            Try("Requête batterie", () => BitConverter.ToString(MouseBattery.BuildQuery(false)) + " / " + BitConverter.ToString(MouseBattery.BuildQuery(true), 0, 8));
            Try("Batterie souris", () => { MouseBattery.PollOnce(); return $"{MouseBattery.Name} {MouseBattery.Percent} % en ligne={MouseBattery.Online} charge={MouseBattery.Charging} {MouseBattery.Millivolts} mV"; });
            Try("Échanges avec la souris", () => MouseBattery.Trace);
            o.AppendLine("\r\nPériphériques HID (la souris doit y figurer) :");
            foreach (var d in MouseBattery.Enumerate())
                o.AppendLine($"  {d.Vid:X4}:{d.Pid:X4} page {d.UsagePage:X4} usage {d.Usage:X4} entrée {d.InLen} sortie {d.OutLen} {d.Product}{(d.IsBatteryInterface ? "  <- interrogé" : "")}");
            o.AppendLine("\r\nJournal (fin) :");
            Try("", () => { var l = Path.Combine(Log.Dir, "docks.log"); return File.Exists(l) ? "\r\n" + string.Join("\r\n", File.ReadLines(l).Reverse().Take(60).Reverse()) : "vide"; });
            Directory.CreateDirectory(Log.Dir);
            var file = Path.Combine(Log.Dir, "diagnostic.txt");
            File.WriteAllText(file, o.ToString(), Encoding.UTF8);
            if (!Environment.GetCommandLineArgs().Contains("--quiet")) Shell.Open(file);
        }
    }
}
