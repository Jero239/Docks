using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Comment les écrans se partagent l'image : les mêmes choix que Windows + P.</summary>
    static class Displays
    {
        public const int First = 1, Same = 2, Wide = 4, Second = 8;
        public static readonly (int kind, string glyph, string name, string brief)[] All =
        {
            (Wide, "\uE740", "Étendre", "Étendus"), (Same, "\uE8C8", "Dupliquer", "Dupliqués"), (First, "\uE7F4", "Écran principal seulement", "Principal seul"), (Second, "\uE7F4", "Deuxième écran seulement", "Deuxième seul"),
        };
        /// <summary>Le choix en cours, ou 0 si Windows ne le dit pas.</summary>
        public static int Now
        {
            get
            {
                if (GetDisplayConfigBufferSizes(4, out var paths, out var modes) != 0) return 0;
                var a = new byte[72 * paths]; var b = new byte[64 * modes]; return QueryDisplayConfig(4 /*ce qui est enregistré*/, ref paths, a, ref modes, b, out int kind) == 0 ? kind : 0;
            }
        }
        /// <summary>Combien d'écrans sont branchés, même éteints par ce choix.</summary>
        public static int Plugged
        {
            get
            {
                if (GetDisplayConfigBufferSizes(1, out var paths, out var modes) != 0) return 1; var a = new byte[72 * paths]; var b = new byte[64 * modes]; if (QueryDisplayConfig(1 /*tous les chemins*/, ref paths, a, ref modes, b, IntPtr.Zero) != 0) return 1;
                // Une prise est la même si sa carte (20) et son numéro (28) sont les mêmes ; 60 : un écran y est branché.
                return Math.Max(1, Enumerable.Range(0, (int)paths).Where(i => BitConverter.ToInt32(a, 72 * i + 60) != 0).Select(i => (BitConverter.ToInt64(a, 72 * i + 20), BitConverter.ToInt32(a, 72 * i + 28))).Distinct().Count());
            }
        }
        public static async void Use(int kind)
        {
            int r = await Task.Run(() => SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, 0x80u /*appliquer*/ | (uint)kind)); if (r == 0) return;
            Log.Write("Écrans : Windows refuse (" + r + ")"); DockWindow.Here?.Notify(() => Toast.Badge("\uE7F4", "Red"), WinForms.Screen.AllScreens.Length < 2 ? "Aucun deuxième écran" : "Refusé par Windows", "", keep: false);
        }
        public static UIElement Page(PanelWindow w)
        {
            var root = Ui.Stack(Ui.Title("Écrans")); root.Width = 270; int now = Now; bool more = Plugged > 1;
            foreach (var d in All) { var x = d; bool on = now == x.kind || !more && x.kind == First; root.Children.Add(Ui.Row(x.glyph, x.name, () => { w.Dismiss(); if (!on) Use(x.kind); }, Ui.Tick(on)).With(r => { r.IsEnabled = more || on; AutomationProperties.SetAutomationId(r, "displays-" + x.kind); AutomationProperties.SetItemStatus(r, on ? "activé" : "désactivé"); })); }
            root.Children.Add(Ui.Line()); root.Children.Add(Ui.Row("\uE713", "Réglages d'affichage…", () => { w.Dismiss(); Shell.Open("ms-settings:display"); })); return root;
        }

        [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] a, ref uint modes, [Out] byte[] b, out int kind);
        [DllImport("user32")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] a, ref uint modes, [Out] byte[] b, IntPtr none);
        [DllImport("user32")] static extern int SetDisplayConfig(uint n, IntPtr paths, uint m, IntPtr modes, uint flags);
    }
}
