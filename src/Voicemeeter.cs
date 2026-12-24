using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Docks
{
    /// <summary>
    /// Avec Voicemeeter, le volume de Windows ne règle plus rien : c'est lui qui envoie le son au casque et le micro aux applications.
    /// Le dock agit alors sur ses sorties (A1, A2…) et sur ses entrées, par la bibliothèque qu'il installe avec lui.
    /// </summary>
    static class Voicemeeter
    {
        static Settings S => Settings.Current;
        /// <summary>Installé sur ce PC.</summary>
        public static bool Installed { get; private set; }
        /// <summary>Ouvert en ce moment, et le dock le pilote.</summary>
        public static bool On => S.Voicemeeter && running;
        static volatile bool running; static bool busy, logged; static DateTime next; static int kind;

        /// <summary>Ses sorties réelles, puis ses entrées de micro.</summary>
        static int Buses => kind == 1 ? 1 : kind == 2 ? 3 : 5;
        static int Mics => kind == 1 ? 2 : kind == 2 ? 3 : 5;

        /// <summary>Cherche s'il est ouvert, sur un autre fil et de temps en temps seulement : la première connexion peut prendre un moment.</summary>
        public static void Watch()
        {
            if (busy || DateTime.Now < next) return; busy = true;
            Task.Run(() =>
            {
                try
                {
                    if (!logged && !Join()) { next = DateTime.Now.AddSeconds(60); return; }
                    bool open = VBVMR_GetVoicemeeterType(out int t) == 0 && t > 0; if (open) { kind = (t - 1) % 3 + 1; if (!running) { VBVMR_IsParametersDirty(); Ready(); } }
                    running = open; next = DateTime.Now.AddSeconds(open ? 2 : 4);
                }
                catch (Exception e) { running = false; next = DateTime.MaxValue; Log.Write("Voicemeeter", e); }
                finally { busy = false; }
            });
        }
        /// <summary>Juste après la connexion, il ne donne pas encore ses réglages.</summary>
        static void Ready() { for (int i = 0; i < 20 && VBVMR_GetParameterFloat("Strip[0].Mute", out _) != 0; i++) { System.Threading.Thread.Sleep(50); VBVMR_IsParametersDirty(); } }
        static bool Join()
        {
            var dir = Environment.GetEnvironmentVariable("DOCKS_VOICEMEETER"); // un faux, pour les essais
            if (dir == null)
                using (var m = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)) using (var k = m.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\VB:Voicemeeter {17359A74-1236-5467}"))
                    if (k?.GetValue("UninstallString") is string s && s.Trim('"', ' ') is var p && p != "") dir = Path.GetDirectoryName(p);
            var dll = dir == null ? null : Path.Combine(dir, "VoicemeeterRemote64.dll"); if (dll == null || !File.Exists(dll)) return false;
            if (LoadLibrary(dll) == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(); // les appels ci-dessous la retrouvent par son nom
            Installed = true; int r = VBVMR_Login(); if (r < 0 && r != -2) throw new InvalidOperationException("Connexion refusée (" + r + ")"); return logged = true;
        }
        /// <summary>À la fermeture du dock.</summary>
        public static void Leave() { if (!logged) return; logged = running = false; next = DateTime.MaxValue; try { VBVMR_Logout(); } catch (Exception e) { Log.Write("Voicemeeter", e); } }

        // ---- Lire et écrire

        // Il met un instant à appliquer un réglage : d'ici là, c'est la valeur demandée qui compte.
        static readonly Dictionary<string, (float value, int at)> asked = new Dictionary<string, (float, int)>(); static readonly object gate = new object();
        static float Get(string name)
        {
            lock (gate)
            {
                if (asked.TryGetValue(name, out var a)) { if (unchecked(Environment.TickCount - a.at) < 400) return a.value; asked.Remove(name); }
                VBVMR_IsParametersDirty(); if (VBVMR_GetParameterFloat(name, out var v) == 0) return v; running = false; return 0;
            }
        }
        /// <summary>Le dernier moment où le dock l'a réglé.</summary>
        public static int Touched { get; private set; }
        static void Set(string name, float v) { Touched = Environment.TickCount; lock (gate) { asked[name] = (v, Environment.TickCount); if (VBVMR_SetParameterFloat(name, v) != 0) running = false; } }
        static string Text(string name) { var s = new StringBuilder(512); lock (gate) return VBVMR_GetParameterStringW(name, s) == 0 ? s.ToString().Trim() : ""; }

        // Le curseur suit l'oreille, comme celui de Windows : à moitié, 10 dB de moins. En haut : 0 dB, ou plus si c'était déjà réglé plus fort.
        static readonly Dictionary<string, float> top = new Dictionary<string, float>();
        static float Level(string who)
        {
            float db = Get(who + ".Gain"); if (db > 0) { top[who] = db; return 1; } if (db > -.05f) { top.Remove(who); return 1; }
            return db <= -59 ? 0 : (float)Math.Pow(10, db / 33.2);
        }
        static void Level(string who, float v)
        {
            v = Math.Max(0, Math.Min(1, v)); float db = v >= .999f ? top.TryGetValue(who, out var t) ? t : 0 : v < .0165f ? -60 : (float)(33.2 * Math.Log10(v));
            Set(who + ".Gain", (float)Math.Round(db, 1));
        }
        static bool Cut(string who) => Get(who + ".Mute") > .5f;
        static void Cut(string who, bool on) => Set(who + ".Mute", on ? 1 : 0);

        // ---- La sortie et le micro que règle le dock

        static List<AudioDevice> List(string kindOf, int count, string letter, string glyph, int chosen)
        {
            var l = new List<AudioDevice>();
            for (int i = 0; i < count; i++)
            {
                string who = kindOf + "[" + i + "]", device = Text(who + ".device.name"), label = Text(who + ".Label"); if (device == "") continue;
                var name = label != "" ? label : Audio.ShortName(device); l.Add(new AudioDevice { Id = i.ToString(), Name = letter == null ? name : letter + (kind == 1 ? "" : (i + 1).ToString()) + "  ·  " + name, Glyph = glyph });
            }
            var def = l.Find(d => d.Id == chosen.ToString()) ?? (l.Count > 0 ? l[0] : null); if (def != null) def.Default = true; return l;
        }
        public static List<AudioDevice> Outs() => List("Bus", Buses, "A", "\uE7F5", S.VmOut);
        public static List<AudioDevice> Ins() => List("Strip", Mics, null, "\uE720", S.VmMic);
        public static void ChooseOut(string id) { S.VmOut = int.Parse(id); Settings.Save(); seen = default; }
        public static void ChooseMic(string id) { S.VmMic = int.Parse(id); Settings.Save(); seen = default; }

        // Les noms des appareils changent rarement : inutile de tout relire à chaque pas du curseur.
        static (int at, string bus, string mic) seen;
        static (int at, string bus, string mic) Who()
        {
            if (seen.bus != null && unchecked(Environment.TickCount - seen.at) < 3000) return seen;
            string One(List<AudioDevice> l, string kindOf) => l.Find(d => d.Default) is AudioDevice d0 ? kindOf + "[" + d0.Id + "]" : null;
            return seen = (Environment.TickCount, One(Outs(), "Bus") ?? "Bus[0]", One(Ins(), "Strip"));
        }
        public static float Volume { get => Level(Who().bus); set => Level(Who().bus, value); }
        public static bool Muted { get => Cut(Who().bus); set => Cut(Who().bus, value); }
        /// <summary>La sortie que règle le dock, et le nom de l'appareil branché dessus suivi de celui qu'on lui a donné.</summary>
        public static string Bus => Who().bus;
        public static string Out => Text(Who().bus + ".device.name") + " " + Text(Who().bus + ".Label");
        public static bool HasMic => Who().mic != null;
        public static float Mic { get => HasMic ? Level(Who().mic) : 0; set { if (HasMic) Level(Who().mic, value); } }
        public static bool MicMuted { get => HasMic && Cut(Who().mic); set { if (HasMic) Cut(Who().mic, value); } }

        const string Dll = "VoicemeeterRemote64.dll";
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
        [DllImport(Dll)] static extern int VBVMR_Login();
        [DllImport(Dll)] static extern int VBVMR_Logout();
        [DllImport(Dll)] static extern int VBVMR_GetVoicemeeterType(out int type);
        [DllImport(Dll)] static extern int VBVMR_IsParametersDirty();
        [DllImport(Dll, CharSet = CharSet.Ansi)] static extern int VBVMR_GetParameterFloat(string name, out float value);
        [DllImport(Dll, CharSet = CharSet.Ansi)] static extern int VBVMR_SetParameterFloat(string name, float value);
        [DllImport(Dll)] static extern int VBVMR_GetParameterStringW([MarshalAs(UnmanagedType.LPStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder value);
    }
}
