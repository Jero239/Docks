using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using WColor = Windows.UI.Color;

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
        readonly Ring[] rings = new Ring[Rings.Length]; readonly ShapeVisual light; readonly CompositionRoundedRectangleGeometry outline, edge, inner; double scale = 1, blur = -1; RECT area; Vector4 laid = new Vector4(-1); float round_;
        /// <summary>Tout le verre, sans découpe : elle se fait autour.</summary>
        public readonly ContainerVisual Root;

        sealed class Ring { public ContainerVisual Box; public CompositionRoundedRectangleGeometry Clip; public readonly SpriteVisual[] Parts = new SpriteVisual[8]; public readonly CompositionSurfaceBrush[] Brushes = new CompositionSurfaceBrush[8]; }

        public Liquid(IntPtr hwnd)
        {
            this.hwnd = hwnd; var c = Compositor; Hide(hwnd); Root = c.CreateContainerVisual(); behind = c.CreateContainerVisual(); sharp = c.CreateContainerVisual(); sharp.Children.InsertAtTop(behind);
            seen = c.CreateVisualSurface(); seen.SourceVisual = sharp; raw = Plain(seen); blurred = c.CreateSpriteVisual(); soft = c.CreateVisualSurface(); soft.SourceVisual = blurred;
            flat = c.CreateSpriteVisual(); flat.Brush = Plain(soft); Root.Children.InsertAtTop(flat);
            for (int i = 0; i < rings.Length; i++)
            {
                // Du plus large au plus petit : chacun recouvre l'intérieur du précédent.
                var r = rings[i] = new Ring { Box = c.CreateContainerVisual(), Clip = c.CreateRoundedRectangleGeometry() }; r.Box.Clip = c.CreateGeometricClip(r.Clip); for (int k = 0; k < 8; k++) { var s = r.Parts[k] = c.CreateSpriteVisual(); s.Brush = r.Brushes[k] = Plain(soft); r.Box.Children.InsertAtTop(s); }
                Root.Children.InsertAtTop(r.Box);
            }
            var mid = c.CreateSpriteVisual(); core = mid; core.Brush = Plain(soft); coreClip = c.CreateRoundedRectangleGeometry(); core.Clip = c.CreateGeometricClip(coreClip); Root.Children.InsertAtTop(core);
            tint = c.CreateSpriteVisual(); veil = c.CreateColorBrush(); tint.Brush = veil; Root.Children.InsertAtTop(tint);
            light = c.CreateShapeVisual(); outline = c.CreateRoundedRectangleGeometry(); edge = c.CreateRoundedRectangleGeometry(); inner = c.CreateRoundedRectangleGeometry(); rim = Stroke(outline); glow = Stroke(edge); fade = Stroke(inner); Root.Children.InsertAtTop(light);
        }
        readonly SpriteVisual core, tint; readonly CompositionColorBrush veil; readonly CompositionRoundedRectangleGeometry coreClip; readonly CompositionSpriteShape rim, glow, fade;
        static CompositionSurfaceBrush Plain(CompositionVisualSurface s) { var b = compositor.CreateSurfaceBrush(s); b.Stretch = CompositionStretch.None; b.HorizontalAlignmentRatio = b.VerticalAlignmentRatio = 0; return b; }
        CompositionSpriteShape Stroke(CompositionGeometry g) { var s = compositor.CreateSpriteShape(g); light.Shapes.Add(s); return s; }

        /// <summary>Cette fenêtre ne se voit pas dans ce que montre le verre.</summary>
        public static void Hide(IntPtr h) { var on = Marshal.AllocHGlobal(4); Marshal.WriteInt32(on, 1); var a = new Attribute_ { what = 13 /*EXCLUDED_FROM_LIVEPREVIEW*/, data = on, size = 4 }; SetWindowCompositionAttribute(h, ref a); Marshal.FreeHGlobal(on); }

        /// <summary>L'endroit de l'écran, en pixels, et l'échelle de l'écran. Faux si Windows refuse son image.</summary>
        public bool Place(RECT r, double scale)
        {
            this.scale = scale; if (thumb != IntPtr.Zero && r.Left == area.Left && r.Top == area.Top && r.Right == area.Right && r.Bottom == area.Bottom) return true; area = r; laid = new Vector4(-1);
            int w = r.Right - r.Left, h = r.Bottom - r.Top, vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79), pad = Pad;
            if (thumb == IntPtr.Zero)
            {
                // Le fond d'écran, puis toutes les fenêtres.
                var p = new Props { flags = 1 | 2 | 4 | 8 | 16 | 0x4000000, to = new RECT { Right = vw, Bottom = vh }, from = new RECT { Right = vw, Bottom = vh }, opacity = 255, visible = 1 };
                if (DwmpCreateSharedThumbnailVisual(hwnd, FindWindow("Progman", null), 2, ref p, device, out var desk, out _) >= 0) { wall = (Visual)Marshal.GetObjectForIUnknown(desk); Marshal.Release(desk); behind.Children.InsertAtBottom(wall); }
                if (DwmpCreateSharedMultiWindowVisual(hwnd, device, out var all, out thumb) < 0) { thumb = IntPtr.Zero; return false; } windows = (Visual)Marshal.GetObjectForIUnknown(all); Marshal.Release(all); behind.Children.InsertAtTop(windows);
            }
            if (wall != null) wall.Offset = new Vector3(vx - r.Left + pad, vy - r.Top + pad, 0);
            var from = new RECT { Left = r.Left - pad, Top = r.Top - pad, Right = r.Right + pad, Bottom = r.Bottom + pad }; var size = new Size_ { w = w + 2 * pad, h = h + 2 * pad }; if (DwmpUpdateSharedMultiWindowVisual(thumb, null, 0, new[] { hwnd }, 1, ref from, ref size, 1) < 0) return false;
            var whole = new Vector2(size.w, size.h); sharp.Size = seen.SourceSize = blurred.Size = soft.SourceSize = whole; return true;
        }
        /// <summary>L'image dépasse du verre, pour que le flou reste juste jusqu'au bord.</summary>
        int Pad => (int)Math.Ceiling(24 * scale); Visual wall, windows;

        /// <summary>Le flou, de 0 à 1, et la lumière du bord.</summary>
        public void Look(double amount, bool dark, WColor color)
        {
            veil.Color = color;
            double dev = (.4 + 11 * amount * amount) * scale; if (Math.Abs(dev - blur) > .01) { blur = dev; var old = blurred.Brush; blurred.Brush = Softened(raw, (float)dev, 1.45f); if (old != raw) old?.Dispose(); }
            float k = (float)scale; rim.StrokeThickness = k; glow.StrokeThickness = 2.5f * k; fade.StrokeThickness = 5 * k;
            void Paint(CompositionSpriteShape s, params (float at, byte alpha)[] stops) { var b = compositor.CreateLinearGradientBrush(); b.StartPoint = new Vector2(0, 0); b.EndPoint = new Vector2(1, 1); b.MappingMode = CompositionMappingMode.Relative; foreach (var (at, alpha) in stops) b.ColorStops.Add(compositor.CreateColorGradientStop(at, WColor.FromArgb(alpha, 255, 255, 255))); var was = s.StrokeBrush; s.StrokeBrush = b; was?.Dispose(); }
            byte A(double a) => (byte)(255 * a * (dark ? .8 : 1));
            Paint(rim, (0, A(.85)), (.22f, A(.42)), (.5f, A(.14)), (.78f, A(.34)), (1, A(.7))); Paint(glow, (0, A(.26)), (.3f, A(.07)), (.5f, 0), (.7f, A(.05)), (1, A(.2))); Paint(fade, (0, A(.09)), (.3f, 0), (.7f, 0), (1, A(.07)));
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
            core.Size = size; ((CompositionSurfaceBrush)core.Brush).Offset = home; coreClip.Offset = new Vector2(at); coreClip.Size = size - new Vector2(2 * at); coreClip.CornerRadius = new Vector2(Math.Max(0, R - at));
            tint.Size = size; light.Size = size; float s = (float)scale; void In(CompositionRoundedRectangleGeometry o, float by) { o.Offset = new Vector2(by); o.Size = Vector2.Max(Vector2.Zero, size - new Vector2(2 * by)); o.CornerRadius = new Vector2(Math.Max(0, R - by)); } In(outline, s / 2); In(edge, 1.75f * s); In(inner, 3.5f * s);
        }

        public void Dispose() { if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; Root.Dispose(); sharp.Dispose(); blurred.Dispose(); seen.Dispose(); soft.Dispose(); }

        // ---- Flou et couleurs plus vives : deux effets de Direct2D, décrits à la main
        static CompositionBrush Softened(CompositionBrush of, float dev, float vivid)
        {
            float s = vivid, r = .213f * (1 - s), g = .715f * (1 - s), b = .072f * (1 - s); var m = new[] { r + s, r, r, 0, g, g + s, g, 0, b, b, b + s, 0, 0, 0, 0, 1, 0, 0, 0, 0 };
            var color = new Effect("921F03D6-641C-47DF-852D-B4BB6153AE11", m, 1u, false) { From = new CompositionEffectSourceParameter("s") }; var made = compositor.CreateEffectFactory(new Effect("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5", dev, 0u, 1u) { From = color }).CreateBrush(); made.SetSourceParameter("s", of); return made;
        }
        [ComVisible(true)] public sealed class Effect : IGraphicsEffect, IGraphicsEffectSource, IEffectInterop
        {
            readonly Guid id; readonly object[] values; internal IGraphicsEffectSource From; public string Name { get; set; } = ""; static readonly IValues make = (IValues)WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue)); const int Bad = unchecked((int)0x80070057);
            internal Effect(string id, params object[] v) { this.id = new Guid(id); values = v; }
            int IEffectInterop.GetEffectId(out Guid i) { i = id; return 0; }
            int IEffectInterop.GetNamedPropertyMapping(string n, out uint i, out int m) { i = 0; m = 0; return Bad; }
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
