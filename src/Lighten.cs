using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Docks
{
    /// <summary>Ce que Windows accroche à sa barre, et les applications lancées avec le PC : ce que ça coûte, et de quoi le couper.</summary>
    static class Lighten
    {
        // ------------------------------------------------------------------ Mesure

        /// <summary>Mémoire (octets, comme le Gestionnaire des tâches) et processeur (0 à 1) d'un groupe de programmes.</summary>
        public struct Cost { public int Count; public long Memory; public double Cpu; }

        public class Proc { public long Start; public uint Parent; public string Name; public long Memory; public double Cpu; }
        static Dictionary<uint, Proc> now = new Dictionary<uint, Proc>(); public static Dictionary<uint, Proc> Now => now;
        static Dictionary<uint, (string name, long time)> before = new Dictionary<uint, (string, long)>();
        static readonly Stopwatch clock = Stopwatch.StartNew(); static long measured;

        /// <summary>Relève tous les programmes. Le processeur est la moyenne depuis le relevé précédent. Un seul fil à la fois.</summary>
        public static void Measure()
        {
            var l = new Dictionary<uint, Proc>(); var times = new Dictionary<uint, (string, long)>(); long t = clock.ElapsedTicks; double span = (t - measured) / (double)Stopwatch.Frequency * 1e7 * Environment.ProcessorCount;
            var snap = CreateToolhelp32Snapshot(2, 0); if (snap == new IntPtr(-1)) return;
            try
            {
                var e = new PROCESSENTRY32 { size = Marshal.SizeOf<PROCESSENTRY32>() };
                for (bool ok = Process32First(snap, ref e); ok; ok = Process32Next(snap, ref e))
                {
                    var p = new Proc { Parent = e.parent, Name = e.exe }; l[e.pid] = p;
                    var h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, e.pid); if (h == IntPtr.Zero) continue;
                    try
                    {
                        var m = new MEMORY { cb = Marshal.SizeOf<MEMORY>() };
                        if (K32GetProcessMemoryInfo(h, ref m, m.cb)) p.Memory = (long)m.privateWorkingSet;
                        else { m.cb = 80; if (K32GetProcessMemoryInfo(h, ref m, m.cb)) p.Memory = (long)m.privateUsage; } // Windows plus ancien
                        if (GetProcessTimes(h, out p.Start, out _, out var k, out var u))
                        {
                            times[e.pid] = (e.exe, k + u);
                            if (before.TryGetValue(e.pid, out var b) && b.name == e.exe && span > 0) p.Cpu = Math.Max(0, Math.Min(1, (k + u - b.time) / span));
                        }
                    }
                    finally { CloseHandle(h); }
                }
            }
            finally { CloseHandle(snap); }
            before = times; measured = t; now = l;
        }

        /// <summary>Le coût de ces programmes et de tout ce qu'ils ont lancé.</summary>
        public static Cost Of(params string[] exes)
        {
            var all = now; var kids = all.ToLookup(x => x.Value.Parent, x => x.Key); var done = new HashSet<uint>();
            var todo = new Stack<uint>(all.Where(x => exes.Contains(x.Value.Name, StringComparer.OrdinalIgnoreCase)).Select(x => x.Key)); var c = new Cost();
            while (todo.Count > 0)
            {
                var id = todo.Pop(); if (!done.Add(id) || !all.TryGetValue(id, out var p)) continue;
                c.Count++; c.Memory += p.Memory; c.Cpu += p.Cpu; foreach (var k in kids[id]) if (k != 0) todo.Push(k);
            }
            return c;
        }
        /// <summary>Le coût de ces programmes seuls : l'Explorateur a lancé presque tout le reste.</summary>
        public static Cost Only(params string[] exes)
        {
            var l = now.Values.Where(p => exes.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).ToList();
            return new Cost { Count = l.Count, Memory = l.Sum(p => p.Memory), Cpu = l.Sum(p => p.Cpu) };
        }
        public static string Say(Cost c) => c.Count == 0 ? "Ne tourne pas" : $"{Math.Round(c.Memory / 1048576.0)} Mo · {(c.Cpu * 100).ToString("0.0")} % du processeur";

        // ------------------------------------------------------------------ Réglages de la barre

        const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", Search = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
        public static bool Widgets => Read(Advanced, "TaskbarDa") != 0;
        public static bool Highlights => Read(Search, "IsDynamicSearchBoxEnabled") != 0;
        /// <summary>Faux si Windows garde ce réglage pour lui : il faut alors passer par ses Paramètres.</summary>
        public static bool SetWidgets(bool on) => Write(Advanced, "TaskbarDa", on);
        public static bool SetHighlights(bool on) => Write(Search, "IsDynamicSearchBoxEnabled", on);

        static int Read(string key, string name) { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k?.GetValue(name) is int v ? v : 1; }
        static bool Write(string key, string name, bool on)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, on ? 1 : 0, RegistryValueKind.DWord); }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException || e is IOException) { Log.Write("Réglage protégé par Windows : " + name, e); return false; }
            Native.SendMessageTimeout(new IntPtr(0xffff), 0x1A /*WM_SETTINGCHANGE*/, IntPtr.Zero, "TraySettings", 2, 200, out _);
            return (Read(key, name) != 0) == on;
        }

        // ------------------------------------------------------------------ Démarrage

        /// <summary>Application lancée avec Windows par la session de l'utilisateur (les autres demandent les droits d'administrateur).</summary>
        public class Startup { public string Name, Exe, List, Value; public bool On; }

        const string Current = @"Software\Microsoft\Windows\CurrentVersion\", Approved = Current + @"Explorer\StartupApproved\";

        public static List<Startup> Startups()
        {
            var l = new List<Startup>();
            using (var k = Registry.CurrentUser.OpenSubKey(Current + "Run"))
                foreach (var n in k?.GetValueNames() ?? new string[0])
                    if (n != "" && n != "Docks") l.Add(Make(n, Program(k.GetValue(n) as string), "Run", n));
            try
            {
                foreach (var f in new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Startup)).GetFiles().Where(f => f.Name != "desktop.ini"))
                    l.Add(Make(Path.GetFileNameWithoutExtension(f.Name), Path.GetFileNameWithoutExtension(f.Name) + ".exe", "StartupFolder", f.Name));
            }
            catch (Exception e) { Log.Write("Dossier de démarrage", e); }
            return l.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static Startup Make(string name, string exe, string list, string value)
        {
            var s = new Startup { Name = name, Exe = exe, List = list, Value = value, On = true };
            using (var k = Registry.CurrentUser.OpenSubKey(Approved + list)) if (k?.GetValue(value) is byte[] b && b.Length > 0) s.On = (b[0] & 1) == 0; // impair : coupée
            return s;
        }
        /// <summary>Même écriture que le Gestionnaire des tâches : rien n'est supprimé, on peut toujours la remettre.</summary>
        public static void Set(Startup s, bool on)
        {
            var b = new byte[12]; b[0] = (byte)(on ? 2 : 3); if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(b, 4);
            using (var k = Registry.CurrentUser.CreateSubKey(Approved + s.List)) k.SetValue(s.Value, b, RegistryValueKind.Binary);
            s.On = on;
        }
        /// <summary>Le programme que lance une commande ; Discord et d'autres passent par leur « Update.exe --processStart X.exe ».</summary>
        public static string Program(string command)
        {
            command = Environment.ExpandEnvironmentVariables(command ?? "").Trim(); if (command == "") return "";
            var m = System.Text.RegularExpressions.Regex.Match(command, "--processStart[= ]+\"?([^\"\\s]+\\.exe)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value;
            m = System.Text.RegularExpressions.Regex.Match(command, "^\"([^\"]+)\"|^(.+?\\.exe)(?=\\s|$)|^(\\S+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var p = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value; return p.Substring(p.LastIndexOfAny(new[] { '\\', '/' }) + 1);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32 { public int size; public uint usage, pid; public IntPtr heap; public uint module, threads, parent; public int pri; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORY { public int cb; public uint faults; public UIntPtr peak, workingSet, a, b, c, d, pagefile, peakPagefile, privateUsage, privateWorkingSet; public ulong sharedCommit; }
        [DllImport("kernel32")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool Process32First(IntPtr h, ref PROCESSENTRY32 e);
        [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Process32Next(IntPtr h, ref PROCESSENTRY32 e);
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32")] static extern bool K32GetProcessMemoryInfo(IntPtr h, ref MEMORY m, int size);
        [DllImport("kernel32")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
    }
}
