using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>La bulle du volume et de la luminosité, comme sur Mac : au milieu en bas de l'écran où est la souris, quand le son change au clavier, sur le casque ou ailleurs. Elle se règle aussi à la souris : sa barre, ou la molette.</summary>
    class LoudBubble : Card
    {
        const double Bar = 132; static LoudBubble open; static double want; static int last;
        readonly TextBlock icon = Ui.Glyph("\uE995", 62); readonly Border fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
        readonly Ellipse knob = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White, Opacity = 0 };
        readonly Border zone = new Border { Background = Brushes.Transparent, Height = 46, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 8, 2) };
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) }; string screen; bool head, sun; double now; Action<float> set;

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
            Tell(Math.Max(0, v), cut || v < 0, Audio.Head, Audio.Set);
        }
        /// <summary>Montre ce niveau. Déjà là, la barre y glisse.</summary>
        public static void Tell(double v, bool cut, bool head, Action<float> set) => Tell(v, cut, head, false, set);
        /// <summary>La même, pour l'écran où est la souris.</summary>
        public static void Shine(double v, Action<float> set) => Tell(v, false, false, true, set);
        static void Tell(double v, bool cut, bool head, bool sun, Action<float> set)
        {
            if (DockWindow.Here?.InPlay == true || open != null && open.zone.IsMouseCaptured) return; // en jeu, ou tenue à la souris
            Native.GetCursorPos(out var p); var s = WinForms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y));
            if (open != null && (open.closing || open.screen != s.DeviceName)) { open.Dismiss(false); open = null; }
            bool born = open == null; if (born) open = new LoudBubble(); open.head = head; open.sun = sun; open.set = set; open.Say(v, cut, !born); if (born) open.Place(s); open.Wait();
        }

        LoudBubble() : base("loud", "Volume", new Thickness(0))
        {
            icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center; icon.Margin = new Thickness(0, 0, 0, 22); fill.SetResourceReference(Border.BackgroundProperty, "Accent");
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3) }; track.SetResourceReference(Border.BackgroundProperty, "Track");
            var end = new Canvas { HorizontalAlignment = HorizontalAlignment.Right, Width = 0 }; Canvas.SetLeft(knob, -9); Canvas.SetTop(knob, -6); end.Children.Add(knob); fill.Child = end; // au bout de la barre
            var bar = new Grid { Width = Bar, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 22) }; bar.Children.Add(track); bar.Children.Add(fill);
            var g = new Grid { Width = 172, Height = 172 }; g.Children.Add(icon); g.Children.Add(bar); g.Children.Add(zone); Body = g; timer.Tick += (s, e) => Dismiss(true);
            MouseEnter += (s, e) => { timer.Stop(); Knob(1); }; MouseLeave += (s, e) => { if (!zone.IsMouseCaptured) { Wait(); Knob(0); } };
            zone.MouseLeftButtonDown += (s, e) => { if (closing) return; zone.CaptureMouse(); Drag(e); }; zone.MouseMove += (s, e) => { if (zone.IsMouseCaptured) Drag(e); };
            zone.MouseLeftButtonUp += (s, e) => zone.ReleaseMouseCapture(); zone.LostMouseCapture += (s, e) => { if (!IsMouseOver) { Wait(); Knob(0); } };
            MouseWheel += (s, e) => { if (!closing) Put(Math.Round(now * 50 + (e.Delta > 0 ? 1 : -1)) / 50, true); };
            void Drag(MouseEventArgs e) => Put(e.GetPosition(track).X / Bar, false); void Put(double v, bool smooth) { v = Math.Max(0, Math.Min(1, v)); set((float)v); Say(v, false, smooth); }
        }
        protected override bool Slides => false; protected override bool Fades => true;
        protected override void Gone() { timer.Stop(); if (open == this) open = null; if (sun) Brightness.Stamp++; } // les curseurs affichés se relisent
        void Wait() { timer.Stop(); if (!IsMouseOver) timer.Start(); }
        void Knob(double to) { if (Theme.Motion) knob.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(140))); else knob.Opacity = to; }

        void Place(WinForms.Screen s) { screen = s.DeviceName; var b = s.Bounds; Appear(b.Left + b.Width / 2 + 100, b.Bottom - 340, () => MoveTo(b.Left + (b.Width + Across) / 2, b.Bottom - High - (int)(150 * k))); }
        void Say(double v, bool cut, bool smooth)
        {
            now = v; icon.Text = sun ? "\uE706" : cut ? "\uE74F" : head ? "\uE7F6" : v < .01 ? "\uE992" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995"; AutomationProperties.SetName(this, sun ? "Luminosité" : head ? "Volume du casque" : "Volume"); AutomationProperties.SetItemStatus(this, cut ? "muet" : Math.Round(v * 100) + " %");
            double to = cut ? 0 : v * Bar; if (!smooth || !Theme.Motion) { fill.BeginAnimation(WidthProperty, null); fill.Width = to; } else fill.BeginAnimation(WidthProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase() });
        }
    }
}
