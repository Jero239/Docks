using System; using System.Numerics; using System.Runtime.InteropServices; using System.Windows.Threading;
using global::Windows.UI.Composition; using global::Windows.UI.Composition.Desktop;
static class P {
  [StructLayout(LayoutKind.Sequential)] struct DQ { public int size, t, a; }
  [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(DQ o, [MarshalAs(UnmanagedType.IUnknown)] out object c);
  [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface I { void Create(IntPtr h, [MarshalAs(UnmanagedType.Bool)] bool top, out IntPtr t); void E(uint i); }
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string c, string n, uint s, int x, int y, int w, int h, IntPtr a, IntPtr b, IntPtr d, IntPtr e);
  [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f);
  [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
  [StructLayout(LayoutKind.Sequential)] struct M { public int l, r, t, b; }
  [DllImport("dwmapi")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref M m);
  [StructLayout(LayoutKind.Sequential)] struct AP { public int state, flags; public uint color; public int anim; }
  [StructLayout(LayoutKind.Sequential)] struct WCA { public int attr; public IntPtr data; public int size; }
  [DllImport("user32")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WCA d);
  static Compositor c;
  static void Host(IntPtr h, bool color) { int on = 1; Console.WriteLine("hb " + DwmSetWindowAttribute(h, 17, ref on, 4));
    ((I)(object)c).Create(h, false, out var r); var t = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(r); keep.Add(t);
    var v = c.CreateSpriteVisual(); v.Size = new Vector2(150, 150); v.Brush = color ? (CompositionBrush)c.CreateColorBrush(global::Windows.UI.Color.FromArgb(120, 255, 0, 0)) : c.CreateHostBackdropBrush(); t.Root = v; keep.Add(v); }
  static System.Collections.Generic.List<object> keep = new System.Collections.Generic.List<object>();
  static void Accent(IntPtr h, int st) { var a = new AP { state = st, flags = 0, color = 0x40202020 }; var p = Marshal.AllocHGlobal(16); Marshal.StructureToPtr(a, p, false); var w = new WCA { attr = 19, data = p, size = 16 }; Console.WriteLine("ac " + SetWindowCompositionAttribute(h, ref w)); }
  [STAThread] static void Main() {
    CreateDispatcherQueueController(new DQ { size = 12, t = 2, a = 0 }, out var q); keep.Add(q); c = new Compositor();
    Console.WriteLine("effets rapides " + CompositionCapabilities.GetForCurrentView().AreEffectsFast() + " pris en charge " + CompositionCapabilities.GetForCurrentView().AreEffectsSupported());
    Console.WriteLine("transparence " + new global::Windows.UI.ViewManagement.UISettings().AdvancedEffectsEnabled);
    for (int i = 0; i < 9; i++) try {
      int NRB = 0x200000, L = 0x80000, T = 0x20, B = 0x80 | 8 | 0x08000000;
      int ex = B | (i == 0 ? NRB | L | T : i == 1 ? NRB | T : i == 2 ? NRB : i == 7 ? NRB | L | T : 0);
      var h = CreateWindowEx(ex, "Static", "", 0x80000000, 1370 + (i % 3) * 160, 100 + (i / 3) * 160, 150, 150, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
      if ((ex & L) != 0) SetLayeredWindowAttributes(h, 0, 255, 2);
      if (i < 3) Host(h, false);
      if (i == 3) { var m = new M { l = -1, r = -1, t = -1, b = -1 }; DwmExtendFrameIntoClientArea(h, ref m); Host(h, false); }
      if (i == 4) Accent(h, 4); if (i == 5) Accent(h, 3);
      if (i == 6) { var m = new M { l = -1, r = -1, t = -1, b = -1 }; DwmExtendFrameIntoClientArea(h, ref m); int v = 3; Console.WriteLine("sb " + DwmSetWindowAttribute(h, 38, ref v, 4)); }
      if (i == 7) Host(h, true);
      if (i == 8) { Host(h, false); Accent(h, 5); }
      ShowWindow(h, 4);
    } catch (Exception e) { Console.WriteLine(i + " " + e); }
    var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) }; tm.Tick += (s, e) => Environment.Exit(0); tm.Start(); Dispatcher.Run();
  } }
