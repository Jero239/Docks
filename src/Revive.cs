using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Docks
{
    /// <summary>Quand la carte graphique redémarre (pilote planté, mis à jour, Win + Ctrl + Maj + B), les fenêtres du dock restent vides
    /// alors qu'il tourne toujours : il se relance alors entièrement, dès que la carte répond.</summary>
    static class Revive
    {
        /// <summary>Fil d'affichage de WPF mort : plus aucune fenêtre ne se dessinera.</summary>
        public const int RenderThreadFailure = unchecked((int)0x88980406);
        const string Arg = "--relance"; static int busy;
        public static bool Asked(string[] args) => args.Contains(Arg);

        // ---- Remarquer que la carte a redémarré

        static IntPtr device, alarm;
        /// <summary>Garde une connexion à la carte graphique, qui ne sert qu'à apprendre qu'elle est perdue.</summary>
        public static void Watch() => System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                device = Open(); if (device == IntPtr.Zero) return; // pas de carte graphique
                alarm = CreateEvent(IntPtr.Zero, false, false, null); Tell(device, alarm);
                var wait = new AutoResetEvent(false); wait.SafeWaitHandle.Dispose(); wait.SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(alarm, true);
                // Prévenu aussitôt ; et toutes les 3 secondes on demande quand même, au cas où.
                ThreadPool.RegisterWaitForSingleObject(wait, (s, late) => { int r = Slot<Reason>(device, 39)(device); if (r != 0) Restart("carte graphique redémarrée, " + r.ToString("X8")); }, null, 3000, false);
            }
            catch (Exception e) { Log.Write("Surveillance de la carte graphique", e); }
        });
        /// <summary>Demande à être prévenu quand cette connexion est perdue ; 0 si c'est accepté.</summary>
        static int Tell(IntPtr device, IntPtr alarm)
        {
            var id = new Guid("8992ab71-02e6-4b8d-ba48-b056dcda42c4"); /* ID3D11Device4 */ int r = Marshal.QueryInterface(device, ref id, out var d4); if (r < 0) return r;
            try { return Slot<Register>(d4, 65)(d4, alarm, out _); } finally { Marshal.Release(d4); }
        }
        /// <summary>Pour --diagnostic : la même chose, avec la vraie carte puis avec celle que Windows simule.</summary>
        public static string Check() => string.Join(" ; ", new[] { (1, "vraie"), (5, "simulée") }.Select(t =>
        {
            var d = Open(t.Item1); if (d == IntPtr.Zero) return t.Item2 + " absente"; var a = CreateEvent(IntPtr.Zero, false, false, null);
            var level = Slot<Reason>(d, 37)(d); var s = $"{t.Item2} : niveau {level:X}, prévenu {Tell(d, a):X}, état {Slot<Reason>(d, 39)(d):X}"; Marshal.Release(d); return s; // le niveau (B000 = 11) prouve qu'on lit au bon endroit
        }));
        static IntPtr Open(int type = 1 /*HARDWARE*/) => D3D11CreateDevice(IntPtr.Zero, type, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out var d, out _, IntPtr.Zero) >= 0 ? d : IntPtr.Zero;
        static T Slot<T>(IntPtr o, int n) => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), n * IntPtr.Size));

        // ---- Se relancer

        /// <summary>Relance Docks, une seule fois quel que soit le nombre de signes reçus. Peut être appelé de n'importe quel fil.</summary>
        /// <param name="soon">La carte graphique va bien : inutile de l'attendre.</param>
        public static void Restart(string why, bool soon = false)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            new Thread(() =>
            {
                try
                {
                    Log.Write("Docks se relance : " + why);
                    // La carte met un moment à revenir ; et jamais deux relances coup sur coup, si elle plante en boucle.
                    if (!soon) Thread.Sleep(2000); bool card = device != IntPtr.Zero; for (int i = 0; card && !soon && i < 60; i++) { var d = Open(); if (d != IntPtr.Zero) { Marshal.Release(d); break; } Thread.Sleep(500); }
                    using (var me = Process.GetCurrentProcess()) { var age = DateTime.Now - me.StartTime; if (!soon && age < TimeSpan.FromSeconds(20)) Thread.Sleep(TimeSpan.FromSeconds(20) - age); }

                    var ui = Application.Current.Dispatcher; string args = Arg + (soon ? " remis" : "");
                    // Le mode en cours est quitté proprement (son, luminosité, notifications), puis repris par le nouveau dock.
                    try
                    {
                        var left = ui.InvokeAsync(async () =>
                        {
                            var m = Modes.Active; if (m != null) await Modes.Use(null);
                            if (m != null) args += " mode=" + (Settings.Current.Modes ?? Modes.Defaults()).FindIndex(x => x.Name == m.Name); else if (Awake.Active) args += " eveil=" + (Awake.Until?.Ticks ?? 0);
                        });
                        left.Task.ContinueWith(t => t.Result.Wait(8000)).Wait(9000);
                    }
                    catch (Exception e) { Log.Write("Relance, mode en cours", e); }
                    Process.Start(new ProcessStartInfo(typeof(App).Assembly.Location, args) { UseShellExecute = false }).Dispose(); // il attend que celui-ci soit fini
                    ui.BeginInvoke(new Action(() => DockWindow.Here.Quit())); Thread.Sleep(6000);
                }
                catch (Exception e) { Log.Write("Relance", e); }
                using (var me = Process.GetCurrentProcess()) me.Kill(); // l'affichage est bloqué : le gardien rend la barre de Windows
            }) { IsBackground = true, Name = "Relance" }.Start();
        }
        /// <summary>Au lancement qui suit : reprend le mode d'avant, ou l'écran gardé allumé.</summary>
        public static void Resume(string[] args)
        {
            string Get(string k) => args.FirstOrDefault(a => a.StartsWith(k + "="))?.Substring(k.Length + 1);
            if (args.Contains("remis")) DockWindow.Here.Notify(() => Toast.Badge("\uE73E", "Green"), "Réglages remis", "", keep: false);
            var all = Settings.Current.Modes ?? Modes.Defaults(); if (int.TryParse(Get("mode"), out int m) && m >= 0 && m < all.Count) _ = Modes.Use(all[m]);
            if (long.TryParse(Get("eveil"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long t)) { var rest = new DateTime(t) - DateTime.Now; if (t == 0) Awake.Set(true); else if (rest > TimeSpan.Zero) Awake.Set(true, rest); }
        }

        delegate int Reason(IntPtr o); delegate int Register(IntPtr o, IntPtr e, out uint cookie);
        [DllImport("d3d11")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, uint flags, IntPtr levels, uint count, uint sdk, out IntPtr device, out int level, IntPtr context);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateEvent(IntPtr sec, bool manual, bool set, string name);
    }
}
