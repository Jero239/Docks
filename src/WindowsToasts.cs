using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using global::Windows.UI.Notifications;
using global::Windows.UI.Notifications.Management;

namespace Docks
{
    /// <summary>Une notification envoyée à Windows par une application.</summary>
    class Note { public uint Id; public string App, Aumid, Title, Text; public ImageSource Icon; }

    /// <summary>
    /// Notifications de Windows : on lit leur contenu pour le montrer dans le style du dock, et on écarte la bannière d'origine.
    /// Si Windows refuse la lecture, la bannière est seulement déplacée en haut à droite.
    /// </summary>
    static class WindowsToasts
    {
        public const int Leave = 0, Move = 1, Restyle = 2;
        public static bool Allowed { get; private set; }
        /// <summary>Vrai seulement si la lecture marche en ce moment : sinon il ne faut surtout pas cacher la bannière d'origine.</summary>
        public static bool Reading => Allowed && seen != null && !failing;
        static UserNotificationListener listener; static HashSet<string> seen; static bool failing; static int failed;

        /// <summary>À appeler sur le fil d'affichage : Windows peut poser une question.</summary>
        public static async Task Ask()
        {
            seen = null;
            try { listener = UserNotificationListener.Current; Allowed = await listener.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed; }
            catch (Exception e) { Allowed = false; Log.Write("Lecture des notifications de Windows refusée", e); }
        }

        /// <summary>Les notifications arrivées depuis le dernier appel (aucune au premier).</summary>
        public static async Task<List<Note>> New()
        {
            var l = new List<Note>(); if (!Allowed) return l;
            try
            {
                var all = await listener.GetNotificationsAsync(NotificationKinds.Toast); var now = new HashSet<string>(); failing = false; failed = 0;
                foreach (var n in all.OrderBy(n => n.CreationTime))
                {
                    var key = n.Id + "|" + n.CreationTime.Ticks; now.Add(key);
                    if (seen == null || seen.Contains(key)) continue;
                    var t = await Read(n); if (t != null) l.Add(t);
                }
                seen = now;
            }
            catch (Exception e)
            {
                // « Ne pas déranger » relance le service des notifications : il ne répond pas pendant quelques secondes.
                failing = true; if (++failed == 15) Log.Write("Notifications de Windows", e);
                try { listener = UserNotificationListener.Current; } catch (Exception) { }
            }
            return l;
        }

        static async Task<Note> Read(UserNotification n)
        {
            var v = n.Notification?.Visual; // les anciennes applications n'utilisent pas le modèle « générique »
            var texts = (v?.GetBinding(KnownNotificationBindings.ToastGeneric) ?? v?.Bindings.FirstOrDefault())?.GetTextElements().Select(t => t.Text?.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList();
            if (texts == null || texts.Count == 0) return null;
            var o = new Note { Id = n.Id, Title = texts[0], Text = string.Join("\n", texts.Skip(1)) };
            // Selon l'application, Windows ne connaît pas toujours son nom ou son logo.
            try { o.Aumid = n.AppInfo?.AppUserModelId; } catch (Exception) { }
            try { o.App = n.AppInfo?.DisplayInfo?.DisplayName; } catch (Exception) { }
            if (Silenced(o.Aumid)) return null;
            try
            {
                var logo = n.AppInfo?.DisplayInfo?.GetLogo(new global::Windows.Foundation.Size(64, 64));
                if (logo != null)
                    using (var s = await logo.OpenReadAsync()) using (var m = new MemoryStream())
                    {
                        await s.AsStreamForRead().CopyToAsync(m); m.Position = 0;
                        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = m; b.EndInit(); b.Freeze(); o.Icon = b;
                    }
            }
            catch (Exception) { }
            if (o.Icon == null && o.Aumid != null) o.Icon = await Task.Run(() => Icons.Get("shell:AppsFolder\\" + o.Aumid, 96));
            return o;
        }

        /// <summary>Vrai si l'utilisateur a coupé les bannières de cette application dans Windows.</summary>
        static bool Silenced(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return false;
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\" + aumid)) return k?.GetValue("ShowBanner") is int v && v == 0; }
            catch (Exception) { return false; }
        }

        public static void Remove(uint id) { try { listener.RemoveNotification(id); } catch (Exception e) { Log.Write("Retrait d'une notification", e); } }

        // ------------------------------------------------------------------ La bannière de Windows

        static readonly string[] Names = { "Nouvelle notification", "New notification" };
        static IntPtr banner, hook; static RECT home; static Func<RECT, POINT?> target;
        static readonly Native.WinEventProc onEvent = (hk, ev, h, obj, child, thread, time) => { if (h == banner && obj == 0) Put(); }; // gardé ici pour ne pas être libéré

        static bool told;
        /// <summary>À appeler quand une notification est arrivée : si la bannière reste introuvable, note les fenêtres de Windows dans le journal.</summary>
        public static void CheckBanner() { if (banner != IntPtr.Zero || told) return; told = true; Log.Write("Bannière de Windows introuvable ; fenêtres : " + Windows()); }
        public static string Windows()
        {
            var l = new List<string>(); var h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
            { Native.GetWindowThreadProcessId(h, out var pid); Native.GetWindowRect(h, out var r); l.Add($"{Path.GetFileName(Running.ExeOf(pid))} « {Native.Text(h)} » {r.Left},{r.Top} {r.Width}x{r.Height}"); }
            return string.Join(" | ", l);
        }

        /// <summary>Suit la bannière de Windows ; « where » donne sa place voulue, ou null pour ne pas y toucher.</summary>
        public static void Follow(Func<RECT, POINT?> where)
        {
            target = where;
            var h = Names.Select(n => Native.FindWindow("Windows.UI.Core.CoreWindow", n)).FirstOrDefault(x => x != IntPtr.Zero);
            if (h != banner)
            {
                if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
                banner = h; hook = IntPtr.Zero; if (h == IntPtr.Zero) return;
                Native.GetWindowRect(h, out home); Native.GetWindowThreadProcessId(h, out var pid);
                hook = Native.SetWinEventHook(0x8002 /*affichée*/, 0x800B /*déplacée*/, IntPtr.Zero, onEvent, pid, 0, 0);
            }
            if (banner != IntPtr.Zero) Put();
        }
        static void Put()
        {
            if (target == null || !Native.GetWindowRect(banner, out var r)) return;
            var p = target(r); if (p == null || p.Value.X == r.Left && p.Value.Y == r.Top) return;
            Native.SetWindowPos(banner, IntPtr.Zero, p.Value.X, p.Value.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4 /*NOZORDER*/ | 0x4000 /*sans attendre*/);
        }
        /// <summary>Rend sa place à la bannière.</summary>
        public static void Restore()
        {
            if (banner == IntPtr.Zero) return;
            target = null; if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook); hook = IntPtr.Zero;
            Native.SetWindowPos(banner, IntPtr.Zero, home.Left, home.Top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4); banner = IntPtr.Zero;
        }
    }
}
