using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Docks
{
    /// <summary>Une capture rangée en bas à droite : on la glisse où on veut (Discord, bureau…), ou on l'ouvre pour l'annoter.</summary>
    class Shelf : Card
    {
        // La plus récente en bas ; au-delà de quatre (moins sur un petit écran), la plus ancienne s'en va (son fichier reste).
        static readonly List<Shelf> open = new List<Shelf>(); static bool shown = true;
        /// <summary>Le coin où elles se posent : bord droit et bas, en pixels.</summary>
        public static Func<(int right, int bottom)> Corner;
        /// <summary>Copie le texte d'une image.</summary>
        public static Action<System.Windows.Media.Imaging.BitmapSource> Read;

        /// <param name="poster">Pour une vidéo : sa première image, et « note » sa durée et sa taille.</param>
        /// <param name="visit">Se montre un moment même pendant un jeu.</param>
        public static void Add(string path, System.Windows.Media.Imaging.BitmapSource poster = null, string note = null, bool visit = false)
        {
            try
            {
                foreach (var o in open.Where(o => o.path == path || !File.Exists(o.path)).ToList()) o.Dismiss(false);
                while (open.Count >= 4 || open.Count > 0 && (open.Count + 1) * (open[0].High + 8) > System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(Corner().right - 1, Corner().bottom - 1)).WorkingArea.Height * .8) open[0].Dismiss(shown);
                var s = new Shelf(path, poster, note); open.Add(s); var c = Corner(); s.Appear(c.right, c.bottom - 200, Arrange); if (!shown) { if (visit) s.Visit(Settings.Current.ToastTime); else s.Reveal(false); } else clock.Start();
            }
            catch (Exception e) { Log.Write("Capture illisible : " + path, e); }
        }
        /// <summary>Remplace une capture par sa version modifiée, à la même place.</summary>
        public static void Replace(string old, string path) { var o = open.FirstOrDefault(x => x.path == old); if (o == null || !o.Set(path)) Add(path); }

        static bool pasting;
        /// <summary>On vient de coller : si c'est une de ces captures, elle a fini son travail et s'en va par la droite.</summary>
        public static async void Pasted()
        {
            if (pasting || !shown || open.Count == 0) return; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid); if (pid == System.Diagnostics.Process.GetCurrentProcess().Id) return; pasting = true;
            try
            {
                for (int i = 0; i < 4; i++)
                {
                    await System.Threading.Tasks.Task.Delay(600); // l'application lit d'abord le presse-papiers
                    try
                    {
                        var d = Clipboard.GetDataObject(); if (d == null) return;
                        if (d.GetDataPresent(DataFormats.FileDrop)) { var files = d.GetData(DataFormats.FileDrop) as string[] ?? new string[0]; open.LastOrDefault(o => files.Contains(o.path, StringComparer.OrdinalIgnoreCase))?.Dismiss(true); return; }
                        byte[] png = d.GetDataPresent("PNG", false) && d.GetData("PNG", false) is MemoryStream m ? m.ToArray() : null; System.Windows.Media.Imaging.BitmapSource raw = null;
                        if (png == null) { if (!Clipboard.ContainsImage() || !(Clipboard.GetImage() is System.Windows.Media.Imaging.BitmapSource b)) return; raw = new System.Windows.Media.Imaging.FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0); raw.Freeze(); }
                        var all = open.Where(o => !o.film).Select(o => o.path).Reverse().ToList(); var it = await System.Threading.Tasks.Task.Run(() => { var img = raw ?? Docks.Clips.Decode(png); return all.FirstOrDefault(f => Same(img, f)); });
                        if (it != null) open.LastOrDefault(o => o.path == it)?.Dismiss(true); return;
                    }
                    catch (System.Runtime.InteropServices.ExternalException) { } // un autre programme tient le presse-papiers
                }
            }
            catch (Exception e) { Log.Write("Capture collée", e); }
            finally { pasting = false; }
        }
        /// <summary>La même image, à un arrondi de couleur près.</summary>
        static bool Same(System.Windows.Media.Imaging.BitmapSource a, string file)
        {
            if (!File.Exists(file)) return false; var b = Shots.Load(file); if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return false;
            byte[] Raw(System.Windows.Media.Imaging.BitmapSource s) { int n = (s.PixelWidth * 3 + 3) / 4 * 4; var p = new byte[n * s.PixelHeight]; new System.Windows.Media.Imaging.FormatConvertedBitmap(s, PixelFormats.Bgr24, null, 0).CopyPixels(p, n, 0); return p; }
            var x = Raw(a); var y = Raw(b); long off = 0; for (int i = 0; i < x.Length; i++) off += Math.Abs(x[i] - y[i]); return off < x.Length / 50;
        }

        // Sans qu'on y touche, chacune repart après le temps choisi. La souris sur l'une d'elles, ou un fichier qu'on glisse, les retient toutes ; pendant un jeu, le temps ne compte pas.
        readonly System.Diagnostics.Stopwatch idle = System.Diagnostics.Stopwatch.StartNew(); static bool dragged;
        static readonly System.Windows.Threading.DispatcherTimer clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        static Shelf() => clock.Tick += (s, e) =>
        {
            if (open.Count == 0 || !shown) { clock.Stop(); return; }
            if (dragged || open.Any(o => o.IsMouseOver)) { Fresh(); return; }
            foreach (var o in open.Where(o => o.idle.Elapsed.TotalSeconds >= Settings.Current.ShotTime).ToList()) o.Dismiss(true);
        };
        static void Fresh() { foreach (var o in open) o.idle.Restart(); }

        public static bool Any => open.Count > 0;
        public static void Clear() { foreach (var s in open.ToArray()) s.Dismiss(false); }
        public static void Shown(bool on) { if (on && !shown) { Fresh(); clock.Start(); } shown = on; Loose.Reveal(on); foreach (var s in open) s.Reveal(on); }
        public static void Arrange() { if (open.Count == 0) return; var (right, bottom) = Corner(); int y = bottom; for (int i = open.Count - 1; i >= 0; i--) { y -= open[i].High; open[i].MoveTo(right, y); y -= (int)(8 * open[i].k); } }
        protected override bool Swipes => true;
        /// <summary>Poussée vers la droite puis emmenée ailleurs : c'est le fichier qu'on voulait glisser.</summary>
        protected override void Turned() { if (press == null) return; press = null; Drag(); }
        protected override void Gone() { open.Remove(this); Arrange(); }

        string path; Point? press; readonly Image thumb = new Image { Stretch = Stretch.Uniform, MaxWidth = 204, MaxHeight = 130 };

        readonly bool film;
        Shelf(string file, System.Windows.Media.Imaging.BitmapSource poster, string note) : base("capture", poster == null ? "Capture d'écran" : "Vidéo de l'écran", new Thickness(8))
        {
            film = poster != null;
            RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.HighQuality);
            if (film) { thumb.Source = poster; path = file; } else if (!Set(file)) throw new InvalidDataException(file);
            var clip = new Border { CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Width = 204, Height = 130, Cursor = Cursors.Hand }; var over = new Grid(); over.Children.Add(thumb); clip.Child = over;
            if (film)
            {
                Border Dark(UIElement c, double round, Thickness pad) => new Border { Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), CornerRadius = new CornerRadius(round), Padding = pad, Child = c };
                over.Children.Add(Dark(Ui.Glyph("\uE768", 16).With(g => g.Foreground = Brushes.White), 20, new Thickness(12)).With(b => { b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Center; }));
                over.Children.Add(Dark(Ui.Text(note, 11, true).With(t => t.Foreground = Brushes.White), 7, new Thickness(7, 2, 7, 3)).With(b => { b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(6); }));
            }
            clip.SetResourceReference(Border.BackgroundProperty, "Fill");
            var edit = Ui.Pill("Ouvrir", Edit); edit.MinHeight = 28;
            Button Small(string g, string n, Action a) => Ui.Icon(g, n, a, 13).With(b => { b.Width = 28; b.MinHeight = 28; });
            var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false }; foot.Children.Add(edit);
            foreach (var b in new[] { Small("\uE711", "Retirer d'ici", () => Dismiss(true)), Small("\uE74D", "Mettre à la corbeille", () => { Dismiss(true); Reels.Toss(path); }), Small("\uE8C8", film ? "Copier la vidéo" : "Copier l'image", () => { if (!Alive()) return; if (film) Shots.CopyFile(path); else Shots.Copy(Shots.Load(path)); }), film ? null : Small("\uE8D2", "Copier le texte", () => { if (Alive()) Read(Shots.Load(path)); }) })
            { if (b == null) continue; DockPanel.SetDock(b, Dock.Right); foot.Children.Add(b); }
            Body = Ui.Stack(clip, foot);

            PreviewMouseLeftButtonDown += (s, e) => press = null;
            clip.MouseLeftButtonDown += (s, e) => { press = e.GetPosition(this); clip.CaptureMouse(); };
            clip.MouseMove += (s, e) => { if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press.Value).Length < 6) return; press = null; clip.ReleaseMouseCapture(); Drag(); };
            clip.MouseLeftButtonUp += (s, e) => { clip.ReleaseMouseCapture(); if (press != null) { press = null; Edit(); } };
        }
        bool Set(string file)
        {
            try { var i = Shots.Load(file, 408); if (i.PixelHeight > i.PixelWidth * 2) { i = new System.Windows.Media.Imaging.CroppedBitmap(i, new Int32Rect(0, 0, i.PixelWidth, i.PixelWidth * 4 / 5)); i.Freeze(); } thumb.Source = i; /* une page entière : on n'en montre que le haut */ path = file; return true; } catch (Exception e) { Log.Write("Miniature de " + file, e); return false; }
        }
        bool Alive() { if (File.Exists(path)) return true; Dismiss(true); return false; }
        void Edit() { if (!Alive()) return; if (film) Reels.Show(DockWindow.Here, path); else Editor.Open(path); }
        /// <summary>Le fichier a changé de nom.</summary>
        public static void Renamed(string old, string path) { foreach (var s in open) if (string.Equals(s.path, old, StringComparison.OrdinalIgnoreCase)) s.path = path; }

        /// <summary>Une fois déposée quelque part, elle s'en va par la droite ; lâchée dans le vide, elle reste.</summary>
        void Drag()
        {
            if (!Alive()) return;
            var done = DragDropEffects.None; Opacity = .5; dragged = true; try { done = Dragging.File(this, path, thumb.Source, DragDropEffects.Copy); } finally { Opacity = 1; dragged = false; }
            if (done != DragDropEffects.None) Dismiss(true);
        }
    }

    /// <summary>Glisser un fichier hors du dock, avec sa miniature qui suit la souris.</summary>
    static class Dragging
    {
        public static DragDropEffects File(UIElement from, string path, ImageSource image, DragDropEffects allowed) => Files(from, new[] { path }, image, allowed);
        public static DragDropEffects Files(UIElement from, string[] paths, ImageSource image, DragDropEffects allowed) => Data(from, new DataObject(DataFormats.FileDrop, paths), new Image { Source = image, MaxWidth = 150, MaxHeight = 100 }, allowed);
        /// <param name="look">Ce qui suit la souris.</param>
        /// <param name="moved">Appelé à chaque mouvement.</param>
        public static DragDropEffects Data(UIElement from, IDataObject data, UIElement look, DragDropEffects allowed, Action moved = null)
        {
            // Les clics traversent la miniature, pour déposer sur ce qui est dessous.
            var ghost = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null, Topmost = true, ShowInTaskbar = false, ShowActivated = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Opacity = .8, Content = look };
            var h = new WindowInteropHelper(ghost).EnsureHandle(); Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT);
            void Follow() { Native.GetCursorPos(out var p); Native.SetWindowPos(h, Native.HWND_TOPMOST, p.X + 14, p.Y + 14, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }
            GiveFeedbackEventHandler move = (s, e) => { Follow(); moved?.Invoke(); e.UseDefaultCursors = true; e.Handled = true; };
            Follow(); ghost.Show(); from.GiveFeedback += move;
            try { return DragDrop.DoDragDrop(from, data, allowed); }
            catch (Exception e) { Log.Write("Glisser vers une autre fenêtre", e); return DragDropEffects.None; }
            finally { from.GiveFeedback -= move; ghost.Close(); }
        }
    }
}
