using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Docks
{
    /// <summary>Processeur, carte graphique et mémoire, relevés toutes les deux secondes (une minute et demie d'historique).</summary>
    static class Perf
    {
        public const int Keep = 45;
        public static volatile float[] Cpu = new float[0], Gpu = new float[0], Ram = new float[0]; // de 0 à 1
        public static int GpuTemp = -1; public static double RamUsed, RamTotal; // Go
        public static int Version;

        static long idle0, total0; static int busy;
        static IntPtr query, counter; static bool gpuReady;

        public static void Sample()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            Task.Run(() =>
            {
                try
                {
                    var c = ReadCpu(); if (c >= 0) Cpu = Push(Cpu, c);
                    if (ReadRam()) Ram = Push(Ram, (float)(RamUsed / RamTotal));
                    var g = ReadGpu(); if (g >= 0) Gpu = Push(Gpu, g);
                    Version++;
                }
                catch (Exception e) { Log.Write("Performances", e); }
                finally { Interlocked.Exchange(ref busy, 0); }
            });
        }
        public static bool ReadRam()
        {
            const double Go = 1 << 30; var m = new MEMORYSTATUSEX { len = 64 }; if (!GlobalMemoryStatusEx(ref m)) return false;
            RamTotal = m.total / Go; RamUsed = (m.total - m.avail) / Go; return true;
        }
        static float[] Push(float[] a, float v) => a.Skip(Math.Max(0, a.Length - Keep + 1)).Concat(new[] { Math.Max(0, Math.Min(1, v)) }).ToArray();

        static float ReadCpu()
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user)) return -1;
            long total = kernel + user, di = idle - idle0, dt = total - total0; bool first = total0 == 0;
            idle0 = idle; total0 = total;
            return first || dt <= 0 ? -1 : 1 - (float)di / dt;
        }

        /// <summary>Comme le Gestionnaire des tâches : l'usage du moteur graphique le plus chargé. -1 si le PC ne le donne pas.</summary>
        static unsafe float ReadGpu()
        {
            if (!gpuReady)
            {
                gpuReady = true;
                if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0 || PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter) != 0) counter = IntPtr.Zero;
            }
            if (counter == IntPtr.Zero || PdhCollectQueryData(query) != 0) return -1;
            int size = 0;
            if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out var n, null) != 0x800007D2 || size == 0) return -1;
            var buf = new byte[size]; var engines = new Dictionary<string, double>();
            fixed (byte* p = buf)
            {
                if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out n, p) != 0) return -1;
                for (int i = 0; i < n; i++)
                {
                    // Chaque élément : nom (pointeur), état, valeur. Nom : pid_123_luid_0x…_0x…_phys_0_eng_0_engtype_3D
                    byte* it = p + i * 24;
                    if (*(uint*)(it + 8) > 1) continue;
                    var name = Marshal.PtrToStringUni(*(IntPtr*)it); int at = name.IndexOf("luid_", StringComparison.Ordinal);
                    if (at < 0) continue;
                    name = name.Substring(at); engines.TryGetValue(name, out var sum); engines[name] = sum + *(double*)(it + 16);
                }
            }
            if (engines.Count == 0) return -1;
            GpuTemp = engines.Keys.Select(k => string.Join("_", k.Split('_').Take(3))).Distinct().Select(Temperature).DefaultIfEmpty(-1).Max();
            return (float)(engines.Values.Max() / 100);
        }

        static IntPtr own, ownCounter;
        /// <summary>Ce que le dock demande lui-même à la carte graphique pour dessiner, de 0 à 1, depuis l'appel d'avant. -1 si le PC ne le dit pas.</summary>
        public static unsafe float Mine()
        {
            if (own == IntPtr.Zero && (PdhOpenQuery(null, IntPtr.Zero, out own) != 0 || PdhAddEnglishCounter(own, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out ownCounter) != 0)) ownCounter = IntPtr.Zero;
            if (ownCounter == IntPtr.Zero || PdhCollectQueryData(own) != 0) return -1; int size = 0; if (PdhGetFormattedCounterArray(ownCounter, 0x200, ref size, out var n, null) != 0x800007D2 || size == 0) return -1;
            string me; using (var p = System.Diagnostics.Process.GetCurrentProcess()) me = "pid_" + p.Id + "_"; double most = -1; var buf = new byte[size];
            fixed (byte* p = buf)
            {
                if (PdhGetFormattedCounterArray(ownCounter, 0x200, ref size, out n, p) != 0) return -1;
                for (int i = 0; i < n; i++) { byte* it = p + i * 24; if (*(uint*)(it + 8) > 1) continue; var name = Marshal.PtrToStringUni(*(IntPtr*)it); if (name.StartsWith(me) && name.EndsWith("engtype_3D")) most = Math.Max(most, *(double*)(it + 16)); }
            }
            return (float)(most / 100);
        }

        /// <summary>Température donnée par le pilote, la même que dans le Gestionnaire des tâches. -1 si inconnue.</summary>
        static int Temperature(string luid)
        {
            var p = luid.Split('_'); if (p.Length < 3) return -1;
            var o = new OPENADAPTER();
            if (!uint.TryParse(p[1].Substring(2), NumberStyles.HexNumber, null, out var high) || !uint.TryParse(p[2].Substring(2), NumberStyles.HexNumber, null, out o.low)) return -1;
            o.high = (int)high;
            if (D3DKMTOpenAdapterFromLuid(ref o) != 0) return -1;
            var mem = Marshal.AllocHGlobal(64);
            try
            {
                for (int i = 0; i < 64; i += 8) Marshal.WriteInt64(mem, i, 0);
                var q = new QUERYADAPTER { adapter = o.adapter, type = 62 /*ADAPTERPERFDATA*/, data = mem, size = 64 };
                if (D3DKMTQueryAdapterInfo(ref q) != 0) return -1;
                int t = (int)Math.Round(Marshal.ReadInt32(mem, 56) / 10.0);
                return t > 0 && t < 130 ? t : -1;
            }
            finally { Marshal.FreeHGlobal(mem); D3DKMTCloseAdapter(ref o.adapter); }
        }

        [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public uint len, load; public ulong total, avail, a, b, c, d, e; }
        [StructLayout(LayoutKind.Sequential)] struct OPENADAPTER { public uint low; public int high; public uint adapter; }
        [StructLayout(LayoutKind.Sequential)] struct QUERYADAPTER { public uint adapter; public int type; public IntPtr data; public uint size; }
        [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("gdi32")] static extern int D3DKMTOpenAdapterFromLuid(ref OPENADAPTER o);
        [DllImport("gdi32")] static extern int D3DKMTQueryAdapterInfo(ref QUERYADAPTER q);
        [DllImport("gdi32")] static extern int D3DKMTCloseAdapter(ref uint a);
        [DllImport("pdh", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string src, IntPtr user, out IntPtr q);
        [DllImport("pdh", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
        [DllImport("pdh")] static extern uint PdhCollectQueryData(IntPtr q);
        [DllImport("pdh", EntryPoint = "PdhGetFormattedCounterArrayW")] static extern unsafe uint PdhGetFormattedCounterArray(IntPtr c, uint fmt, ref int size, out int n, byte* buf);
    }
}
