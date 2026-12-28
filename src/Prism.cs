using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.UI.Composition;

namespace Docks
{
    /// <summary>Une forme de verre : sa place en pixels dans la fenêtre, et son arrondi.</summary>
    struct Pebble { public float X, Y, W, H, R; }

    /// <summary>
    /// La lumière du Liquid Glass, calculée pour chaque pixel par la carte graphique. Windows donne l'image de ce qui est derrière à chaque fois qu'elle change ; elle est floutée,
    /// déviée par le bord bombé du verre, un peu séparée en couleurs, puis le bord accroche la lumière : celle d'en haut à gauche, ou la souris quand elle approche.
    /// Un seul fil dessine tous les verres, et seulement ceux dont quelque chose a changé.
    /// </summary>
    sealed unsafe class Prism
    {
        public const int Most = 40;

        // ---- Commun à tous les verres
        static IntPtr device, context, factory, vertex, down, soften, glass, sampler, constants; static IDirect3DDevice shared; static bool tried, failed; static volatile bool worked; /// <summary>Il a déjà dessiné sur ce PC.</summary>
        public static bool Works => worked && !failed;
        static readonly List<Prism> all = new List<Prism>(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static Thread thread;

        /// <summary>Faux si la carte graphique ou Windows ne le permet pas : le verre ordinaire reste alors.</summary>
        public static bool On { get { if (!tried) { tried = true; try { Make(); } catch (Exception e) { Fail(e); } } return !failed; } }
        static void Fail(Exception e)
        {
            if (failed) return; failed = true; Log.Write("Reflets du verre indisponibles", e); Application.Current?.Dispatcher.BeginInvoke(new Action(() => { Theme.Glass(); Backdrop.Follow(); }));
        }

        static void Make()
        {
            if (Environment.GetEnvironmentVariable("DOCKS_REFLETS") == "0") throw new NotSupportedException("coupés"); // sert aux essais
            if (D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, null, 0, 7, out device, out _, out context) < 0) Ok(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, null, 0, 7, out device, out _, out context));
            // Windows remplit nos images depuis son propre fil.
            var many = Ask(device, "9B7E4E00-342C-4106-A19F-4F2704F689F0"); ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Method(many, 5))(many, 1); Marshal.Release(many);
            var dxgi = Ask(device, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Ok(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var raw)); shared = (IDirect3DDevice)Marshal.GetObjectForIUnknown(raw); Marshal.Release(raw);
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, out IntPtr, int>)Method(dxgi, 7))(dxgi, out var adapter)); var id = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); Ok(((delegate* unmanaged[Stdcall]<IntPtr, ref Guid, out IntPtr, int>)Method(adapter, 6))(adapter, ref id, out factory)); Marshal.Release(adapter); Marshal.Release(dxgi);
            vertex = Shader("Plein", "vs_4_0", 12); down = Shader("Reduit", "ps_4_0", 15); soften = Shader("Flou", "ps_4_0", 15); glass = Shader("Verre", "ps_4_0", 15);
            var how = stackalloc int[13]; how[0] = 0x15 /*linéaire*/; how[1] = how[2] = how[3] = 3 /*le bord se prolonge*/; how[5] = 1; how[6] = 1; ((float*)how)[12] = float.MaxValue; Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, out IntPtr, int>)Method(device, 23))(device, how, out sampler));
            var b = stackalloc int[6]; b[0] = sizeof(Data); b[1] = 0; b[2] = 4 /*constantes*/; b[3] = b[4] = b[5] = 0; Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, void*, out IntPtr, int>)Method(device, 3))(device, b, null, out constants));
        }
        static IntPtr Shader(string name, string kind, int make)
        {
            var text = Encoding.ASCII.GetBytes(Code); int r = D3DCompile(text, (IntPtr)text.Length, null, IntPtr.Zero, IntPtr.Zero, name, kind, 1 << 15 /*optimisé*/, 0, out var code, out var errors);
            if (r < 0) { var why = errors == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(At(errors)); throw new InvalidOperationException($"{name} : {r:X8} {why}"); } if (errors != IntPtr.Zero) Marshal.Release(errors);
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, out IntPtr, int>)Method(device, make))(device, At(code), ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Method(code, 4))(code), IntPtr.Zero, out var shader)); Marshal.Release(code); return shader;
            IntPtr At(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Method(blob, 3))(blob);
        }

        // ---- Un verre
        readonly Compositor compositor; readonly Visual source; public readonly SpriteVisual Face; readonly Action ready; readonly object gate = new object();
        GraphicsCaptureItem item; Direct3D11CaptureFramePool pool; GraphicsCaptureSession session; Direct3D11CaptureFrame frame;
        IntPtr seen, swap, target; readonly IntPtr[] soft = new IntPtr[2], softTo = new IntPtr[2]; int wide, high, pad, softW, softH, part, asked; bool dirty, fresh, shown, running;
        Data data; float blur = 1; int n; Vector2 origin, mouse; float near;

        public Prism(Compositor c, Visual source, Action ready) { compositor = c; this.source = source; this.ready = ready; Face = c.CreateSpriteVisual(); Face.IsVisible = false; }

        /// <summary>La taille de la fenêtre, et de combien l'image du fond la dépasse. Elle ne fait que grandir, par paliers : refaire ses images prend un instant, et elle dit alors « vrai ».</summary>
        public bool Size(int w, int h, int pad, POINT at)
        {
            lock (gate)
            {
                origin = new Vector2(at.X, at.Y); if (swap != IntPtr.Zero && w <= wide && h <= high && pad == this.pad) return false; bool was = running; Stop(); Free();
                wide = Math.Max(wide, Step(w)); high = Math.Max(high, Step(h)); this.pad = pad; source.Size = new Vector2(wide + 2 * pad, high + 2 * pad);
                var d = stackalloc int[12]; d[0] = wide; d[1] = high; d[2] = 87 /*BGRA*/; d[3] = 0; d[4] = 1; d[5] = 0; d[6] = 0x20; d[7] = 2; d[8] = 0; d[9] = 3; d[10] = 1 /*transparence*/; d[11] = 0;
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, IntPtr, out IntPtr, int>)Method(factory, 24))(factory, device, d, IntPtr.Zero, out swap));
                var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Ok(((delegate* unmanaged[Stdcall]<IntPtr, int, ref Guid, out IntPtr, int>)Method(swap, 9))(swap, 0, ref id, out var page)); target = View(page, 9); Marshal.Release(page);
                ((IInterop)(object)compositor).CreateCompositionSurfaceForSwapChain(swap, out var at_); var surface = (ICompositionSurface)Marshal.GetObjectForIUnknown(at_); Marshal.Release(at_);
                var brush = compositor.CreateSurfaceBrush(surface); brush.Stretch = CompositionStretch.None; brush.HorizontalAlignmentRatio = brush.VerticalAlignmentRatio = 0; var old = Face.Brush; Face.Brush = brush; old?.Dispose(); Face.Size = new Vector2(wide, high); if (was) Start(); return true;
            }
            int Step(int v) => (Math.Max(8, v) + 127) / 128 * 128;
        }

        public void Look(double blur, double scale, bool dark, System.Windows.Media.Color tint)
        {
            lock (gate) { this.blur = (float)blur; data.scale = (float)scale; data.dark = dark ? 1 : 0; data.tint = new Vector4(tint.R / 255f, tint.G / 255f, tint.B / 255f, tint.A / 255f); fresh = dirty = true; } wake.Set();
        }
        public void Shape(Pebble[] stones)
        {
            lock (gate)
            {
                n = Math.Min(Most, stones.Length); fixed (float* to = data.box, round = data.round) for (int i = 0; i < n; i++) { var s = stones[i]; to[4 * i] = s.X; to[4 * i + 1] = s.Y; to[4 * i + 2] = s.W; to[4 * i + 3] = s.H; round[4 * i] = s.R; } data.count = n; dirty = true;
            }
            wake.Set();
        }

        /// <summary>À l'écran, il regarde ; caché, il ne coûte plus rien.</summary>
        public void Run(bool on)
        {
            lock (gate) { if (on == running) return; if (on) { if (swap == IntPtr.Zero) return; Start(); } else Stop(); }
            lock (all) { if (on) { if (!all.Contains(this)) all.Add(this); if (thread == null) { thread = new Thread(Loop) { IsBackground = true, Name = "Reflets", Priority = ThreadPriority.AboveNormal }; thread.Start(); } } else all.Remove(this); } wake.Set();
        }
        void Start()
        {
            running = true; asked = Environment.TickCount; item = GraphicsCaptureItem.CreateFromVisual(source); pool = Direct3D11CaptureFramePool.CreateFreeThreaded(shared, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, new Windows.Graphics.SizeInt32 { Width = wide + 2 * pad, Height = high + 2 * pad });
            pool.FrameArrived += (s, e) => wake.Set(); session = pool.CreateCaptureSession(item); try { session.IsCursorCaptureEnabled = false; } catch (Exception) { } session.StartCapture();
        }
        void Stop()
        {
            running = shown = false; Face.IsVisible = false; Drop(); session?.Dispose(); pool?.Dispose(); session = null; pool = null; item = null;
        }
        void Drop() { Free(ref seen); frame?.Dispose(); frame = null; }
        void Free() { Free(ref target); Free(ref swap); for (int i = 0; i < 2; i++) { Free(ref soft[i]); Free(ref softTo[i]); } part = 0; }
        static void Free(ref IntPtr p) { if (p != IntPtr.Zero) Marshal.Release(p); p = IntPtr.Zero; }
        public void Dispose() { Run(false); lock (gate) { Stop(); Free(); Face.Dispose(); } }

        // ---- Le fil qui dessine
        static void Loop()
        {
            bool close = false;
            while (true)
            {
                int count; lock (all) count = all.Count; wake.WaitOne(count == 0 ? -1 : close ? 15 : 120); Prism[] now; lock (all) now = all.ToArray(); if (now.Length == 0) continue;
                bool moves = Theme.Motion; Native.GetCursorPos(out var p); close = false;
                foreach (var g in now) try { lock (g.gate) if (g.running) close |= g.Next(new Vector2(p.X, p.Y), moves); } catch (Exception e) { Fail(e); Thread.Sleep(500); }
            }
        }

        /// <summary>Prend la dernière image du fond, tourne un peu la lumière vers la souris, et redessine si quelque chose a changé. Vrai si la souris est près.</summary>
        bool Next(Vector2 at, bool moves)
        {
            for (Direct3D11CaptureFrame f; (f = pool.TryGetNextFrame()) != null;) { Drop(); frame = f; fresh = true; }
            if (frame == null) { if (!worked && Environment.TickCount - asked > 6000) Fail(new TimeoutException("aucune image du bureau")); return false; }
            var m = at - origin; float dx = 0, dy = 0, best = float.MaxValue; for (int i = 0; i < n; i++) { float x = Math.Max(0, Math.Max(data.box[4 * i] - m.X, m.X - data.box[4 * i] - data.box[4 * i + 2])), y = Math.Max(0, Math.Max(data.box[4 * i + 1] - m.Y, m.Y - data.box[4 * i + 1] - data.box[4 * i + 3])); if (x * x + y * y < best) { best = x * x + y * y; dx = x; dy = y; } }
            float goal = moves ? Math.Max(0, 1 - (float)Math.Sqrt(dx * dx + dy * dy) / (240 * data.scale)) : 0; bool turning = Math.Abs(goal - near) > .004f || goal > 0 && m != mouse;
            if (turning) { near += (goal - near) * .22f; if (Math.Abs(goal - near) <= .004f) near = goal; mouse = m; data.mouse = m; data.near = near; dirty = true; }
            if (fresh || dirty) Draw(); return goal > 0 || near > 0;
        }

        void Draw()
        {
            if (n == 0 || target == IntPtr.Zero) return; int w = wide + 2 * pad, h = high + 2 * pad; data.size = new Vector4(wide, high, w, h); data.pad = pad;
            if (seen == IntPtr.Zero) { var access = (IAccess)(object)frame.Surface; var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); access.GetInterface(ref id, out var page); seen = View(page, 7); Marshal.Release(page); }
            Common(); int by = blur < 1.6 ? 1 : blur < 5 ? 2 : 4;
            if (by != part)
            {
                part = by; softW = (w + by - 1) / by; softH = (h + by - 1) / by; var d = stackalloc int[11]; d[0] = softW; d[1] = softH; d[2] = d[3] = 1; d[4] = 87; d[5] = 1; d[6] = 0; d[7] = 0; d[8] = 0x28 /*lue et dessinée*/; d[9] = d[10] = 0;
                for (int i = 0; i < 2; i++) { Free(ref soft[i]); Free(ref softTo[i]); Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, void*, out IntPtr, int>)Method(device, 5))(device, d, null, out var page)); soft[i] = View(page, 7); softTo[i] = View(page, 9); Marshal.Release(page); } fresh = true;
            }
            if (fresh)
            {
                float sigma = blur / by; if (by > 1) { data.pass = new Vector4(by * .25f / w, by * .25f / h, 0, 0); Pass(down, seen, IntPtr.Zero, softTo[1], softW, softH); }
                data.pass = new Vector4(1f / softW, 0, sigma, 0); Pass(soften, by > 1 ? soft[1] : seen, IntPtr.Zero, softTo[0], softW, softH); data.pass = new Vector4(0, 1f / softH, sigma, 0); Pass(soften, soft[0], IntPtr.Zero, softTo[1], softW, softH);
            }
            Pass(glass, seen, soft[1], target, wide, high); fresh = dirty = false;
            int r = ((delegate* unmanaged[Stdcall]<IntPtr, int, int, int>)Method(swap, 8))(swap, 0, 0); if (r < 0) Ok(r); worked = true; if (!shown) { shown = true; Application.Current?.Dispatcher.BeginInvoke(new Action(() => { bool still; lock (gate) still = shown; if (still) { Face.IsVisible = true; ready(); } })); }
        }
        static void Common()
        {
            var s = sampler; var c = constants; ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Method(context, 24))(context, 4 /*triangles*/); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int, void>)Method(context, 11))(context, vertex, IntPtr.Zero, 0);
            ((delegate* unmanaged[Stdcall]<IntPtr, int, int, IntPtr*, void>)Method(context, 10))(context, 0, 1, &s); ((delegate* unmanaged[Stdcall]<IntPtr, int, int, IntPtr*, void>)Method(context, 16))(context, 0, 1, &c);
        }
        void Pass(IntPtr shader, IntPtr one, IntPtr two, IntPtr to, int w, int h)
        {
            var from = stackalloc IntPtr[2]; from[0] = from[1] = IntPtr.Zero; ((delegate* unmanaged[Stdcall]<IntPtr, int, int, IntPtr*, void>)Method(context, 8))(context, 0, 2, from);
            fixed (Data* d = &data) ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, void*, void*, int, int, void>)Method(context, 48))(context, constants, 0, null, d, 0, 0);
            ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, IntPtr, void>)Method(context, 33))(context, 1, &to, IntPtr.Zero); var view = stackalloc float[6]; view[0] = view[1] = view[4] = 0; view[2] = w; view[3] = h; view[5] = 1; ((delegate* unmanaged[Stdcall]<IntPtr, int, float*, void>)Method(context, 44))(context, 1, view);
            from[0] = one; from[1] = two; ((delegate* unmanaged[Stdcall]<IntPtr, int, int, IntPtr*, void>)Method(context, 8))(context, 0, 2, from); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int, void>)Method(context, 9))(context, shader, IntPtr.Zero, 0); ((delegate* unmanaged[Stdcall]<IntPtr, int, int, void>)Method(context, 13))(context, 3, 0);
        }
        static IntPtr View(IntPtr page, int how) { Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, out IntPtr, int>)Method(device, how))(device, page, null, out var v)); return v; }

        [StructLayout(LayoutKind.Sequential)] struct Data { public Vector4 pass, size; public float pad, scale, dark, count; public Vector4 tint; public Vector2 mouse; public float near, rest; public fixed float box[4 * Most], round[4 * Most]; }

        // ---- Ce que calcule la carte graphique
        const string Code = @"
cbuffer Tout : register(b0) { float4 pas, size; float pad, k, dark, count; float4 tint; float2 mouse; float pres, rest; float4 box[40], rond[40]; };
Texture2D net : register(t0); Texture2D flou : register(t1); SamplerState lisse : register(s0);
struct Coin { float4 at : SV_Position; float2 uv : TEXCOORD0; };
Coin Plein(uint i : SV_VertexID) { Coin c; c.uv = float2(i == 1 ? 2 : 0, i == 2 ? 2 : 0); c.at = float4(c.uv.x * 2 - 1, 1 - c.uv.y * 2, 0, 1); return c; }
float4 Reduit(Coin c) : SV_Target { float2 e = pas.xy; return .25 * (net.SampleLevel(lisse, c.uv + e, 0) + net.SampleLevel(lisse, c.uv - e, 0) + net.SampleLevel(lisse, c.uv + float2(e.x, -e.y), 0) + net.SampleLevel(lisse, c.uv + float2(-e.x, e.y), 0)); }
float4 Flou(Coin c) : SV_Target
{
    float s = max(pas.z, .05); int most = min(24, (int)ceil(s * 2.6)); float3 v = net.SampleLevel(lisse, c.uv, 0).rgb; float sum = 1;
    [loop] for (int i = 1; i <= most; i += 2) { float a = exp(-.5 * i * i / (s * s)), b = exp(-.5 * (i + 1) * (i + 1) / (s * s)), w = a + b; float2 e = pas.xy * (i + b / max(w, 1e-6)); v += w * (net.SampleLevel(lisse, c.uv + e, 0).rgb + net.SampleLevel(lisse, c.uv - e, 0).rgb); sum += 2 * w; }
    return float4(v / sum, 1);
}
// Distance au bord : negative dedans. Et de quel cote est ce bord.
float Loin(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return min(max(q.x, q.y), 0) + length(max(q, 0)) - r; }
float2 Cote(float2 p, float2 b, float r) { float2 q = abs(p) - b + r, s = float2(p.x < 0 ? -1 : 1, p.y < 0 ? -1 : 1); if (q.x > 0 && q.y > 0) return s * q / max(length(q), 1e-4); float m = saturate((q.x - q.y) / (6 * k) + .5); float2 g = float2(m, 1 - m); return s * g / length(g); }
float4 Verre(Coin c) : SV_Target
{
    float2 p = c.at.xy; float d = 1e9, r = 0, ombre = 1e9; float4 f = 0;
    [loop] for (int i = 0; i < (int)count; i++) { float2 h = box[i].zw * .5, o = p - box[i].xy - h; float e = Loin(o, h, rond[i].x); if (e < d) { d = e; f = box[i]; r = rond[i].x; } ombre = min(ombre, Loin(o - float2(0, 5 * k), h, rond[i].x)); }
    float noir = count > 1 ? .24 * exp(-max(ombre, 0) / (4.5 * k)) * (1 - smoothstep(3 * k, 9 * k, d)) : 0; // elle finit avant le bord de la fenetre
     if (d > 1) return float4(0, 0, 0, noir);
    float2 b = f.zw * .5, g = Cote(p - f.xy - b, b, r); float prof = max(-d, 0), B = min(20 * k, min(b.x, b.y) * .8), x = 1 - saturate(prof / max(B, 1));
    // Un bord bombe : l'image s'ecarte de plus en plus vite en approchant du bord, et ne bouge pas au milieu.
    float dev = B * (.95 * (1 - sqrt(max(1 - x * x * x * x, 0))) + .3 * x * x), clair = smoothstep(.7, 1, x) * .3; float3 v;
    float2 a0 = (p - g * dev * .975 + pad) / size.zw, a1 = (p - g * dev + pad) / size.zw, a2 = (p - g * dev * 1.025 + pad) / size.zw;
    v.r = lerp(flou.SampleLevel(lisse, a0, 0).r, net.SampleLevel(lisse, a0, 0).r, clair); v.g = lerp(flou.SampleLevel(lisse, a1, 0).g, net.SampleLevel(lisse, a1, 0).g, clair); v.b = lerp(flou.SampleLevel(lisse, a2, 0).b, net.SampleLevel(lisse, a2, 0).b, clair);
    // Verre sombre : le clair s'eteint, les couleurs restent. Du blanc derriere donne un gris profond, ou le texte blanc se lit. Verre clair : pareil a l'envers.
    if (dark < .5) v = 1 - v; float l = dot(v, float3(.213, .715, .072)), fort = max(v.r, max(v.g, v.b)), vif = (fort - min(v.r, min(v.g, v.b))) / max(fort, .02); v = max(lerp(l.xxx, v, dark > .5 ? 1.5 : 1.3), 0) * .97 / (1 + (dark > .5 ? 1.55 : 2.3) * (1 - .5 * vif) * l * sqrt(max(l, 0))); v = dark > .5 ? v + .025 : 1 - v; v = lerp(v, tint.rgb, tint.a);
    // La lumiere : un arc du cote ou elle arrive, son echo en face, dans la couleur de ce qui est derriere. Devant du clair, elle se retient : un trait blanc y ferait un double contour.
    float2 vers = mouse - p; float s = pres * .85; float2 L = normalize(lerp(float2(-.6, -.8), vers / max(length(vers), 1), s) + 1e-4); float lampe = pres * exp(-dot(vers, vers) / (2 * 80 * 80 * k * k));
    float face = dot(g, L), b1 = pow(max(face, 0), 2.2), b2 = pow(max(-face, 0), 2.6) * .75; float3 fond = flou.SampleLevel(lisse, (p + g * 6 * k + pad) / size.zw, 0).rgb, vive = fond * .5 + v * .8; vive = lerp(1, vive / max(max(vive.r, vive.g), max(vive.b, .02)), .5);
    float retenue = dark > .5 ? 1 - .55 * smoothstep(.35, 1, dot(fond, float3(.213, .715, .072))) : 1, trait = exp(-pow(max(prof - .5 * k, 0) / (.65 * k), 2)) * retenue, halo = exp(-prof / (5 * k)) * retenue;
    v += vive * trait * (.16 + .62 * b1 + .5 * b2 + .5 * lampe) + vive * halo * (.04 + .12 * b1 + .09 * b2 + .12 * lampe) + .045 * lampe;
    v *= 1 - (dark > .5 ? .07 : .03) * exp(-pow((prof - 6 * k) / (4.5 * k), 2)) * (1 - b1); // le creux juste apres le bord : l'epaisseur
    v += .03 * (1 - saturate((p.y - f.y) / max(f.w, 1)));
    float plein = saturate(.5 - d); return float4(saturate(v) * plein, max(plein, noir));
}";

        // ---- Windows
        static void* Method(IntPtr o, int i) => (*(void***)o)[i];
        static IntPtr Ask(IntPtr o, string iid) { var id = new Guid(iid); Ok(Marshal.QueryInterface(o, ref id, out var p)); return p; }
        static void Ok(int r) { if (r < 0) Marshal.ThrowExceptionForHR(r); }
        [DllImport("d3d11")] static extern int D3D11CreateDevice(IntPtr a, int type, IntPtr soft, uint flags, int[] levels, int n, uint sdk, out IntPtr device, out int level, out IntPtr context);
        [DllImport("d3d11")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr device);
        [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] static extern int D3DCompile(byte[] text, IntPtr size, string name, IntPtr defines, IntPtr include, string entry, string kind, uint flags, uint more, out IntPtr code, out IntPtr errors);
        [ComImport, Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IInterop { void CreateCompositionSurfaceForHandle(IntPtr h, out IntPtr surface); void CreateCompositionSurfaceForSwapChain(IntPtr swap, out IntPtr surface); }
        [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAccess { void GetInterface(ref Guid id, out IntPtr p); }
    }
}
