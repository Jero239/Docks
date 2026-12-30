using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Radios = global::Windows.Devices.Radios;
using global::Windows.Devices.Bluetooth;
using global::Windows.Devices.Enumeration;
using global::Windows.Networking.Connectivity;

namespace Docks
{
    static class Shell
    {
        /// <summary>Ouvre un fichier, un dossier, une page de réglages (ms-settings:) ou une application.</summary>
        public static void Open(string target, string args = "")
        {
            if (Explorer.Take(target, args)) return;
            try { Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) { Log.Write("Ouverture de " + target, e); }
        }
        public static void Admin(string exe)
        {
            try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { } // refusé dans la fenêtre de Windows
            catch (Exception e) { Log.Write("Ouverture en administrateur de " + exe, e); }
        }
        public static void Hidden(string exe, string args)
        {
            try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); }
            catch (Exception e) { Log.Write("Lancement de " + exe, e); }
        }
    }

    /// <summary>« Ne pas déranger » de Windows. Aucune API publique : on passe par le service COM interne des réglages.</summary>
    static class Dnd
    {
        const string Off = "Microsoft.QuietHoursProfile.Unrestricted", On = "Microsoft.QuietHoursProfile.PriorityOnly";
        static volatile bool last; static bool failing;
        /// <summary>Dernier état connu, tout de suite : une relecture peut mettre du temps et livrer une valeur déjà ancienne.</summary>
        public static bool Now => last;

        /// <summary>État actuel ; en cas d'échec passager du service, la dernière valeur connue.</summary>
        public static bool Get()
        {
            try { string p = null; Ask(s => s.GetUserSelectedProfile(out p)); failing = false; return last = p != null && p != Off; }
            catch (Exception e) { if (!failing) Log.Write("Ne pas déranger (lecture)", e); failing = true; return last; }
        }
        public static bool Set(bool on)
        {
            try
            {
                // Il arrive que Windows réponde « fait » sans rien changer, ou qu'il mette un moment : on relit, puis on redemande.
                for (int i = 0; i < 3; i++)
                {
                    Ask(s => s.SetUserSelectedProfile(on ? On : Off));
                    for (int n = 0; n < 4; n++) { if (Get() == on && !failing) return true; Thread.Sleep(120); }
                }
                Log.Write("Ne pas déranger : Windows a ignoré le changement");
            }
            catch (Exception e) { Log.Write("Ne pas déranger (écriture)", e); }
            return false;
        }
        static void Ask(Action<IQuietHoursSettings> what)
        {
            // Le service de Windows s'arrête quand il ne sert pas : à chaque étape, un appel peut échouer le temps qu'il redémarre.
            for (int i = 0; ; i++)
                try { what((IQuietHoursSettings)new QuietHoursSettings()); return; }
                catch (Exception e) when (i < 5 && (e is COMException || e is InvalidCastException)) { Thread.Sleep(150); }
        }

        [ComImport, Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF")] class QuietHoursSettings { }
        [ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IQuietHoursSettings
        {
            void GetUserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void SetUserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] string id);
        }
    }

    /// <summary>Garde l'écran allumé, sans limite ou jusqu'à une heure donnée.</summary>
    static class Awake
    {
        public static bool Active { get; private set; }
        public static DateTime? Until { get; private set; }

        // À appeler depuis le fil de l'interface : l'état appartient au fil qui l'a demandé.
        public static void Set(bool on, TimeSpan? duration = null)
        {
            Active = on; Until = on && duration != null ? DateTime.Now + duration : (DateTime?)null;
            Native.SetThreadExecutionState(on ? 0x80000003 : 0x80000000);
        }
        public static void Tick() { if (Until != null && DateTime.Now >= Until) Set(false); }
    }

    static class Power
    {
        public static void Sleep() => Task.Run(() => Native.SetSuspendState(false, false, false));
        static bool leaving;
        /// <summary>Éteint tous les écrans ; la souris ou le clavier les rallume. On attend que la main ait quitté la souris : le moindre mouvement les rallumerait aussitôt.</summary>
        public static async void ScreensOff(IntPtr hwnd)
        {
            if (leaving) return; leaving = true;
            try { for (int i = 0; i < 100 && ScreenTime.Idle < 1000; i++) await Task.Delay(100); Native.PostMessage(hwnd, 0x112, new IntPtr(0xF170), new IntPtr(2)); }
            finally { leaving = false; }
        }
        public static void Lock() => Native.LockWorkStation();
        public static void Restart() => Shell.Hidden("shutdown.exe", "/r /t 0");
        public static void Shutdown() => Shell.Hidden("shutdown.exe", "/s /t 0");
        public static void SignOut() => Shell.Hidden("shutdown.exe", "/l");
    }

    class Screen_ { public string Name, Device; public int Value, Min, Max; public bool Soft; public Func<int, bool> Write; }

    /// <summary>Luminosité : écrans externes (DDC/CI) et écran intégré (WMI). Lent, donc jamais sur le fil de l'interface.</summary>
    static class Brightness
    {
        static readonly Dictionary<string, int> pending = new Dictionary<string, int>();
        static readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        // Juste après un changement, beaucoup d'écrans donnent encore l'ancienne valeur.
        static readonly Dictionary<string, (int v, DateTime at)> recent = new Dictionary<string, (int, DateTime)>();
        static readonly Dictionary<string, (uint min, uint cur, uint max)> known = new Dictionary<string, (uint, uint, uint)>();
        /// <summary>Change quand un mode a touché à la luminosité : les curseurs affichés se relisent.</summary>
        public static int Stamp;

        public static Task<List<Screen_>> Read() => Task.Run(async () =>
        {
            var list = new List<Screen_>(); var names = MonitorNames();
            await gate.WaitAsync();
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hm, IntPtr dc, ref RECT r, IntPtr l) =>
                {
                    try { return One(hm); } catch (Exception e) { Log.Write("Luminosité d'un écran", e); return true; } // une erreur ici, appelée par Windows, fermerait le programme
                }, IntPtr.Zero);
                bool One(IntPtr hm)
                {
                    var mi = new MONITORINFOEX { size = Marshal.SizeOf<MONITORINFOEX>() };
                    bool who = GetMonitorInfo(hm, ref mi); string model = who && names.TryGetValue(mi.device, out var nm) && nm != "" ? nm : null; int had = list.Count;
                    if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out var n)) n = 0; var arr = new PHYSICAL_MONITOR[n]; if (n > 0 && !GetPhysicalMonitorsFromHMONITOR(hm, n, arr)) n = 0;
                    for (int i = 0; i < n; i++)
                    {
                        // Un écran occupé peut ne pas répondre du premier coup ; s'il l'a déjà fait, on garde ce qu'il avait dit.
                        uint min = 0, cur = 0, max = 0; bool said = false; var key = mi.device + "|" + i; for (int t = 0; t < 3 && !said; t++) { if (t > 0) Thread.Sleep(60); said = GetMonitorBrightness(arr[i].h, out min, out cur, out max) && max > min; }
                        if (said) known[key] = (min, cur, max); else if (known.TryGetValue(key, out var k)) { (min, cur, max) = k; said = true; }
                        if (said)
                        {
                            int idx = i;
                            list.Add(new Screen_ { Name = Unique(model ?? "Écran " + (list.Count + 1)), Min = (int)min, Max = (int)max, Value = (int)cur, Device = mi.device, Write = v => WriteDdc(hm, idx, v) });
                        }
                    }
                    if (n > 0) DestroyPhysicalMonitors(n, arr); if (!who) return true; var device = mi.device;
                    if (list.Count > had) Shade.Clear(device); // il se règle lui-même
                    else list.Add(new Screen_ { Name = Unique(model ?? "Écran " + (list.Count + 1)), Min = Shade.Least, Max = 100, Value = Shade.Level(device), Device = device, Write = v => Shade.Set(device, v), Soft = model == null });
                    return true;
                    string Unique(string x) { var y = x; for (int k = 2; list.Any(s => s.Name == y); k++) y = $"{x} ({k})"; return y; }
                }
            }
            finally { gate.Release(); }
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (var o in s.Get())
                    {
                        var at = list.Find(x => x.Soft)?.Device; list.RemoveAll(x => x.Soft); list.Insert(0, new Screen_ { Name = "Écran intégré", Device = at, Min = 0, Max = 100, Value = Convert.ToInt32(o["CurrentBrightness"]), Write = WriteWmi });
                    }
            }
            catch (ManagementException) { /* pas d'écran intégré */ }
            catch (COMException) { }
            if (Environment.GetEnvironmentVariable("DOCKS_ECRAN") is string fake) list.Add(new Screen_ { Name = "Écran d'essai", Min = 0, Max = 100, Value = int.Parse(System.IO.File.ReadAllText(fake)), Write = v => { System.IO.File.WriteAllText(fake, v.ToString()); return true; } }); // la machine d'essai n'a pas d'écran réglable
            lock (pending) foreach (var s in list) if (recent.TryGetValue(s.Name, out var r) && (DateTime.Now - r.at).TotalSeconds < 5) s.Value = r.v;
            return list;
        });

        /// <summary>Pendant qu'on fait glisser le curseur, seule la dernière valeur compte.</summary>
        public static async void Set(Screen_ s, int v)
        {
            bool running;
            lock (pending) { running = pending.ContainsKey(s.Name); pending[s.Name] = v; recent[s.Name] = (v, DateTime.Now); }
            if (running) return;
            await gate.WaitAsync();
            try
            {
                int done = -1;
                while (true)
                {
                    int want;
                    lock (pending) { want = pending[s.Name]; if (want == done) { pending.Remove(s.Name); return; } }
                    await Task.Run(() => { for (int i = 0; i < 4 && !s.Write(want); i++) Thread.Sleep(250); });
                    done = want;
                }
            }
            catch (Exception e) { Log.Write("Luminosité", e); lock (pending) pending.Remove(s.Name); }
            finally { gate.Release(); }
        }

        static bool WriteDdc(IntPtr hm, int idx, int v)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out var n) || idx >= n) return false;
            var arr = new PHYSICAL_MONITOR[n];
            if (!GetPhysicalMonitorsFromHMONITOR(hm, n, arr)) return false;
            bool ok = SetMonitorBrightness(arr[idx].h, (uint)v);
            DestroyPhysicalMonitors(n, arr); return ok;
        }
        static bool WriteWmi(int v)
        {
            using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                foreach (ManagementObject o in s.Get()) o.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)v });
            return true;
        }

        /// <summary>Le nom que l'écran donne lui-même (« DELL AW2523HF »), par sortie Windows (« \\.\DISPLAY1 »).</summary>
        static unsafe Dictionary<string, string> MonitorNames()
        {
            var r = new Dictionary<string, string>();
            if (GetDisplayConfigBufferSizes(2, out var np, out var nm) != 0) return r;
            // Structures de Windows : chemin de 72 octets (source : 0, cible : 20), mode de 64 octets.
            var paths = new byte[np * 72]; var modes = new byte[nm * 64];
            fixed (byte* p = paths) fixed (byte* m = modes)
            {
                if (QueryDisplayConfig(2 /*actifs*/, ref np, p, ref nm, m, IntPtr.Zero) != 0) return r;
                byte* src = stackalloc byte[84], dst = stackalloc byte[420];
                for (int i = 0; i < np; i++)
                {
                    Ask(src, 1, 84, p + i * 72); Ask(dst, 2, 420, p + i * 72 + 20);
                    if (DisplayConfigGetDeviceInfo(src) != 0 || DisplayConfigGetDeviceInfo(dst) != 0) continue;
                    var key = new string((char*)(src + 20)); if (!r.ContainsKey(key)) r[key] = new string((char*)(dst + 36)).Trim();
                }
            }
            return r;
            void Ask(byte* b, int type, int size, byte* id)
            {
                for (int i = 0; i < size; i++) b[i] = 0;
                *(int*)b = type; *(int*)(b + 4) = size; *(long*)(b + 8) = *(long*)id; *(int*)(b + 16) = *(int*)(id + 8);
            }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX { public int size; public RECT a, b; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
        [DllImport("user32", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX i);
        [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint f, out uint paths, out uint modes);
        [DllImport("user32")] static extern unsafe int QueryDisplayConfig(uint f, ref uint np, byte* p, ref uint nm, byte* m, IntPtr topology);
        [DllImport("user32")] static extern unsafe int DisplayConfigGetDeviceInfo(byte* b);

        delegate bool MonitorProc(IntPtr h, IntPtr dc, ref RECT r, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct PHYSICAL_MONITOR { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
        [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc p, IntPtr l);
        [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
        [DllImport("dxva2", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint n, [Out] PHYSICAL_MONITOR[] a);
        [DllImport("dxva2", CharSet = CharSet.Unicode)] static extern bool DestroyPhysicalMonitors(uint n, [In] PHYSICAL_MONITOR[] a);
        [DllImport("dxva2")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
        [DllImport("dxva2")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
    }

    /// <summary>Interrupteurs Wi-Fi et Bluetooth.</summary>
    static class Radio
    {
        static async Task<Radios.Radio> Find(Radios.RadioKind k) =>
            (await Radios.Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == k);

        /// <summary>null : ce PC n'a pas cette radio.</summary>
        public static async Task<bool?> Get(Radios.RadioKind k)
        {
            try { var r = await Find(k); return r == null ? (bool?)null : r.State == Radios.RadioState.On; }
            catch (Exception e) { Log.Write("Radio " + k, e); return null; }
        }
        public static async Task<bool> Set(Radios.RadioKind k, bool on)
        {
            try
            {
                if (await Radios.Radio.RequestAccessAsync() != Radios.RadioAccessStatus.Allowed) return false;
                var r = await Find(k);
                return r != null && await r.SetStateAsync(on ? Radios.RadioState.On : Radios.RadioState.Off) == Radios.RadioAccessStatus.Allowed;
            }
            catch (Exception e) { Log.Write("Radio " + k, e); return false; }
        }
    }

    class BtDevice { public string Name, Id; public bool Connected, IsMouse; public int Battery = -1; }

    static class Bluetooth
    {
        public static volatile List<BtDevice> Devices = new List<BtDevice>();
        const string Batt = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2", Container = "System.Devices.ContainerId",
            AepContainer = "System.Devices.Aep.ContainerId", AepConnected = "System.Devices.Aep.IsConnected";

        public static async Task Refresh()
        {
            try
            {
                var found = new Dictionary<string, BtDevice>();
                foreach (var sel in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) })
                    foreach (var d in await DeviceInformation.FindAllAsync(sel, new[] { AepContainer, AepConnected }, DeviceInformationKind.AssociationEndpoint))
                    {
                        var key = Prop(d, AepContainer)?.ToString() ?? d.Id;
                        if (!found.TryGetValue(key, out var b)) found[key] = b = new BtDevice { Name = d.Name, Id = d.Id };
                        b.Connected |= Prop(d, AepConnected) is bool c && c;
                        b.IsMouse = new[] { "mouse", "souris", "ATK", "VXE", "VGN" }.Any(w => b.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
                    }
                if (found.Count > 0)
                    foreach (var d in await DeviceInformation.FindAllAsync("", new[] { Batt, Container }, DeviceInformationKind.Device))
                        if (Prop(d, Batt) is byte pct && Prop(d, Container) is Guid g && found.TryGetValue(g.ToString(), out var b)) b.Battery = pct;
                Devices = found.Values.OrderByDescending(b => b.Connected).ThenBy(b => b.Name).ToList();
            }
            catch (Exception e) { Log.Write("Appareils Bluetooth", e); }
        }
        static object Prop(DeviceInformation d, string k) => d.Properties.TryGetValue(k, out var v) ? v : null;
    }

    static class Net
    {
        public enum Kind { None, Ethernet, Wifi }
        public static Kind Type; public static string Name = ""; public static int Bars; public static bool Internet;

        public static void Refresh()
        {
            try
            {
                var p = NetworkInformation.GetInternetConnectionProfile();
                Type = p == null ? Kind.None : p.IsWlanConnectionProfile ? Kind.Wifi : Kind.Ethernet;
                Name = p?.ProfileName ?? "";
                Bars = p?.GetSignalBars() ?? 0;
                Internet = p?.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
            }
            catch (Exception e) { Log.Write("Réseau", e); }
        }
        public static string Glyph => Type == Kind.None ? "\uF384" : Type == Kind.Ethernet ? "\uE839" : Bars >= 4 ? "\uE701" : Bars == 3 ? "\uE874" : Bars == 2 ? "\uE873" : "\uE872";
        public static string Label => Type == Kind.None ? "Internet : non connecté" : (Type == Kind.Ethernet ? "Ethernet" : "Wi-Fi") + " : " + Name + (Internet ? "" : " (sans internet)");
    }
}
