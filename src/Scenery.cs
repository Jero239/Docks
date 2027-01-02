using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Docks
{
    /// <summary>Le fond des paroles posées sur le bureau : toujours tiré de la pochette, il change au fil du titre, avance et s'éclaire sur les basses. Toujours assez sombre pour du texte blanc.</summary>
    class Scenery : Grid
    {
        /// <summary>Le fond d'écran ne sert qu'à l'ouverture, à la fermeture, et pour un titre sans pochette.</summary>
        public const int Paper = 0, Colors_ = 1, Photo = 2, Cover = 3, Tiles = 4, Live = 5;
        /// <summary>Les fonds au choix ; « Automatique » les fait tous tourner.</summary>
        public static IEnumerable<(int kind, string name)> Choices => new[] { (0, "Automatique"), (-1, "Pochette") }.Concat(Kinds); static IEnumerable<(int, string)> Kinds => new[] { (Colors_, "Couleurs"), (Photo, "Pochette en grand"), (Cover, "Pochette floue"), (Tiles, "Mur de pochettes") }.Concat(World.On ? Worlds.All.Select((w, i) => (Live + i, w.name)) : new (int, string)[0]);
        public static string Name(int kind) => Choices.Where(c => c.kind == kind).Select(c => c.name).FirstOrDefault() ?? "Ambiance";
        abstract class Layer : Grid { public int Kind; public abstract void Draw(double time, double kick, double dt); }

        readonly Grid layers = new Grid(), over = new Grid(); readonly Rectangle plate = new Rectangle { Opacity = 0 }, flash = new Rectangle { Opacity = 0 }, dim = new Rectangle { Fill = Brushes.Black, Opacity = 0 }; BitmapSource wall, cover; float[] melt; Hues hues = Hues.Plain; double time, swell, glow, rest = 1; Layer shown; World.Floor floor; int wide, high;
        public Scenery()
        {
            IsHitTestVisible = false; Background = Brushes.Black; ClipToBounds = true; Children.Add(layers); foreach (var r in new[] { dim, plate }) Children.Add(r);
            flash.Fill = Veil(255, (x, y) => 150 * Math.Max(0, 1 - Math.Sqrt((x - .5) * (x - .5) + (y - .55) * (y - .55)) / .75)); Children.Add(flash);
            // Les bords restent un peu plus sombres : l'heure, la liste et la barre s'y lisent toujours.
            over.Children.Add(new Rectangle { Fill = Veil(0, (x, y) => { double d = Math.Max(0, (Math.Sqrt((x - .5) * (x - .5) + (y - .5) * (y - .5)) / .8 - .45) / .55), a = .59 * Math.Min(1, d), b = .51 * Math.Max(0, 1 - x / .3); return 255 * (1 - (1 - a) * (1 - b)); }) }); over.Opacity = 0; Children.Add(over);
        }
        /// <summary>Un voile dégradé, dessiné une fois pour toutes : plus léger qu'un dégradé refait à chaque image, et un grain invisible y efface les marches.</summary>
        static Brush Veil(byte tone, Func<double, double, double> alpha)
        {
            const int W = 960, H = 540; var p = new byte[W * H * 4]; var grain = new Random(7); for (int y = 0, i = 0; y < H; y++) for (int x = 0; x < W; x++, i += 4) { byte a = (byte)Math.Max(0, Math.Min(255, alpha((x + .5) / W, (y + .5) / H) + grain.NextDouble())); p[i] = p[i + 1] = p[i + 2] = (byte)(tone * a / 255); p[i + 3] = a; }
            var b = new ImageBrush(BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, p, W * 4)) { Stretch = Stretch.Fill }; b.Freeze(); return b;
        }
        /// <summary>Le vrai fond d'écran, tel quel : la scène s'ouvre et se ferme sans qu'on voie le passage.</summary>
        public void Open(BitmapSource paper) { wall = paper; if (wall != null) Put(new PaperLayer(wall), 0); }
        public void Wake() { rest = 0; Anim.Glide(over, OpacityProperty, 1, 900); Anim.Glide(dim, OpacityProperty, .3, 900); }
        /// <summary>La fenêtre de derrière : les fonds animés s'y dessinent. Sans elle, il reste ceux de la pochette.</summary>
        public void Ground(World.Floor f) { floor = f; } public void Follow() => floor?.Follow(); public void Room(int w, int h) { wide = w; high = h; }
        public void End() { foreach (var l in layers.Children.OfType<LiveLayer>()) l.World?.Dispose(); floor?.Dispose(); floor = null; }
        /// <summary>Redevient le simple fond d'écran.</summary>
        public void Calm() { rest = 1; foreach (var x in new UIElement[] { over, dim, plate, flash }) Anim.Glide(x, OpacityProperty, 0, 500); if (wall != null && shown?.Kind != Paper) Put(new PaperLayer(wall), 500); }

        public void Song(BitmapSource art, float[] soft, Hues h) { fresh |= cover != art; cover = art; melt = soft; hues = h; } bool fresh;
        // Un fond de la pochette, un fond animé, et ainsi de suite.
        static readonly int[] turns = { Colors_, Live + 3, Photo, Live, Cover, Live + 2, Tiles, Live + 5, Live + 1, Live + 4, Live + 7, Live + 6 };
        /// <summary>Le fond de ce passage : celui qui est choisi, ou le suivant. Une nouvelle pochette refait le fond, même s'il est du même genre.</summary>
        public void Show(int choice, int n)
        {
            bool live = floor != null && World.On; n &= int.MaxValue; int want = choice > 0 ? choice : choice < 0 || !live ? n % 4 + 1 : turns[(int)((n * 5L + n / 12) % turns.Length)]; if (want >= Live && (!live || want - Live >= Worlds.All.Length)) want = n % 4 + 1;
            if (want < Live && cover == null) want = live && choice == 0 ? turns[(n % 4) * 2 + 1] : Paper; if (want == Paper && wall == null || want == shown?.Kind && (!fresh || want == Paper)) return; fresh = false; if (want >= Live && shown is LiveLayer now && now.Kind == want) { now.World.Paint(hues); return; }
            Put(want == Paper ? new PaperLayer(wall) : want == Colors_ ? new ColorLayer(melt) : want == Photo ? new PhotoLayer(cover) : want == Cover ? new CoverLayer(cover) : want == Tiles ? (Layer)new TilesLayer(cover, hues) : new LiveLayer(want), 1100); AutomationId = want;
        }
        public int AutomationId { get; private set; }
        async void Put(Layer l, int ms)
        {
            var old = layers.Children.Cast<Layer>().ToList(); shown = l;
            if (l is LiveLayer live)
            {
                // Il se dessine sous la fenêtre : on l'attend, puis ce qui le couvre s'efface.
                var come = new System.Threading.Tasks.TaskCompletionSource<bool>(); try { live.World = new World(floor, l.Kind - Live, hues, wide, high, () => come.TrySetResult(true)) { Fade = old.LastOrDefault() is LiveLayer ? ms : 0 }; } catch (Exception e) { Log.Write("Fond animé", e); shown = old.LastOrDefault(); return; }
                layers.Children.Insert(0, l); live.World.Step(0, 0, 0); await System.Threading.Tasks.Task.WhenAny(come.Task, System.Threading.Tasks.Task.Delay(4000)); if (!World.On) { layers.Children.Remove(l); live.World.Dispose(); if (shown == l) { shown = old.LastOrDefault(); Show(-1, AutomationId); } return; }
                if (floor == null) return; if (!floor.Shown) { floor.Show(); await System.Threading.Tasks.Task.Delay(50); Background = Brushes.Transparent; } foreach (var x in old) if (!(x is LiveLayer)) Anim.Glide(x, OpacityProperty, 0, ms); Anim.Glide(dim, OpacityProperty, 0, ms); await System.Threading.Tasks.Task.Delay(ms + 60); Gone(old); return;
            }
            if (ms > 0) l.Opacity = 0; layers.Children.Add(l); if (ms > 0) Anim.Glide(l, OpacityProperty, 1, ms); Anim.Glide(dim, OpacityProperty, rest > 0 && ms == 0 ? 0 : l.Kind == Paper ? .3 : .06, Math.Max(ms, 1)); l.Draw(time, 0, 0);
            await System.Threading.Tasks.Task.Delay(ms + 60); Gone(old);
        }
        void Gone(List<Layer> old) { foreach (var x in old) { layers.Children.Remove(x); (x as LiveLayer)?.World?.Dispose(); } }
        /// <summary>L'aplat de couleur d'une phrase ; null : aucun.</summary>
        public void Plate(Color? c) { if (c is Color k) { var b = new SolidColorBrush(k); b.Freeze(); plate.Fill = b; } Anim.Glide(plate, OpacityProperty, c == null ? 0 : .94, 180); }

        public void Draw(double dt, double kick, double treble, double shine)
        {
            if (shown is LiveLayer && !World.On) { Show(-1, AutomationId); return; } time += dt; if (rest < 1) { swell += (kick - swell) * Math.Min(1, dt * 22); glow += (shine - glow) * Math.Min(1, dt * 22); flash.BeginAnimation(OpacityProperty, null); flash.Opacity = (shown is LiveLayer ? .2 : .42) * glow; } else swell *= Math.Exp(-dt * 8); foreach (Layer l in layers.Children) if (l is LiveLayer w) w.World?.Step(dt, swell, treble); else l.Draw(time, swell, dt);
        }

        /// <summary>Un fond qui avance doucement, et d'un coup sur les basses.</summary>
        static ScaleTransform Push(FrameworkElement x) { var s = new ScaleTransform(1, 1); x.RenderTransform = s; x.RenderTransformOrigin = new Point(.5, .5); return s; }

        /// <summary>Un fond animé : rien dans cette fenêtre, tout est dans celle de derrière.</summary>
        class LiveLayer : Layer { public World World; public LiveLayer(int kind) { Kind = kind; } public override void Draw(double time, double kick, double dt) { } }

        /// <summary>Une petite image d'un fond, pour le choisir.</summary>
        public static async System.Threading.Tasks.Task<ImageSource> Picture(int kind, BitmapSource art, Hues h)
        {
            const int W = 296, H = 168; if (kind >= Live) return await System.Threading.Tasks.Task.Run(() => World.Picture(kind - Live, h, W, H)); await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background); if (art == null) art = Blank(h);
            if (kind == 0) { var g = new DrawingGroup(); using (var c = g.Open()) { c.DrawRectangle(Brushes.Black, null, new Rect(0, 0, W, H)); var some = new List<ImageSource>(); foreach (var k in World.On ? new[] { Photo, Live, Live + 3, Live + 2 } : new[] { Photo, Colors_, Cover, Tiles }) some.Add(await Picture(k, art, h)); for (int i = 0; i < 4; i++) if (some[i] != null) c.DrawImage(some[i], new Rect(i % 2 * W / 2, i / 2 * H / 2, W / 2, H / 2)); } var d = new DrawingImage(g); d.Freeze(); return d; }
            if (kind < 0) return art; Layer l = kind == Colors_ ? new ColorLayer(Lyrics.Flow.Melt(art)) : kind == Photo ? new PhotoLayer(art) : kind == Cover ? (Layer)new CoverLayer(art) : new TilesLayer(art, h); l.Measure(new Size(W, H)); l.Arrange(new Rect(0, 0, W, H)); l.UpdateLayout(); l.Draw(7, 0, 0); l.UpdateLayout(); var t = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); t.Render(l); t.Freeze(); return t;
        }
        /// <summary>Sans musique : une pochette inventée, aux couleurs données.</summary>
        static BitmapSource Blank(Hues h)
        {
            var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.DrawRectangle(new LinearGradientBrush(h.Vivid, h.Deep, 70), null, new Rect(0, 0, 200, 200)); c.DrawEllipse(new SolidColorBrush(h.Light), null, new Point(138, 62), 26, 26); c.DrawEllipse(new SolidColorBrush(h.Second), null, new Point(60, 210), 90, 70); c.DrawEllipse(new SolidColorBrush(h.Dark), null, new Point(160, 220), 80, 62); } var t = new RenderTargetBitmap(200, 200, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
        }

        class PaperLayer : Layer
        {
            readonly ScaleTransform size; double since;
            public PaperLayer(BitmapSource b) { Kind = Paper; var i = new Image { Source = b, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; size = Push(i); Children.Add(i); }
            public override void Draw(double time, double kick, double dt) { since += dt; double k = 1 + .05 * (1 - Math.Cos(Math.Min(since, 1e6) * .09)) / 2 + .045 * kick; size.ScaleX = size.ScaleY = k; }
        }
        class ColorLayer : Layer
        {
            readonly Lyrics.Flow flow; readonly ScaleTransform size; double due;
            public ColorLayer(float[] m) { Kind = Colors_; flow = new Lyrics.Flow(m); var r = new Rectangle { Fill = new ImageBrush(flow.Image) { Stretch = Stretch.Fill } }; size = Push(r); Children.Add(r); }
            public override void Draw(double time, double kick, double dt) { due += dt; if (due > .03) { flow.Time += due * (1.1 + 5 * kick); due = 0; flow.Draw(); } size.ScaleX = size.ScaleY = 1.02 + .05 * kick; }
        }
        /// <summary>La pochette en très grand, très floue, qui tourne lentement.</summary>
        class CoverLayer : Layer
        {
            readonly ScaleTransform size = new ScaleTransform(1.03, 1.03); readonly RotateTransform turn = new RotateTransform();
            public CoverLayer(BitmapSource b)
            {
                Kind = Cover; var v = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 26, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality } }; using (var d = v.RenderOpen()) d.DrawImage(b, new Rect(-40, -40, 272, 272)); var t = new RenderTargetBitmap(192, 192, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze();
                var g = new TransformGroup(); g.Children.Add(size); g.Children.Add(turn); var i = new Image { Source = t, Stretch = Stretch.Fill, RenderTransform = g, RenderTransformOrigin = new Point(.5, .5) };
                // Un carré aussi large que la diagonale de l'écran : il le couvre toujours, même en biais.
                var c = new Canvas(); c.Children.Add(i); c.SizeChanged += (s, e) => { double w = e.NewSize.Width, h = e.NewSize.Height, d = Math.Sqrt(w * w + h * h); i.Width = i.Height = d; Canvas.SetLeft(i, (w - d) / 2); Canvas.SetTop(i, (h - d) / 2); }; Children.Add(c); Children.Add(new Rectangle { Fill = Brushes.Black, Opacity = .46 });
            }
            public override void Draw(double time, double kick, double dt) { turn.Angle = time * 2.2 % 360; size.ScaleX = size.ScaleY = 1.03 + .08 * kick; }
        }
        /// <summary>La pochette elle-même, sur tout l'écran : à peine adoucie, elle défile lentement de haut en bas.</summary>
        class PhotoLayer : Layer
        {
            readonly ScaleTransform size = new ScaleTransform(1.02, 1.02); readonly TranslateTransform move = new TranslateTransform(); double free;
            public PhotoLayer(BitmapSource b)
            {
                Kind = Photo; const int Side = 1024; var v = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 9, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality } }; RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.Fant); using (var d = v.RenderOpen()) d.DrawImage(b, new Rect(-16, -16, Side + 32, Side + 32)); var t = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze();
                var g = new TransformGroup(); g.Children.Add(size); g.Children.Add(move); var i = new Image { Source = t, Stretch = Stretch.Fill, RenderTransform = g, RenderTransformOrigin = new Point(.5, .5) }; var c = new Canvas(); c.Children.Add(i);
                c.SizeChanged += (s, e) => { double w = e.NewSize.Width, h = e.NewSize.Height; i.Width = i.Height = Math.Max(w, h); free = Math.Max(0, w - h); Canvas.SetLeft(i, Math.Min(0, (w - h) / 2)); Draw(0, 0, 0); }; Children.Add(c); Children.Add(new Rectangle { Fill = Brushes.Black, Opacity = .5 });
            }
            public override void Draw(double time, double kick, double dt) { move.Y = -free * (.42 + .34 * Math.Sin(time * .11)); size.ScaleX = size.ScaleY = 1.02 + .06 * kick; }
        }
        /// <summary>Un mur de pochettes penché : une colonne monte, sa voisine descend, et toutes filent sur les basses.</summary>
        class TilesLayer : Layer
        {
            readonly Canvas wall = new Canvas { RenderTransformOrigin = new Point(.5, .5) }; readonly ScaleTransform size = new ScaleTransform(1, 1); readonly List<TranslateTransform> columns = new List<TranslateTransform>(); readonly ImageSource tile; double step = 1, run;
            public TilesLayer(BitmapSource b, Hues h)
            {
                Kind = Tiles; var back = new SolidColorBrush(Color.FromRgb((byte)(h.Deep.R / 3), (byte)(h.Deep.G / 3), (byte)(h.Deep.B / 3))); back.Freeze(); Background = back;
                const int Side = 448; var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.Fant); using (var d = v.RenderOpen()) { var r = new Rect(13, 13, Side - 26, Side - 26); d.PushClip(new RectangleGeometry(r, 36, 36)); d.DrawImage(b, r); d.Pop(); } var t = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); tile = t;
                var g = new TransformGroup(); g.Children.Add(size); g.Children.Add(new RotateTransform(-14)); wall.RenderTransform = g; var c = new Canvas(); c.Children.Add(wall); Children.Add(c); Children.Add(new Rectangle { Fill = Brushes.Black, Opacity = .56 });
                c.SizeChanged += (s, e) =>
                {
                    double w = e.NewSize.Width, high = e.NewSize.Height, all = Math.Sqrt(w * w + high * high) * 1.02; step = high / 2.35; int n = (int)Math.Ceiling(all / step); double wide = n * step; wall.Children.Clear(); columns.Clear(); wall.Width = wide; wall.Height = all; Canvas.SetLeft(wall, (w - wide) / 2); Canvas.SetTop(wall, (high - all) / 2);
                    for (int i = 0; i < n; i++) { var m = new TranslateTransform(); var r = new Rectangle { Width = step, Height = all, Fill = new ImageBrush(tile) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, step, step), Transform = m } }; Canvas.SetLeft(r, i * step); wall.Children.Add(r); columns.Add(m); } Draw(0, 0, 0);
                };
            }
            public override void Draw(double time, double kick, double dt) { run += dt * step * (.05 + .55 * kick); for (int i = 0; i < columns.Count; i++) columns[i].Y = ((i % 2 == 0 ? -run : run) + i * .37 * step) % step; size.ScaleX = size.ScaleY = 1 + .03 * kick; }
        }
    }
}
