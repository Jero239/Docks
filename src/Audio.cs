using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Docks
{
    class AudioDevice { public string Id, Name, Glyph; public bool Default; }
    class AppSound { public string Exe; public float Volume; public bool Muted; }

    /// <summary>Volume, sourdine et choix de la sortie, via l'API Core Audio de Windows.</summary>
    static partial class Audio
    {
        const int Render = 0, Capture = 1;
        static readonly IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();

        static IAudioEndpointVolume Endpoint(int flow)
        {
            if (devices.GetDefaultAudioEndpoint(flow, 1, out var d) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return d.Activate(ref iid, 23, IntPtr.Zero, out var o) == 0 ? (IAudioEndpointVolume)o : null;
        }

        /// <summary>La sortie du moment, ou le micro du moment.</summary>
        public static string DefaultId(bool mic = false) => Try(() => { if (devices.GetDefaultAudioEndpoint(mic ? Capture : Render, 1, out var d) != 0) return null; d.GetId(out var id); return id; }, null);
        /// <summary>Un IAudioClient neuf sur la sortie (ou le micro) du moment, pour l'enregistrement de l'écran ; zéro s'il n'y en a pas. À libérer.</summary>
        public static IntPtr Client(bool mic = false)
        {
            if (((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(mic ? Capture : Render, 1, out var d) != 0) return IntPtr.Zero;
            var iid = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"); if (d.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0) return IntPtr.Zero;
            var p = Marshal.GetIUnknownForObject(o); try { return Marshal.QueryInterface(p, ref iid, out var r) == 0 ? r : IntPtr.Zero; } finally { Marshal.Release(p); }
        }

        static T Try<T>(Func<T> f, T def) { try { return f(); } catch (Exception e) when (e is COMException || e is NullReferenceException) { return def; } }

        /// <summary>0 à 1, ou -1 s'il n'y a pas de sortie audio. Si Voicemeeter est ouvert, tout ceci agit sur lui.</summary>
        public static float Volume
        {
            get => Voicemeeter.On ? Voicemeeter.Volume : Try(() => { Endpoint(Render).GetMasterVolumeLevelScalar(out var v); return v; }, -1f);
            set => Try(() => { if (Voicemeeter.On) { Voicemeeter.Volume = value; return 0; } var e = Endpoint(Render); e.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, value)), ref mine); return 0; }, 0);
        }
        public static bool Muted
        {
            get => Voicemeeter.On ? Voicemeeter.Muted : Try(() => { Endpoint(Render).GetMute(out var m); return m; }, false);
            set => Try(() => { if (Voicemeeter.On) { Voicemeeter.Muted = value; return 0; } Endpoint(Render).SetMute(value, ref mine); return 0; }, 0);
        }
        public static bool HasMic => Voicemeeter.On && Voicemeeter.HasMic || Try(() => Endpoint(Capture) != null, false);
        public static bool MicMuted
        {
            get => Voicemeeter.On && Voicemeeter.HasMic ? Voicemeeter.MicMuted : Try(() => { Endpoint(Capture).GetMute(out var m); return m; }, false);
            set => Try(() => { if (Voicemeeter.On && Voicemeeter.HasMic) { Voicemeeter.MicMuted = value; return 0; } var g = Guid.Empty; Endpoint(Capture).SetMute(value, ref g); return 0; }, 0);
        }

        /// <summary>Les sorties que le curseur peut régler : celles de Voicemeeter s'il est ouvert, sinon celles de Windows.</summary>
        public static List<AudioDevice> Outputs() => Voicemeeter.On ? Voicemeeter.Outs() : Devices();
        public static void SetOutput(string id) { if (Voicemeeter.On) Voicemeeter.ChooseOut(id); else SetDevice(id); }

        /// <summary>Les sorties de Windows.</summary>
        public static List<AudioDevice> Devices()
        {
            var list = new List<AudioDevice>();
            return Try(() =>
            {
                string def = null;
                if (devices.GetDefaultAudioEndpoint(Render, 1, out var dd) == 0) dd.GetId(out def);
                devices.EnumAudioEndpoints(Render, 1, out var col);
                col.GetCount(out var n);
                for (uint i = 0; i < n; i++)
                {
                    col.Item(i, out var d); d.GetId(out var id);
                    d.OpenPropertyStore(0, out var ps); int form = ps.GetInt(PROPERTYKEY.AudioForm);
                    var full = ps.Get(PROPERTYKEY.FriendlyName) ?? "Sortie audio";
                    list.Add(new AudioDevice { Id = id, Name = full, Default = id == def,
                        Glyph = form == 9 ? "\uE7F4" : IsHead(full, form) ? "\uE7F6" : "\uE7F5" });
                }
                var names = list.ConvertAll(x => ShortName(x.Name));
                for (int i = 0; i < list.Count; i++) if (names.FindAll(x => x == names[i]).Count == 1) list[i].Name = names[i];
                return list;
            }, list);
        }

        /// <summary>« Haut-parleurs (Casque X) » devient « Casque X » ; « Écran Y (Carte graphique) » devient « Écran Y ».</summary>
        public static string ShortName(string s)
        {
            int a = s.IndexOf(" ("), b = s.LastIndexOf(')'); if (a <= 0 || b < a + 3) return s;
            string head = s.Substring(0, a), tail = System.Text.RegularExpressions.Regex.Replace(s.Substring(a + 2, b - a - 2), @"^\d+- ", "");
            foreach (var g in new[] { "haut-parleur", "écouteur", "casque", "speaker", "headphone", "headset", "earphone" })
                if (head.StartsWith(g, StringComparison.OrdinalIgnoreCase)) return tail;
            return head;
        }

        // ---- Volume de chaque application, sur la sortie en cours
        static readonly Dictionary<uint, string> exes = new Dictionary<uint, string>();
        static List<(string exe, ISimpleAudioVolume v)> Sessions()
        {
            var list = new List<(string, ISimpleAudioVolume)>();
            return Try(() =>
            {
                if (devices.GetDefaultAudioEndpoint(Render, 1, out var d) != 0) return list;
                var iid = typeof(IAudioSessionManager2).GUID;
                if (d.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0) return list;
                ((IAudioSessionManager2)o).GetSessionEnumerator(out var en); en.GetCount(out var n);
                for (int i = 0; i < n; i++)
                {
                    en.GetSession(i, out var s); s.GetState(out var state);
                    if (state == 2 /*terminée*/ || s.IsSystemSoundsSession() == 0) continue;
                    s.GetProcessId(out var pid); if (pid == 0) continue;
                    if (!exes.TryGetValue(pid, out var exe)) exes[pid] = exe = Running.ExeOf(pid);
                    if (exe != null) list.Add((exe, (ISimpleAudioVolume)s));
                }
                return list;
            }, list);
        }
        /// <summary>Un numéro de processus peut resservir : les chemins ne sont gardés que le temps d'une ouverture du panneau.</summary>
        public static void ForgetApps() => exes.Clear();
        /// <summary>Un fichier « programme;volume;coupé » à la place des vraies applications, pour les essais.</summary>
        static readonly string Fake = Environment.GetEnvironmentVariable("DOCKS_APPLIS");
        public static List<AppSound> Apps()
        {
            var r = new List<AppSound>(); if (Fake != null) { foreach (var l in System.IO.File.ReadAllLines(Fake)) { var p = l.Split(';'); if (p.Length == 3) r.Add(new AppSound { Exe = p[0], Volume = float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), Muted = p[2] == "1" }); } return r; }
            foreach (var (exe, v) in Sessions())
                if (!r.Exists(a => a.Exe == exe)) Try(() => { v.GetMasterVolume(out var x); v.GetMute(out var m); r.Add(new AppSound { Exe = exe, Volume = x, Muted = m }); return 0; }, 0);
            r.Sort((a, b) => string.Compare(System.IO.Path.GetFileName(a.Exe), System.IO.Path.GetFileName(b.Exe), StringComparison.OrdinalIgnoreCase));
            return r;
        }
        public static void SetApp(string exe, float volume, bool muted)
        {
            if (Fake != null) { System.IO.File.WriteAllLines(Fake, Apps().ConvertAll(a => a.Exe == exe ? FormattableString.Invariant($"{exe};{volume:0.##};{(muted ? 1 : 0)}") : FormattableString.Invariant($"{a.Exe};{a.Volume};{(a.Muted ? 1 : 0)}"))); return; }
            var g = Guid.Empty;
            foreach (var (e, v) in Sessions()) if (e == exe) Try(() => { v.SetMasterVolume(Math.Max(0, Math.Min(1, volume)), ref g); v.SetMute(muted, ref g); return 0; }, 0);
        }

        public static void SetDevice(string id)
        {
            try
            {
                var p = (IPolicyConfig)new PolicyConfigClient();
                for (int role = 0; role < 3; role++) p.SetDefaultEndpoint(id, role);
            }
            catch (Exception e) { Log.Write("Changement de sortie audio", e); }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfigClient { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, uint state, out IMMDeviceCollection c);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient c);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection { void GetCount(out uint n); void Item(uint i, out IMMDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            void OpenPropertyStore(int access, out IPropertyStore s);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            void RegisterControlChangeNotify(IAudioEndpointVolumeCallback c); void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback c);
            void GetChannelCount(out int n);
            void SetMasterVolumeLevel(float db, ref Guid ctx);
            void SetMasterVolumeLevelScalar(float v, ref Guid ctx);
            void GetMasterVolumeLevel(out float db);
            void GetMasterVolumeLevelScalar(out float v);
            void SetChannelVolumeLevel(uint c, float db, ref Guid ctx);
            void SetChannelVolumeLevelScalar(uint c, float v, ref Guid ctx);
            void GetChannelVolumeLevel(uint c, out float db);
            void GetChannelVolumeLevelScalar(uint c, out float v);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2 { void _0(); void _1(); void GetSessionEnumerator(out IAudioSessionEnumerator e); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.Interface)] out IAudioSessionControl2 s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            void GetState(out int s); void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
            [PreserveSig] int GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleAudioVolume
        {
            void SetMasterVolume(float v, ref Guid ctx); void GetMasterVolume(out float v);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void _0(); void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9();
            void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }
    }
}
