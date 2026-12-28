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
            base.OnStartup(e); Anim.Limit();
            DispatcherUnhandledException += (s, a) => { Log.Write("Erreur", a.Exception); a.Handled = true; if (a.Exception.HResult == Revive.RenderThreadFailure) Revive.Restart("affichage perdu"); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, a) => { Log.Write("Erreur de tâche", a.Exception); a.SetObserved(); };

            if (e.Args.Contains("--diagnostic")) { Diagnostic(); Shutdown(); return; }

            if (e.Args.Contains(FolderIcons.All) || e.Args.Contains(FolderIcons.None)) { FolderIcons.Admin(e.Args.Contains(FolderIcons.All)); Shutdown(); return; }

            if (e.Args.Contains(Phone.Open_)) { Shutdown(Phone.Admin()); return; }
            if (e.Args.Contains(Share.On_) || e.Args.Contains(Share.Off_)) { Shutdown(Share.Admin(e.Args)); return; }

            if (e.Args.Contains(Assistant.On_) || e.Args.Contains(Assistant.Off_)) { Shutdown(Assistant.Admin(e.Args)); return; }

            bool again = Revive.Asked(e.Args);
            bool back = e.Args.Contains(Updater.Returned), updated = back || e.Args.Contains("--updated");
            // L'essai s'est fermé avant qu'on ait dit s'il s'affiche bien, ou on demande à revenir : la version normale reprend sa place.
            if (Updater.Trial && (e.Args.Contains(Updater.Back) || Updater.Pending && !updated && !again))
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("Docks")) using (p) if (p.Id != System.Diagnostics.Process.GetCurrentProcess().Id) try { p.Kill(); p.WaitForExit(5000); } catch (Exception x) { Log.Write("Fermeture de la version d'essai", x); }
                if (Updater.ToNormal(true) || Updater.ToNormal()) { Shutdown(); return; }
            }
            if (!again && Updater.Better() is string better)
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(better, back ? Updater.Returned : updated ? "--updated" : "") { UseShellExecute = false }).Dispose(); Shutdown(); return; }
                catch (Exception x) { Log.Write("Lancement de la copie la plus récente", x); }

            single = new Mutex(true, "Docks.SingleInstance", out var first);
            if (!first && (updated || again)) try { first = single.WaitOne(15000); } catch (AbandonedMutexException) { first = true; } // l'ancien dock se ferme
            if (!first) { Shutdown(); return; }

            Settings.Load();
            var S = Settings.Current;
            if (S.Favorites == null) { S.Favorites = Apps.Defaults(); S.HiddenApps = new List<Favorite>(); Settings.Save(); }
            // Venant d'une version sans cette liste : ce qui a été retiré des favoris de départ ne doit plus s'afficher.
            if (S.HiddenApps == null) { S.HiddenApps = Apps.Defaults().Where(d => !S.Favorites.Any(f => string.Equals(f.Path, d.Path, StringComparison.OrdinalIgnoreCase))).ToList(); Settings.Save(); }
            Theme.Apply();
            if (Theme.Transparency) { await Backdrop.Probe(); Theme.Apply(); }
            dock = new DockWindow(updated);
            dock.Show();
            _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(MouseBattery.Start));
            _ = System.Threading.Tasks.Task.Run(Updater.Safety); _ = Assistant.Begin(); Revive.Watch(); if (again) Revive.Resume(e.Args);
            if (updated)
            {
                if (Updater.Trial && Updater.Pending) TrialCard.Ask(dock);
                else dock.Notify(() => Toast.Badge("\uE73E", "Green"), back ? "Version normale remise" : "Docks est à jour", $"La version {Updater.Say(Updater.Current)} est installée.");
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
            Try("Surveillance de la carte graphique", Revive.Check);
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
