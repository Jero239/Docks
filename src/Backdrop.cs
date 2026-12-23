using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WColor = Windows.UI.Color;

namespace Docks
{
    /// <summary>
    /// Le « verre » : une fenêtre transparente aux clics, placée juste sous la fenêtre WPF, dans laquelle
    /// Windows peint le flou de ce qui se trouve derrière, découpé en rectangle arrondi (lissé, rayon libre).
    /// </summary>
    sealed class Backdrop : IDisposable
    {
        static Compositor compositor;
        static object queue;

        public readonly IntPtr Hwnd;
        readonly DesktopWindowTarget target;
        readonly SpriteVisual visual;
        readonly CompositionRoundedRectangleGeometry shape;

        public Backdrop()
        {
            Hwnd = Native.CreateWindowEx(
                Native.WS_EX_NOREDIRECTIONBITMAP | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT |
                Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST,
                "Static", "", 0x80000000 /*WS_POPUP*/, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Native.SetLayeredWindowAttributes(Hwnd, 0, 255, 2);
            try
            {
                if (compositor == null)
                {
                    var o = new DispatcherQueueOptions { size = Marshal.SizeOf<DispatcherQueueOptions>(), threadType = 2, apartmentType = 0 };
                    Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(o, out queue));
                    compositor = new Compositor();
                }
                int on = 1;
                Native.DwmSetWindowAttribute(Hwnd, 17 /*USE_HOSTBACKDROPBRUSH*/, ref on, 4);

                ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(Hwnd, false, out var raw);
                target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw);
                Marshal.Release(raw);

                shape = compositor.CreateRoundedRectangleGeometry();
                visual = compositor.CreateSpriteVisual();
                visual.Brush = compositor.CreateHostBackdropBrush();
                visual.Clip = compositor.CreateGeometricClip(shape);
                target.Root = visual;
            }
            catch (Exception e) { Log.Write("Flou indisponible", e); }
        }

        /// <summary>Position du verre, en pixels physiques relatifs à la fenêtre.</summary>
        public void SetShape(double x, double y, double w, double h, double radius)
        {
            if (visual == null) return;
            visual.Offset = new Vector3((float)x, (float)y, 0);
            var size = new Vector2((float)Math.Max(0, w), (float)Math.Max(0, h));
            visual.Size = size; shape.Size = size;
            shape.CornerRadius = new Vector2((float)radius);
        }

        public void FadeIn(int ms)
        {
            if (visual == null) return;
            var a = compositor.CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(0, 0); a.InsertKeyFrame(1, 1); a.Duration = TimeSpan.FromMilliseconds(ms);
            visual.StartAnimation("Opacity", a);
        }

        public void Place(RECT r) =>
            Native.SetWindowPos(Hwnd, Native.HWND_TOPMOST, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE);

        public void Show(bool on) => Native.ShowWindow(Hwnd, on && Theme.Transparency ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);

        public void Dispose()
        {
            target?.Dispose();
            Native.DestroyWindow(Hwnd);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DispatcherQueueOptions { public int size, threadType, apartmentType; }

        [DllImport("CoreMessaging.dll")]
        static extern int CreateDispatcherQueueController(DispatcherQueueOptions o, [MarshalAs(UnmanagedType.IUnknown)] out object c);

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorDesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
            void EnsureOnThread(uint id);
        }
    }
}
