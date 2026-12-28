using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Docks
{
    /// <summary>
    /// Un choix parmi quelques mots, dans une seule barre. Le mot choisi est toujours dans une bulle de verre : elle se soulève, glisse vers celui qu'on prend, puis se pose ; on peut aussi l'attraper.
    /// De vrais ressorts, calculés à chaque image, et seulement tant que quelque chose bouge.
    /// </summary>
    class Segments : Grid
    {
        public const double Tall = 38; const double Round = 19, Pad = 3; // la barre
        const double Wider = 5, Taller = 4, Stretch_ = 6, Flat = 2, Fast = 1800, Near = 5, Grown = .18, Pale = .75, Drag = 7;

        /// <summary>Une position et sa vitesse : reprendre en route garde les deux, donc rien ne saute.</summary>
        struct Spring
        {
            public double At, Speed;
            public void Step(double goal, double force, double brake, double dt) { Speed += (force * (goal - At) - brake * Speed) * dt; At += Speed * dt; }
            public bool Still(double goal, double near, double slow) => Math.Abs(goal - At) < near && Math.Abs(Speed) < slow;
        }

        readonly Bubble bubble = new Bubble(); readonly List<Button> all = new List<Button>(); readonly List<(TextBlock word, TextBlock room, ScaleTransform size)> words = new List<(TextBlock, TextBlock, ScaleTransform)>(); readonly Action<int> pick; readonly string key;
        int at = -1; Spring left, right, up; bool placed, running, pressed, dragging; double from, grip, finger; TimeSpan last;
        static WeakReference<Segments> latest; static DateTime moved; // une page refaite par le choix lui-même reprend la bulle là où elle en était

        /// <param name="say">Le nom lu pour chaque choix, et son identifiant.</param>
        public Segments(IEnumerable<string> names, int now, Action<int> pick, Func<string, (string name, string id)> say, double pad = 14, bool even = false)
        {
            this.pick = pick; Height = Tall; Background = Brushes.Transparent; HorizontalAlignment = even ? HorizontalAlignment.Stretch : HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center; Stylus.SetIsPressAndHoldEnabled(this, false); Stylus.SetIsFlicksEnabled(this, false);
            var back = new Border { CornerRadius = new CornerRadius(Round) }; back.SetResourceReference(Border.BackgroundProperty, "Bar"); bubble.SetResourceReference(Bubble.FillProperty, "Glass");
            Panel row = even ? new UniformGrid { Rows = 1 } : (Panel)new StackPanel { Orientation = Orientation.Horizontal }; row.Margin = new Thickness(Pad); Children.Add(back); Children.Add(bubble); Children.Add(row);
            foreach (var n in names)
            {
                // Le mot choisi est plus gras : sa place est gardée d'avance, pour que les boutons ne changent pas de taille.
                int me = all.Count; var room = Ui.Text(n, 13, true); room.Visibility = Visibility.Hidden; var t = Ui.Text(n); t.HorizontalAlignment = HorizontalAlignment.Center; var size = new ScaleTransform(1, 1); t.RenderTransform = size; t.RenderTransformOrigin = new Point(.5, .5);
                var b = new Button { Content = new Grid { Children = { room, t } }, Style = (Style)Application.Current.Resources["Choice"], Padding = new Thickness(pad, 0, pad, 1), MinWidth = 46 };
                var (name, id) = say(n); key += name + "|"; AutomationProperties.SetName(b, name); if (id != null) AutomationProperties.SetAutomationId(b, id); b.Click += (s, e) => Choose(me); all.Add(b); words.Add((t, room, size)); row.Children.Add(b);
            }
            Mark(now); SizeChanged += (s, e) => Fit(); row.SizeChanged += (s, e) => Fit(); Unloaded += (s, e) => Rest();
            Loaded += (s, e) => { if (latest != null && latest.TryGetTarget(out var o) && o != this && o.key == key && o.placed && (DateTime.UtcNow - moved).TotalMilliseconds < 600) { (left, right, up, placed) = (o.left, o.right, o.up, true); Wake(); } else Fit(); };
            PreviewMouseLeftButtonDown += (s, e) => { double x = e.GetPosition(this).X; if (at < 0 || Under(e.GetPosition(this)) != at) return; pressed = true; from = x; grip = x - (left.At + right.At) / 2; Wake(); };
            PreviewMouseMove += (s, e) =>
            {
                if (!pressed) return; finger = e.GetPosition(this).X; if (!dragging && Math.Abs(finger - from) > Drag) { dragging = true; CaptureMouse(); /*le bouton le perd : le lâcher ne sera pas un clic*/ } if (dragging) { e.Handled = true; Wake(); }
            };
            PreviewMouseLeftButtonUp += (s, e) => { if (!pressed) return; bool was = dragging; int to = was ? Nearest() : at; pressed = dragging = false; if (was) { e.Handled = true; ReleaseMouseCapture(); Choose(to); } Wake(); };
            LostMouseCapture += (s, e) => { if (e.OriginalSource == this && pressed) { pressed = dragging = false; Wake(); } };
        }

        /// <summary>Le choix qui se trouve sous un point, ou -1.</summary>
        public int Under(Point p) => all.FindIndex(b => new Rect(b.TranslatePoint(new Point(), this), b.RenderSize).Contains(p));
        /// <summary>Entoure un choix sur lequel on peut déposer ; -1 : aucun.</summary>
        public void Offer(int i) { for (int n = 0; n < all.Count; n++) if (n == i) all[n].SetResourceReference(BackgroundProperty, "FillHover"); else all[n].ClearValue(BackgroundProperty); }

        /// <summary>Choisit au clavier, comme un clic.</summary>
        public void Take(int i) => Choose(i);
        void Choose(int i) { if (i == at || i < 0) return; Mark(i); latest = new WeakReference<Segments>(this); moved = DateTime.UtcNow; Wake(); pick(i); }
        void Mark(int i) { at = i; for (int n = 0; n < all.Count; n++) { AutomationProperties.SetItemStatus(all[n], n == i ? "activé" : "désactivé"); words[n].word.FontWeight = n == i ? FontWeights.SemiBold : FontWeights.Normal; } }

        (double l, double r) Spot(int i) { var b = all[i]; double x = b.TranslatePoint(new Point(), this).X; return (x, x + b.ActualWidth); }
        /// <summary>Le bouton le plus proche du doigt, sans que la bulle sorte de la barre.</summary>
        int Nearest() { double c = finger - grip; return Enumerable.Range(0, all.Count).OrderBy(i => { var (l, r) = Spot(i); return Math.Abs((l + r) / 2 - c); }).First(); }
        (double l, double r) Goal()
        {
            if (!dragging) return Spot(at); var (l, r) = Spot(Nearest()); double w = r - l, x = Math.Max(Pad, Math.Min(ActualWidth - Pad - w, finger - grip - w / 2)); return (x, x + w);
        }

        /// <summary>La place a changé : elle suit. Au repos, elle s'y pose sans bouger.</summary>
        void Fit() { if (at < 0 || !IsLoaded || ActualWidth < 1) { if (at < 0) bubble.Hide(); return; } if (!running) Rest(); }
        void Rest()
        {
            if (running) { running = false; CompositionTarget.Rendering -= Frame; } if (at < 0 || !IsLoaded) return;
            var (l, r) = Spot(at); if (r - l < 1) return; left = new Spring { At = l }; right = new Spring { At = r }; up = default; placed = true; Draw();
        }
        void Wake()
        {
            if (at < 0 || !IsLoaded) return; if (!placed || !Anim.On && !dragging) { Rest(); return; } if (running) return; running = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Frame;
        }
        void Frame(object s, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime; if (last == TimeSpan.Zero) { last = now; return; } double dt = (now - last).TotalSeconds; if (dt < Anim.Pace) return; last = now; dt = Math.Min(dt, .05); // une image en retard ralentit la bulle, elle ne la fait pas sauter
            var (l, r) = Goal(); bool still = false;
            if (!Anim.On) { left = new Spring { At = l }; right = new Spring { At = r }; up = default; still = true; }
            else
            {
                int n = (int)Math.Ceiling(dt / .004); double h = dt / n;
                for (int i = 0; i < n; i++)
                {
                    bool ahead = l + r > left.At + right.At; // elle va vers la droite
                    if (dragging) { left.Step(l, 900, 55, h); right.Step(r, 900, 55, h); } else if (ahead) { right.Step(r, 340, 28, h); left.Step(l, 270, 26, h); } else { left.Step(l, 340, 28, h); right.Step(r, 270, 26, h); }
                    up.Step(pressed || Math.Abs(l - left.At) >= Near || Math.Abs(r - right.At) >= Near ? 1 : 0, 480, 34, h);
                }
                still = left.Still(l, .1, 2) && right.Still(r, .1, 2) && up.Still(pressed ? 1 : 0, .004, .05); if (still) { left = new Spring { At = l }; right = new Spring { At = r }; up = new Spring { At = pressed ? 1 : 0 }; }
            }
            Draw(); if (still) { running = false; CompositionTarget.Rendering -= Frame; }
        }
        void Draw()
        {
            double high = Math.Max(0, up.At), quick = Math.Min(1, Math.Abs(left.Speed + right.Speed) / 2 / Fast), out_ = Wider * high + Stretch_ * quick, tall = Taller * high - Flat * quick, l = left.At, r = Math.Max(left.At + 8, right.At);
            bubble.Set(new Rect(l - out_, Pad - tall, r - l + 2 * out_, Math.Max(8, ActualHeight - 2 * Pad + 2 * tall)), high);
            for (int i = 0; i < all.Count; i++)
            {
                var (a, b) = Spot(i); double reach = (b - a + r - l) / 2, near = reach < 1 ? 0 : Math.Max(0, 1 - Math.Abs((a + b - l - r) / 2) / reach); near = near * near * (3 - 2 * near);
                var (word, _, size) = words[i]; double grow = 1 + Math.Min(Grown, 9 / Math.Max(1, word.ActualWidth)) * near * Math.Min(1, high); size.ScaleX = size.ScaleY = grow; word.Opacity = Pale + (1 - Pale) * near;
            }
        }

        /// <summary>La bulle de verre : un gris plus clair que la barre, un reflet en haut, un liseré, et une ombre qui grandit quand elle se soulève.</summary>
        sealed class Bubble : FrameworkElement
        {
            public static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(Bubble), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
            Rect box = Rect.Empty; double high; public Bubble() { IsHitTestVisible = false; }
            public void Set(Rect r, double h) { if (r == box && h == high) return; box = r; high = h; InvalidateVisual(); }
            public void Hide() => Set(Rect.Empty, 0);
            static readonly Brush rim = Still(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Light(.50), 0), new GradientStop(Light(.13), .28), new GradientStop(Light(.13), .78), new GradientStop(Light(.27), 1) }, 90)); static readonly Pen edge = Still(new Pen(rim, 1));
            static readonly Pen[] glow = Enumerable.Range(0, 6).Select(i => Still(new Pen(Still(new SolidColorBrush(Light(.045 * (1 - i / 6.0)))), 1))).ToArray(); // la lueur sous le bord, de plus en plus faible
            static Color Light(double a) => Color.FromArgb((byte)Math.Round(a * 255), 255, 255, 255); static T Still<T>(T f) where T : Freezable { f.Freeze(); return f; }
            protected override void OnRender(DrawingContext d)
            {
                if (box.IsEmpty || box.Width < 2 || box.Height < 2 || !(GetValue(FillProperty) is Brush fill)) return; double r = Math.Min(box.Height, box.Width) / 2, blur = 7 + 13 * high, drop = 2 + 5 * high, dark = .2 + .18 * high; const int Steps = 14;
                // L'ombre reste dehors : sous un verre transparent, elle le salirait.
                var wide = box; wide.Inflate(40, 40); d.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(wide), new RectangleGeometry(box, r, r))); var shade = Still(new SolidColorBrush(Color.FromArgb((byte)Math.Round(dark / Steps * 255), 0, 0, 0)));
                for (int i = 0; i < Steps; i++) { double by = blur / 2 * (2.0 * (i + .5) / Steps - 1); var s = new Rect(box.X - by, box.Y - by + drop, Math.Max(0, box.Width + 2 * by), Math.Max(0, box.Height + 2 * by)); d.DrawRoundedRectangle(shade, null, s, r + by, r + by); }
                d.Pop(); d.PushOpacity(.68 - .31 * Math.Min(1, high)); d.DrawRoundedRectangle(fill, null, box, r, r); d.Pop();
                for (int i = 0; i < glow.Length; i++) { double by = i + .5; if (box.Height > 2 * by + 1) d.DrawRoundedRectangle(null, glow[i], new Rect(box.X + by, box.Y + by, box.Width - 2 * by, box.Height - 2 * by), r - by, r - by); }
                d.DrawRoundedRectangle(null, edge, new Rect(box.X + .5, box.Y + .5, box.Width - 1, box.Height - 1), r - .5, r - .5);
            }
        }
    }
}
