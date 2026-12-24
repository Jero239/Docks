using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>La bulle du volume, comme sur Mac : au milieu en bas de l'écran où est la souris, quand on change le son au clavier.</summary>
    class LoudBubble : Card
    {
        const double Bar = 132; static LoudBubble open; static double want; static int last;
        readonly TextBlock icon = Ui.Glyph("\uE995", 62); readonly Border fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) }; string screen;

        /// <summary>Touche muet (0xAD), moins (0xAE) ou plus (0xAF).</summary>
        public static void Key(int key)
        {
            double v = Audio.Volume; bool cut = Audio.Muted;
            if (v >= 0)
            {
                if (key == 0xAD) Audio.Muted = cut = !cut;
                else
                {
                    if (Environment.TickCount - last < 700) v = want; // touche gardée enfoncée : Voicemeeter ne donne sa nouvelle valeur qu'un peu après
                    v = want = Math.Max(0, Math.Min(1, Math.Round(v * 50 + (key == 0xAF ? 1 : -1)) / 50)); last = Environment.TickCount; if (cut) Audio.Muted = cut = false; Audio.Volume = (float)v;
                }
            }
            Native.GetCursorPos(out var p); var s = WinForms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y));
            if (open != null && (open.closing || open.screen != s.DeviceName)) { open.Dismiss(false); open = null; }
            bool born = open == null; if (born) open = new LoudBubble(); open.Say(Math.Max(0, v), cut || v < 0, !born); if (born) open.Place(s);
            open.timer.Stop(); open.timer.Start();
        }

        LoudBubble() : base("loud", "Volume", new Thickness(0))
        {
            icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center; icon.Margin = new Thickness(0, 0, 0, 22); fill.SetResourceReference(Border.BackgroundProperty, "Accent");
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3) }; track.SetResourceReference(Border.BackgroundProperty, "Track");
            var bar = new Grid { Width = Bar, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 22) }; bar.Children.Add(track); bar.Children.Add(fill);
            var g = new Grid { Width = 172, Height = 172 }; g.Children.Add(icon); g.Children.Add(bar); Body = g; timer.Tick += (s, e) => Dismiss(true);
        }
        protected override bool Slides => false; protected override bool Fades => true;
        protected override void Gone() { timer.Stop(); if (open == this) open = null; }

        void Place(WinForms.Screen s)
        {
            screen = s.DeviceName; var b = s.Bounds; Appear(b.Left + b.Width / 2 + 100, b.Bottom - 340, () => MoveTo(b.Left + (b.Width + Across) / 2, b.Bottom - High - (int)(150 * k)));
            var h = new WindowInteropHelper(this).Handle; Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TRANSPARENT); // les clics passent au travers
        }
        void Say(double v, bool cut, bool smooth)
        {
            icon.Text = cut ? "\uE74F" : v < .01 ? "\uE992" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995"; AutomationProperties.SetItemStatus(this, cut ? "muet" : Math.Round(v * 100) + " %");
            double to = cut ? 0 : v * Bar; if (!smooth || !Theme.Motion) { fill.BeginAnimation(WidthProperty, null); fill.Width = to; } else fill.BeginAnimation(WidthProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase() });
        }
    }
}
