using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace Docks
{
    /// <summary>Trouve les coups de basse dans du son, un centième de seconde à la fois.</summary>
    class Ear
    {
        readonly double cut, edge; double a, b, c, d; readonly Band low = new Band(.15, .004, .6), high = new Band(.1, .0008, 1); public readonly int Size;
        /// <summary>Un coup dans une partie du son : 1 quand il tombe, puis il retombe vite.</summary>
        class Band
        {
            readonly double fall, floor, quick; double slow, top, was; public double Kick; const double step = .01; /// <param name="quick">Une cymbale monte d'un coup, une grosse caisse en plusieurs fois.</param>
            public Band(double fall, double floor, double quick) { this.fall = fall; this.floor = floor; this.quick = quick; }
            public void Hear(double e)
            {
                // « slow » : le fond ; « top » : les plus gros coups des dernières secondes. Un morceau calme bouge donc autant qu'un fort.
                slow += (e - slow) * (step / 1.1); top = Math.Max(Math.Max(e, floor), top * (1 - step / 7)); double rise = Math.Max(0, e - was), hit = Math.Max(0, Math.Min(1, (e - slow * 1.12) / Math.Max(floor / 2, (top - slow) * .8))); was = e;
                Kick *= Math.Exp(-step / fall); if (hit > Kick && rise > 0) Kick += (hit - Kick) * quick;
            }
        }
        /// <summary>Les basses : la grosse caisse. Les aigus : les cymbales, les claquements, le souffle des voix.</summary>
        public double Kick => low.Kick; public double High => high.Kick;
        public bool Heard { get; private set; }
        public Ear(int rate) { Size = rate / 100; cut = 1 - Math.Exp(-2 * Math.PI * 115 / rate); edge = 1 - Math.Exp(-2 * Math.PI * 5500 / rate); }
        /// <param name="left">Deux voies mélangées : gauche, droite, gauche…</param>
        public unsafe void Hear(short* left)
        {
            double sum = 0, all = 0, thin = 0; for (int i = 0; i < Size; i++) { double x = left == null ? 0 : (left[2 * i] + left[2 * i + 1]) / 65536.0; a += (x - a) * cut; b += (a - b) * cut; sum += b * b; all += x * x; c += (x - c) * edge; double h = x - c; d += (h - d) * edge; h -= d; thin += h * h; }
            Heard = Math.Sqrt(all / Size) > .0008;
            low.Hear(Math.Sqrt(sum / Size)); high.Hear(Math.Sqrt(thin / Size));
        }
    }

    /// <summary>Le rythme de ce que joue le PC. On écoute la sortie du son, comme pour une vidéo, mais rien n'est gardé ni envoyé ; et seulement tant que les paroles sont sur le bureau.</summary>
    static unsafe class Pulse
    {
        const int Rate = 48000; static Thread thread; static volatile bool on; static volatile float kick, high; static int heard;
        /// <summary>Remplacé pendant les essais, qui n'ont pas de son : tant de coups par minute.</summary>
        static readonly double fake = double.TryParse(Environment.GetEnvironmentVariable("DOCKS_RYTHME"), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        public static double Kick => fake > 0 ? Math.Exp(-(DateTime.UtcNow.TimeOfDay.TotalSeconds % (60 / fake)) / .15) : kick;
        /// <summary>Le dernier coup d'aigus : entre les basses, pendant les essais.</summary>
        public static double High => fake > 0 ? Math.Exp(-((DateTime.UtcNow.TimeOfDay.TotalSeconds + 30 / fake) % (60 / fake)) / .1) : high;
        /// <summary>On entend quelque chose. Sinon (musique envoyée ailleurs), le rythme des mots prend le relais.</summary>
        public static bool Alive => fake > 0 || on && Environment.TickCount - heard < 1500;

        public static void Listen(bool want)
        {
            if (want == on || fake > 0) return; on = want; if (!want) { kick = high = 0; return; }
            heard = Environment.TickCount - 5000; thread = new Thread(Run) { IsBackground = true, Name = "Rythme" }; thread.Start();
        }
        static void Run()
        {
            var me = Thread.CurrentThread; bool told = false;
            while (on && thread == me)
            {
                try { Hear(me); } catch (Exception e) { if (!told) Log.Write("Rythme de la musique", e); told = true; }
                for (int i = 0; i < 20 && on && thread == me; i++) Thread.Sleep(100); // pas de sortie, ou elle vient de changer
            }
        }
        static void Hear(Thread me)
        {
            IntPtr client = Audio.Client(), reader = IntPtr.Zero; if (client == IntPtr.Zero) return; var which = Audio.DefaultId(); var ear = new Ear(Rate); var some = new short[ear.Size * 2]; int have = 0, looked = Environment.TickCount, fed = looked;
            try
            {
                // En écoute de la sortie, converti par Windows, avec un cinquième de seconde d'avance.
                var f = new Format { tag = 1, channels = 2, rate = Rate, bytes = Rate * 4, block = 4, bits = 16 }; Check(((delegate* unmanaged[Stdcall]<IntPtr, int, uint, long, long, Format*, Guid*, int>)Slot(client, 3))(client, 0, 0x88020000, 2000000, 0, &f, null));
                var iid = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"); Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(client, 14))(client, &iid, &reader)); Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(client, 10))(client));
                while (on && thread == me)
                {
                    uint frames, flags; byte* data; int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, ulong*, ulong*, int>)Slot(reader, 3))(reader, &data, &frames, &flags, null, null); int now = Environment.TickCount;
                    if (hr < 0) return; // sortie débranchée
                    if (hr == 0 && frames > 0)
                    {
                        fed = now; var s = (short*)data; bool quiet = (flags & 2) != 0;
                        for (uint i = 0; i < frames; i++) { some[have++] = quiet ? (short)0 : s[2 * i]; some[have++] = quiet ? (short)0 : s[2 * i + 1]; if (have == some.Length) { have = 0; fixed (short* p = some) ear.Hear(p); if (ear.Heard) heard = now; } }
                        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(reader, 4))(reader, frames)); kick = (float)ear.Kick; high = (float)ear.High; continue;
                    }
                    if (now - fed > 60) { fed = now - 50; ear.Hear(null); kick = (float)ear.Kick; high = (float)ear.High; } // rien ne joue : Windows ne donne rien
                    if (now - looked > 3000) { looked = now; if (Audio.DefaultId() != which) return; } // une autre sortie a été choisie
                    Thread.Sleep(8);
                }
            }
            finally { if (reader != IntPtr.Zero) { ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(client, 11))(client); Marshal.Release(reader); } Marshal.Release(client); }
        }
        static void* Slot(IntPtr o, int n) => (*(void***)o)[n];
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1)); }
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public ushort tag, channels; public uint rate, bytes; public ushort block, bits, extra; }
    }
}
