using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Docks
{
    class AudioDevice { public string Id, Name; public bool Default; }

    /// <summary>Volume, sourdine et choix de la sortie, via l'API Core Audio de Windows.</summary>
    static class Audio
    {
        const int Render = 0, Capture = 1;
        static readonly IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();

        static IAudioEndpointVolume Endpoint(int flow)
        {
            if (devices.GetDefaultAudioEndpoint(flow, 1, out var d) != 0) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return d.Activate(ref iid, 23, IntPtr.Zero, out var o) == 0 ? (IAudioEndpointVolume)o : null;
        }

        static T Try<T>(Func<T> f, T def) { try { return f(); } catch (Exception e) when (e is COMException || e is NullReferenceException) { return def; } }

        /// <summary>0 à 1, ou -1 s'il n'y a pas de sortie audio.</summary>
        public static float Volume
        {
            get => Try(() => { Endpoint(Render).GetMasterVolumeLevelScalar(out var v); return v; }, -1f);
            set => Try(() => { var e = Endpoint(Render); var g = Guid.Empty; e.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(1, value)), ref g); return 0; }, 0);
        }
        public static bool Muted
        {
            get => Try(() => { Endpoint(Render).GetMute(out var m); return m; }, false);
            set => Try(() => { var g = Guid.Empty; Endpoint(Render).SetMute(value, ref g); return 0; }, 0);
        }
        public static bool HasMic => Try(() => Endpoint(Capture) != null, false);
        public static bool MicMuted
        {
            get => Try(() => { Endpoint(Capture).GetMute(out var m); return m; }, false);
            set => Try(() => { var g = Guid.Empty; Endpoint(Capture).SetMute(value, ref g); return 0; }, 0);
        }

        public static List<AudioDevice> Outputs()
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
                    d.OpenPropertyStore(0, out var ps);
                    list.Add(new AudioDevice { Id = id, Name = ps.Get(PROPERTYKEY.FriendlyName) ?? "Sortie audio", Default = id == def });
                }
                return list;
            }, list);
        }

        public static void SetOutput(string id)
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
            void RegisterControlChangeNotify(IntPtr p); void UnregisterControlChangeNotify(IntPtr p);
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
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void _0(); void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9();
            void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }
    }
}
