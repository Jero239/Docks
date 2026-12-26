using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Docks
{
    /// <summary>
    /// Les petits mouvements, tous au même endroit pour garder partout la même allure : brefs, avec un arrivé tout en douceur.
    /// Rien ne bouge si « Effets d'animation » est coupé dans Windows, et rien ne tourne en permanence.
    /// </summary>
    static class Anim
    {
        public static bool On => Theme.Motion;
        /// <summary>
        /// Sur un écran à 144 ou 240 images par seconde, en suivre une sur deux ou trois se voit à peine et demande d'autant moins à la carte graphique :
        /// chaque image d'une fenêtre transparente est dessinée par elle, relue, puis recomposée avec le flou.
        /// </summary>
        public const double Pace = .012;
        public static void Limit() => Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(60));
        /// <summary>Part vite et se pose lentement.</summary>
        public static readonly IEasingFunction Out = Still(new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut });
        /// <summary>Dépasse à peine, puis revient, comme un ressort.</summary>
        public static readonly IEasingFunction Spring = Still(new BackEase { Amplitude = .55, EasingMode = EasingMode.EaseOut });
        public static readonly IEasingFunction In = Still(new CubicEase { EasingMode = EasingMode.EaseIn });
        static T Still<T>(T f) where T : Freezable { f.Freeze(); return f; }

        static DoubleAnimation To(double v, int ms, IEasingFunction f = null) => new DoubleAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = f ?? Out };
        /// <summary>De « from » à « goal », puis l'élément retrouve sa vraie valeur.</summary>
        static DoubleAnimationUsingKeyFrames Path(double from, double goal, int ms, int delay, IEasingFunction f)
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop }; KeyTime T(int t) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t));
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, T(0))); if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, T(delay))); a.KeyFrames.Add(new EasingDoubleKeyFrame(goal, T(delay + ms), f)); return a;
        }

        /// <summary>L'agrandissement et le déplacement d'un élément ; null s'il a déjà une transformation à lui.</summary>
        static TransformGroup Body(FrameworkElement e)
        {
            if (e.RenderTransform is TransformGroup g && !g.IsFrozen && g.Children.Count == 3 && g.Children[0] is ScaleTransform && g.Children[1] is RotateTransform && g.Children[2] is TranslateTransform) return g;
            if (e.RenderTransform != null && e.RenderTransform != Transform.Identity) return null;
            g = new TransformGroup(); g.Children.Add(new ScaleTransform()); g.Children.Add(new RotateTransform()); g.Children.Add(new TranslateTransform()); e.RenderTransformOrigin = new Point(.5, .5); e.RenderTransform = g; return g;
        }
        static void Size(FrameworkElement e, AnimationTimeline a) { if (!(Body(e) is TransformGroup g)) return; g.Children[0].BeginAnimation(ScaleTransform.ScaleXProperty, a); g.Children[0].BeginAnimation(ScaleTransform.ScaleYProperty, a); }

        /// <summary>Va de là où il en est jusqu'à « goal », et y reste. Tout de suite si « ms » vaut 0.</summary>
        public static void Glide(IAnimatable x, DependencyProperty p, double goal, int ms, int delay = 0, IEasingFunction f = null)
        {
            var o = (DependencyObject)x; double from = (double)o.GetValue(p); if (!On || ms <= 0) { x.BeginAnimation(p, null); o.SetValue(p, goal); return; }
            if (Math.Abs(from - goal) < .001 && (double)x.GetAnimationBaseValue(p) == goal) return; o.SetValue(p, goal); x.BeginAnimation(p, Path(from, goal, ms, delay, f ?? Out));
        }
        /// <summary>Arrive en glissant et en se dévoilant.</summary>
        public static void Enter(FrameworkElement e, double dx, double dy, int ms = 320, int delay = 0)
        {
            if (!On || e == null || !(Body(e) is TransformGroup g)) return;
            e.BeginAnimation(UIElement.OpacityProperty, Path(0, e.Opacity, ms * 2 / 3, delay, null));
            if (dx != 0) g.Children[2].BeginAnimation(TranslateTransform.XProperty, Path(dx, 0, ms, delay, Out)); if (dy != 0) g.Children[2].BeginAnimation(TranslateTransform.YProperty, Path(dy, 0, ms, delay, Out));
        }
        /// <summary>Arrive en grandissant.</summary>
        public static void Grow(FrameworkElement e, double from = .9, int ms = 320, int delay = 0, bool fade = true)
        {
            if (!On || e == null || Body(e) == null) return; if (fade) e.BeginAnimation(UIElement.OpacityProperty, Path(0, e.Opacity, ms / 2, delay, null)); Size(e, Path(from, 1, ms, delay, Spring));
        }
        /// <summary>Un petit bond : quelque chose vient de changer.</summary>
        public static void Pop(FrameworkElement e, double from = .72) => Grow(e, from, 340, 0, false);
        /// <summary>Se balance, comme une cloche.</summary>
        public static void Swing(FrameworkElement e, double turn = 16)
        {
            if (!On || e == null || !(Body(e) is TransformGroup g)) return; var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop }; int t = 0; var f = Still(new SineEase { EasingMode = EasingMode.EaseInOut });
            foreach (var v in new[] { 0, turn, -turn * .8, turn * .55, -turn * .3, turn * .12, 0 }) { a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t)), f)); t += 115; }
            g.Children[1].BeginAnimation(RotateTransform.AngleProperty, a);
        }
        /// <summary>Un nouveau texte monte à la place de l'ancien.</summary>
        public static void Say(TextBlock t, string text) { if (t.Text == text) return; bool first = t.Text == ""; t.Text = text; if (!first && t.IsVisible) Enter(t, 0, t.FontSize * .35, 300); }

        /// <summary>Les éléments d'une page arrivent l'un après l'autre.</summary>
        public static void Cascade(DependencyObject page, double dx, double dy)
        {
            if (!On) return; int i = 0; foreach (var e in Pieces(page).OfType<FrameworkElement>().Where(e => e.Visibility == Visibility.Visible).Take(24)) Enter(e, dx, dy, 340, Math.Min(i++, 10) * 22);
        }
        static System.Collections.Generic.IEnumerable<DependencyObject> Pieces(DependencyObject e)
        {
            while (true)
            {
                var kids = e is Panel p ? p.Children.Cast<DependencyObject>().ToList() : e is ScrollViewer s ? new[] { s.Content as DependencyObject }.Where(x => x != null).ToList() : e is Decorator d ? new DependencyObject[] { d.Child }.Where(x => x != null).ToList() : null;
                if (kids == null || kids.Count == 0) return new[] { e }; if (kids.Count > 1) return kids; e = kids[0];
            }
        }

        // ------------------------------------------------------------------ Réglés dans les styles (App.xaml)

        /// <summary>S'enfonce sous le clic, jusqu'à cette taille, puis revient.</summary>
        public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached("Press", typeof(double), typeof(Anim), new PropertyMetadata(1.0, (o, e) =>
        {
            if (!(o is FrameworkElement b) || (double)e.OldValue != 1) return; bool down = false;
            void Up() { if (!down) return; down = false; Size(b, To(1, 300, Spring)); }
            b.PreviewMouseLeftButtonDown += (s, x) => { if (!On || Body(b) == null) return; down = true; Size(b, To(GetPress(b), 90)); };
            b.PreviewMouseLeftButtonUp += (s, x) => Up(); b.MouseLeave += (s, x) => Up(); b.LostMouseCapture += (s, x) => Up();
        }));
        public static double GetPress(DependencyObject o) => (double)o.GetValue(PressProperty); public static void SetPress(DependencyObject o, double v) => o.SetValue(PressProperty, v);

        /// <summary>Un voile qui se montre en douceur sous la souris.</summary>
        public static readonly DependencyProperty HoverProperty = Part("Hover", (part, owner, v) =>
        {
            void Show(bool on) { if (On) part.BeginAnimation(UIElement.OpacityProperty, To(on ? 1 : 0, on ? 110 : 220)); else { part.BeginAnimation(UIElement.OpacityProperty, null); part.Opacity = on ? 1 : 0; } }
            owner.MouseEnter += (s, e) => Show(true); owner.MouseLeave += (s, e) => Show(false);
            // Une page refaite sous la souris : le voile y est déjà.
            var p = Mouse.GetPosition(owner); if (owner.IsMouseOver || Window.GetWindow(owner)?.IsMouseOver == true && p.X >= 0 && p.Y >= 0 && p.X < owner.ActualWidth && p.Y < owner.ActualHeight) part.Opacity = 1;
        });
        public static double GetHover(DependencyObject o) => (double)o.GetValue(HoverProperty); public static void SetHover(DependencyObject o, double v) => o.SetValue(HoverProperty, v);

        /// <summary>Grossit quand on l'attrape.</summary>
        public static readonly DependencyProperty HeldProperty = Part("Held", (part, owner, v) =>
        {
            if (!(owner is Thumb t)) return; t.DragStarted += (s, e) => Go(v); t.DragCompleted += (s, e) => Go(t.IsMouseOver ? 1 + (v - 1) / 2 : 1); t.MouseEnter += (s, e) => { if (!t.IsDragging) Go(1 + (v - 1) / 2); }; t.MouseLeave += (s, e) => { if (!t.IsDragging) Go(1); };
            void Go(double k) => Size(part, To(k, On ? 240 : 1, On ? Spring : Out));
        });
        public static double GetHeld(DependencyObject o) => (double)o.GetValue(HeldProperty); public static void SetHeld(DependencyObject o, double v) => o.SetValue(HeldProperty, v);

        /// <summary>La barre de défilement : là quand on défile ou qu'on arrive sur la liste, plus large sous la souris, effacée ensuite.</summary>
        public static readonly DependencyProperty RollProperty = Part("Roll", (part, owner, v) =>
        {
            if (!(owner is ScrollBar bar) || !(bar.Template.FindName("PART_Track", bar) is System.Windows.Controls.Primitives.Track track)) return; var rail = (UIElement)((Panel)part).Children[0]; var hide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.1) };
            bool Busy() => bar.IsMouseOver || track.Thumb.IsDragging;
            void Show() { Glide(part, UIElement.OpacityProperty, 1, 120); hide.Stop(); hide.Start(); }
            void Wide(bool on) { Glide(rail, UIElement.OpacityProperty, on ? 1 : 0, 160); if (VisualTreeHelper.GetChildrenCount(track.Thumb) > 0 && VisualTreeHelper.GetChild(track.Thumb, 0) is Panel p && p.Children[0] is FrameworkElement line) { Glide(line, FrameworkElement.WidthProperty, on ? 10 : 7, 160); Glide(line, UIElement.OpacityProperty, on ? .6 : .42, 160); } }
            hide.Tick += (s, e) => { if (Busy()) return; hide.Stop(); Glide(part, UIElement.OpacityProperty, 0, 320); }; bar.Unloaded += (s, e) => hide.Stop();
            bar.ValueChanged += (s, e) => Show(); bar.MouseEnter += (s, e) => { Show(); Wide(true); }; bar.MouseLeave += (s, e) => { if (!track.Thumb.IsDragging) Wide(false); }; track.Thumb.DragCompleted += (s, e) => { if (!bar.IsMouseOver) Wide(false); };
            if (bar.TemplatedParent is ScrollViewer list) list.MouseEnter += (s, e) => Show(); bar.IsVisibleChanged += (s, e) => { if (bar.IsVisible) Show(); }; Show();
        });
        public static double GetRoll(DependencyObject o) => (double)o.GetValue(RollProperty); public static void SetRoll(DependencyObject o, double v) => o.SetValue(RollProperty, v);

        /// <summary>L'anneau de la zone de texte où l'on écrit se resserre autour d'elle.</summary>
        public static readonly DependencyProperty RingProperty = Part("Ring", (part, owner, v) =>
        {
            void Show(bool on) { part.BeginAnimation(UIElement.OpacityProperty, To(on ? 1 : 0, On ? 160 : 1)); if (on && On) Size(part, Path(v, 1, 260, 0, Out)); }
            owner.GotKeyboardFocus += (s, e) => Show(true); owner.LostKeyboardFocus += (s, e) => Show(false); if (owner.IsKeyboardFocusWithin) Show(true);
        });
        public static double GetRing(DependencyObject o) => (double)o.GetValue(RingProperty); public static void SetRing(DependencyObject o, double v) => o.SetValue(RingProperty, v);

        /// <summary>L'interrupteur : le rond glisse, s'étire sous le doigt, et la couleur se fond. Posé sur le rond ; la couleur est l'élément d'avant.</summary>
        public static readonly DependencyProperty KnobProperty = Part("Knob", (knob, owner, room) =>
        {
            if (!(owner is CheckBox c) || !(VisualTreeHelper.GetParent(knob) is Panel p)) return; var fill = (UIElement)p.Children[p.Children.IndexOf(knob) - 1]; var at = new TranslateTransform(); knob.RenderTransform = at; bool held = false; double small = knob.Width;
            void Go(bool quiet)
            {
                bool on = c.IsChecked == true; double w = held ? small + 4 : small, x = on ? room - w : 0, o = on ? 1 : 0;
                if (quiet || !On) { at.BeginAnimation(TranslateTransform.XProperty, null); fill.BeginAnimation(UIElement.OpacityProperty, null); knob.BeginAnimation(FrameworkElement.WidthProperty, null); at.X = x; fill.Opacity = o; knob.Width = small; return; }
                at.BeginAnimation(TranslateTransform.XProperty, To(x, 280)); fill.BeginAnimation(UIElement.OpacityProperty, To(o, 220)); knob.BeginAnimation(FrameworkElement.WidthProperty, To(w, 200));
            }
            Go(true); c.Checked += (s, e) => Go(false); c.Unchecked += (s, e) => Go(false);
            c.PreviewMouseLeftButtonDown += (s, e) => { held = true; Go(false); }; void Free() { if (!held) return; held = false; Go(false); }
            c.PreviewMouseLeftButtonUp += (s, e) => Free(); c.MouseLeave += (s, e) => Free();
        });
        public static double GetKnob(DependencyObject o) => (double)o.GetValue(KnobProperty); public static void SetKnob(DependencyObject o, double v) => o.SetValue(KnobProperty, v);

        /// <summary>Une propriété posée sur un morceau de modèle : « set » est appelé une fois, quand il est en place.</summary>
        static DependencyProperty Part(string name, Action<FrameworkElement, FrameworkElement, double> set) => DependencyProperty.RegisterAttached(name, typeof(double), typeof(Anim), new PropertyMetadata(0.0, (o, e) =>
        {
            if (!(o is FrameworkElement part)) return; bool done = false; RoutedEventHandler ready = null;
            ready = (s, x) => { part.Loaded -= ready; if (done || !(part.TemplatedParent is FrameworkElement owner)) return; done = true; set(part, owner, (double)e.NewValue); };
            part.Loaded += ready;
        }));
    }
}
