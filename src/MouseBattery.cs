using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Docks
{
    /// <summary>
    /// Batterie des souris ATK / VXE, lue directement sur le récepteur USB (ou le câble), sans logiciel ATK.
    /// Deux langages selon le modèle :
    /// - ancien (« Compx ») : rapport 0x08 de 17 octets, commande 0x04 ; % à l'octet 6, charge à l'octet 7, mV aux octets 8-9 ;
    /// - nouveau (A9 Pro Max 2.0, dongles 8K et NANO) : page FF05, trame 0x72 de 64 octets, commande 0x07 ;
    ///   % à l'octet 7, mV aux octets 8-9 (octet faible d'abord).
    /// </summary>
    static class MouseBattery
    {
        public static int Percent = -1;      // -1 : jamais lu
        public static bool Charging, Online;
        public static int Millivolts;
        public static string Name = "Souris";
        /// <summary>Dernier échange avec chaque récepteur, pour le diagnostic.</summary>
        public static string Trace = "";
        public static event Action Changed;

        static readonly AutoResetEvent wake = new AutoResetEvent(false);

        public static void Start()
        {
            new Thread(() =>
            {
                while (true)
                {
                    try { Poll(); } catch (Exception e) { Log.Write("Batterie souris", e); }
                    Changed?.Invoke();
                    wake.WaitOne(Online ? 60_000 : 15_000);
                }
            }) { IsBackground = true, Name = "Souris" }.Start();
        }
        public static void Refresh() => wake.Set();

        public static void PollOnce() => Poll();

        static void Poll()
        {
            var trace = new StringBuilder();
            try
            {
                foreach (var d in Enumerate())
                {
                    if (!d.IsBatteryInterface) continue;
                    trace.Append($"\r\n  {d.Vid:X4}:{d.Pid:X4} {d.UsagePage:X4} : ");
                    var r = Query(d, trace);
                    if (r == null) continue;
                    if (d.IsNew) { Percent = r[7]; Millivolts = r[8] | r[9] << 8; Charging = d.IsCable; }
                    else { Percent = r[6]; Millivolts = r[8] << 8 | r[9]; Charging = r[7] != 0; }
                    Online = true; Name = d.IsCable && !string.IsNullOrWhiteSpace(d.Product) ? d.Product : "Souris ATK";
                    return;
                }
            }
            finally { Trace = trace.Length > 0 ? trace.ToString() : "aucun récepteur ATK trouvé"; }
            // Pas de réponse : souris endormie ou éteinte. On garde la dernière valeur, affichée en grisé.
            Online = false;
            var bt = Bluetooth.Devices;
            foreach (var b in bt)
                if (b.Battery >= 0 && b.IsMouse) { Percent = b.Battery; Online = b.Connected; Charging = false; Millivolts = 0; Name = b.Name; }
        }

        /// <summary>La question « quelle batterie ? », dans l'un des deux langages.</summary>
        public static byte[] BuildQuery(bool isNew)
        {
            int sum = 0;
            if (isNew)
            {
                var n = new byte[64]; new byte[] { 0x08, 0, 0x72, 0x02, 0x00, 0x01, 0x07, 0x01 }.CopyTo(n, 0);
                for (int i = 2; i < n.Length; i++) sum += n[i];
                n[1] = (byte)sum;
                return n;
            }
            var q = new byte[17]; q[0] = 8; q[1] = 4;
            for (int i = 0; i < 16; i++) sum += q[i];
            q[16] = (byte)(0x55 - sum);
            return q;
        }

        /// <summary>Une réponse valide reprend la commande et porte un % plausible (souris endormie : état non nul, ou zéros).</summary>
        public static bool IsValidReply(byte[] r, int n, bool isNew) => n >= 10 && r[0] == 8 && (isNew
            ? r[1] == 0x72 && r[2] == 0 && r[5] == 7 && r[7] > 0 && r[7] <= 100
            : r[1] == 4 && r[6] <= 100 && (r[8] | r[9]) != 0);

        static byte[] Query(Hid d, StringBuilder trace)
        {
            var h = CreateFile(d.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000 /*OVERLAPPED*/, IntPtr.Zero);
            if (h == new IntPtr(-1)) { trace.Append("accès refusé"); return null; }
            try
            {
                // Windows exige des tampons de la taille annoncée par l'appareil.
                var q = BuildQuery(d.IsNew); Array.Resize(ref q, d.OutLen); var r = new byte[d.InLen];
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (Io(h, q, true, 300) <= 0 && !HidD_SetOutputReport(h, q, q.Length)) { trace.Append("[envoi refusé] "); continue; }
                    var end = Environment.TickCount + 400;
                    int left;
                    while ((left = end - Environment.TickCount) > 0)
                    {
                        var n = Io(h, r, false, left);
                        if (n <= 0) { trace.Append("[pas de réponse] "); break; }
                        if (trace.Length < 4000) trace.Append(BitConverter.ToString(r, 0, Math.Min(n, 17))).Append("  ");
                        if (IsValidReply(r, n, d.IsNew)) return r;
                    }
                }
                return null;
            }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>Lecture ou écriture avec délai maximal ; renvoie le nombre d'octets, ou -1.</summary>
        static unsafe int Io(IntPtr h, byte[] buf, bool write, int ms)
        {
            using (var ev = new ManualResetEvent(false))
            fixed (byte* p = buf)
            {
                var ov = new NativeOverlapped { EventHandle = ev.SafeWaitHandle.DangerousGetHandle() };
                bool ok = write ? WriteFile(h, p, buf.Length, IntPtr.Zero, &ov) : ReadFile(h, p, buf.Length, IntPtr.Zero, &ov);
                if (!ok && Marshal.GetLastWin32Error() != 997 /*IO_PENDING*/) return -1;
                if (!ev.WaitOne(ms)) CancelIoEx(h, &ov);
                // bWait = true : le noyau ne doit plus toucher au tampon quand on le libère.
                return GetOverlappedResult(h, &ov, out var n, true) ? n : -1;
            }
        }

        public class Hid
        {
            public string Path, Product; public ushort Vid, Pid, UsagePage, Usage, InLen, OutLen;
            // 373B : ATK ; 3554 : Compx (VXE, VGN et certains récepteurs ATK). On n'écrit à aucun autre appareil.
            public bool IsBatteryInterface => (Vid == 0x373B || Vid == 0x3554) && OutLen >= 17 && OutLen <= 65 && InLen >= 17 && InLen <= 65 && UsagePage >= 0xFF00;
            public bool IsNew => UsagePage == 0xFF05 && OutLen >= 64;
            // Le nouveau langage est lu sans son état de charge : souris branchée par le câble = en charge.
            public bool IsCable => Pid != 0x11DC && Pid != 0x1216 && !new[] { "dongle", "receiver", "wireless" }.Any(w => (Product ?? "").ToLowerInvariant().Contains(w));
        }

        public static List<Hid> Enumerate()
        {
            var list = new List<Hid>();
            HidD_GetHidGuid(out var g);
            var set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            try
            {
                var did = new SP_DEVICE_INTERFACE_DATA { cb = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref did); i++)
                {
                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out var need, IntPtr.Zero);
                    var mem = Marshal.AllocHGlobal(need);
                    string path = null;
                    try
                    {
                        Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref did, mem, need, out _, IntPtr.Zero)) path = Marshal.PtrToStringUni(mem + 4);
                    }
                    finally { Marshal.FreeHGlobal(mem); }
                    if (path == null) continue;
                    var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h == new IntPtr(-1)) continue;
                    try
                    {
                        var a = new HIDD_ATTRIBUTES { size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                        if (!HidD_GetAttributes(h, ref a) || !HidD_GetPreparsedData(h, out var pp)) continue;
                        HidP_GetCaps(pp, out var c); HidD_FreePreparsedData(pp);
                        var s = new StringBuilder(126);
                        HidD_GetProductString(h, s, 252);
                        list.Add(new Hid { Path = path, Vid = a.vid, Pid = a.pid, Product = s.ToString(), UsagePage = c.UsagePage, Usage = c.Usage, InLen = c.In, OutLen = c.Out });
                    }
                    finally { Native.CloseHandle(h); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        [StructLayout(LayoutKind.Sequential)] struct SP_DEVICE_INTERFACE_DATA { public int cb; public Guid g; public int flags; public IntPtr r; }
        [StructLayout(LayoutKind.Sequential)] struct HIDD_ATTRIBUTES { public int size; public ushort vid, pid, ver; }
        [StructLayout(LayoutKind.Sequential)] unsafe struct HIDP_CAPS { public ushort Usage, UsagePage, In, Out, Feature; fixed ushort rest[27]; }

        [DllImport("hid")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid")] static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid")] static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr p);
        [DllImport("hid")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid")] static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS c);
        [DllImport("hid", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(IntPtr h, StringBuilder s, int bytes);
        [DllImport("hid")] static extern bool HidD_SetOutputReport(IntPtr h, byte[] b, int n);
        [DllImport("setupapi")] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr p, int f);
        [DllImport("setupapi")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA o);
        [DllImport("setupapi", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA d, IntPtr o, int n, out int need, IntPtr i);
        [DllImport("setupapi")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateFile(string p, uint a, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
        [DllImport("kernel32", SetLastError = true)] static extern unsafe bool ReadFile(IntPtr h, byte* b, int n, IntPtr r, NativeOverlapped* o);
        [DllImport("kernel32", SetLastError = true)] static extern unsafe bool WriteFile(IntPtr h, byte* b, int n, IntPtr r, NativeOverlapped* o);
        [DllImport("kernel32")] static extern unsafe bool CancelIoEx(IntPtr h, NativeOverlapped* o);
        [DllImport("kernel32")] static extern unsafe bool GetOverlappedResult(IntPtr h, NativeOverlapped* o, out int n, bool wait);
    }
}
