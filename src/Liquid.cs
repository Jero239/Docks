using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Effects;
using Windows.UI.Composition;

namespace Docks
{
    /// <summary>
    /// Le Liquid Glass : un verre épais, plat au milieu et bombé sur ses bords. Il montre l'image vivante de ce qui est derrière, à peine floutée ;
    /// sur les bords, chaque anneau la prend un peu plus à l'intérieur, comme une lentille. Tout est fait par Windows, sur la carte graphique.
    /// </summary>
    sealed class Liquid
    {
        /// <summary>Les anneaux du bord vers l'intérieur, en points : fins là où la courbe est forte.</summary>
        static readonly double[] Rings = { 1, 1, 1, 1, 1, 1, 1.5, 1.5, 2, 2, 2.5, 3 };
        static readonly string Lab = "," + Environment.GetEnvironmentVariable("DOCKS_LAB") + ","; static bool L(string s) => Lab.Contains("," + s + ",");
        const double Pull = 15; // de combien l'image est déviée tout au bord

        static IntPtr device; static Compositor compositor;
        /// <summary>Le compositeur capable de lire l'image du bureau ; nul si cette version de Windows ne le permet pas.</summary>
        public static Compositor Compositor { get { if (!tried) { tried = true; try { Make(); } catch (Exception) { compositor = null; device = IntPtr.Zero; } } return compositor; } }
        static bool tried;
        static void Make()
        {
            if (D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, null, 0, 7, out var d3d, out _, out _) < 0 && D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, null, 0, 7, out d3d, out _, out _) < 0) return;
            var dxgi = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, ref dxgi, out var at)); var desk = new Guid("5F4633FE-1E08-4CB8-8C75-CE24333F5602");
            Marshal.ThrowExceptionForHR(((IInteropFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(Compositor))).CreateInteropCompositor(at, IntPtr.Zero, ref desk, out device)); compositor = (Compositor)Marshal.GetObjectForIUnknown(device); Marshal.Release(at); Marshal.Release(d3d);
        }

        readonly IntPtr hwnd; readonly ContainerVisual behind, sharp; readonly CompositionVisualSurface seen, soft; readonly SpriteVisual blurred, flat; readonly CompositionSurfaceBrush raw; IntPtr thumb;
        readonly Ring[] rings = new Ring[Rings.Length]; double scale = 1, blur = -1, amount; RECT area; IntPtr[] own = new IntPtr[0], others = new IntPtr[0], without; static readonly HashSet<IntPtr> glasses = new HashSet<IntPtr>(); Vector4 laid = new Vector4(-1); float round_;
        /// <summary>Tout le verre, sans découpe : elle se fait autour.</summary>
        public readonly ContainerVisual Root;

        sealed class Ring { public ContainerVisual Box; public CompositionRoundedRectangleGeometry Clip; public readonly SpriteVisual[] Parts = new SpriteVisual[8]; public readonly CompositionSurfaceBrush[] Brushes = new CompositionSurfaceBrush[8]; }

        public Liquid(IntPtr hwnd)
        {
            this.hwnd = hwnd; var c = Compositor; Hide(hwnd); lock (glasses) glasses.Add(hwnd); Root = c.CreateContainerVisual(); behind = c.CreateContainerVisual(); sharp = c.CreateContainerVisual(); sharp.Children.InsertAtTop(behind);
            seen = c.CreateVisualSurface(); seen.SourceVisual = sharp; raw = Plain(seen); blurred = c.CreateSpriteVisual(); soft = c.CreateVisualSurface(); if (!L("sanssoft")) soft.SourceVisual = blurred; else soft = seen;
            flat = c.CreateSpriteVisual(); flat.Brush = Plain(soft); if (!L("sansflat")) Root.Children.InsertAtTop(flat);
            for (int i = 0; i < rings.Length; i++)
            {
                // Du plus large au plus petit : chacun recouvre l'intérieur du précédent.
                var r = rings[i] = new Ring { Box = c.CreateContainerVisual(), Clip = c.CreateRoundedRectangleGeometry() }; r.Box.Clip = c.CreateGeometricClip(r.Clip); for (int k = 0; k < 8; k++) { var s = r.Parts[k] = c.CreateSpriteVisual(); s.Brush = r.Brushes[k] = Plain(soft); r.Box.Children.InsertAtTop(s); }
                if (!L("sansanneaux")) Root.Children.InsertAtTop(r.Box);
            }
            var mid = c.CreateSpriteVisual(); core = mid; core.Brush = Plain(soft); coreClip = c.CreateRoundedRectangleGeometry(); core.Clip = c.CreateGeometricClip(coreClip); if (!L("sanscoeur")) Root.Children.InsertAtTop(core);
           
        }
        readonly SpriteVisual core; readonly CompositionRoundedRectangleGeometry coreClip;
        static CompositionSurfaceBrush Plain(CompositionVisualSurface s) { var b = compositor.CreateSurfaceBrush(s); b.Stretch = CompositionStretch.None; b.HorizontalAlignmentRatio = b.VerticalAlignmentRatio = 0; return b; }

        /// <summary>Sans cette marque, Windows refuse de lui donner l'image du bureau.</summary>
        static void Hide(IntPtr h) { var on = Marshal.AllocHGlobal(4); Marshal.WriteInt32(on, 1); var a = new Attribute_ { what = 13 /*EXCLUDED_FROM_LIVEPREVIEW*/, data = on, size = 4 }; SetWindowCompositionAttribute(h, ref a); Marshal.FreeHGlobal(on); }

        /// <summary>L'endroit de l'écran, en pixels, et l'échelle de l'écran. Faux si Windows refuse son image.</summary>
        public bool Place(RECT r, double scale)
        {
            var screen = new RECT { Left = GetSystemMetrics(76), Top = GetSystemMetrics(77) }; screen.Right = screen.Left + GetSystemMetrics(78); screen.Bottom = screen.Top + GetSystemMetrics(79); var hide = Own(); int pad;
            lock (gate)
            {
                this.scale = scale; pad = Pad; bool first = thumb == IntPtr.Zero, fresh = first || !screen.Equals(whole) || !hide.SequenceEqual(own); if (!fresh && r.Equals(area)) return true; if (!r.Equals(area)) laid = new Vector4(-1); area = r; whole = screen; own = hide; if (first) others = Others(Behind.Windows()); without = own.Concat(others).ToArray();
                if (first)
                {
                    // Le fond d'écran, puis toutes les fenêtres.
                    var size = new RECT { Right = screen.Right - screen.Left, Bottom = screen.Bottom - screen.Top }; var p = new Props { flags = 1 | 2 | 4 | 8 | 16 | 0x4000000, to = size, from = size, opacity = 255, visible = 1 };
                    if (DwmpCreateSharedThumbnailVisual(hwnd, FindWindow("Progman", null), 2, ref p, device, out var desk, out _) >= 0) { wall = (Visual)Marshal.GetObjectForIUnknown(desk); Marshal.Release(desk); if (!L("sansfond")) behind.Children.InsertAtBottom(wall); }
                    if (DwmpCreateSharedMultiWindowVisual(hwnd, device, out var all, out thumb) < 0) { thumb = IntPtr.Zero; return false; } windows = (Visual)Marshal.GetObjectForIUnknown(all); Marshal.Release(all); if (!L("sansfenetres")) behind.Children.InsertAtTop(windows);
                }
                if (fresh && !Ask()) { print = 0; return false; }
            }
            // Tout l'écran est là : bouger le verre ne redemande rien à Windows.
            var at = new Vector3(screen.Left - r.Left + pad, screen.Top - r.Top + pad, 0); if (wall != null) wall.Offset = at; windows.Offset = at;
            sharp.Size = seen.SourceSize = blurred.Size = soft.SourceSize = new Vector2(r.Right - r.Left + 2 * pad, r.Bottom - r.Top + 2 * pad); return true;
        }
        readonly object gate = new object(); RECT whole; int print;
        bool Ask() { var from = whole; var size = new Size_ { w = whole.Right - whole.Left, h = whole.Bottom - whole.Top }; return DwmpUpdateSharedMultiWindowVisual(thumb, null, 0, without, without.Length, ref from, ref size, 1) >= 0 && (Worked = true); }
        /// <summary>Windows a déjà donné son image une fois.</summary>
        public static bool Worked { get; private set; }
        /// <summary>Redemande l'image si une fenêtre a bougé derrière ce verre. Appelé par un autre fil.</summary>
        internal bool Refresh(List<(IntPtr h, RECT r)> all)
        {
            lock (gate)
            {
                if (thumb == IntPtr.Zero) return false; int pad = Pad, n = 17; others = Others(all); without = own.Concat(others).ToArray(); foreach (var h in others) n = unchecked(n * 31 + h.GetHashCode());
                foreach (var (h, r) in all) if (r.Left < area.Right + pad && r.Right > area.Left - pad && r.Top < area.Bottom + pad && r.Bottom > area.Top - pad && Array.IndexOf(without, h) < 0) n = unchecked((((n * 31 + h.GetHashCode()) * 31 + r.Left) * 31 + r.Top) * 31 + r.Right * 7 + r.Bottom);
                if (n == print) return false; bool got = Ask(); print = got ? n : 0; return got;
            }
        }
        /// <summary>
        /// Les autres verres, sauf ceux posés dessous et touchés par celui-ci. Deux verres qui se montreraient l'un l'autre se redessineraient sans fin.
        /// </summary>
        IntPtr[] Others(List<(IntPtr h, RECT r)> all)
        {
            var l = new List<IntPtr>(); int pad = Pad, me = all.FindIndex(w => w.h == hwnd); // pas encore à l'écran : il va s'ouvrir devant
            lock (glasses) for (int i = 0; i < all.Count; i++) { var (h, r) = all[i]; if (h != hwnd && glasses.Contains(h) && (i < me || r.Left >= area.Right + pad || r.Right <= area.Left - pad || r.Top >= area.Bottom + pad || r.Bottom <= area.Top - pad)) l.Add(h); }
            return l.ToArray();
        }
        /// <summary>La fenêtre du verre et celles posées dessus : son propre contenu ne s'y reflète pas.</summary>
        IntPtr[] Own()
        {
            var l = new List<IntPtr> { hwnd }; var all = new List<IntPtr>(); EnumThreadWindows(GetCurrentThreadId(), (h, _) => { all.Add(h); return true; }, IntPtr.Zero);
            foreach (var h in all) { var o = h; for (int i = 0; i < 6 && o != IntPtr.Zero; i++) if ((o = Native.GetWindow(o, 4 /*GW_OWNER*/)) == hwnd) { l.Add(h); break; } } return l.ToArray();
        }
        delegate bool Each(IntPtr h, IntPtr l); [DllImport("user32")] static extern bool EnumThreadWindows(uint thread, Each f, IntPtr l); [DllImport("kernel32")] static extern uint GetCurrentThreadId();
        /// <summary>L'image dépasse du verre, pour que le flou reste juste jusqu'au bord.</summary>
        int Pad => (int)Math.Ceiling(24 * scale); Visual wall, windows;

        /// <summary>Le flou, de 0 à 1. Un grand verre est plus épais, donc plus flou : on y lit du texte.</summary>
        public void Blur(double v) { amount = v; Soften(); }
        bool dark; static readonly CompositionEffectFactory[] made = new CompositionEffectFactory[2];
        void Soften()
        {
            double dev = (.4 + 11 * amount * amount) * scale * (Math.Min(laid.Z, laid.W) > 140 * scale ? 1.8 : 1); if (Math.Abs(dev - blur) < .01 && dark == Theme.Dark) return;
            // Un seul effet pour tous les verres : Windows ne le prépare qu'une fois, et une fenêtre s'ouvre avec le sien.
            if (blurred.Brush == null || dark != Theme.Dark) { dark = Theme.Dark; var old = blurred.Brush; blurred.Brush = Softened(raw, dark); old?.Dispose(); }
            blur = dev; blurred.Brush.Properties.InsertScalar("flou.BlurAmount", (float)dev);
        }

        /// <summary>De combien l'image est déviée à cette distance du bord.</summary>
        static double Bend(double d, double wide) { double left = Math.Max(0, 1 - d / wide); return Pull * Math.Pow(left, 2.3); }

        /// <summary>La forme du verre, en pixels, dans la fenêtre.</summary>
        public void Shape(double x, double y, double w, double h, double radius)
        {
            var now = new Vector4((float)x, (float)y, (float)w, (float)h); if (now == laid && round_ == (float)radius) return; laid = now; round_ = (float)radius; Root.Offset = new Vector3(now.X, now.Y, 0); var size = new Vector2(now.Z, now.W); if (w < 2 || h < 2) return;
            float pad = Pad, W = now.Z, H = now.W, R = Math.Min(round_, Math.Min(W, H) / 2); var home = new Vector2(-pad - now.X, -pad - now.Y); // où commence l'image dans le verre
            float wide = 0; foreach (var r in Rings) wide += (float)(r * scale); float shrink = Math.Min(1, (Math.Min(W, H) / 2 - 1) / wide), at = 0; wide *= shrink; double points = wide / scale;
            flat.Size = size; ((CompositionSurfaceBrush)flat.Brush).Offset = home;
            for (int i = 0; i < rings.Length; i++)
            {
                float thick = (float)(Rings[i] * scale) * shrink, mid = at + thick / 2, move = (float)(Bend(mid / scale, points) * scale) * shrink, over = thick + 1, r = Math.Max(0, R - at); var g = rings[i]; g.Box.Size = size; g.Clip.Offset = new Vector2(at); g.Clip.Size = size - new Vector2(2 * at); g.Clip.CornerRadius = new Vector2(r);
                float from = Math.Max(R, at); var long_ = W - 2 * from; var tall = H - 2 * from;
                Put(0, from, at, long_, over, 1, default, new Vector2(0, move)); Put(1, from, H - at - over, long_, over, 1, default, new Vector2(0, -move)); Put(2, at, from, over, tall, 1, default, new Vector2(move, 0)); Put(3, W - at - over, from, over, tall, 1, default, new Vector2(-move, 0));
                // Dans un coin, l'image se resserre vers le centre de l'arrondi.
                float rad = R - mid, k = rad > .5f ? (rad - move) / rad : 0; bool any = R - at > .5f; if (Math.Abs(k) < .04f) k = .04f;
                Put(4, 0, 0, any ? R : 0, R, k, new Vector2(R, R), default); Put(5, W - R, 0, any ? R : 0, R, k, new Vector2(W - R, R), default); Put(6, 0, H - R, any ? R : 0, R, k, new Vector2(R, H - R), default); Put(7, W - R, H - R, any ? R : 0, R, k, new Vector2(W - R, H - R), default);
                at += thick;
                void Put(int n, float px, float py, float pw, float ph, float zoom, Vector2 center, Vector2 shift)
                {
                    var v = g.Parts[n]; v.Offset = new Vector3(px, py, 0); v.Size = new Vector2(Math.Max(0, pw), Math.Max(0, ph)); var b = g.Brushes[n]; b.Scale = new Vector2(1 / zoom); b.Offset = zoom == 1 ? home - new Vector2(px, py) - shift : center + (home - center) / zoom - new Vector2(px, py);
                }
            }
            core.Size = size; ((CompositionSurfaceBrush)core.Brush).Offset = home; coreClip.Offset = new Vector2(at); coreClip.Size = size - new Vector2(2 * at); coreClip.CornerRadius = new Vector2(Math.Max(0, R - at)); Soften();
        }

        public void Dispose() { Behind.Remove(this); lock (glasses) glasses.Remove(hwnd); lock (gate) { if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; } Root.Dispose(); sharp.Dispose(); blurred.Dispose(); seen.Dispose(); soft.Dispose(); }

        // ---- Flou et couleurs plus vives : des effets de Direct2D, décrits à la main. En sombre, ce qui est clair derrière s'assombrit, pour que le texte blanc se lise.
        static CompositionBrush Softened(CompositionBrush of, bool dark)
        {
            int n = dark ? 1 : 0;
            if (made[n] == null)
            {
                float s = 1.4f, r = .213f * (1 - s), g = .715f * (1 - s), b = .072f * (1 - s); var m = new[] { r + s, r, r, 0, g, g + s, g, 0, b, b, b + s, 0, 0, 0, 0, 1, 0, 0, 0, 0 };
                IGraphicsEffectSource from = new Effect("921F03D6-641C-47DF-852D-B4BB6153AE11", m, 1u, true) { From = new CompositionEffectSourceParameter("s") };
                if (dark) from = new Effect("409444C4-C419-41A0-B0C1-8CD0C0A18E42", .66f, .85f, 0f, false, .66f, .85f, 0f, false, .66f, .85f, 0f, false, 1f, 1f, 0f, true, false) { From = from };
                made[n] = compositor.CreateEffectFactory(new Effect("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5", 3f, 0u, 1u) { From = from, Name = "flou", Moves = "BlurAmount" }, new[] { "flou.BlurAmount" });
            }
            var brush = made[n].CreateBrush(); brush.SetSourceParameter("s", of); return brush;
        }
        [ComVisible(true)] public sealed class Effect : IGraphicsEffect, IGraphicsEffectSource, IEffectInterop
        {
            readonly Guid id; readonly object[] values; internal IGraphicsEffectSource From; internal string Moves; // sa première valeur, si elle change en route
            public string Name { get; set; } = ""; static readonly IValues make = (IValues)WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue)); const int Bad = unchecked((int)0x80070057);
            internal Effect(string id, params object[] v) { this.id = new Guid(id); values = v; }
            int IEffectInterop.GetEffectId(out Guid i) { i = id; return 0; }
            int IEffectInterop.GetNamedPropertyMapping(string n, out uint i, out int m) { i = 0; m = n == Moves ? 1 /*telle quelle*/ : 0; return n == Moves ? 0 : Bad; }
            int IEffectInterop.GetPropertyCount(out uint n) { n = (uint)values.Length; return 0; }
            int IEffectInterop.GetProperty(uint i, out IntPtr v) { v = IntPtr.Zero; if (i >= values.Length) return Bad; switch (values[i]) { case float f: v = make.CreateSingle(f); break; case uint u: v = make.CreateUInt32(u); break; case bool b: v = make.CreateBoolean(b); break; case float[] l: v = make.CreateSingleArray(l.Length, l); break; } return 0; }
            int IEffectInterop.GetSource(uint i, out IGraphicsEffectSource s) { s = From; return i == 0 ? 0 : Bad; }
            int IEffectInterop.GetSourceCount(out uint n) { n = 1; return 0; }
        }
        [ComImport, Guid("2FC57384-A068-44D7-A331-30982FCF7177"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IEffectInterop
        {
            [PreserveSig] int GetEffectId(out Guid id); [PreserveSig] int GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name, out uint index, out int mapping); [PreserveSig] int GetPropertyCount(out uint n);
            [PreserveSig] int GetProperty(uint i, out IntPtr value); [PreserveSig] int GetSource(uint i, out IGraphicsEffectSource s); [PreserveSig] int GetSourceCount(out uint n);
        }
        [ComImport, Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)] interface IValues
        {
            IntPtr CreateEmpty(); IntPtr CreateUInt8(byte v); IntPtr CreateInt16(short v); IntPtr CreateUInt16(ushort v); IntPtr CreateInt32(int v); IntPtr CreateUInt32(uint v); IntPtr CreateInt64(long v); IntPtr CreateUInt64(ulong v); IntPtr CreateSingle(float v); IntPtr CreateDouble(double v); IntPtr CreateChar16(char v);
            IntPtr CreateBoolean([MarshalAs(UnmanagedType.U1)] bool v); void String_(); void Inspectable_(); void Guid_(); void DateTime_(); void TimeSpan_(); void Point_(); void Size_(); void Rect_(); void Bytes_(); void Shorts_(); void UShorts_(); void Ints_(); void UInts_(); void Longs_(); void ULongs_();
            IntPtr CreateSingleArray(int n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] v);
        }

        // ---- Windows
        [StructLayout(LayoutKind.Sequential)] struct Size_ { public int w, h; } [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Props { public uint flags; public RECT to, from; public byte opacity; public int visible, client; } [StructLayout(LayoutKind.Sequential)] struct Attribute_ { public int what; public IntPtr data; public int size; }
        [DllImport("dwmapi", EntryPoint = "#147")] static extern int DwmpCreateSharedThumbnailVisual(IntPtr to, IntPtr from, uint flags, ref Props p, IntPtr device, out IntPtr visual, out IntPtr id);
        [DllImport("dwmapi", EntryPoint = "#163")] static extern int DwmpCreateSharedMultiWindowVisual(IntPtr to, IntPtr device, out IntPtr visual, out IntPtr id);
        [DllImport("dwmapi", EntryPoint = "#164")] static extern int DwmpUpdateSharedMultiWindowVisual(IntPtr id, IntPtr[] with, int nw, IntPtr[] without, int nwo, ref RECT from, ref Size_ size, uint flags);
        [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("d3d11")] static extern int D3D11CreateDevice(IntPtr a, int type, IntPtr soft, uint flags, int[] levels, int n, uint sdk, out IntPtr device, out int level, out IntPtr context);
        [DllImport("user32")] static extern bool SetWindowCompositionAttribute(IntPtr h, ref Attribute_ a); [DllImport("user32")] static extern int GetSystemMetrics(int i); [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
        [ComImport, Guid("22118adf-23f1-4801-bcfa-66cbf48cc51b"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)] interface IInteropFactory { [PreserveSig] int CreateInteropCompositor(IntPtr device, IntPtr callback, ref Guid iid, out IntPtr instance); [PreserveSig] int CheckEnabled(out bool a, out bool b); }
    }
}
