using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Docks
{
    /// <summary>Les fenêtres d'une application en petit et en direct, à côté de sa case. Un clic y va, la croix la ferme.</summary>
    class Peek : Card
    {
        const double Wide = 210, Tall = 132; const int Most = 8;
        readonly List<(IntPtr source, Border place, IntPtr thumb)> shown = new List<(IntPtr, Border, IntPtr)>();
        public readonly Tile Tile;
        protected override bool Slides => false;

        /// <param name="middle">Hauteur de la case, en pixels de l'écran.</param>
        public Peek(Tile tile, List<AppWindow> windows, int right, int middle, System.Drawing.Rectangle area, Action<IntPtr> open) : base("peek", "Fenêtres ouvertes", new Thickness(6))
        {
            Tile = tile; var h = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
            var list = windows.Take(Most).ToList(); int columns = list.Count > 3 ? 2 : 1; var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns };
            foreach (var w in list)
            {
                // Réduite depuis toujours, une fenêtre n'a pas d'image : on montre son icône.
                IntPtr thumb = IntPtr.Zero; if (DwmRegisterThumbnail(h, w.Hwnd, out thumb) != 0) thumb = IntPtr.Zero;
                var size = new SIZE(); if (thumb != IntPtr.Zero && (DwmQueryThumbnailSourceSize(thumb, out size) != 0 || size.cx < 40 || size.cy < 60)) { DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; }
                double k = thumb == IntPtr.Zero ? 0 : Math.Min(1, Math.Min(Wide / size.cx, Tall / size.cy));
                var place = new Border { Width = thumb == IntPtr.Zero ? Wide : Math.Max(1, size.cx * k), Height = thumb == IntPtr.Zero ? 72 : Math.Max(1, size.cy * k), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (thumb == IntPtr.Zero) { var i = new Image { Width = 40, Height = 40 }; place.Child = i; Face(i, w); }
                shown.Add((w.Hwnd, place, thumb));

                var close = Ui.Icon("\uE711", "Fermer la fenêtre", () => Native.PostMessage(w.Hwnd, 0x10 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero), 9); close.Width = 24; close.MinHeight = 24; DockPanel.SetDock(close, Dock.Right);
                var top = new DockPanel { Width = Wide, Margin = new Thickness(0, 0, 0, 4) }; top.Children.Add(close); top.Children.Add(Ui.Text(w.Title, 12));
                var b = new Button { Content = Ui.Stack(top, place), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 8, 8), Focusable = false, VerticalAlignment = VerticalAlignment.Top };
                AutomationProperties.SetName(b, w.Title); AutomationProperties.SetAutomationId(b, "peek-window"); b.Click += (s, e) => open(w.Hwnd); grid.Children.Add(b);
            }
            Body = grid;
            Appear(right, middle, () => MoveTo(right, Math.Max(area.Top + 8, Math.Min(area.Bottom - High - 8, middle - High / 2))));
            foreach (var (_, place, thumb) in shown.Where(x => x.thumb != IntPtr.Zero))
            {
                var r = place.TransformToAncestor(this).TransformBounds(new Rect(place.RenderSize)); r.Scale(k, k);
                var p = new Props { flags = 1 | 4 | 8, dest = new RECT { Left = (int)Math.Round(r.Left), Top = (int)Math.Round(r.Top), Right = (int)Math.Round(r.Right), Bottom = (int)Math.Round(r.Bottom) }, opacity = 255, visible = true };
                DwmUpdateThumbnailProperties(thumb, ref p);
            }
        }
        async void Face(Image i, AppWindow w) => i.Source = await Task.Run(() => (w.Aumid != null ? Icons.Get(Apps.AppsFolder + w.Aumid) : null) ?? Icons.Get(w.Exe));

        /// <summary>Une des fenêtres montrées a été fermée.</summary>
        public bool Stale => shown.Any(x => !Native.IsWindowVisible(x.source));
        public bool Under(POINT p) { Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out var r); return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom; }
        protected override void Gone() { foreach (var x in shown) if (x.thumb != IntPtr.Zero) DwmUnregisterThumbnail(x.thumb); shown.Clear(); }

        [StructLayout(LayoutKind.Sequential)] struct Props { public int flags; public RECT dest, source; public byte opacity; [MarshalAs(UnmanagedType.Bool)] public bool visible, client; }
        [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr thumb);
        [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
        [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref Props p);
    }

    /// <summary>
    /// Retire de la barre de Windows les fenêtres déjà montrées par le dock, et les y remet quand elles le quittent ou qu'il se ferme.
    /// Une application épinglée à la barre y garde son icône : Windows ne laisse pas un programme la désépingler.
    /// </summary>
    static class Taskbar
    {
        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList { void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h); }
        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarList { }

        static ITaskbarList bar; static readonly HashSet<IntPtr> gone = new HashSet<IntPtr>(); static bool failed;

        /// <summary>Appelé à chaque relevé des fenêtres : Windows remet parfois un bouton de lui-même, on le retire donc à nouveau.</summary>
        public static void Without(IEnumerable<IntPtr> windows)
        {
            var want = new HashSet<IntPtr>(windows); if (failed || want.Count == 0 && gone.Count == 0) return;
            try
            {
                if (bar == null) { bar = (ITaskbarList)new TaskbarList(); bar.HrInit(); }
                foreach (var h in gone.Where(h => !want.Contains(h)).ToList()) { gone.Remove(h); if (Native.IsWindowVisible(h)) bar.AddTab(h); }
                foreach (var h in want) { bar.DeleteTab(h); gone.Add(h); }
            }
            catch (Exception e) { failed = true; Log.Write("Barre des tâches", e); }
        }
        public static void Restore() => Without(new IntPtr[0]);
    }
}
