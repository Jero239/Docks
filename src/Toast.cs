using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Notification de verre, en haut à droite. Part seule après le temps choisi dans les réglages ; reste affichée tant que la souris est dessus.</summary>
    class Toast : Card
    {
        // Les plus récentes sous les plus anciennes ; quand l'une part, les suivantes remontent.
        static readonly List<Toast> open = new List<Toast>();
        static int edge, first;
        public static bool Full => open.Count(t => !t.stays) >= 4;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Settings.Current.ToastTime) };

        /// <param name="right">Bord droit, en pixels de l'écran.</param>
        /// <param name="from">Application d'où vient la notification.</param>
        /// <param name="seen">Appelé si elle est ouverte ou renvoyée à la main.</param>
        /// <param name="later">Elle reste jusqu'à ce qu'on s'en occupe, et propose de revenir dans 10 minutes.</param>
        /// <param name="lost">Appelé si elle a disparu sans qu'on s'en occupe.</param>
        public static void Show(UIElement icon, string title, string text, int right, int top, Action click = null, string from = null, Action seen = null, Action later = null, Action lost = null)
        {
            edge = right; first = top; var t = new Toast(icon, title, text, click, from, seen, later, lost); open.Add(t); t.Appear(edge, first, Arrange); if (later == null) t.timer.Start();
        }
        /// <summary>Pastille ronde de couleur avec un symbole.</summary>
        public static UIElement Badge(string glyph, string color)
        {
            var g = Ui.Glyph(glyph, 19); g.Foreground = System.Windows.Media.Brushes.White;
            var b = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Child = g, VerticalAlignment = VerticalAlignment.Center }; b.SetResourceReference(Border.BackgroundProperty, color); return b;
        }

        public static void Clear() { foreach (var t in open.ToArray()) t.Dismiss(false); }
        static void Arrange() { int y = first; foreach (var t in open) { t.MoveTo(edge, y); Widgets.Cover(t, new System.Drawing.Rectangle(edge - t.Across, y, t.Across, t.High)); y += t.High + (int)(8 * t.k); } }
        protected override bool Swipes => true;
        readonly Action seen, lost; readonly bool stays; bool handled; protected override void Pushed() { handled = true; seen?.Invoke(); }
        protected override void Gone() { timer.Stop(); open.Remove(this); Widgets.Cover(this, null); Arrange(); if (!handled) lost?.Invoke(); }

        Toast(UIElement icon, string title, string text, Action click, string from, Action seen, Action later, Action lost) : base("notif", title + ". " + text, new Thickness(12, 10, 10, 10))
        {
            this.seen = seen; this.lost = lost; stays = later != null; var close = Ui.Cross("Fermer la notification", () => { Pushed(); Dismiss(true); }); close.VerticalAlignment = VerticalAlignment.Top;
            var t = Ui.Text(title, 13, true); var d = Ui.Wrap(text, "Fg2"); d.Margin = new Thickness(0, 2, 0, 0); d.MaxHeight = 50; d.TextTrimming = TextTrimming.CharacterEllipsis;
            if (text == "") d.Visibility = Visibility.Collapsed;
            var texts = Ui.Stack(string.IsNullOrEmpty(from) ? null : Ui.Text(from, 11, false, "Fg2"), t, d, !stays ? null : Ui.Pill("Dans 10 min", () => { handled = true; Dismiss(true); later(); }).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 2); AutomationProperties.SetAutomationId(b, "notif-later"); })); texts.VerticalAlignment = VerticalAlignment.Center; texts.Margin = new Thickness(12, 0, 6, 0);
            var row = new DockPanel { Width = 320 }; DockPanel.SetDock(close, Dock.Right); row.Children.Add(close); row.Children.Add(icon); row.Children.Add(texts); Body = row; Anim.Grow(icon as FrameworkElement, .5, 420, 140);

            MouseEnter += (s, e) => timer.Stop(); MouseLeave += (s, e) => { if (!closing && !stays) timer.Start(); };
            MouseLeftButtonUp += (s, e) => { Pushed(); Dismiss(true); click?.Invoke(); };
            timer.Tick += (s, e) => Dismiss(true);
        }
    }

    /// <summary>Décide quand prévenir : une fois à 20 %, une fois à 10 %, et quand une charge se termine.</summary>
    class BatteryAlert
    {
        int warned = 100; bool filling;

        /// <summary>Le palier à signaler maintenant (20, 10, ou 100 pour « chargée »), ou 0.</summary>
        public int Next(int percent, bool charging)
        {
            if (charging)
            {
                warned = 100; bool done = filling && percent >= 100; filling = percent < 100; // déjà pleine au démarrage : rien à dire
                return done ? 100 : 0;
            }
            filling = false; if (percent > 25) warned = 100; // la mesure oscille : on ne réarme pas dès 21 %
            int level = percent <= 10 ? 10 : percent <= 20 ? 20 : 100;
            if (level >= warned) return 0;
            return warned = level;
        }
    }
}
