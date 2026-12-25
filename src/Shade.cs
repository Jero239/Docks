using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>
    /// Baisse la luminosité d'un écran que Windows ne sait pas régler : un voile noir par-dessus tout, que la souris traverse
    /// et que les captures ne voient pas.
    /// </summary>
    static class Shade
    {
        /// <summary>Jamais tout à fait noir : il faut encore voir le curseur pour remonter.</summary>
        public const int Least = 20;
        static readonly Dictionary<string, Veil> veils = new Dictionary<string, Veil>(); static Dispatcher ui; static DispatcherTimer above;
        static Dictionary<string, int> Kept => Settings.Current == null ? new Dictionary<string, int>() /*diagnostic : réglages pas encore lus*/ : Settings.Current.Dim = Settings.Current.Dim ?? new Dictionary<string, int>();

        public static void Start()
        {
            ui = Dispatcher.CurrentDispatcher; above = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; above.Tick += (s, e) => { foreach (var v in veils.Values) v.Raise(); }; // les fenêtres toujours visibles passent devant en s'ouvrant
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => ui.BeginInvoke(new Action(Apply)); Apply();
        }
        public static int Level(string device) { lock (veils) return Kept.TryGetValue(device, out var v) ? Math.Max(Least, Math.Min(100, v)) : 100; }
        public static bool Set(string device, int level)
        {
            ui?.BeginInvoke(new Action(() => { lock (veils) { if (level >= 100) Kept.Remove(device); else Kept[device] = Math.Max(Least, level); } Settings.Save(); Apply(); })); return ui != null;
        }
        /// <summary>L'écran se règle finalement lui-même : plus de voile.</summary>
        public static void Clear(string device) { bool had; lock (veils) had = Kept.ContainsKey(device); if (had) Set(device, 100); }

        static void Apply()
        {
            var screens = WinForms.Screen.AllScreens;
            foreach (var d in veils.Keys.Where(d => Level(d) >= 100 || screens.All(s => s.DeviceName != d)).ToList()) { veils[d].Dispose(); veils.Remove(d); }
            foreach (var s in screens.Where(s => Level(s.DeviceName) < 100)) { if (!veils.TryGetValue(s.DeviceName, out var v)) veils[s.DeviceName] = v = new Veil(); v.Cover(s.Bounds, 100 - Level(s.DeviceName)); }
            above.IsEnabled = veils.Count > 0;
        }

        /// <summary>Pendant un jeu, le voile reste une fenêtre ordinaire, visible dans les captures : les anti-triches se méfient de celles qui s'en cachent.</summary>
        public static void Playing(bool on) { if (playing == on) return; playing = on; foreach (var v in veils.Values) v.Hide_(); }
        static bool playing;

        class Veil : WinForms.Form
        {
            public Veil()
            {
                Text = "Luminosité"; Name = "shade"; FormBorderStyle = WinForms.FormBorderStyle.None; ShowInTaskbar = false; StartPosition = WinForms.FormStartPosition.Manual; BackColor = System.Drawing.Color.Black; Opacity = 0; AutoScaleMode = WinForms.AutoScaleMode.None;
            }
            protected override bool ShowWithoutActivation => true;
            protected override WinForms.CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 8 /*TOPMOST*/; return p; } }
            public void Cover(System.Drawing.Rectangle r, int percent)
            {
                if (!Visible) { SetProp(Handle, "NonRudeHWND", new IntPtr(1)); /*pour Windows, ce n'est pas une application en plein écran*/ Hide_(); Show(); }
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE); Opacity = percent / 100.0;
            }
            public void Hide_() => SetWindowDisplayAffinity(Handle, playing ? 0 : 0x11u /*absente des captures*/);
            public void Raise() => Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE);
        }
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string name, IntPtr v);
        [DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
    }
}
