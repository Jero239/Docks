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

    /// <summary>Ce qu'un bloc peut être : son nom, ses tailles (la première est celle de départ), et de quoi le dessiner à une taille.</summary>
    class Piece { public string Id, Name, Glyph; public (int w, int h)[] Sizes; public Func<int, int, FrameworkElement> Make; }

    /// <summary>
    /// Le quadrillage du panneau Paramètres. En temps normal, il montre ses blocs ; pendant qu'on le modifie, ils se déplacent, changent de taille et s'enlèvent.
    /// Un bloc va exactement où on le pose ; ceux qu'il recouvre se poussent à la place libre la plus proche.
    /// </summary>
    class Board : Canvas
    {
        public const int Columns = 4; public const double Side = 78, Gap = 8, Step = Side + Gap, Wide = Columns * Step - Gap;

        class Cell { public Block Block; public Piece Piece; public Grid Host; public Border Skin; public Button Less; public Border Grip; public RotateTransform Turn; }
        readonly List<Cell> cells = new List<Cell>(); readonly Func<string, Piece> find; readonly Action changed; bool editing;

        public Board(List<Block> blocks, Func<string, Piece> find, Action changed)
        {
            this.find = find; this.changed = changed; Width = Wide; HorizontalAlignment = HorizontalAlignment.Left; Background = Brushes.Transparent;
            foreach (var b in blocks) Put(b.Copy()); Fit(); Move(0);
        }
        public List<Block> Blocks => cells.Select(c => c.Block.Copy()).ToList();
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
            var p = find(b.Id); var c = new Cell { Block = b, Piece = p, Host = new Grid(), Turn = new RotateTransform() };
            c.Host.LayoutTransform = Transform.Identity; c.Host.RenderTransformOrigin = new Point(.5, .5); c.Host.RenderTransform = c.Turn; Draw(c);
            cells.Add(c); Children.Add(c.Host); return c;
        }
        void Draw(Cell c)
        {
            c.Host.Children.Clear(); c.Host.Width = c.Block.W * Step - Gap; c.Host.Height = c.Block.H * Step - Gap; c.Host.Children.Add(c.Piece.Make(c.Block.W, c.Block.H)); if (editing) Dress(c);
        }
        /// <summary>Chaque bloc glisse vers ses cases.</summary>
        void Move(int ms, Cell but = null) { foreach (var c in cells) if (c != but) { To(c.Host, LeftProperty, c.Block.X * Step, ms); To(c.Host, TopProperty, c.Block.Y * Step, ms); } }
        static void To(FrameworkElement e, DependencyProperty p, double v, int ms) { if (double.IsNaN((double)e.GetValue(p))) ms = 0; Anim.Glide(e, p, v, ms); }
        void Fit() { int rows = cells.Select(c => c.Block.Y + c.Block.H).DefaultIfEmpty(1).Max() + (editing ? 1 : 0); Height = rows * Step - Gap; }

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
        void Done() { Tighten(cells.Select(c => c.Block).ToList()); Move(260); Fit(); changed(); }

        void Dress(Cell c)
        {
            // Une peau par-dessus : pendant qu'on modifie, rien de ce qui est dessous ne se clique.
            c.Skin = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(Metric.Tile), Cursor = Cursors.SizeAll }; c.Host.Children.Add(c.Skin); Carry(c);
            c.Less = Ui.Cross("Enlever " + c.Piece.Name, () => Remove(c)).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(-6, -6, 0, 0); ((TextBlock)b.Content).Text = "\uE738"; ((TextBlock)b.Content).Foreground = Brushes.Black; b.Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE8)); AutomationProperties.SetAutomationId(b, "cc-less-" + c.Block.Id); }); c.Host.Children.Add(c.Less);
            if (c.Piece.Sizes.Length > 1)
            {
                var arc = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 14,2 A 12,12 0 0 1 2,14"), StrokeThickness = 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3) }; arc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Fg");
                c.Grip = new Border { Background = Brushes.Transparent, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE, Child = arc }; c.Host.Children.Add(c.Grip); Stretch(c);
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
                foreach (var (b, bx, by) in before) { b.X = bx; b.Y = by; } c.Block.X = x; c.Block.Y = y; Settle(before.Select(o => o.b).ToList(), c.Block); Move(240, c);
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
        /// <summary>Changer de taille : on tire le coin, ou un simple clic passe à la suivante.</summary>
        void Stretch(Cell c)
        {
            bool on = false, moved = false; Point from = default; var g = c.Grip;
            g.MouseLeftButtonDown += (s, e) => { e.Handled = true; from = e.GetPosition(this); moved = false; on = g.CaptureMouse(); };
            g.MouseMove += (s, e) =>
            {
                if (!on) return; var p = e.GetPosition(this); if (!moved && (p - from).Length < 6) return; moved = true; SetZIndex(c.Host, 10);
                double w = p.X - c.Block.X * Step, h = p.Y - c.Block.Y * Step; c.Host.Width = Math.Max(Side, Math.Min(Wide, w)); c.Host.Height = Math.Max(Side, Math.Min(2 * Step - Gap, h));
            };
            g.MouseLeftButtonUp += (s, e) => g.ReleaseMouseCapture();
            g.LostMouseCapture += (s, e) =>
            {
                if (!on) return; on = false; SetZIndex(c.Host, 0); var all = c.Piece.Sizes; int at = Array.IndexOf(all, (c.Block.W, c.Block.H));
                var to = moved ? all.OrderBy(z => Math.Abs(z.w * Step - Gap - c.Host.Width) + Math.Abs(z.h * Step - Gap - c.Host.Height)).First() : all[(at + 1) % all.Length]; Resize(c, to.w, to.h);
            };
        }
        void Resize(Cell c, int w, int h)
        {
            c.Block.W = w; c.Block.H = h; c.Block.X = Math.Min(c.Block.X, Columns - w); Settle(cells.Select(o => o.Block).ToList(), c.Block); Draw(c); Done();
        }
    }
}
