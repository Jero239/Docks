using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Docks
{
    /// <summary>Un QR code, d'après la norme ISO 18004 : jusqu'à 106 octets, avec la correction « M » (15 % peuvent manquer).</summary>
    static class Qr
    {
        // Par version, de 1 à 6 : octets en tout, octets de correction par bloc, nombre de blocs, place du repère du bas à droite.
        static readonly int[] whole = { 26, 44, 70, 100, 134, 172 }, fix = { 10, 16, 26, 18, 24, 16 }, parts = { 1, 1, 1, 2, 2, 4 }, mark = { 0, 18, 22, 26, 30, 34 };

        /// <summary>Vrai : une case noire. Le bord blanc autour est à laisser par celui qui dessine.</summary>
        public static bool[,] Make(string text)
        {
            var data = Encoding.UTF8.GetBytes(text); int v = Enumerable.Range(0, 6).First(i => whole[i] - fix[i] * parts[i] >= data.Length + 2), room = whole[v] - fix[v] * parts[v];
            var bits = new List<bool>(); void Put(int x, int n) { for (int i = n - 1; i >= 0; i--) bits.Add((x >> i & 1) != 0); }
            Put(4, 4); Put(data.Length, 8); foreach (var b in data) Put(b, 8); Put(0, Math.Min(4, room * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false); for (int i = 0; bits.Count < room * 8; i++) Put(i % 2 == 0 ? 0xEC : 0x11, 8);
            var all = Enumerable.Range(0, room).Select(i => (byte)Enumerable.Range(0, 8).Sum(k => bits[8 * i + k] ? 128 >> k : 0)).ToArray();
            // Les blocs sont mêlés : une tache n'en abîme aucun en entier.
            int each = room / parts[v]; var blocks = Enumerable.Range(0, parts[v]).Select(i => all.Skip(i * each).Take(each).ToArray()).ToList(); var ends = blocks.Select(b => Rest(b, fix[v])).ToList();
            var sent = Enumerable.Range(0, each).SelectMany(i => blocks.Select(b => b[i])).Concat(Enumerable.Range(0, fix[v]).SelectMany(i => ends.Select(b => b[i]))).ToArray();

            int n_ = 21 + 4 * v; var best = (bool[,])null; int least = int.MaxValue;
            for (int mask = 0; mask < 8; mask++) { var g = Draw(v, n_, sent, mask); int p = Ugly(g, n_); if (p < least) { least = p; best = g; } }
            return best;
        }

        static bool[,] Draw(int v, int n, byte[] sent, int mask)
        {
            var g = new bool[n, n]; var used = new bool[n, n]; void Set(int x, int y, bool on) { if (x < 0 || y < 0 || x >= n || y >= n) return; g[x, y] = on; used[x, y] = true; }
            for (int i = 0; i < n; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            foreach (var (cx, cy) in new[] { (3, 3), (n - 4, 3), (3, n - 4) }) for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) { int d = Math.Max(Math.Abs(x), Math.Abs(y)); Set(cx + x, cy + y, d != 2 && d != 4); }
            if (v > 0) for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) Set(mark[v] + x, mark[v] + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
            // Le format : la correction M (0) et le masque, avec leur propre correction.
            int f = mask, r = f; for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; int form = (f << 10 | r) ^ 0x5412; bool F(int i) => (form >> i & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(8, i, F(i)); Set(8, 7, F(6)); Set(8, 8, F(7)); Set(7, 8, F(8)); for (int i = 9; i < 15; i++) Set(14 - i, 8, F(i));
            for (int i = 0; i < 8; i++) Set(n - 1 - i, 8, F(i)); for (int i = 8; i < 15; i++) Set(8, n - 15 + i, F(i)); Set(8, n - 8, true);
            int k = 0;
            for (int right = n - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5; bool up = (right + 1 & 2) == 0;
                for (int j = 0; j < n; j++) for (int c = 0; c < 2; c++)
                    {
                        int x = right - c, y = up ? n - 1 - j : j; if (used[x, y]) continue; bool on = k < sent.Length * 8 && (sent[k >> 3] >> 7 - (k & 7) & 1) != 0; k++;
                        bool flip = mask == 0 ? (x + y) % 2 == 0 : mask == 1 ? y % 2 == 0 : mask == 2 ? x % 3 == 0 : mask == 3 ? (x + y) % 3 == 0 : mask == 4 ? (x / 3 + y / 2) % 2 == 0 : mask == 5 ? x * y % 2 + x * y % 3 == 0 : mask == 6 ? (x * y % 2 + x * y % 3) % 2 == 0 : ((x + y) % 2 + x * y % 3) % 2 == 0; g[x, y] = on ^ flip;
                    }
            }
            return g;
        }

        /// <summary>Plus un dessin a de longues lignes, de pavés et de faux repères, plus il se lit mal.</summary>
        static int Ugly(bool[,] g, int n)
        {
            int p = 0, dark = 0;
            for (int pass = 0; pass < 2; pass++) for (int a = 0; a < n; a++)
                {
                    bool At(int i) => pass == 0 ? g[i, a] : g[a, i]; int run = 0;
                    for (int i = 0; i < n; i++) { run = i > 0 && At(i) == At(i - 1) ? run + 1 : 1; if (run == 5) p += 3; else if (run > 5) p++; }
                    for (int i = 0; i + 10 < n; i++) { bool M(string s) => Enumerable.Range(0, 11).All(j => At(i + j) == (s[j] == '1')); if (M("10111010000") || M("00001011101")) p += 40; }
                }
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (g[x, y]) dark++; if (x + 1 < n && y + 1 < n && g[x, y] == g[x + 1, y] && g[x, y] == g[x, y + 1] && g[x, y] == g[x + 1, y + 1]) p += 3; }
            return p + Math.Abs(dark * 20 - n * n * 10) / (n * n) * 10;
        }

        static byte Times(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return (byte)z; }
        /// <summary>Les octets de correction (Reed-Solomon).</summary>
        static byte[] Rest(byte[] data, int n)
        {
            var d = new byte[n]; d[n - 1] = 1; int root = 1; for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) { d[j] = Times(d[j], root); if (j + 1 < n) d[j] ^= d[j + 1]; } root = Times(root, 2); }
            var r = new byte[n]; foreach (var b in data) { int f = b ^ r[0]; Array.Copy(r, 1, r, 0, n - 1); r[n - 1] = 0; for (int i = 0; i < n; i++) r[i] ^= Times(d[i], f); } return r;
        }
    }
}
