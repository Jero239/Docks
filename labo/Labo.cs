using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Forms;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

static class Labo
{
    static Compositor compositor; static object queue; static IntPtr dcomp;
    static void Say(string s) => Console.WriteLine(s);
    static void Pump(int ms) { var t = Environment.TickCount; while (Environment.TickCount - t < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } }

    [STAThread]
    static void Main()
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Say(Environment.OSVersion + " " + Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", ""));
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "verre") < 0) { Autres(); return; }
        var scene = new Scene(); scene.Show(); Pump(800); Shot("0-scene", new Rectangle(100, 100, 1000, 700));
        var o = new Q { size = 12, thread = 2, apart = 0 }; Say($"file : {CreateDispatcherQueueController(o, out queue):X8}");
        try { compositor = new Compositor(); Say("compositor ok"); } catch (Exception e) { Say("compositor " + e); return; }
        var u = Marshal.GetIUnknownForObject(compositor); var iid = new Guid("5F4633FE-1E08-4CB8-8C75-CE24333F5602");
        Say($"QI IDCompositionDesktopDevice : {Marshal.QueryInterface(u, ref iid, out dcomp):X8}");
        if (dcomp == IntPtr.Zero) Interop();
        if (dcomp == IntPtr.Zero) { Say("pas de DComp"); return; }

        compositor = Docks.Liquid.Compositor; Say("liquide " + (compositor != null)); if (compositor == null) return;
        Verre("1-sombre", new Rectangle(250, 300, 520, 64), 20, .35, true); Verre("2-clair", new Rectangle(250, 300, 520, 64), 20, .35, false); Verre("3-net", new Rectangle(250, 300, 520, 64), 20, 0, true); Verre("4-haut", new Rectangle(640, 180, 330, 460), 26, .35, true); Verre("5-haut-clair", new Rectangle(640, 180, 330, 460), 26, .35, false);
        Verre("6-bord", new Rectangle(-120, 330, 420, 200), 24, .2, true); Verre("7-doux", new Rectangle(640, 180, 330, 460), 26, .8, true); Verre("8-pilule", new Rectangle(300, 300, 300, 44), 22, .2, false);
        Say("fin");
    }

    /// <summary>Les autres fenêtres du dock dans le nouveau verre.</summary>
    static void Autres()
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + @"\Docks"; System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(dir + @"\settings.json", "{\"Liquid\":true,\"MainDocks\":true,\"Files\":true,\"FilesKey\":true,\"Mission\":true,\"Widgets\":[{\"Kind\":\"clock\",\"Big\":true,\"X\":300,\"Y\":60},{\"Kind\":\"calendar\",\"Big\":true,\"X\":300,\"Y\":300},{\"Kind\":\"perf\",\"Big\":true,\"X\":300,\"Y\":620}]}");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell", "-NoProfile -Command Set-DisplayResolution -Width 1920 -Height 1080 -Force") { UseShellExecute = false }).WaitForExit(30000); Pump(1500); var all = SystemInformation.VirtualScreen;
        foreach (var dark in new[] { true, false })
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { k.SetValue("AppsUseLightTheme", dark ? 0 : 1); k.SetValue("SystemUsesLightTheme", dark ? 0 : 1); }
            var t = dark ? "sombre" : "clair"; Cursor.Position = new Point(100, 700); var p = System.Diagnostics.Process.Start(@"src\bin\Release\net48\Docks.exe"); Pump(10000); Shot(t + "-1-widgets", all);
            var sc = new Scene { Bounds = new Rectangle(1000, 150, 740, 780) }; sc.Show(); foreach (var x in new[] { "Une première copie", "https://github.com", "Encore un texte copié, un peu plus long que les autres" }) { try { Clipboard.SetText(x); } catch { } Pump(700); }
            Hit(0x5B, 0x56); Pump(600); Shot(t + "-2a-presse", new Rectangle(1000, 150, 920, 780)); Pump(2000); Shot(t + "-2-presse", all); Hit(0x1B); Pump(1000); Hit(0x12, 0x20); Pump(2000); Hit(0x50); Pump(200); Hit(0x41); Pump(4000); Shot(t + "-3-recherche", all); Hit(0x1B); Pump(300); Hit(0x1B); Pump(800);
            Hit(0x5B, 0x45); Pump(5000); Shot(t + "-4-fichiers", all); sc.Close(); Hit(0x11, 0x12, 0x44); Pump(2500); Shot(t + "-5-panneau", all); if (p.HasExited) Say("arrêté : " + p.ExitCode); else p.Kill(); Pump(1500);
        }
        if (System.IO.File.Exists(dir + @"\docks.log")) Say(System.IO.File.ReadAllText(dir + @"\docks.log")); Say("fin");
    }
    /// <summary>Le verre du vrai dock suit-il ce qui bouge derrière lui ?</summary>
    static void Suit()
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + @"\Docks"; System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllText(dir + @"\settings.json", "{\"Liquid\":true,\"MainDocks\":true}");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell", "-NoProfile -Command Set-DisplayResolution -Width 1920 -Height 1080 -Force") { UseShellExecute = false }).WaitForExit(30000); Pump(1500);
        var zone = new Rectangle(1420, 100, 500, 900); Cursor.Position = new Point(300, 500); var p = System.Diagnostics.Process.Start(@"src\bin\Release\net48\Docks.exe"); Pump(12000); Shot("a-rien", zone);
        double Cpu(string n, int ms, Action f) { p.Refresh(); var c = p.TotalProcessorTime; var w = System.Diagnostics.Stopwatch.StartNew(); f(); while (w.ElapsedMilliseconds < ms) Pump(20); p.Refresh(); var v = (p.TotalProcessorTime - c).TotalMilliseconds / w.ElapsedMilliseconds * 100; Say($"{n} : dock {v:0.0} %"); return v; }
        var sc = new Scene { Bounds = new Rectangle(1480, 200, 440, 700) }; sc.Show(); Pump(700); Shot("b-ouverte", zone); sc.BackColor = Color.Yellow; Pump(500); Shot("c-couleur", zone); Cpu("immobile", 4000, () => { });
        Cpu("bouge", 4000, () => { for (int i = 0; i < 120; i++) { sc.Top = 200 + i; Pump(16); } }); sc.Top = 420; Pump(500); Shot("d-bougee", zone);
        var n = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(1700, 300, 220, 220), BackColor = Color.DeepPink }; n.Show(); Pump(600); Shot("e-nouvelle", zone); n.Close(); Pump(600); Shot("f-fermee", zone); sc.WindowState = FormWindowState.Minimized; Pump(1200); Shot("g-reduite", zone);
        if (p.HasExited) Say("arrêté : " + p.ExitCode); else p.Kill(); Pump(500); if (System.IO.File.Exists(dir + @"\docks.log")) Say(System.IO.File.ReadAllText(dir + @"\docks.log")); Say("fin");
    }
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f);
    /// <summary>Le vrai dock en Liquid Glass, devant un bureau chargé.</summary>
    static void Vrai()
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + @"\Docks"; System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllText(dir + @"\settings.json", "{\"Liquid\":true,\"MainDocks\":true}");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell", "-NoProfile -Command Set-DisplayResolution -Width 1920 -Height 1080 -Force") { UseShellExecute = false }).WaitForExit(30000); Pump(1500); Say("écran " + SystemInformation.VirtualScreen);
        var sc = new Scene { Bounds = new Rectangle(1180, 200, 740, 880) }; sc.Show(); Pump(500); var all = SystemInformation.VirtualScreen;
        foreach (var dark in new[] { true, false })
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { k.SetValue("AppsUseLightTheme", dark ? 0 : 1); k.SetValue("SystemUsesLightTheme", dark ? 0 : 1); }
            var t = dark ? "sombre" : "clair"; Cursor.Position = new Point(300, 500); var p = System.Diagnostics.Process.Start(@"src\bin\Release\net48\Docks.exe"); Pump(9000); Shot(t + "-1-dock", all); Pump(3000); Shot(t + "-1b-dock", all); var cpu = p.TotalProcessorTime; Pump(4000); Say($"{t} : dock {(p.TotalProcessorTime - cpu).TotalMilliseconds / 40:0.0} %");
            Hit(0x11, 0x12, 0x44); Pump(2500); Shot(t + "-2-panneau", all); Hit(0x11, 0x12, 0x44); Pump(1200); Hit(0x5B); Pump(3500); Shot(t + "-3-demarrer", all); Hit(0x1B); Pump(1000);
            if (p.HasExited) Say("arrêté : " + p.ExitCode); else p.Kill(); Pump(1500);
        }
        if (System.IO.File.Exists(dir + @"\docks.log")) Say(System.IO.File.ReadAllText(dir + @"\docks.log")); Say(System.IO.File.ReadAllText(dir + @"\settings.json")); Say("fin");
    }
    static void Hit(params byte[] k) { foreach (var x in k) { keybd_event(x, 0, 0, IntPtr.Zero); Pump(40); } Array.Reverse(k); foreach (var x in k) { keybd_event(x, 0, 2, IntPtr.Zero); Pump(40); } } [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
    [StructLayout(LayoutKind.Sequential)] struct Wca { public int what; public IntPtr data; public int size; } [DllImport("user32")] static extern bool SetWindowCompositionAttribute(IntPtr h, ref Wca a);
    static void Varie()
    {
        var w = CreateWindowEx(0x08000000 | 0x200000 | 0x80 | 0x8 | 0x20, "Static", "", 0x80000000, 300, 300, 520, 90, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        var on = Marshal.AllocHGlobal(4); Marshal.WriteInt32(on, 1); var c = new Wca { what = 0xD, data = on, size = 4 }; Say("caché des aperçus : " + SetWindowCompositionAttribute(w, ref c)); ShowWindow(w, 8); Pump(300);
        Say($"créer {DwmpCreateSharedMultiWindowVisual(w, dcomp, out var v, out var id):X8}"); var scene = GetForegroundWindow(); var s = SystemInformation.VirtualScreen;
        foreach (var f in new uint[] { 0, 1, 2, 3, 4 }) foreach (var (n, with, wo) in new (string, IntPtr[], IntPtr[])[] { ("rien", null, null), ("sauf 0", null, new[] { IntPtr.Zero }), ("sauf moi", null, new[] { w }), ("sauf moi et 0", null, new[] { w, IntPtr.Zero }), ("avec la scène", new[] { scene }, null), ("avec la scène, sauf 0", new[] { scene }, new[] { IntPtr.Zero }), ("avec la scène, sauf moi", new[] { scene }, new[] { w }) })
        {
            var src = new R { l = s.X, t = s.Y, r = s.Right, b = s.Bottom }; var size = new Sz { x = s.Width, y = s.Height }; int h = DwmpUpdateSharedMultiWindowVisual(id, with, with?.Length ?? 0, wo, wo?.Length ?? 0, ref src, ref size, f); Say($"  {f} {n} : {h:X8}");
        }
        DestroyWindow(w);
    }
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    static void Interop()
    {
        int r = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, null, 0, 7, out var d3d, out _, out _); Say($"D3D matériel {r:X8}"); if (r < 0) { r = D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, null, 0, 7, out d3d, out _, out _); Say($"D3D logiciel {r:X8}"); }
        var g = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Say($"DXGI {Marshal.QueryInterface(d3d, ref g, out var dxgi):X8}");
        try
        {
            var f = (IInteropFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(Compositor)); var i = new Guid("5F4633FE-1E08-4CB8-8C75-CE24333F5602");
            r = f.CreateInteropCompositor(dxgi, IntPtr.Zero, ref i, out dcomp); Say($"interop {r:X8}"); if (r >= 0) compositor = (Compositor)Marshal.GetObjectForIUnknown(dcomp);
        }
        catch (Exception e) { Say("interop " + e); }
    }

    /// <summary>Tout ce qui est derrière la fenêtre : le fond d'écran, puis les fenêtres.</summary>
    static ContainerVisual Behind(IntPtr w, Rectangle r)
    {
        var box = compositor.CreateContainerVisual(); var s = SystemInformation.VirtualScreen;
        var desk = FindWindow("Progman", null); var p = new Props { flags = 1 | 2 | 4 | 8 | 16 | 0x4000000, dest = new R { r = s.Width, b = s.Height }, src = new R { r = s.Width, b = s.Height }, opacity = 255, visible = 1 };
        int h = DwmpCreateSharedThumbnailVisual(w, desk, 2, ref p, dcomp, out var v1, out _); Say($"  fond d'écran {h:X8} {v1}"); if (h >= 0) box.Children.InsertAtTop((Visual)Marshal.GetObjectForIUnknown(v1));
        h = DwmpCreateSharedMultiWindowVisual(w, dcomp, out var v2, out var id); Say($"  fenêtres {h:X8} {v2}"); if (h < 0) return box;
        var src = new R { l = s.X, t = s.Y, r = s.Right, b = s.Bottom }; var size = new Sz { x = s.Width, y = s.Height };
        h = DwmpUpdateSharedMultiWindowVisual(id, null, 0, new[] { w }, 1, ref src, ref size, 1); Say($"  mise à jour {h:X8}"); box.Children.InsertAtTop((Visual)Marshal.GetObjectForIUnknown(v2)); return box;
    }
    static CompositionVisualSurface Surface(IntPtr w, Rectangle r) { var s = compositor.CreateVisualSurface(); s.SourceVisual = Behind(w, r); s.SourceOffset = new Vector2(r.X, r.Y); s.SourceSize = new Vector2(r.Width, r.Height); return s; }
    internal static CompositionSurfaceBrush Brush(CompositionVisualSurface s) { var b = compositor.CreateSurfaceBrush(s); b.Stretch = CompositionStretch.None; b.HorizontalAlignmentRatio = 0; b.VerticalAlignmentRatio = 0; return b; }
    internal static CompositionBrush Blurred(CompositionBrush of, float dev, float color)
    {
        try
        {
            var sat = new Effect("921F03D6-641C-47DF-852D-B4BB6153AE11", Vivid(color)) { From = new CompositionEffectSourceParameter("s") }; var blur = new Effect("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5", dev, 1u, 1u) { From = sat };
            var b = compositor.CreateEffectFactory(blur).CreateBrush(); b.SetSourceParameter("s", of); return b;
        }
        catch (Exception e) { Say("  effet : " + e.Message); return of; }
    }
    /// <summary>Des couleurs plus vives : une matrice de 5 sur 4.</summary>
    static float[] Vivid(float s) { float r = .213f * (1 - s), g = .715f * (1 - s), b = .072f * (1 - s); return new[] { r + s, r, r, 0, g, g + s, g, 0, b, b, b + s, 0, 0, 0, 0, 1, 0, 0, 0, 0 }; }

    static void Verre(string name, Rectangle r, double round, double blur, bool dark)
    {
        Say(name); var w = CreateWindowEx(0x08000000 | 0x200000 | 0x80 | 0x8 | 0x20, "Static", "", 0x80000000, r.X, r.Y, r.Width, r.Height, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); Docks.Liquid g = null; DesktopWindowTarget t = null; var top = new Top(r, dark);
        try
        {
            ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(w, false, out var raw); t = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw); g = new Docks.Liquid(w); Say("  place " + g.Place(new Docks.RECT { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom }, 1)); g.Look(blur, dark, dark ? Windows.UI.Color.FromArgb(80, 24, 24, 28) : Windows.UI.Color.FromArgb(100, 255, 255, 255)); g.Shape(0, 0, r.Width, r.Height, round);
            var box = compositor.CreateContainerVisual(); box.Size = new Vector2(r.Width, r.Height); var q = compositor.CreateRoundedRectangleGeometry(); q.Size = box.Size; q.CornerRadius = new Vector2((float)round); box.Clip = compositor.CreateGeometricClip(q); box.Children.InsertAtTop(g.Root); t.Root = box; ShowWindow(w, 8); Docks.Liquid.Hide(top.Handle); top.Show(); SetWindowPos(top.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); Pump(1000); Shot(name, new Rectangle(0, 100, 1100, 700));
        }
        catch (Exception e) { Say("  " + e.GetType().Name + " " + e.Message + " " + e.HResult.ToString("X8") + "\n" + e.StackTrace); }
        top.Dispose(); g?.Dispose(); t?.Dispose(); DestroyWindow(w); Pump(200);
    }
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int c, uint f);
    /// <summary>Le contenu du verre : il ne doit pas s'y refléter.</summary>
    class Top : Form
    {
        readonly bool dark; public Top(Rectangle r, bool dark) { this.dark = dark; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = r; BackColor = TransparencyKey = dark ? Color.FromArgb(1, 1, 1) : Color.FromArgb(254, 254, 254); ShowInTaskbar = false; }
        protected override bool ShowWithoutActivation => true;
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit; using (var f = new Font("Segoe UI", 13, FontStyle.Bold)) using (var b = new SolidBrush(dark ? Color.White : Color.Black)) { e.Graphics.DrawString("Réglages", f, b, 24, Height / 2 - 14); e.Graphics.FillEllipse(b, Width / 2 - 14, Height / 2 - 14, 28, 28); } }
    }
    static void Essai(string name, Rectangle r, Func<IntPtr, Rectangle, Visual> make)
    {
        Say(name); var w = CreateWindowEx(0x08000000 | 0x200000 | 0x80 | 0x8 | 0x20, "Static", "", 0x80000000, r.X, r.Y, r.Width, r.Height, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        var on = Marshal.AllocHGlobal(4); Marshal.WriteInt32(on, 1); var wca = new Wca { what = 0xD, data = on, size = 4 }; if (name[0] != '1') SetWindowCompositionAttribute(w, ref wca); if (name[0] != '2') ShowWindow(w, 8);
        try
        {
            ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(w, false, out var raw); var t = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw); t.Root = make(w, r); ShowWindow(w, 8); Pump(900); Shot(name, new Rectangle(100, 100, 1000, 700)); t.Dispose();
        }
        catch (Exception e) { Say("  " + e.GetType().Name + " " + e.Message + " " + e.HResult.ToString("X8") + "\n" + e.StackTrace); }
        DestroyWindow(w); Pump(200);
    }
    static void Shot(string n, Rectangle r) { using (var b = new Bitmap(r.Width, r.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size, CopyPixelOperation.SourceCopy); b.Save(n + ".png"); } }

    class Scene : Form
    {
        public Scene() { FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(150, 150, 760, 520); BackColor = Color.White; DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; for (int i = 0; i < 36; i++) using (var f = new Font("Segoe UI", 12)) g.DrawString("Le verre courbe la lumière sur ses bords, et laisse voir le texte au milieu.", f, Brushes.Black, 20, 10 + i * 25);
            g.FillEllipse(Brushes.OrangeRed, 250, 120, 130, 130); for (int i = 0; i < 9; i++) g.FillRectangle(i % 2 == 0 ? Brushes.Teal : Brushes.Orange, Width - 90, 30 + i * 90, 90, 45); g.FillEllipse(Brushes.MediumVioletRed, Width - 260, Height - 90, 80, 80); g.FillEllipse(Brushes.RoyalBlue, 40, Height - 100, 110, 110); g.FillEllipse(Brushes.RoyalBlue, 420, 160, 150, 150); for (int i = 0; i < 12; i++) g.FillRectangle(i % 2 == 0 ? Brushes.SeaGreen : Brushes.Gold, 560 + i * 16, 60, 16, 200);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct R { public int l, t, r, b; } [StructLayout(LayoutKind.Sequential)] struct Sz { public int x, y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Props { public uint flags; public R dest, src; public byte opacity; public int visible, client; }
    [StructLayout(LayoutKind.Sequential)] struct Q { public int size, thread, apart; }
    [DllImport("dwmapi", EntryPoint = "#147")] static extern int DwmpCreateSharedThumbnailVisual(IntPtr to, IntPtr from, uint flags, ref Props p, IntPtr device, out IntPtr visual, out IntPtr id);
    [DllImport("dwmapi", EntryPoint = "#163")] static extern int DwmpCreateSharedMultiWindowVisual(IntPtr to, IntPtr device, out IntPtr visual, out IntPtr id);
    [DllImport("dwmapi", EntryPoint = "#164")] static extern int DwmpUpdateSharedMultiWindowVisual(IntPtr id, IntPtr[] with, int nw, IntPtr[] without, int nwo, ref R src, ref Sz size, uint flags);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
    [DllImport("d3d11")] static extern int D3D11CreateDevice(IntPtr a, int type, IntPtr soft, uint flags, int[] levels, int n, uint sdk, out IntPtr device, out int level, out IntPtr context);
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(Q o, [MarshalAs(UnmanagedType.IUnknown)] out object c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n); [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32")] static extern bool DestroyWindow(IntPtr h); [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex, string c, string n, uint style, int x, int y, int w, int h, IntPtr a, IntPtr b, IntPtr d, IntPtr e);
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDesktopInterop { void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target); void EnsureOnThread(uint id); }
    [ComImport, Guid("22118adf-23f1-4801-bcfa-66cbf48cc51b"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)] interface IInteropFactory { [PreserveSig] int CreateInteropCompositor(IntPtr device, IntPtr callback, ref Guid iid, out IntPtr instance); [PreserveSig] int CheckEnabled(out bool a, out bool b); }
}

/// <summary>Un effet de Direct2D décrit à la main : Win2D ferait 2 Mo de plus.</summary>
[ComVisible(true)]
class Effect : IGraphicsEffect, IGraphicsEffectSource, IEffectInterop
{
    readonly Guid id; readonly object[] values; public IGraphicsEffectSource From; public string Name { get; set; } = "";
    public Effect(string id, params object[] v) { this.id = new Guid(id); values = v; } public Effect(string id, float[] v) : this(id, new object[] { v, 1u, 0 }) { }
    public int GetEffectId(out Guid i) { i = id; return 0; }
    public int GetNamedPropertyMapping(string n, out uint i, out int m) { i = 0; m = 0; return unchecked((int)0x80070057); }
    public int GetPropertyCount(out uint n) { n = (uint)values.Length; return 0; }
    static readonly IValues make = (IValues)WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue));
    public int GetProperty(uint i, out IntPtr v)
    {
        v = IntPtr.Zero; if (i >= values.Length) return unchecked((int)0x80070057);
        switch (values[i]) { case float f: v = make.CreateSingle(f); break; case uint u: v = make.CreateUInt32(u); break; case int b: v = make.CreateBoolean(b != 0); break; case float[] l: v = make.CreateSingleArray(l.Length, l); break; } return 0;
    }
    public int GetSource(uint i, out IGraphicsEffectSource s) { s = From; return i == 0 ? 0 : unchecked((int)0x80070057); }
    public int GetSourceCount(out uint n) { n = 1; return 0; }
}
[ComImport, Guid("2FC57384-A068-44D7-A331-30982FCF7177"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IEffectInterop
{
    [PreserveSig] int GetEffectId(out Guid id); [PreserveSig] int GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name, out uint index, out int mapping); [PreserveSig] int GetPropertyCount(out uint n);
    [PreserveSig] int GetProperty(uint i, out IntPtr value); [PreserveSig] int GetSource(uint i, out IGraphicsEffectSource s); [PreserveSig] int GetSourceCount(out uint n);
}
[ComImport, Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
interface IValues
{
    IntPtr CreateEmpty(); IntPtr CreateUInt8(byte v); IntPtr CreateInt16(short v); IntPtr CreateUInt16(ushort v); IntPtr CreateInt32(int v); IntPtr CreateUInt32(uint v); IntPtr CreateInt64(long v); IntPtr CreateUInt64(ulong v); IntPtr CreateSingle(float v); IntPtr CreateDouble(double v); IntPtr CreateChar16(char v);
    IntPtr CreateBoolean([MarshalAs(UnmanagedType.U1)] bool v); IntPtr CreateString(IntPtr v); IntPtr CreateInspectable(IntPtr v); IntPtr CreateGuid(Guid v); IntPtr CreateDateTime(long v); IntPtr CreateTimeSpan(long v); IntPtr CreatePoint(Windows.Foundation.Point v); IntPtr CreateSize(Windows.Foundation.Size v); IntPtr CreateRect(Windows.Foundation.Rect v);
    IntPtr CreateUInt8Array(int n, IntPtr v); IntPtr CreateInt16Array(int n, IntPtr v); IntPtr CreateUInt16Array(int n, IntPtr v); IntPtr CreateInt32Array(int n, IntPtr v); IntPtr CreateUInt32Array(int n, IntPtr v); IntPtr CreateInt64Array(int n, IntPtr v); IntPtr CreateUInt64Array(int n, IntPtr v); IntPtr CreateSingleArray(int n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] v);
}

/// <summary>Un verre bombé sur les bords : chaque anneau d'un point montre l'image prise plus à l'intérieur, comme à travers une lentille.</summary>
static class Lens
{
    /// <summary>De combien un rayon est dévié à cette distance du bord : une courbe d'Apple (superellipse), et la loi de Snell.</summary>
    static double Bend(double d, double wide)
    {
        double t = Math.Min(1, d / wide), k = 1 - t, y = Math.Pow(1 - k * k * k * k, .25); if (y < .02) y = .02; double slope = k * k * k / (y * y * y) * 1.25; double i = Math.Atan(slope), r = Math.Asin(Math.Sin(i) / 1.5); return Math.Tan(i - r) * wide * (.6 + 1.25 * y);
    }
    public static Visual Make(Compositor c, CompositionVisualSurface s, float w, float h, float round, float wide)
    {
        var all = c.CreateContainerVisual(); var g0 = c.CreateRoundedRectangleGeometry(); g0.Size = new Vector2(w, h); g0.CornerRadius = new Vector2(round); all.Size = new Vector2(w, h); all.Clip = c.CreateGeometricClip(g0);
        void Add(ContainerVisual to, float x, float y, float sw, float sh, float k, Vector2 mid, Vector2 shift)
        {
            var v = c.CreateSpriteVisual(); v.Offset = new Vector3(x, y, 0); v.Size = new Vector2(sw, sh); var b = Labo.Brush(s); b.Scale = new Vector2(1 / k); b.Offset = mid - mid / k - new Vector2(x, y) - shift; v.Brush = b; to.Children.InsertAtTop(v);
        }
        int n = (int)Math.Min(wide, Math.Min(w, h) / 2);
        for (int i = 0; i < n; i++)
        {
            // Chaque niveau recouvre l'intérieur du précédent.
            float r = Math.Max(0, round - i), move = (float)Bend(i + .5, wide), rr = round - i - .5f; var ring = c.CreateContainerVisual(); ring.Size = new Vector2(w, h); var g = c.CreateRoundedRectangleGeometry(); g.Offset = new Vector2(i, i); g.Size = new Vector2(w - 2 * i, h - 2 * i); g.CornerRadius = new Vector2(r); ring.Clip = c.CreateGeometricClip(g);
            float cut = Math.Max(round, n); Add(ring, cut, i, w - 2 * cut, 1.5f, 1, Vector2.Zero, new Vector2(0, move)); Add(ring, cut, h - i - 1.5f, w - 2 * cut, 1.5f, 1, Vector2.Zero, new Vector2(0, -move)); Add(ring, i, cut, 1.5f, h - 2 * cut, 1, Vector2.Zero, new Vector2(move, 0)); Add(ring, w - i - 1.5f, cut, 1.5f, h - 2 * cut, 1, Vector2.Zero, new Vector2(-move, 0));
            float k = rr > 1 ? (rr - move) / rr : 1; if (Math.Abs(k) < .05f) k = .05f; foreach (var (x, y, mx, my) in new[] { (0f, 0f, round, round), (w - cut, 0f, w - round, round), (0f, h - cut, round, h - round), (w - cut, h - cut, w - round, h - round) }) Add(ring, x, y, cut, cut, k, new Vector2(mx, my), Vector2.Zero);
            all.Children.InsertAtTop(ring);
        }
        var mid2 = c.CreateSpriteVisual(); mid2.Offset = new Vector3(n, n, 0); mid2.Size = new Vector2(w - 2 * n, h - 2 * n); var bm = Labo.Brush(s); bm.Offset = new Vector2(-n, -n); mid2.Brush = Labo.Blurred(bm, 2, 1.3f); all.Children.InsertAtTop(mid2); return all;
    }
}
