using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>
    /// Entend le son changer, d'où que ça vienne : la molette d'un casque, une autre application, la fenêtre de Voicemeeter.
    /// Windows prévient lui-même ; Voicemeeter, lui, doit être regardé de temps en temps.
    /// L'écoute a son propre fil : quand Windows tarde à répondre, au démarrage du PC par exemple, le dock ne se fige pas.
    /// Ces objets de Windows ne servent que sur le fil qui les a créés.
    /// </summary>
    static partial class Audio
    {
        /// <summary>Le niveau (0 à 1), s'il est coupé, si c'est un casque, et de quoi le régler.</summary>
        public delegate void Changed(float level, bool cut, bool head, Action<float> set);

        static Guid mine = Guid.NewGuid(); // signe nos propres réglages, pour ne pas les montrer
        static volatile List<Ear> ears = new List<Ear>(); static Dispatcher ui, own; static IMMDeviceEnumerator found; static Changed heard; static Plugs plugs; static DispatcherTimer again, look; static (string bus, float v, bool cut)? vm; static int since; static bool there;
        static Settings S => Settings.Current;

        public static void Listen(Changed say)
        {
            ui = Dispatcher.CurrentDispatcher; heard = say;
            look = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) }; look.Tick += (s, e) => Look(); look.Start();
            var t = new System.Threading.Thread(() =>
            {
                own = Dispatcher.CurrentDispatcher; again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; again.Tick += (s, e) => { again.Stop(); Find(); };
                Try(() => { found = (IMMDeviceEnumerator)new MMDeviceEnumerator(); return found.RegisterEndpointNotificationCallback(plugs = new Plugs()); }, 0); Find(); Dispatcher.Run();
            }) { IsBackground = true, Name = "Son" };
            t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start();
        }

        /// <summary>Le dock règle le son d'un casque.</summary>
        public static bool Head => S.LoudIcon == 1 || S.LoudIcon == 0 && (Voicemeeter.On ? Named(Voicemeeter.Out) : ears.Find(e => e.Default)?.Head == true);
        static bool Named(string name) => IsHead(name, 0) || ears.Exists(e => e.Head && name.StartsWith(e.Name, StringComparison.OrdinalIgnoreCase));
        // Beaucoup de casques se présentent à Windows comme de simples haut-parleurs : leur nom les trahit.
        static readonly string[] heads = { "casque", "écouteur", "headphone", "headset", "earphone", "earbud", "airpods", "buds", "arctis", "hyperx", "blackshark", "barracuda", "kraken", "g pro x", "g733", "g935", "g535", "g432", "astro a", "virtuoso", "corsair void", "corsair hs", "quietcomfort", "wh-1000", "wf-1000", "inzone h", "momentum", "jabra", "maxwell", "beats" };
        static bool IsHead(string name, int form) => form == 3 || form == 5 || heads.Any(w => name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Les sorties branchées, chacune écoutée.</summary>
        static void Find()
        {
            foreach (var e in ears) Try(() => { e.End.UnregisterControlChangeNotify(e); return 0; }, 0);
            var l = new List<Ear>();
            Try(() =>
            {
                string def = null; if (found.GetDefaultAudioEndpoint(Render, 1, out var dd) == 0) dd.GetId(out def); found.EnumAudioEndpoints(Render, 1, out var all); all.GetCount(out var n);
                for (uint i = 0; i < n; i++)
                {
                    all.Item(i, out var d); d.GetId(out var id); d.OpenPropertyStore(0, out var ps); var iid = typeof(IAudioEndpointVolume).GUID; if (d.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0) continue;
                    var e = new Ear { Name = ps.Get(PROPERTYKEY.FriendlyName) ?? "", End = (IAudioEndpointVolume)o, Default = id == def }; e.Head = IsHead(e.Name, ps.GetInt(PROPERTYKEY.AudioForm));
                    e.End.GetMasterVolumeLevelScalar(out e.Level); e.End.GetMute(out e.Cut); e.End.RegisterControlChangeNotify(e); l.Add(e);
                }
                return 0;
            }, 0);
            ears = l;
        }
        static void Say(float v, bool cut, bool head, Action<float> set) => ui.BeginInvoke(new Action(() => Tell(v, cut, head, set)));
        static void Tell(float v, bool cut, bool head, Action<float> set) { if (S.Loud) heard(v, cut, S.LoudIcon == 0 ? head : S.LoudIcon == 1, set); }

        static void Hear(Ear e, float v, bool cut, bool ours)
        {
            bool same = Math.Abs(v - e.Level) < .002f && cut == e.Cut; e.Level = v; e.Cut = cut; if (same || ours || !ears.Contains(e)) return;
            // Avec Voicemeeter, les sorties de Windows sont les siennes, sauf le vrai casque et sa molette.
            if (Voicemeeter.On ? e.Name.IndexOf("VB-Audio", StringComparison.OrdinalIgnoreCase) >= 0 || e.Name.IndexOf("Voicemeeter", StringComparison.OrdinalIgnoreCase) >= 0 : !e.Default) return;
            Say(v, cut, e.Head, x => own.BeginInvoke(new Action(() => Try(() => { e.End.SetMasterVolumeLevelScalar(x, ref mine); if (x > 0) e.End.SetMute(false, ref mine); return 0; }, 0))));
        }
        static void Look()
        {
            if (!Voicemeeter.On) { vm = null; there = false; return; }
            if (!there) { there = true; since = Environment.TickCount; } if (!S.Loud) { vm = null; return; }
            var was = vm; var now = (bus: Voicemeeter.Bus, v: Voicemeeter.Volume, cut: Voicemeeter.Muted); if (!Voicemeeter.On) { vm = null; return; } vm = now;
            // Pas quand il vient de s'ouvrir et reprend ses réglages, ni quand c'est le dock qui le règle.
            if (was == null || was.Value.bus != now.bus || Math.Abs(was.Value.v - now.v) < .004f && was.Value.cut == now.cut || unchecked(Environment.TickCount - since) < 4000 || unchecked(Environment.TickCount - Voicemeeter.Touched) < 900) return;
            Tell(now.v, now.cut, Head, Set);
        }
        /// <summary>Règle le volume, et remet le son s'il était coupé.</summary>
        public static void Set(float v) { Volume = v; if (v > 0 && Muted) Muted = false; }

        /// <summary>Une sortie de Windows, qui prévient sur un fil à elle.</summary>
        class Ear : IAudioEndpointVolumeCallback
        {
            public string Name; public bool Head, Default, Cut; public float Level; public IAudioEndpointVolume End;
            public int OnNotify(IntPtr p)
            {
                if (p == IntPtr.Zero) return 0; bool ours = (Guid)Marshal.PtrToStructure(p, typeof(Guid)) == mine, cut = Marshal.ReadInt32(p, 16) != 0; float v = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(p, 20)), 0);
                own.BeginInvoke(new Action(() => Hear(this, v, cut, ours))); return 0;
            }
        }
        /// <summary>Une sortie branchée, débranchée ou choisie.</summary>
        class Plugs : IMMNotificationClient
        {
            static int Soon() { own.BeginInvoke(new Action(() => { again.Stop(); again.Start(); })); return 0; }
            public int OnDeviceStateChanged(string id, uint state) => Soon(); public int OnDeviceAdded(string id) => Soon(); public int OnDeviceRemoved(string id) => Soon();
            public int OnDefaultDeviceChanged(int flow, int role, string id) => flow == Render && role == 1 ? Soon() : 0; public int OnPropertyValueChanged(string id, PROPERTYKEY key) => 0;
        }

        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }
        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMNotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, uint state);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PROPERTYKEY key);
        }
    }
}
