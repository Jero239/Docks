using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media.Imaging;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Color = System.Windows.Media.Color;

namespace Docks
{
    /// <summary>
    /// Dessine un fond animé (Worlds) dans une fenêtre placée derrière celle des paroles. Tout se passe sur la carte graphique, dans un fil à part :
    /// la fenêtre dit seulement où en est la musique. Si une image prend trop de temps, elle est calculée en plus petit, puis agrandie.
    /// </summary>
    sealed unsafe class World : IDisposable
    {
        // ---- Commun à tous les fonds
        static IntPtr device, context, factory, vertex, constants, query; static readonly Dictionary<string, IntPtr> shaders = new Dictionary<string, IntPtr>(); static volatile bool tried, making, failed; static readonly object gate = new object(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static readonly List<World> all = new List<World>(); static Thread thread; static double size = 1; static int slow, quick;
        /// <summary>Faux si la carte graphique ou Windows ne le permet pas : il reste les fonds tirés de la pochette.</summary>
        public static bool On { get { if (tried && !making) return !failed; /* sans attendre la carte graphique */ lock (gate) if (!tried) { making = tried = true; try { Make(); } catch (Exception e) { Fail(e); } making = false; } return !failed; } }
        static void Fail(Exception e) { if (failed) return; failed = true; Log.Write("Fonds animés indisponibles", e); }
        static void Make()
        {
            if (Environment.GetEnvironmentVariable("DOCKS_FONDS") == "0") throw new NotSupportedException("coupés"); // sert aux essais
            if (Prism.D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, null, 0, 7, out device, out _, out context) < 0) Prism.Ok(Prism.D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, null, 0, 7, out device, out _, out context));
            var dxgi = Prism.Ask(device, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, out IntPtr, int>)Prism.Method(dxgi, 7))(dxgi, out var adapter)); var id = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, ref Guid, out IntPtr, int>)Prism.Method(adapter, 6))(adapter, ref id, out factory)); Marshal.Release(adapter); Marshal.Release(dxgi);
            vertex = Prism.Shader(device, Worlds.Code, "Plein", "vs_4_0", 12); var b = stackalloc int[6]; b[0] = sizeof(Data); b[1] = 0; b[2] = 4 /*constantes*/; b[3] = b[4] = b[5] = 0; Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, void*, out IntPtr, int>)Prism.Method(device, 3))(device, b, null, out constants));
            var q = stackalloc int[2]; q[0] = 0 /*fini de dessiner*/; q[1] = 0; Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, out IntPtr, int>)Prism.Method(device, 24))(device, q, out query));
        }
        static IntPtr Pixel(string name) { if (!shaders.TryGetValue(name, out var s)) shaders[name] = s = Prism.Shader(device, Worlds.Code, name, "ps_4_0", 15); return s; }
        static IntPtr View(IntPtr page) { Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, out IntPtr, int>)Prism.Method(device, 9))(device, page, null, out var v)); return v; }
        static void Draw(IntPtr shader, IntPtr to, int w, int h, Data d)
        {
            d.size = new Vector2(w, h); var c = constants; ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, void*, void*, int, int, void>)Prism.Method(context, 48))(context, constants, 0, null, &d, 0, 0);
            ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Prism.Method(context, 24))(context, 4 /*triangles*/); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int, void>)Prism.Method(context, 11))(context, vertex, IntPtr.Zero, 0); ((delegate* unmanaged[Stdcall]<IntPtr, int, int, IntPtr*, void>)Prism.Method(context, 16))(context, 0, 1, &c);
            ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, IntPtr, void>)Prism.Method(context, 33))(context, 1, &to, IntPtr.Zero); var view = stackalloc float[6]; view[0] = view[1] = view[4] = 0; view[2] = w; view[3] = h; view[5] = 1; ((delegate* unmanaged[Stdcall]<IntPtr, int, float*, void>)Prism.Method(context, 44))(context, 1, view);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int, void>)Prism.Method(context, 9))(context, shader, IntPtr.Zero, 0); ((delegate* unmanaged[Stdcall]<IntPtr, int, int, void>)Prism.Method(context, 13))(context, 3, 0);
        }

        /// <summary>Une petite image fixe d'un fond, pour le choisir.</summary>
        public static BitmapSource Picture(int kind, Hues hues, int w, int h)
        {
            if (!On) return null; IntPtr page = IntPtr.Zero, to = IntPtr.Zero, back = IntPtr.Zero;
            lock (gate)
                try
                {
                    var d = stackalloc int[11]; d[0] = w; d[1] = h; d[2] = d[3] = 1; d[4] = 87 /*BGRA*/; d[5] = 1; d[6] = 0; d[7] = 0; d[8] = 0x20 /*dessinée*/; d[9] = d[10] = 0; Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, void*, out IntPtr, int>)Prism.Method(device, 5))(device, d, null, out page)); to = View(page);
                    d[7] = 3 /*lue par nous*/; d[8] = 0; d[9] = 0x20000; Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, int*, void*, out IntPtr, int>)Prism.Method(device, 5))(device, d, null, out back));
                    Draw(Pixel(Worlds.All[kind].shader), to, w, h, new Data { time = 21, run = 29, kick = .45f, high = .2f, flash = .8f, number = 3 }.With(hues)); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Prism.Method(context, 47))(context, back, page);
                    var at = stackalloc IntPtr[2]; Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, int, int, void*, int>)Prism.Method(context, 14))(context, back, 0, 1, 0, at)); int line = *(int*)(at + 1); var b = BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, at[0], line * h, line); b.Freeze(); ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, void>)Prism.Method(context, 15))(context, back, 0); return b;
                }
                catch (Exception e) { Log.Write("Image d'un fond", e); return null; }
                finally { foreach (var p in new[] { to, page, back }) if (p != IntPtr.Zero) Marshal.Release(p); }
        }

        // ---- Une fenêtre juste derrière celle des paroles : du noir, et les fonds par-dessus. Windows dessine ses images devant le contenu d'une fenêtre, jamais derrière : il en faut donc deux
        public sealed class Floor : IDisposable
        {
            internal readonly Compositor Compositor; readonly DesktopWindowTarget target; internal readonly ContainerVisual Root; readonly IntPtr me, front; public bool Shown { get; private set; }
            public Floor(IntPtr front)
            {
                this.front = front; me = Native.CreateWindowEx(Native.WS_EX_NOREDIRECTIONBITMAP | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE, "Static", "", 0x80000000 /*WS_POPUP*/, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); int on = 1; Native.DwmSetWindowAttribute(me, 12 /*reste visible avec « Afficher le bureau »*/, ref on, 4); Native.DwmSetWindowAttribute(me, 3 /*sans animation*/, ref on, 4);
                try { (Compositor, target) = Backdrop.Under(me); if (target == null) throw new NotSupportedException("pas de composition"); } catch { Native.DestroyWindow(me); throw; }
                Root = Compositor.CreateContainerVisual(); Root.RelativeSizeAdjustment = Vector2.One; var black = Compositor.CreateSpriteVisual(); black.RelativeSizeAdjustment = Vector2.One; black.Brush = Compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0)); Root.Children.InsertAtBottom(black); target.Root = Root;
            }
            /// <summary>Se montre avec son premier fond ; avant, la fenêtre des paroles est pleine.</summary>
            public void Show() { Shown = true; Follow(); }
            /// <summary>Reprend sa place, juste derrière.</summary>
            public void Follow() { if (!Shown || gone) return; Native.GetWindowRect(front, out var r); Native.GetWindowRect(me, out var was); if (Native.GetWindow(front, 2 /*en dessous*/) == me && r.Equals(was)) return; Native.SetWindowPos(me, front, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOACTIVATE | 0x40 /*SHOWWINDOW*/); }
            bool gone; public void Dispose() { if (gone) return; gone = true; target.Dispose(); Native.DestroyWindow(me); }
        }

        // ---- Un fond
        readonly Floor floor; readonly SpriteVisual face; readonly CompositionSurfaceBrush brush; IntPtr swap, target_; readonly int wide, high; readonly string shader; Data data; readonly object mine = new object(); /* ce que dit la fenêtre : jamais le verrou de la carte graphique, sinon elle l'attendrait à chaque image */ bool due; volatile bool gone; double set = -1; readonly Action ready; bool shown;
        /// <param name="ready">Sa première image est là.</param>
        public World(Floor f, int kind, Hues hues, int w, int h, Action ready)
        {
            floor = f; wide = w; high = h; shader = Worlds.All[kind].shader; this.ready = ready; data = new Data { time = 20, run = 20, number = 1 }.With(hues); face = f.Compositor.CreateSpriteVisual(); face.Size = new Vector2(w, h); face.Opacity = 0;
            lock (gate)
            {
                var d = stackalloc int[12]; d[0] = w; d[1] = h; d[2] = 87 /*BGRA*/; d[3] = 0; d[4] = 1; d[5] = 0; d[6] = 0x20; d[7] = 2; d[8] = 0; d[9] = 3; d[10] = 3 /*opaque*/; d[11] = 0; Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, IntPtr, out IntPtr, int>)Prism.Method(factory, 24))(factory, device, d, IntPtr.Zero, out swap));
                var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, int, ref Guid, out IntPtr, int>)Prism.Method(swap, 9))(swap, 0, ref id, out var page)); target_ = View(page); Marshal.Release(page);
            }
            ((Prism.IInterop)(object)f.Compositor).CreateCompositionSurfaceForSwapChain(swap, out var at); var surface = (ICompositionSurface)Marshal.GetObjectForIUnknown(at); Marshal.Release(at);
            brush = f.Compositor.CreateSurfaceBrush(surface); brush.Stretch = CompositionStretch.None; brush.HorizontalAlignmentRatio = brush.VerticalAlignmentRatio = 0; brush.BitmapInterpolationMode = CompositionBitmapInterpolationMode.Linear; face.Brush = brush; f.Root.Children.InsertAtTop(face);
            lock (all) { all.Add(this); if (thread == null) { thread = new Thread(Loop) { IsBackground = true, Name = "Fonds" }; thread.Start(); } }
        }
        /// <summary>Apparaît par-dessus le fond d'avant.</summary>
        void Rise(int ms) { if (ms <= 0) { face.Opacity = 1; return; } var a = floor.Compositor.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(1, 1); a.Duration = TimeSpan.FromMilliseconds(ms); face.StartAnimation("Opacity", a); }
        public int Fade = 0;

        double since = 9;
        /// <param name="kick">La basse.</param><param name="high">Les aigus.</param>
        public void Step(double dt, double kick, double treble)
        {
            lock (mine)
            {
                data.time += (float)dt; data.run += (float)(dt * (.75 + 3.4 * kick)); data.kick = (float)kick; data.high = (float)treble;
                // Un éclair tombe sur une basse franche, jamais deux de suite de trop près, et toujours ailleurs.
                since += dt; if (kick > .72 && since > 2.6) { since = 0; data.number = (data.number * 7 + 3) % 97; } data.flash = (float)(since > 1.2 ? 0 : Math.Exp(-since / .22) * (since > .09 && since < .15 ? .35 : 1)); due = true;
            }
            wake.Set();
        }
        public void Paint(Hues h) { lock (mine) { data = data.With(h); due = true; } wake.Set(); }
        public void Dispose() { if (gone) return; lock (all) all.Remove(this); lock (gate) { gone = true; if (target_ != IntPtr.Zero) Marshal.Release(target_); if (swap != IntPtr.Zero) Marshal.Release(swap); target_ = swap = IntPtr.Zero; } floor.Root.Children.Remove(face); face.Dispose(); brush.Dispose(); }

        static void Loop()
        {
            while (true) { wake.WaitOne(); World[] now; lock (all) now = all.ToArray(); foreach (var w in now) try { w.Next(); } catch (Exception e) { Fail(e); return; } }
        }
        void Next()
        {
            double use; bool first; Data d; lock (mine) { if (!due) return; due = false; d = data; }
            lock (gate)
            {
                if (gone) return; use = size; var s = Pixel(shader); long t = System.Diagnostics.Stopwatch.GetTimestamp(); int w = (int)Math.Round(wide * use), h = (int)Math.Round(high * use); Draw(s, target_, w, h, d);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Prism.Method(context, 28))(context, query); int done = 0; while (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, int, int, int>)Prism.Method(context, 29))(context, query, &done, 4, 0) == 1 && Ms(t) < 400) Thread.Sleep(Ms(t) > 2 ? 1 : 0);
                double took = Ms(t); Prism.Ok(((delegate* unmanaged[Stdcall]<IntPtr, int, int, int>)Prism.Method(swap, 8))(swap, 0, 0)); first = !shown; shown = true;
                // Trop lent plusieurs fois de suite : plus petit. Largement à l'aise pendant dix secondes : plus grand.
                if (!first) { if (took > 9) { quick = 0; if (++slow > 6 && size > .3) { slow = 0; size = Math.Max(.3, size * (took > 30 ? .6 : .82)); } } else { slow = 0; if (took < 3.5 && size < 1) { if (++quick > 600) { quick = 0; size = Math.Min(1, size * 1.2); } } else quick = 0; } }
            }
            if (use != set) { set = use; System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (gone) return; brush.Scale = new Vector2((float)(wide / Math.Round(wide * use)), (float)(high / Math.Round(high * use))); })); }
            if (first) System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (gone) return; Rise(Fade); ready(); }));
            double Ms(long from) => (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        [StructLayout(LayoutKind.Sequential)] struct Data
        {
            public Vector2 size; public float time, kick; public Vector4 c0, c1, c2, c3; public float high, run, flash, number;
            public Data With(Hues h) { var d = this; d.c0 = V(h.Vivid); d.c1 = V(h.Second); d.c2 = V(h.Light); d.c3 = V(h.Dark); return d; }
            static Vector4 V(Color c) => new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, 1);
        }
    }
}
