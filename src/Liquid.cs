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
    /// Le Liquid Glass : une goutte de verre, bombée sur ses bords. Elle montre l'image vivante de ce qui est derrière, à peine floutée ;
    /// sur les bords, elle est prise un peu plus à l'intérieur et s'étire, comme sous une loupe. Tout est fait par Windows, sur la carte graphique.
    /// </summary>
    sealed class Liquid
    {
        const double Pull = 12; // de combien l'image est déviée tout au bord

        static IntPtr device; static Compositor compositor;
        /// <summary>Le compositeur capable de lire l'image du bureau ; nul si cette version de Windows ne le permet pas.</summary>
        public static Compositor Compositor { get { if (!tried) { tried = true; try { Make(); } catch (Exception e) { compositor = null; device = IntPtr.Zero; Log.Write("Liquid Glass impossible", e); } Log.Write($"Docks {typeof(Liquid).Assembly.GetName().Version.ToString(3)}, Liquid Glass : {(compositor == null ? "remplacé par un flou simple" : Prism.On ? "complet, avec ses reflets" : "sans reflets")}"); } return compositor; } }
        static bool tried;
        static void Make()
        {
            if (D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, null, 0, 7, out var d3d, out _, out _) < 0 && D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, null, 0, 7, out d3d, out _, out _) < 0) return;
            var dxgi = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, ref dxgi, out var at)); var desk = new Guid("5F4633FE-1E08-4CB8-8C75-CE24333F5602");
            Marshal.ThrowExceptionForHR(((IInteropFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(Compositor))).CreateInteropCompositor(at, IntPtr.Zero, ref desk, out device)); compositor = (Compositor)Marshal.GetObjectForIUnknown(device); Marshal.Release(at); Marshal.Release(d3d);
        }

        readonly IntPtr hwnd; readonly ContainerVisual behind, sharp; IntPtr thumb; readonly Part[] parts = new Part[9];
        double scale = 1, blur = -1, amount; RECT area; IntPtr[] own = new IntPtr[0], others = new IntPtr[0], without; Vector4 laid = new Vector4(-1); float round_;
        /// <summary>Tout le verre, sans découpe : elle se fait autour.</summary>
        public readonly ContainerVisual Root;
        /// <summary>Les reflets et la vraie déviation. En attendant leur première image, ou si la carte graphique les refuse, les neuf morceaux.</summary>
        Prism prism; readonly ContainerVisual plain; readonly SpriteVisual cover; readonly string tone; bool running; readonly Action<bool?> toned; bool night;
        /// <summary>Faux s'il suit le mode de Windows, vrai s'il devient clair ou sombre d'après ce qui est derrière.</summary>
        public bool Adapts => prism != null; bool Night => prism == null ? Theme.Dark : night;
        /// <summary>Le ton à montrer d'abord ; il se corrige à sa première image.</summary>
        public void Begin(bool n) { night = n; prism?.Begin(n); Soften(); Colour(); }
        void Turned(bool n) { if (prism == null) return; night = n; Soften(); Colour(); toned(n); }

        /// <summary>
        /// Un morceau du verre : le milieu, un côté ou un coin. Windows refait le flou pour chaque morceau qui s'en sert, à chaque image : il y en a donc peu, et chacun ne floute que sa part de l'écran.
        /// </summary>
        sealed class Part { public CompositionVisualSurface Seen, Soft; public SpriteVisual Blurred, Face; public CompositionSurfaceBrush Raw, Brush; }

        /// <param name="toned">Prévenu quand il devient sombre (vrai) ou clair (faux), ou qu'il suit de nouveau Windows (nul).</param>
        /// <param name="shape">La forme du verre, pour l'image d'attente ; le vrai verre dessine la sienne, avec son ombre.</param>
        public Liquid(IntPtr hwnd, string tone, CompositionGeometry shape, Action<bool?> toned)
        {
            this.hwnd = hwnd; this.tone = tone; this.toned = toned; night = Theme.Dark; var c = Compositor; Hide(hwnd); Root = c.CreateContainerVisual(); plain = c.CreateContainerVisual(); plain.Clip = c.CreateGeometricClip(shape); Root.Children.InsertAtTop(plain); cover = c.CreateSpriteVisual(); behind = c.CreateContainerVisual(); sharp = c.CreateContainerVisual(); sharp.Children.InsertAtTop(behind);
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i] = new Part { Seen = c.CreateVisualSurface(), Soft = c.CreateVisualSurface(), Blurred = c.CreateSpriteVisual(), Face = c.CreateSpriteVisual() }; p.Seen.SourceVisual = sharp; p.Raw = Plain(p.Seen); p.Soft.SourceVisual = p.Blurred; p.Face.Brush = p.Brush = Plain(p.Soft); plain.Children.InsertAtTop(p.Face);
            }
            plain.Children.InsertAtTop(cover); if (Prism.On) try { prism = new Prism(c, sharp, () => plain.IsVisible = false, Turned); Root.Children.InsertAtTop(prism.Face); } catch (Exception e) { Log.Write("Reflets du verre", e); prism = null; }
        }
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
                    if (DwmpCreateSharedThumbnailVisual(hwnd, FindWindow("Progman", null), 2, ref p, device, out var desk, out _) >= 0) { wall = (Visual)Marshal.GetObjectForIUnknown(desk); Marshal.Release(desk); behind.Children.InsertAtBottom(wall); }
                    if (DwmpCreateSharedMultiWindowVisual(hwnd, device, out var all, out thumb) < 0) { thumb = IntPtr.Zero; return false; } windows = (Visual)Marshal.GetObjectForIUnknown(all); Marshal.Release(all); behind.Children.InsertAtTop(windows);
                }
                if (fresh && !Ask()) { print = 0; return false; }
            }
            // Tout l'écran est là : bouger le verre ne redemande rien à Windows.
            var at = new Vector3(screen.Left - r.Left + pad, screen.Top - r.Top + pad, 0); if (wall != null) wall.Offset = at; windows.Offset = at;
            plain.Size = cover.Size = new Vector2(r.Right - r.Left, r.Bottom - r.Top); if (prism == null) { sharp.Size = new Vector2(r.Right - r.Left + 2 * pad, r.Bottom - r.Top + 2 * pad); return true; }
            try { if (prism.Size(r.Right - r.Left, r.Bottom - r.Top, pad, new POINT { X = r.Left, Y = r.Top })) plain.IsVisible = stones == null || !Prism.Works; if (running) Run(true); } catch (Exception e) { NoPrism(e); } return true;
        }
        /// <summary>À l'écran ou non : caché, il ne demande plus rien à la carte graphique.</summary>
        public void Run(bool on)
        {
            running = on; if (on) Behind.Add(this); else Behind.Remove(this); if (prism == null) return; if (!on) plain.IsVisible = stones == null || !Prism.Works; try { prism.Run(on); } catch (Exception e) { NoPrism(e); }
        }
        void NoPrism(Exception e) { if (e != null) Log.Write("Reflets du verre", e); prism?.Dispose(); prism = null; plain.IsVisible = true; toned(null); }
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
        /// Les fenêtres qui ne sont pas derrière ce verre : ailleurs, ou devant. S'il les gardait, un curseur qui clignote à l'autre bout de l'écran le ferait redessiner, et deux verres pourraient se montrer l'un l'autre sans fin.
        /// </summary>
        IntPtr[] Others(List<(IntPtr h, RECT r)> all)
        {
            var l = new List<IntPtr>(); int far = Pad * 3, me = all.FindIndex(w => w.h == hwnd); // pas encore à l'écran : il va s'ouvrir devant
            for (int i = 0; i < all.Count; i++) { var (h, r) = all[i]; if (h != hwnd && (i < me || r.Left >= area.Right + far || r.Right <= area.Left - far || r.Top >= area.Bottom + far || r.Bottom <= area.Top - far)) l.Add(h); }
            return l.ToArray();
        }
        /// <summary>
        /// La fenêtre du verre et celles posées dessus : son propre contenu ne s'y reflète pas. Le verre dont il dépend non plus : Windows ramènerait avec lui tout ce qui en dépend, donc ce verre-ci et son contenu.
        /// </summary>
        IntPtr[] Own()
        {
            var l = new List<IntPtr> { hwnd }; var all = new List<IntPtr>(); EnumThreadWindows(GetCurrentThreadId(), (h, _) => { all.Add(h); return true; }, IntPtr.Zero);
            foreach (var h in all) { var o = h; for (int i = 0; i < 6 && o != IntPtr.Zero; i++) if ((o = Native.GetWindow(o, 4 /*GW_OWNER*/)) == hwnd) { l.Add(h); break; } }
            for (var o = hwnd; (o = Native.GetWindow(o, 4)) != IntPtr.Zero && l.Count < 200;) l.Add(o); return l.ToArray();
        }
        delegate bool Each(IntPtr h, IntPtr l); [DllImport("user32")] static extern bool EnumThreadWindows(uint thread, Each f, IntPtr l); [DllImport("kernel32")] static extern uint GetCurrentThreadId();
        /// <summary>L'image dépasse du verre, pour que le flou reste juste jusqu'au bord.</summary>
        int Pad => (int)Math.Ceiling(24 * scale); Visual wall, windows;

        /// <summary>Le flou, de 0 à 1. Un grand verre est plus épais, donc plus flou : on y lit du texte.</summary>
        public void Blur(double v) { amount = v; Soften(); Colour(); }
        /// <summary>La teinte est dans le verre, sous la lumière du bord.</summary>
        void Colour()
        {
            if (prism != null && !Prism.On) NoPrism(null); var t = Theme.Tone(tone, Night); if (t != painted) { painted = t; var old = cover.Brush; cover.Brush = Compositor.CreateColorBrush(Windows.UI.Color.FromArgb(t.A, t.R, t.G, t.B)); old?.Dispose(); } prism?.Look(blur, scale, Theme.Dark, Theme.Tone(tone, true), Theme.Tone(tone, false));
        }
        System.Windows.Media.Color painted;
        bool dark; static readonly CompositionEffectFactory[] made = new CompositionEffectFactory[2];
        void Soften()
        {
            // Un dock est presque clair ; une fenêtre, où on lit, est givrée.
            double thick = Math.Min(laid.Z, laid.W) / scale - 80, dev = scale * (prism != null ? 1.1 + 9.9 * Math.Max(0, Math.Min(1, thick / 160)) : (.4 + 13 * Math.Pow(amount, 1.4)) * (1 + 2 * Math.Max(0, Math.Min(1, thick / 240)))); if (Math.Abs(dev - blur) < .01 && dark == Night) return;
            // Un seul effet pour tous les verres : Windows ne le prépare qu'une fois, et une fenêtre s'ouvre avec le sien.
            bool fresh = parts[0].Blurred.Brush == null || dark != Night; dark = Night; blur = dev;
            foreach (var p in parts) { if (fresh) { var old = p.Blurred.Brush; p.Blurred.Brush = Softened(p.Raw, dark); old?.Dispose(); } p.Blurred.Brush.Properties.InsertScalar("flou.BlurAmount", (float)dev); }
            if (laid.Z > 0) Cut(); Colour();
        }

        /// <summary>La forme du verre, en pixels, dans la fenêtre.</summary>
        public void Shape(double x, double y, double w, double h, double radius)
        {
            var now = new Vector4((float)x, (float)y, (float)w, (float)h); if (now == laid && round_ == (float)radius) return; laid = now; round_ = (float)radius; if (w < 2 || h < 2) return; double was = blur; Soften(); if (was == blur) Cut(); if (stones == null) prism?.Shape(new[] { new Pebble { X = now.X, Y = now.Y, W = now.Z, H = now.W, R = round_ } });
        }
        /// <summary>Plusieurs morceaux de verre au lieu d'un seul ; rien pour revenir au grand.</summary>
        public bool Splits => prism != null;
        public void Split(Pebble[] l) { stones = l; if (prism == null) return; if (l != null && Prism.Works) plain.IsVisible = false; /*le grand verre d'attente se verrait un instant*/ prism.Shape(l ?? new[] { new Pebble { X = laid.X, Y = laid.Y, W = laid.Z, H = laid.W, R = round_ } }); }
        Pebble[] stones;
        /// <summary>
        /// Découpe le verre en neuf : le milieu, tel quel ; les côtés et les coins, aussi larges que l'arrondi, où l'image est étirée vers le bord. Les coins s'étirent depuis le centre de leur arrondi : tout se raccorde.
        /// </summary>
        void Cut()
        {
            double R = Math.Min(round_, Math.Min(laid.Z, laid.W) / 2), k = R < 4 ? 1 : 1 - Math.Min(R * .5, Pull * scale) / R; float more = (float)Math.Min(Pad, Math.Ceiling(blur * 3) + 1), pad = Pad; // le flou a besoin de voir un peu plus loin
            // Les limites tombent sur des pixels entiers, sinon on verrait un trait entre deux morceaux.
            float[] Lines(double from, double size) { double a = Math.Floor(from), b = Math.Round(from + R), c = Math.Max(b, Math.Round(from + size - R)); return new[] { (float)a, (float)b, (float)c, (float)Math.Ceiling(from + size) }; }
            var xs = Lines(laid.X, laid.Z); var ys = Lines(laid.Y, laid.W);
            for (int i = 0; i < 9; i++)
            {
                var (ax, aw, fx, sx) = Side(xs, i % 3); var (ay, ah, fy, sy) = Side(ys, i / 3); var p = parts[i]; p.Face.IsVisible = aw > 0 && ah > 0; if (!p.Face.IsVisible) continue;
                p.Face.Offset = new Vector3(ax, ay, 0); p.Face.Size = new Vector2(aw, ah); p.Seen.SourceOffset = new Vector2(fx + pad - more, fy + pad - more);
                p.Seen.SourceSize = p.Blurred.Size = p.Soft.SourceSize = new Vector2(aw * sx + 2 * more, ah * sy + 2 * more); p.Brush.Scale = new Vector2(1 / sx, 1 / sy); p.Brush.Offset = new Vector2(-more / sx, -more / sy);
            }
            // Où est ce morceau, sa taille, d'où vient son image, et de combien elle est resserrée.
            (float at, float size, float from, float squeeze) Side(float[] l, int n) { float s = n == 1 ? 1 : (float)k; return (l[n], l[n + 1] - l[n], n == 0 ? l[1] + (l[0] - l[1]) * s : l[n], s); }
        }

        public void Dispose() { Behind.Remove(this); prism?.Dispose(); prism = null; lock (gate) { if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; } Root.Dispose(); sharp.Dispose(); foreach (var p in parts) { p.Blurred.Dispose(); p.Seen.Dispose(); p.Soft.Dispose(); } }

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
