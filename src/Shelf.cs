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
        // La plus récente en bas ; au-delà de quatre, la plus ancienne s'en va (son fichier reste).
        static readonly List<Shelf> open = new List<Shelf>(); static bool shown = true;
        /// <summary>Le coin où elles se posent : bord droit et bas, en pixels.</summary>
        public static Func<(int right, int bottom)> Corner;

        public static void Add(string path)
        {
            try
            {
                foreach (var o in open.Where(o => o.path == path || !File.Exists(o.path)).ToList()) o.Dismiss(false);
                while (open.Count >= 4) open[0].Dismiss(shown);
                var s = new Shelf(path); open.Add(s); var c = Corner(); s.Appear(c.right, c.bottom - 200, Arrange); if (!shown) s.Reveal(false);
            }
            catch (Exception e) { Log.Write("Capture illisible : " + path, e); }
        }
        /// <summary>Remplace une capture par sa version modifiée, à la même place.</summary>
        public static void Replace(string old, string path) { var o = open.FirstOrDefault(x => x.path == old); if (o == null || !o.Set(path)) Add(path); }

        public static void Clear() { foreach (var s in open.ToArray()) s.Dismiss(false); }
        public static void Shown(bool on) { shown = on; foreach (var s in open) s.Reveal(on); }
        public static void Arrange() { if (open.Count == 0) return; var (right, bottom) = Corner(); int y = bottom; for (int i = open.Count - 1; i >= 0; i--) { y -= open[i].High; open[i].MoveTo(right, y); y -= (int)(8 * open[i].k); } }
        protected override void Gone() { open.Remove(this); Arrange(); }

        string path; Point? press; readonly Image thumb = new Image { Stretch = Stretch.Uniform, MaxWidth = 204, MaxHeight = 130 };

        Shelf(string file) : base("capture", "Capture d'écran", new Thickness(8))
        {
            RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.HighQuality);
            if (!Set(file)) throw new InvalidDataException(file);
            var clip = new Border { CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Width = 204, Height = 130, Child = thumb, Cursor = Cursors.Hand, ToolTip = "Glisse-la où tu veux, ou clique pour l'ouvrir" };
            clip.SetResourceReference(Border.BackgroundProperty, "Fill");
            var edit = Ui.Pill("Ouvrir", Edit); edit.MinHeight = 28;
            Button Small(string g, string n, Action a) => Ui.Icon(g, n, a, 13).With(b => { b.Width = 30; b.MinHeight = 28; });
            var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false }; foot.Children.Add(edit);
            foreach (var b in new[] { Small("\uE711", "Retirer d'ici (le fichier reste dans Images)", () => Dismiss(true)), Small("\uE74D", "Mettre à la corbeille", () => { Dismiss(true); if (File.Exists(path)) Trash.Put(new[] { path }); }), Small("\uE8C8", "Copier l'image", () => { if (Alive()) Shots.Copy(Shots.Load(path)); }) })
            { DockPanel.SetDock(b, Dock.Right); foot.Children.Add(b); }
            Body = Ui.Stack(clip, foot);

            clip.MouseLeftButtonDown += (s, e) => { press = e.GetPosition(this); clip.CaptureMouse(); };
            clip.MouseMove += (s, e) => { if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press.Value).Length < 6) return; press = null; clip.ReleaseMouseCapture(); Drag(); };
            clip.MouseLeftButtonUp += (s, e) => { clip.ReleaseMouseCapture(); if (press != null) { press = null; Edit(); } };
        }
        bool Set(string file)
        {
            try { thumb.Source = Shots.Load(file, 408); path = file; return true; } catch (Exception e) { Log.Write("Miniature de " + file, e); return false; }
        }
        bool Alive() { if (File.Exists(path)) return true; Dismiss(true); return false; }
        void Edit() { if (Alive()) Editor.Open(path); }

        void Drag()
        {
            if (!Alive()) return;
            // La miniature suit la souris ; les clics la traversent, pour déposer sur ce qui est dessous.
            var ghost = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null, Topmost = true, ShowInTaskbar = false, ShowActivated = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Opacity = .8, Content = new Image { Source = thumb.Source, MaxWidth = 150, MaxHeight = 100 } };
            var h = new WindowInteropHelper(ghost).EnsureHandle(); Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT);
            void Follow() { Native.GetCursorPos(out var p); Native.SetWindowPos(h, Native.HWND_TOPMOST, p.X + 14, p.Y + 14, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }
            GiveFeedbackEventHandler move = (s, e) => { Follow(); e.UseDefaultCursors = true; e.Handled = true; };
            Follow(); ghost.Show(); GiveFeedback += move; Opacity = .5;
            // Copie seulement : le fichier d'origine reste, on peut donc le déposer plusieurs fois.
            try { DragDrop.DoDragDrop(this, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy); }
            catch (Exception e) { Log.Write("Glisser une capture", e); }
            finally { GiveFeedback -= move; ghost.Close(); Opacity = 1; }
        }
    }
}
