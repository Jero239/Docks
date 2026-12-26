using System;
using System.Linq;
using System.Threading.Tasks;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>La luminosité de l'écran où est la souris, d'un geste : Maj avec les touches du volume, ou Maj avec la molette sur Paramètres. La même bulle que le son la montre.</summary>
    static class Glow
    {
        static Screen_ screen; static string device; static double level; static int last, waiting; static bool reading;

        /// <summary>Maj est enfoncée : la molette règle l'écran, pas le son.</summary>
        public static bool Wanted => Settings.Current.LightKeys && Native.GetAsyncKeyState(0x10) < 0;

        /// <summary>Un cran de plus ou de moins. Lire un écran prend un instant : les crans demandés d'ici là sont gardés.</summary>
        public static async void Step(bool up)
        {
            Native.GetCursorPos(out var p); var d = WinForms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).DeviceName;
            if (screen != null && d == device && Environment.TickCount - last < 3000) { Go(up ? 1 : -1); return; }
            waiting += up ? 1 : -1; if (reading) return; reading = true;
            try
            {
                var all = await Brightness.Read(); screen = all.FirstOrDefault(s => s.Device == d) ?? (all.Count == 1 ? all[0] : null); device = d; if (screen == null) return;
                level = Math.Max(0, Math.Min(1, (screen.Value - screen.Min) / (double)(screen.Max - screen.Min))); Go(waiting);
            }
            catch (Exception e) { Log.Write("Luminosité au clavier", e); }
            finally { reading = false; waiting = 0; }
        }
        /// <summary>Tous les écrans à cette luminosité, de 0 à 1.</summary>
        public static async Task<bool> All(double v)
        {
            var all = await Brightness.Read(); screen = null; void Put(float x) { foreach (var s in all) { s.Value = s.Min + (int)Math.Round((s.Max - s.Min) * Math.Max(0, Math.Min(1, x))); Brightness.Set(s, s.Value); } }
            if (all.Count == 0) return false; Put((float)v); LoudBubble.Shine(v, Put); return true;
        }
        static void Go(int steps) { Set((float)(Math.Round(level * 20 + steps) / 20)); LoudBubble.Shine(level, Set); }
        static void Set(float v)
        {
            level = Math.Max(0, Math.Min(1, v)); last = Environment.TickCount; if (screen == null) return;
            screen.Value = screen.Min + (int)Math.Round((screen.Max - screen.Min) * level); Brightness.Set(screen, screen.Value);
        }
    }
}
