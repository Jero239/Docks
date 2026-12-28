using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Docks
{
    /// <summary>Un bloc du panneau Paramètres : lequel, et les cases qu'il occupe.</summary>
    [DataContract] class Block
    {
        [DataMember] public string Id; [DataMember] public int X, Y, W, H;
        public Block() { }
        public Block(string id, int x, int y, int w, int h) { Id = id; X = x; Y = y; W = w; H = h; }
        public Block Copy() => new Block(Id, X, Y, W, H);
        public bool Hits(Block b) => X < b.X + b.W && b.X < X + W && Y < b.Y + b.H && b.Y < Y + H;
    }

    /// <summary>Ce qu'un bloc peut être : son nom, ses tailles courantes (la première est celle de départ ; un clic sur le coin passe de l'une à l'autre), celles qu'il accepte, et de quoi le dessiner.</summary>
    class Piece { public string Id, Name, Glyph; public (int w, int h)[] Sizes; public Func<int, int, bool> Fits; public Func<int, int, FrameworkElement> Make; }

    /// <summary>
    /// Le quadrillage du panneau Paramètres. En temps normal, il montre ses blocs ; pendant qu'on le modifie, ils se déplacent, changent de taille et s'enlèvent.
    /// Un bloc va exactement où on le pose ; ceux qu'il recouvre se poussent à la place libre la plus proche.
    /// </summary>
    class Board : Canvas
    {
        public const int Columns = 4, Most = 4 /*rangées d'un même bloc*/; public const double Side = 78, Gap = 8, Step = Side + Gap, Wide = Columns * Step - Gap;

        class Cell { public Block Block; public Piece Piece; public Grid Host, Body; public Border Skin; public RotateTransform Turn; }
        readonly List<Cell> cells = new List<Cell>(); readonly Func<string, Piece> find; readonly Action changed; bool editing;

        public Board(List<Block> blocks, Func<string, Piece> find, Action changed)
        {
            this.find = find; this.changed = changed; Width = Wide; HorizontalAlignment = HorizontalAlignment.Left; Background = Brushes.Transparent;
            foreach (var b in blocks) Put(b.Copy()); Fit(); Move(0);
        }
        public List<Block> Blocks => cells.Select(c => c.Block.Copy()).ToList();
        /// <summary>Les cadres des blocs, là où ils sont en ce moment.</summary>
        public IEnumerable<(FrameworkElement of, double round)> Hosts => cells.Select(c => c.Body.Children.Count > 0 && c.Body.Children[0] is Slab s && s.Disc ? (s, Metric.Disc / 2) : ((FrameworkElement)c.Host, Metric.Tile));
        public bool Has(string id) => cells.Any(c => c.Block.Id == id);

        // ------------------------------------------------------------------ Rangement (sans rien d'affiché)

        /// <summary>« first » reste où il est ; les autres gardent leur place, ou vont à la plus proche.</summary>
        public static void Settle(List<Block> all, Block first)
        {
            var done = new List<Block>(); if (first != null) done.Add(first);
            foreach (var b in all.Where(x => x != first).OrderBy(x => x.Y).ThenBy(x => x.X).ToList())
            {
                if (done.Any(b.Hits)) { var (x, y) = Near(done.Concat(all.Where(o => o != b && o != first && !done.Contains(o) && !done.Any(o.Hits))).ToList(), b); b.X = x; b.Y = y; }
                done.Add(b);
            }
        }
        static (int x, int y) Near(List<Block> taken, Block b)
        {
            var best = (x: 0, y: 0); int least = int.MaxValue, end = taken.Select(t => t.Y + t.H).DefaultIfEmpty(0).Max();
            for (int y = 0; y <= end; y++) for (int x = 0; x + b.W <= Columns; x++)
            {
                int far = Math.Abs(y - b.Y) * 3 + Math.Abs(x - b.X) + (y < b.Y ? 1 : 0); if (far >= least || taken.Any(new Block(null, x, y, b.W, b.H).Hits)) continue; least = far; best = (x, y);
            }
            return best;
        }
        /// <summary>Les rangées vides disparaissent.</summary>
        public static void Tighten(List<Block> all)
        {
            for (int y = 0; all.Any(b => b.Y >= y);) if (all.Any(b => b.Y <= y && y < b.Y + b.H)) y++; else foreach (var b in all.Where(b => b.Y > y)) b.Y--;
        }
        /// <summary>Ajoute un bloc à la première place libre.</summary>
        public static Block Add(List<Block> all, Piece p) { var (w, h) = p.Sizes[0]; var b = new Block(p.Id, 0, 0, w, h); (b.X, b.Y) = Near(all, b); all.Add(b); return b; }

        // ------------------------------------------------------------------ Affichage

        Cell Put(Block b)
        {
            var p = find(b.Id); var c = new Cell { Block = b, Piece = p, Host = new Grid(), Body = new Grid(), Turn = new RotateTransform() };
            c.Host.LayoutTransform = Transform.Identity; c.Host.RenderTransformOrigin = new Point(.5, .5); c.Host.RenderTransform = c.Turn; Draw(c);
            cells.Add(c); Children.Add(c.Host); return c;
        }
        void Draw(Cell c)
        {
            c.Host.Children.Clear(); To(c.Host, WidthProperty, c.Block.W * Step - Gap, 200); To(c.Host, HeightProperty, c.Block.H * Step - Gap, 200); Fill(c); c.Host.Children.Add(c.Body); if (editing) Dress(c);
        }
        static void Fill(Cell c) { c.Body.Children.Clear(); c.Body.Children.Add(c.Piece.Make(c.Block.W, c.Block.H)); }
        /// <summary>Chaque bloc glisse vers ses cases.</summary>
        void Move(int ms, Cell but = null) { foreach (var c in cells) if (c != but) { To(c.Host, LeftProperty, c.Block.X * Step, ms); To(c.Host, TopProperty, c.Block.Y * Step, ms); } }
        static void To(FrameworkElement e, DependencyProperty p, double v, int ms) { if (double.IsNaN((double)e.GetValue(p))) ms = 0; Anim.Glide(e, p, v, ms); }
        /// <param name="more">Seulement s'il faut plus de place : pendant un geste, le panneau ne rétrécit pas.</param>
        void Fit(bool more = false) { double h = (cells.Select(c => c.Block.Y + c.Block.H).DefaultIfEmpty(1).Max() + (editing ? 1 : 0)) * Step - Gap; if (!more || h > Height) Height = h; }

        // ------------------------------------------------------------------ Modifier

        public bool Editing
        {
            get => editing;
            set { editing = value; foreach (var c in cells) Draw(c); Fit(); }
        }
        public void Add(string id)
        {
            var all = cells.Select(c => c.Block).ToList(); var b = Add(all, find(id)); var cell = Put(b); Fit(); Move(0); if (editing) Anim.Grow(cell.Skin, .6, 320); changed();
        }
        void Remove(Cell c)
        {
            cells.Remove(c); c.Host.IsHitTestVisible = false; if (!Anim.On) Children.Remove(c.Host); else { var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)); a.Completed += (s, e) => Children.Remove(c.Host); c.Host.BeginAnimation(OpacityProperty, a); }
            Done();
        }
        void Done() { Mark(null); Tighten(cells.Select(c => c.Block).ToList()); Move(260); Fit(); changed(); }

        void Dress(Cell c)
        {
            // Une peau par-dessus : pendant qu'on modifie, rien de ce qui est dessous ne se clique.
            c.Skin = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(Metric.Tile), Cursor = Cursors.SizeAll }; c.Host.Children.Add(c.Skin); Carry(c);
            Sides(c); var less = Ui.Cross("Enlever " + c.Piece.Name, () => Remove(c)).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(-6, -6, 0, 0); ((TextBlock)b.Content).Text = "\uE738"; ((TextBlock)b.Content).Foreground = Brushes.Black; b.Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE8)); AutomationProperties.SetAutomationId(b, "cc-less-" + c.Block.Id); }); c.Host.Children.Add(less);
            void Sides(Cell of)
            {
                var arc = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 14,2 A 12,12 0 0 1 2,14"), StrokeThickness = 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3) }; arc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Fg");
                var bars = new List<UIElement>();
                // Les quatre côtés, puis les coins par-dessus. En haut à gauche, c'est le rond qui enlève.
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (1, -1), (-1, 1), (1, 1) })
                {
                    bool side = dx == 0 || dy == 0, up = dy == 0; var g = new Border { Background = Brushes.Transparent, Cursor = side ? up ? Cursors.SizeWE : Cursors.SizeNS : dx == dy ? Cursors.SizeNWSE : Cursors.SizeNESW }; const double In = 14, Out = 4, Corner = 24;
                    g.HorizontalAlignment = dx < 0 ? HorizontalAlignment.Left : dx > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch; g.VerticalAlignment = dy < 0 ? VerticalAlignment.Top : dy > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
                    if (dx != 0) g.Width = side ? In : Corner; if (dy != 0) g.Height = side ? In : Corner; g.Margin = new Thickness(dx < 0 ? -Out : 0, dy < 0 ? -Out : 0, dx > 0 ? -Out : 0, dy > 0 ? -Out : 0);
                    if (side)
                    {
                        var bar = new Border { CornerRadius = new CornerRadius(2), Width = up ? 4 : 22, Height = up ? 22 : 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(dx < 0 ? Out : 0, dy < 0 ? Out : 0, dx > 0 ? Out : 0, dy > 0 ? Out : 0), Opacity = 0 }; bar.SetResourceReference(Border.BackgroundProperty, "Fg"); g.Child = bar; bars.Add(bar);
                    }
                    else if (dx == dy) { arc.Margin = new Thickness(0, 0, 3 + Out, 3 + Out); g.Width = g.Height = 28 + Out; g.Child = arc; }
                    of.Host.Children.Add(g); Stretch(of, g, dx, dy);
                }
                void Bars(double to) { foreach (var x in bars) if (Anim.On) x.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(140))); else x.Opacity = to; }
                of.Skin.MouseEnter += (s, e) => Bars(.55); of.Host.MouseLeave += (s, e) => { if (of.Host.Children.Contains(of.Skin)) Bars(0); };
            }
            if (Anim.On)
            {
                // Ils tremblent un peu, comme sur iPhone : on voit qu'ils se déplacent.
                double turn = .9 / Math.Max(c.Block.W, c.Block.H); int ms = 130 + cells.IndexOf(c) * 17 % 40;
                c.Turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-turn, turn, TimeSpan.FromMilliseconds(ms)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            }
        }

        /// <summary>Déplacer : le bloc suit la souris, les autres lui font de la place, et la reprennent s'il s'en va.</summary>
        void Carry(Cell c)
        {
            Point grab = default; bool on = false; List<(Block b, int x, int y)> before = null;
            c.Skin.MouseLeftButtonDown += (s, e) => { e.Handled = true; grab = e.GetPosition(this); grab.Offset(-c.Block.X * Step, -c.Block.Y * Step); before = cells.Select(o => (o.Block, o.Block.X, o.Block.Y)).ToList(); on = c.Skin.CaptureMouse(); SetZIndex(c.Host, 10); if (Anim.On) c.Host.Opacity = .85; };
            c.Skin.MouseMove += (s, e) =>
            {
                if (!on) return; Follow(e); var p = e.GetPosition(this); double left = p.X - grab.X, top = p.Y - grab.Y; To(c.Host, LeftProperty, left, 0); To(c.Host, TopProperty, top, 0);
                int x = Math.Max(0, Math.Min(Columns - c.Block.W, (int)Math.Round(left / Step))), y = Math.Max(0, Math.Min((int)Math.Round((Height + Gap) / Step) - 1, (int)Math.Round(top / Step))); if (x == c.Block.X && y == c.Block.Y) return;
                foreach (var (b, bx, by) in before) { b.X = bx; b.Y = by; } c.Block.X = x; c.Block.Y = y; Settle(before.Select(o => o.b).ToList(), c.Block); Move(240, c); Fit(true); Mark(c.Block);
            };
            c.Skin.MouseLeftButtonUp += (s, e) => c.Skin.ReleaseMouseCapture();
            c.Skin.LostMouseCapture += (s, e) => { if (!on) return; on = false; SetZIndex(c.Host, 0); c.Host.Opacity = 1; Done(); };
        }
        /// <summary>Près du haut ou du bas, la page défile pour qu'on puisse aller plus loin.</summary>
        void Follow(MouseEventArgs e)
        {
            DependencyObject o = this; while (o != null && !(o is ScrollViewer)) o = VisualTreeHelper.GetParent(o); if (!(o is ScrollViewer s) || s.ScrollableHeight <= 0) return;
            double y = e.GetPosition(s).Y; if (y < 30) s.ScrollToVerticalOffset(s.VerticalOffset - 10); else if (y > s.ActualHeight - 30) s.ScrollToVerticalOffset(s.VerticalOffset + 10);
        }
        /// <summary>La place où le bloc tombera, sous lui, pendant un geste.</summary>
        void Mark(Block b)
        {
            if (b == null) { Children.Remove(slot); slot = null; return; }
            bool born = slot == null; if (born) { slot = new Border { CornerRadius = new CornerRadius(Metric.Tile) }; slot.SetResourceReference(Border.BackgroundProperty, "Fill"); SetZIndex(slot, -1); Children.Add(slot); } int ms = born ? 0 : 160;
            To(slot, LeftProperty, b.X * Step, ms); To(slot, TopProperty, b.Y * Step, ms); To(slot, WidthProperty, b.W * Step - Gap, ms); To(slot, HeightProperty, b.H * Step - Gap, ms);
        }
        Border slot;

        /// <summary>La souris, même si le panneau bouge ou défile pendant le geste.</summary>
        Point Where(MouseEventArgs e)
        {
            var w = Window.GetWindow(this); var p = w.PointToScreen(e.GetPosition(w)); p = PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(p);
            DependencyObject o = this; while (o != null && !(o is ScrollViewer)) o = VisualTreeHelper.GetParent(o); if (o is ScrollViewer s) p.Y += s.VerticalOffset; return p;
        }
        /// <summary>Changer de taille en tirant un côté ou un coin : le côté d'en face ne bouge pas, et les autres blocs font de la place. Un simple clic sur le coin passe à la taille suivante.</summary>
        /// <param name="dx">-1 : le côté gauche ; 1 : le droit ; 0 : ni l'un ni l'autre.</param>
        void Stretch(Cell c, Border g, int dx, int dy)
        {
            bool on = false, moved = false; Point from = default; Block was = null; List<(Block b, int x, int y)> before = null; double Between(double v, double least, double most) => Math.Max(least, Math.Min(most, v));
            g.MouseLeftButtonDown += (s, e) => { e.Handled = true; from = Where(e); moved = false; was = c.Block.Copy(); before = cells.Select(o => (o.Block, o.Block.X, o.Block.Y)).ToList(); on = g.CaptureMouse(); };
            g.MouseMove += (s, e) =>
            {
                if (!on) return; var d = Where(e) - from; if (!moved) { if (d.Length < 5) return; moved = true; SetZIndex(c.Host, 10); c.Turn.BeginAnimation(RotateTransform.AngleProperty, null); Mark(c.Block); } Follow(e);
                double l = was.X * Step, t = was.Y * Step, r = l + was.W * Step - Gap, b = t + was.H * Step - Gap;
                if (dx < 0) l = Between(l + d.X, 0, r - Side); if (dx > 0) r = Between(r + d.X, l + Side, Wide); if (dy < 0) t = Between(t + d.Y, Math.Max(0, b + Gap - Most * Step), b - Side); if (dy > 0) b = Between(b + d.Y, t + Side, t + Most * Step - Gap);
                To(c.Host, LeftProperty, l, 0); To(c.Host, TopProperty, t, 0); To(c.Host, WidthProperty, r - l, 0); To(c.Host, HeightProperty, b - t, 0);
                int x = (int)Math.Round(l / Step), y = (int)Math.Round(t / Step), w = (int)Math.Round((r + Gap) / Step) - x, h = (int)Math.Round((b + Gap) / Step) - y; var k = c.Block; if (x == k.X && y == k.Y && w == k.W && h == k.H || !c.Piece.Fits(w, h)) return;
                foreach (var (o, ox, oy) in before) { o.X = ox; o.Y = oy; } k.X = x; k.Y = y; k.W = w; k.H = h; Settle(before.Select(o => o.b).ToList(), k); Fill(c); Move(240, c); Fit(true); Mark(k);
            };
            g.MouseLeftButtonUp += (s, e) => g.ReleaseMouseCapture();
            g.LostMouseCapture += (s, e) =>
            {
                if (!on) return; on = false; SetZIndex(c.Host, 0); if (moved) { Draw(c); Done(); return; } if (dx != 1 || dy != 1) return;
                var all = c.Piece.Sizes; var to = all[(Array.IndexOf(all, (c.Block.W, c.Block.H)) + 1) % all.Length]; Resize(c, to.w, to.h);
            };
        }
        void Resize(Cell c, int w, int h)
        {
            c.Block.W = w; c.Block.H = h; c.Block.X = Math.Min(c.Block.X, Columns - w); Settle(cells.Select(o => o.Block).ToList(), c.Block); Draw(c); Done();
        }
    }
}
