using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WinForms = System.Windows.Forms;

namespace Docks
{
    /// <summary>Un widget posé sur le bureau : lequel, sa taille, et son coin en pixels de l'écran.</summary>
    [DataContract] class Spot { [DataMember] public string Kind; [DataMember] public bool Big; [DataMember] public int X, Y; /* ce qu'il contient, s'il a été modifié */ [DataMember] public List<Favorite> Apps; [DataMember] public List<string> Keys; }

    /// <summary>Les widgets du bureau, façon Mac : toujours derrière les fenêtres, et jamais cachés par « Afficher le bureau ».</summary>
    static class Widgets
    {
        public const double Small = 156, Gap = 12, Large = 2 * Small + Gap;
        static readonly (string cat, string id, string name, bool small, bool big)[] kinds =
        {
            ("Temps", "clock", "Heure", true, true), ("Temps", "analog", "Horloge à aiguilles", true, false), ("Temps", "world", "Heures du monde", true, true), ("Temps", "calendar", "Calendrier", true, true), ("Temps", "date", "Date", true, false), ("Temps", "timer", "Minuteur", true, false), ("Temps", "watch", "Chronomètre", true, false),
            ("Temps", "countdown", "Compte à rebours", true, false), ("Temps", "progress", "Temps écoulé", true, false), ("Temps", "holiday", "Jour férié", true, false),
            ("Météo", "weather", "Météo", true, true), ("Météo", "hours", "Heure par heure", false, true), ("Météo", "air", "Vent et humidité", true, false), ("Météo", "sun", "Lever et coucher", true, false), ("Météo", "moon", "Lune", true, false),
            ("Mon PC", "perf", "Performances", true, true), ("Mon PC", "cpu", "Processeur", true, false), ("Mon PC", "gpu", "Carte graphique", true, false), ("Mon PC", "ram", "Mémoire", true, false), ("Mon PC", "disks", "Disques", true, true), ("Mon PC", "net", "Débit internet", true, true),
            ("Mon PC", "battery", "Batterie de la souris", true, false), ("Mon PC", "batteries", "Toutes les batteries", true, true), ("Mon PC", "uptime", "PC allumé depuis", true, false), ("Mon PC", "spent", "Temps d'écran", true, true),
            ("Commandes", "music", "Musique", true, true), ("Commandes", "volume", "Volume", true, false), ("Commandes", "bright", "Luminosité", true, false), ("Commandes", "quick", "Boutons rapides", true, true), ("Commandes", "modes", "Modes", true, false), ("Commandes", "calc", "Calculatrice", false, true),
            ("Fichiers", "apps", "Applis favorites", true, true), ("Fichiers", "downloads", "Téléchargements", false, true), ("Fichiers", "shots", "Captures", false, true), ("Fichiers", "tray", "Étagère", false, true), ("Fichiers", "clips", "Copies récentes", false, true), ("Fichiers", "trash", "Corbeille", true, false),
            ("Perso", "photo", "Photo", true, true), ("Perso", "note", "Note", true, true), ("Perso", "todo", "À faire", true, true), ("Perso", "notifs", "Notifications", false, true), ("Perso", "colors", "Couleurs", true, false), ("Perso", "water", "Verres d'eau", true, false), ("Perso", "proverb", "Proverbe", false, true), ("Perso", "dice", "Dé", true, false),
        };
        static readonly List<Widget> open = new List<Widget>(); static DockWindow dock; public static DockWindow Host => dock;
        static List<Spot> Spots => Settings.Current.Widgets;
        public static string Name(string id) => kinds.First(k => k.id == id).name;
        public static bool Both(string id) => kinds.Any(k => k.id == id && k.small && k.big);
        /// <summary>Un widget montre l'activité du PC, ou on est en train d'en choisir un.</summary>
        public static bool Busy => open.Any(w => (w.Spot.Kind == "perf" || w.Spot.Kind == "cpu" || w.Spot.Kind == "gpu" || w.Spot.Kind == "ram") && !dock.Covers(w.Area));
        /// <summary>Ouvre une page à côté du widget posé de ce genre.</summary>
        public static void Beside(string kind, Func<PanelWindow, UIElement> page) { if (open.FirstOrDefault(w => w.Spot.Kind == kind) is Widget w) dock.OpenBeside(page, w.Area, w.K); }

        public static void Start(DockWindow d)
        {
            dock = d; Spots.RemoveAll(s => !kinds.Any(k => k.id == s.Kind && (s.Big ? k.big : k.small)));
            foreach (var s in Spots) Open(s, false);
        }
        static void Open(Spot s, bool fade) { var w = new Widget(s, dock); open.Add(w); w.Appear(fade); Settle(); Uncover(); w.Away(Gone(w)); }
        public static void Tick() { Chrono.Tick(dock); if (open.Count == 0 && Concert.Floor == null) return; foreach (var w in open) if (!dock.Covers(w.Area)) w.Tick(); Settle(); }
        public static void Redraw() { foreach (var w in open) w.Redraw(); }
        /// <summary>L'écran a changé : chacun reprend sa place, ou la plus proche qui se voit.</summary>
        public static void Place() { foreach (var w in open) w.Put(); }

        public static bool Has(string kind, bool big) => Spots.Any(s => s.Kind == kind && s.Big == big);
        public static void Toggle(string kind, bool big)
        {
            if (open.FirstOrDefault(w => w.Spot.Kind == kind && w.Spot.Big == big) is Widget old) { Remove(old); return; }
            var s = new Spot { Kind = kind, Big = big }; Free(s); Spots.Add(s); Settings.Save(); Open(s, true);
        }
        public static void Remove(Widget w) { open.Remove(w); Spots.Remove(w.Spot); Settings.Save(); w.Leave(); }
        public static void Resize(Widget w)
        {
            if (Has(w.Spot.Kind, !w.Spot.Big)) return; int left = w.Area.Left, right = w.Area.Right; var a = WinForms.Screen.FromRectangle(w.Area).WorkingArea; bool inward = left + right > a.Left + a.Right; bool Hit() => open.Any(o => o != w && o.Area.IntersectsWith(w.Area));
            w.Spot.Big = !w.Spot.Big; w.Redraw(); Grow(inward);
            // Agrandi sur un voisin : il s'étend de l'autre côté, sinon il va à la première place libre.
            if (Hit()) Grow(!inward); if (Hit()) { Free(w.Spot, w); w.Put(); }
            w.Spot.X = w.Area.X; w.Spot.Y = w.Area.Y; Settings.Save();
            void Grow(bool toLeft) { w.Spot.X = left; w.Put(); if (toLeft) { w.Spot.X = right - w.Area.Width; w.Put(); } } // dans la moitié droite de l'écran, le bord droit ne bouge pas
        }

        /// <summary>La première place libre, colonne par colonne en partant du dock : les icônes du bureau sont de l'autre côté.</summary>
        static void Free(Spot s, Widget me = null)
        {
            var (a, right, k) = dock.Desk; int step = (int)((Small + Gap) * k), w = (int)((s.Big ? Large : Small) * k), h = (int)(Small * k), m = (int)(16 * k);
            for (int x = right - m - w; x >= a.Left + m; x -= step)
                for (int y = a.Top + m; y + h <= a.Bottom - m; y += step)
                {
                    var r = new System.Drawing.Rectangle(x, y, w, h); if (open.Any(o => o != me && o.Area.IntersectsWith(r))) continue;
                    s.X = x; s.Y = y; return;
                }
            s.X = a.Left + (a.Width - w) / 2; s.Y = a.Top + (a.Height - h) / 2;
        }

        /// <summary>Colle le widget au bord de l'écran ou à un voisin, quand il en passe tout près.</summary>
        public static void Snap(Widget w, ref int x, ref int y)
        {
            var me = w.Area; double k = w.K; int near = (int)(10 * k), gap = (int)(Gap * k), m = (int)(16 * k); var a = WinForms.Screen.FromPoint(new System.Drawing.Point(x + me.Width / 2, y + me.Height / 2)).WorkingArea;
            var (main, right, _) = dock.Desk; int end = a == main ? right : a.Right;
            var xs = new List<int> { a.Left + m, end - m - me.Width }; var ys = new List<int> { a.Top + m, a.Bottom - m - me.Height };
            foreach (var o in open.Where(o => o != w).Select(o => o.Area)) { xs.AddRange(new[] { o.Left, o.Right - me.Width, o.Right + gap, o.Left - gap - me.Width }); ys.AddRange(new[] { o.Top, o.Bottom - me.Height, o.Bottom + gap, o.Top - gap - me.Height }); }
            int Best(int v, List<int> l) { var b = l.OrderBy(t => Math.Abs(t - v)).First(); return Math.Abs(b - v) <= near ? b : v; }
            x = Best(x, xs); y = Best(y, ys);
        }

        // Un panneau de verre par-dessus un widget mélangerait leurs textes : le widget s'efface tant que le panneau est là.
        static readonly Dictionary<object, System.Drawing.Rectangle> covers = new Dictionary<object, System.Drawing.Rectangle>();
        public static void Cover(object who, System.Drawing.Rectangle? area)
        {
            if (area is System.Drawing.Rectangle r) covers[who] = r; else if (!covers.Remove(who)) return;
            Uncover();
        }
        static void Uncover() { foreach (var w in open) w.Veil(covers.Values.Any(c => c.IntersectsWith(w.Area))); }

        // ------------------------------------------------------------------ Juste au-dessus du bureau

        /// <summary>La fenêtre qui porte les icônes du bureau.</summary>
        static IntPtr Desktop()
        {
            var p = Native.FindWindow("Progman", null); if (Native.FindWindowEx(p, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return p;
            for (var w = IntPtr.Zero; (w = Native.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero;) if (Native.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return w;
            return p;
        }
        static bool raised;
        /// <summary>« Afficher le bureau » le fait passer devant toutes les fenêtres : les widgets montent avec lui, puis redescendent.</summary>
        public static void Settle()
        {
            var floor = Concert.Floor; if (open.Count == 0 && floor == null) return; var desk = Desktop(); if (desk == IntPtr.Zero) return;
            const uint Still = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            if (raised) { var c = Native.Class(Native.GetForegroundWindow()); if (c != "Progman" && c != "WorkerW" && c != "Shell_TrayWnd" && c != "") { raised = false; foreach (var w in open) w.Low = false; if (floor != null) floor.Low = false; } }
            foreach (var w in open) if (Sit(w.Hwnd, ref w.Low)) w.Follow();
            if (floor != null) Sit(floor.Hwnd, ref floor.Low);

            // Vrai si elle a changé de place.
            bool Sit(IntPtr me, ref bool low)
            {
                bool moved = false; if (!low) { Native.SetWindowPos(me, new IntPtr(1) /*HWND_BOTTOM*/, 0, 0, 0, 0, Still); low = moved = true; }
                var h = me; while (h != IntPtr.Zero && h != desk) h = Native.GetWindow(h, 2 /*en dessous*/); if (h == desk) return moved;
                var above = Native.GetWindow(desk, 3 /*au-dessus*/); raised = true;
                if (above != IntPtr.Zero && (Native.GetWindowLong(above, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) == 0) Native.SetWindowPos(me, above, 0, 0, 0, 0, Still);
                else { Native.SetWindowPos(me, Native.HWND_TOPMOST, 0, 0, 0, 0, Still); Native.SetWindowPos(me, new IntPtr(-2) /*HWND_NOTOPMOST*/, 0, 0, 0, 0, Still); }
                return true;
            }
        }
        static System.Drawing.Rectangle? away;
        /// <summary>Les paroles prennent le bureau de cet écran : ses widgets s'en vont, et reviennent après.</summary>
        public static void Away(System.Drawing.Rectangle? screen) { away = screen; foreach (var w in open) w.Away(Gone(w)); }
        static bool Gone(Widget w) => away is System.Drawing.Rectangle a && a.IntersectsWith(w.Area);

        // ------------------------------------------------------------------ Le choix

        static string cat = "Temps";
        /// <summary>Tous les widgets en petit, par thème ; un clic pose celui qu'on veut, ou le retire.</summary>
        public static UIElement Gallery(PanelWindow w)
        {
            const double Scale = .62; var root = new StackPanel(); var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) }; var page = new WrapPanel { Margin = new Thickness(-8, 0, -8, 0) }; var beats = new List<Action>(); int n = 0;
            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) }; foot.Children.Add(Ui.Pill("Voir le bureau", ShowDesktop)); Button none = null; none = Ui.Pill("Tout retirer", () => { foreach (var o in open.ToList()) Remove(o); Fill(); }); none.Margin = new Thickness(8, 0, 0, 0); foot.Children.Add(none);
            foot.Children.Add(Ui.Switch("Bloquer les widgets", Settings.Current.WidgetsLocked, on => { Settings.Current.WidgetsLocked = on; Settings.Save(); }).With(s => { s.Width = 210; s.Margin = new Thickness(16, 0, 0, 0); }));
            root.Children.Add(tabs); root.Children.Add(page); root.Children.Add(foot); Fill(); w.Refresh += () => { if (++n % 2 != 0) return; if (n % 4 == 0) Perf.Sample(); beats.ForEach(b => b()); }; return root;

            void Fill()
            {
                page.Children.Clear(); beats.Clear(); none.IsEnabled = open.Count > 0;
                if (tabs.Children.Count == 0) { var cats = kinds.Select(k => k.cat).Distinct().ToList(); tabs.Children.Add(new Segments(cats, cats.IndexOf(cat), i => { cat = cats[i]; Fill(); Anim.Cascade(page, 0, 12); }, c => (c, "widgets-" + c), 16)); }
                foreach (var k in kinds.Where(k => k.cat == cat))
                {
                    var pair = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left }; if (k.small) pair.Children.Add(Sample(k.id, false, k.name + (k.big ? ", petit" : ""))); if (k.big) pair.Children.Add(Sample(k.id, true, k.name + (k.small ? ", grand" : "")));
                    page.Children.Add(Ui.Stack(pair, Ui.Text(k.name, 13, true).With(t => t.Margin = new Thickness(9, 2, 4, 0))).With(s => s.Margin = new Thickness(0, 0, 6, 16)));
                }
            }
            Button Sample(string id, bool big, string label)
            {
                var (face, tick) = Faces.Make(id, big); tick(); beats.Add(tick);
                var card = new Border { Width = big ? Large : Small, Height = Small, CornerRadius = new CornerRadius(22), Padding = new Thickness(14), Child = face, IsHitTestVisible = false }; card.SetResourceReference(Border.BackgroundProperty, "Fill");
                var ring = new Border { CornerRadius = new CornerRadius(26), BorderThickness = new Thickness(4), Padding = new Thickness(2), Child = card, IsHitTestVisible = false, LayoutTransform = new ScaleTransform(Scale, Scale) };
                var check = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = Ui.Glyph("\uE73E", 12).With(g => g.Foreground = Brushes.White) }; check.SetResourceReference(Border.BackgroundProperty, "Accent");
                var both = new Grid(); both.Children.Add(ring); both.Children.Add(check); var b = new Button { Content = both, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(5) };
                AutomationProperties.SetName(b, label); AutomationProperties.SetAutomationId(b, "widget-" + id + (big ? "-big" : "")); Mark(); b.Click += (s, e) => { Toggle(id, big); Mark(); if (Has(id, big)) Anim.Pop(check, .2); none.IsEnabled = open.Count > 0; }; return b;
                void Mark() { bool on = Has(id, big); check.Visibility = on ? Visibility.Visible : Visibility.Hidden; if (on) ring.SetResourceReference(Border.BorderBrushProperty, "Accent"); else ring.BorderBrush = Brushes.Transparent; AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); }
            }
        }
        static void ShowDesktop()
        {
            try { dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); shell.MinimizeAll(); } catch (Exception e) { Log.Write("Voir le bureau", e); }
        }
    }

    /// <summary>Une plaque de verre sur le bureau. On la déplace en la glissant ; clic droit pour la taille ou la retirer.</summary>
    class Widget : Window
    {
        public readonly Spot Spot; readonly DockWindow dock; readonly Border card; Backdrop backdrop; Action tick; bool gone;
        public IntPtr Hwnd { get; private set; }
        public double K { get; private set; } = 1;
        /// <summary>Déjà mis tout en bas de la pile des fenêtres.</summary>
        public bool Low;
        public System.Drawing.Rectangle Area { get; private set; }

        public Widget(Spot spot, DockWindow dock)
        {
            Spot = spot; this.dock = dock; Title = "Widget"; WindowStyle = WindowStyle.None; Thin.Dress(this); ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; FontSize = 13;
            SetResourceReference(FontFamilyProperty, "Font"); SetResourceReference(ForegroundProperty, "Fg");
            Border outer; (outer, card) = Metric.Glass("PanelTint", Metric.Panel, new Thickness(12)); card.Height = Widgets.Small - 2; Content = outer;
            MouseLeftButtonDown += (s, e) => { Native.GetCursorPos(out var p); grip = p; from = new POINT { X = Area.X, Y = Area.Y }; moved = false; CaptureMouse(); };
            MouseMove += (s, e) => Drag(); MouseLeftButtonUp += (s, e) => { bool click = grip != null && !moved; Let(); if (click) Click(); }; LostMouseCapture += (s, e) => Let();
            MouseRightButtonUp += (s, e) => { e.Handled = true; Beside(Menu); };
            Redraw();
        }

        public void Redraw()
        {
            var (face, t) = Faces.Make(Spot.Kind, Spot.Big, Spot); tick = t; card.Width = (Spot.Big ? Widgets.Large : Widgets.Small) - 2; card.Child = face; tick();
            AutomationProperties.SetAutomationId(this, "desk-" + Spot.Kind); AutomationProperties.SetName(this, Widgets.Name(Spot.Kind)); backdrop?.Show(true);
        }
        public void Tick() => tick();

        public void Appear(bool fade)
        {
            Hwnd = new WindowInteropHelper(this).EnsureHandle(); int on = 1; Native.DwmSetWindowAttribute(Hwnd, 12 /*reste visible quand on survole « Afficher le bureau »*/, ref on, 4);
            Native.SetWindowLong(Hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(Hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            // Placé d'emblée sur le bon écran, pour prendre sa mise à l'échelle.
            Native.SetWindowPos(Hwnd, new IntPtr(1), Spot.X, Spot.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            fade &= Theme.Motion; Opacity = fade ? 0 : 1; backdrop = new Backdrop(Hwnd); backdrop.Wear(this); Show(); Put(); backdrop.Show(true); if (fade) { backdrop.FadeIn(200); BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200))); Anim.Grow(card.Child as FrameworkElement, .84, 460, 0, false); }
        }
        public void Leave()
        {
            gone = true; IsHitTestVisible = false; void End() { backdrop.Show(false); Close(); backdrop.Dispose(); } if (!Theme.Motion) { End(); return; }
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)); a.CurrentTimeInvalidated += (s, e) => backdrop.SetOpacity(Opacity); a.Completed += (s, e) => End(); BeginAnimation(OpacityProperty, a);
        }

        bool away;
        public void Away(bool on) { if (gone || away == on) return; away = on; Native.ShowWindow(Hwnd, on ? Native.SW_HIDE : Native.SW_SHOWNOACTIVATE); backdrop.Show(!on); if (!on) { Low = false; Follow(); } }

        bool veiled;
        /// <summary>S'efface sous un panneau, puis revient.</summary>
        public void Veil(bool on)
        {
            if (gone || veiled == on) return; veiled = on; IsHitTestVisible = !on; double to = on ? 0 : 1;
            if (!Theme.Motion) { BeginAnimation(OpacityProperty, null); Opacity = to; backdrop.SetOpacity(to); return; }
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(130)); a.CurrentTimeInvalidated += (s, e) => backdrop.SetOpacity(Opacity); a.Completed += (s, e) => { if (veiled == on && !gone) backdrop.SetOpacity(to); }; BeginAnimation(OpacityProperty, a);
        }

        /// <summary>À sa place, ou au plus près si l'écran a rétréci ou n'est plus là.</summary>
        public void Put() => Put(Spot.X, Spot.Y);
        void Put(int x, int y)
        {
            if (gone || Hwnd == IntPtr.Zero) return; UpdateLayout(); K = Native.GetDpiForWindow(Hwnd) / 96.0; int w = (int)Math.Ceiling(ActualWidth * K), h = (int)Math.Ceiling(ActualHeight * K);
            var a = WinForms.Screen.FromPoint(new System.Drawing.Point(x + w / 2, y + h / 2)).WorkingArea; x = Math.Max(a.Left, Math.Min(a.Right - w, x)); y = Math.Max(a.Top, Math.Min(a.Bottom - h, y));
            Area = new System.Drawing.Rectangle(x, y, w, h); Native.SetWindowPos(Hwnd, IntPtr.Zero, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 4 /*NOZORDER*/); Follow();
        }
        /// <summary>Le flou juste dessous.</summary>
        public void Follow()
        {
            if (gone) return; backdrop.Place(new RECT { Left = Area.Left, Top = Area.Top, Right = Area.Right, Bottom = Area.Bottom }); backdrop.SetShape(K, K, Area.Width - 2 * K, Area.Height - 2 * K, 22 * K);
        }

        POINT? grip; POINT from; bool moved;
        void Drag()
        {
            if (grip == null) return; Native.GetCursorPos(out var p); int dx = p.X - grip.Value.X, dy = p.Y - grip.Value.Y; if (!moved && Math.Sqrt(dx * dx + dy * dy) < 6 * K) return;
            moved = true; if (Settings.Current.WidgetsLocked) return; /*bloqué : il ne bouge pas, et ce n'est pas un clic non plus*/ int x = from.X + dx, y = from.Y + dy; Widgets.Snap(this, ref x, ref y); Put(x, y);
        }
        void Let() { if (grip == null) return; grip = null; ReleaseMouseCapture(); if (!moved) return; Spot.X = Area.X; Spot.Y = Area.Y; Settings.Save(); }

        void Click()
        {
            if (Spot.Kind == "battery") MouseBattery.Refresh(); if (Spot.Kind == "spent") TimeApp.Open(dock, true); else if (Faces.Opens(Spot.Kind) is string target) Shell.Open(target); else if (Faces.Page(Spot.Kind) is Func<PanelWindow, UIElement> page) Beside(page);
        }
        void Beside(Func<PanelWindow, UIElement> page) => dock.OpenBeside(page, Area, K);
        UIElement Menu(PanelWindow w)
        {
            var l = new List<(string, Action)>(); bool fixed_ = Settings.Current.WidgetsLocked; if (Faces.Edit(Spot, w0 => Redraw()) is Func<PanelWindow, UIElement> edit) l.Add(("Modifier…", () => Beside(edit)));
            if (Spot.Kind == "modes") l.Add(("Modifier…", () => Prefs.Open(dock, "modes"))); if (Spot.Kind == "notifs") l.Add(("Modifier…", () => Prefs.Open(dock, "notifs")));
            if (!fixed_ && Widgets.Both(Spot.Kind) && !Widgets.Has(Spot.Kind, !Spot.Big)) l.Add((Spot.Big ? "Petit" : "Grand", () => Widgets.Resize(this)));
            if (!fixed_) l.Add(("Retirer", () => Widgets.Remove(this))); if (l.Count > 0) l.Add((null, null));
            l.Add((fixed_ ? "Débloquer les widgets" : "Bloquer les widgets", () => { Settings.Current.WidgetsLocked = !fixed_; Settings.Save(); })); l.Add(("Tous les widgets…", () => Prefs.Open(dock, "widgets"))); return Ui.Menu(w, l.ToArray());
        }
    }

    /// <summary>Le contenu des widgets. Chacun rend son dessin et de quoi le tenir à jour, appelé chaque seconde.</summary>
    static partial class Faces
    {
        /// <param name="spot">Le widget posé ; null pour un modèle dans le choix.</param>
        public static (UIElement face, Action tick) Make(string kind, bool big, Spot spot = null)
        {
            switch (kind)
            {
                case "clock": return big ? Digits() : Stacked();
                case "weather": return Sky(big);
                case "calendar": return Month(big);
                case "perf": return big ? Curves() : Bars();
                case "battery": return Battery();
                case "music": return big ? Player() : Cover();
                case "apps": return Favorites(big, spot);
                case "quick": return Quick(big, spot);
                default: return More(kind, big);
            }
        }
        static TextBlock Num(string t, double size) => Ui.Text(t, size, true).With(x => x.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"));
        /// <summary>Refait le contenu seulement quand « key » change.</summary>
        static (UIElement, Action) Live(Func<object> key, Func<UIElement> draw) { var host = new Border(); object was = new object(); return (host, () => { var k = key(); if (Equals(k, was)) return; was = k; host.Child = draw(); }); }

        /// <summary>L'heure en deux étages, et dessous les batteries connues : la souris, puis le casque ou un autre appareil Bluetooth.</summary>
        static (UIElement, Action) Stacked() => Live(() => (DateTime.Now.ToString("d HH:mm"), string.Join("|", Batteries())), () =>
        {
            var all = Batteries(); if (all.Count == 0) return new BigTime(46, 14) { VerticalAlignment = VerticalAlignment.Center };
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            foreach (var (glyph, percent, charging) in all) row.Children.Add(Ui.Stack(Ring(glyph, percent, charging), Ui.Text(percent + " %", 11, true).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 1, 0, 0); })).With(s => s.Margin = new Thickness(8, 0, 8, 0)));
            return Ui.Stack(new BigTime(33, 12), row).With(s => s.VerticalAlignment = VerticalAlignment.Center);
        });
        // Remplacé pendant les essais, où il n'y a pas de souris.
        static readonly string Fake = Environment.GetEnvironmentVariable("DOCKS_BATTERY");
        static List<(string glyph, int percent, bool charging)> Batteries()
        {
            if (Fake != null) return Fake.Split(',').Select((p, i) => (i == 0 ? "\uE962" : "\uE7F6", int.Parse(p), false)).ToList();
            var l = new List<(string, int, bool)>(); if (MouseBattery.Percent >= 0) l.Add(("\uE962", MouseBattery.Percent, MouseBattery.Charging));
            if (Docks.Bluetooth.Devices.FirstOrDefault(b => b.Connected && b.Battery >= 0 && !b.IsMouse) is BtDevice d) l.Add((Sort(d), d.Battery, false));
            return l;
        }
        /// <summary>Le symbole d'un appareil Bluetooth, d'après son nom.</summary>
        static string Sort(BtDevice b) { bool Named(params string[] w) => w.Any(x => b.Name.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0); return b.IsMouse ? "\uE962" : Named("clavier", "keyboard") ? "\uE765" : Named("manette", "controller", "xbox") ? "\uE7FC" : "\uE7F6"; }
        static UIElement Ring(string glyph, int percent, bool charging)
        {
            const double S = 25, T = 2.6, R = (S - T) / 2; var g = new Grid { Width = S, Height = S, HorizontalAlignment = HorizontalAlignment.Center }; var track = new Ellipse { StrokeThickness = T }; track.SetResourceReference(Shape.StrokeProperty, "Track"); g.Children.Add(track);
            double a = Math.Min(359.9, percent * 3.6) * Math.PI / 180; var arc = new Path { StrokeThickness = T, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Data = new PathGeometry(new[] { new PathFigure(new Point(S / 2, S / 2 - R), new[] { new ArcSegment(new Point(S / 2 + R * Math.Sin(a), S / 2 - R * Math.Cos(a)), new Size(R, R), 0, percent > 50, SweepDirection.Clockwise, true) }, false) }) };
            arc.SetResourceReference(Shape.StrokeProperty, charging || percent > 30 ? "Green" : percent > 15 ? "Orange" : "Red"); g.Children.Add(arc); g.Children.Add(Ui.Glyph(glyph, 11.5).With(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; })); return g;
        }
        static (UIElement, Action) Digits()
        {
            var time = Num("", 68); var date = Ui.Text("", 15, false, "Fg2"); foreach (var t in new[] { time, date }) t.HorizontalAlignment = HorizontalAlignment.Center; time.Margin = new Thickness(0, -14, 0, 0);
            return (Ui.Stack(time, date).With(s => s.VerticalAlignment = VerticalAlignment.Center), () => { var n = DateTime.Now; time.Text = n.ToString("HH:mm"); date.Text = Day.Cap(n.ToString("dddd d MMMM", Day.French)); });
        }

        static (UIElement, Action) Sky(bool big)
        {
            var (face, tick) = Live(() => (Settings.Current.City?.Name, Weather.Now, Weather.Failed, Theme.Dark, DateTime.Today), Draw); return (face, () => { _ = Weather.Refresh(); tick(); });
            UIElement Draw()
            {
                var city = Settings.Current.City; var now = Weather.Now; var days = Weather.Days;
                if (city == null || now == null)
                {
                    var say = Ui.Text(city == null ? "Choisir ma ville" : Weather.Failed ? "Météo indisponible" : "Chargement…", 13, false, "Fg2"); say.HorizontalAlignment = HorizontalAlignment.Center; say.Margin = new Thickness(0, 8, 0, 0);
                    return Ui.Stack(new Border { Child = Weather.Icon(2, false, 54), HorizontalAlignment = HorizontalAlignment.Center }, say).With(s => s.VerticalAlignment = VerticalAlignment.Center);
                }
                string range = days.Max.Length > 0 && days.Min.Length > 0 ? $"Max {Weather.Degrees(days.Max[0])}  Min {Weather.Degrees(days.Min[0])}" : ""; var temp = Num(Weather.Degrees(now.Temp), big ? 38 : 42); temp.Margin = new Thickness(0, -5, 0, 0); AutomationProperties.SetAutomationId(temp, "desk-temp");
                var place = Ui.Text(city.Name, 13, true); var icon = new Border { Child = Weather.Icon(now.Code, now.IsDay == 0, big ? 30 : 26), HorizontalAlignment = big ? HorizontalAlignment.Right : HorizontalAlignment.Left };
                if (!big) return Ui.Stack(place, temp, icon, Ui.Text(Weather.Words(now.Code), 12, true).With(t => t.Margin = new Thickness(0, 3, 0, 0)), Ui.Text(range, 12, false, "Fg2")).With(s => s.Margin = new Thickness(3, 0, 0, 0));
                var right = Ui.Stack(icon, Ui.Text(Weather.Words(now.Code), 12, true), Ui.Text(range, 12, false, "Fg2")); foreach (FrameworkElement x in right.Children) x.HorizontalAlignment = HorizontalAlignment.Right; DockPanel.SetDock(right, Dock.Right);
                var top = new DockPanel { Margin = new Thickness(3, -2, 3, 0) }; top.Children.Add(right); top.Children.Add(Ui.Stack(place, temp)); var row = Day.Next(days, 24, 11.5, false); row.Margin = new Thickness(0, 5, 0, 0); return Ui.Stack(top, row);
            }
        }

        static (UIElement, Action) Month(bool big) => Live(() => (DateTime.Today, Settings.Current.FirstDay, Theme.Dark), () =>
        {
            var n = DateTime.Today; var first = new DateTime(n.Year, n.Month, 1); UIElement grid = Day.Month(n, first, 18, 15.5, 10.5);
            if (!big) return Ui.Stack(Ui.Text(Day.Cap(first.ToString("MMMM", Day.French)), 12, true, "Red").With(t => t.Margin = new Thickness(4, -3, 0, 1)), grid);
            var left = Ui.Stack(Ui.Text(Day.Cap(n.ToString("dddd", Day.French)), 15, true, "Red"), Num(n.Day.ToString(), 60).With(t => t.Margin = new Thickness(-2, -10, 0, -4)), Ui.Text(Day.Cap(n.ToString("MMMM yyyy", Day.French)), 13, false, "Fg2")); left.VerticalAlignment = VerticalAlignment.Center; left.Margin = new Thickness(6, 0, 0, 0);
            var d = new DockPanel(); var side = new Border { Child = grid, VerticalAlignment = VerticalAlignment.Center, Width = 150 }; DockPanel.SetDock(side, Dock.Right); d.Children.Add(side); d.Children.Add(left); return d;
        });

        static string Part(float[] a) => a.Length == 0 ? "–" : Math.Round(a[a.Length - 1] * 100) + " %";
        static (UIElement, Action) Bars()
        {
            var root = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) }; var ticks = new List<Action>();
            foreach (var (name, read) in new (string, Func<float[]>)[] { ("Processeur", () => Perf.Cpu), ("Graphique", () => Perf.Gpu), ("Mémoire", () => Perf.Ram) })
            {
                var v = Ui.Text("–", 13, true); DockPanel.SetDock(v, Dock.Right); var line = new DockPanel { Margin = new Thickness(0, root.Children.Count > 0 ? 11 : 0, 0, 5) }; line.Children.Add(v); line.Children.Add(Ui.Text(name, 12, false, "Fg2")); root.Children.Add(line);
                var fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Child = fill }; track.SetResourceReference(Border.BackgroundProperty, "Fill"); root.Children.Add(track);
                ticks.Add(() => { var a = read(); v.Text = Part(a); if (a.Length == 0) return; float p = a[a.Length - 1]; fill.Width = 122 * p; fill.SetResourceReference(Border.BackgroundProperty, p > .85 ? "Red" : p > .7 ? "Orange" : "Green"); });
            }
            return (root, () => ticks.ForEach(t => t()));
        }
        static (UIElement, Action) Curves()
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(4, 2, 4, 2) }; var ticks = new List<Action>();
            foreach (var (name, read) in new (string, Func<float[]>)[] { ("Processeur", () => Perf.Cpu), ("Graphique", () => Perf.Gpu), ("Mémoire", () => Perf.Ram) })
            {
                var v = Num("–", 21); var c = new ControlCenter.Graph { Height = 66, Margin = new Thickness(0, 10, 0, 0) }; g.Children.Add(Ui.Stack(v, Ui.Text(name, 12, false, "Fg2"), c).With(s => { s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(g.Children.Count > 0 ? 6 : 0, 0, g.Children.Count < 2 ? 6 : 0, 0); }));
                ticks.Add(() => { var a = read(); v.Text = Part(a); c.Values = a; });
            }
            int seen = -1; return (g, () => { if (seen == Perf.Version) return; seen = Perf.Version; ticks.ForEach(t => t()); });
        }

        static (UIElement, Action) Battery()
        {
            var ring = new BatteryRing(98); var name = Ui.Text("", 12, false, "Fg2"); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 5, 0, -3);
            return (Ui.Stack(ring, name).With(s => s.VerticalAlignment = VerticalAlignment.Center), () => { ring.Update(); name.Text = MouseBattery.Percent < 0 ? "Souris" : MouseBattery.Name; });
        }

        /// <summary>La pochette plein cadre, le titre, et un bouton de lecture.</summary>
        static (UIElement, Action) Cover()
        {
            var host = new Border(); Track shown = null; bool first = true;
            return (host, async () =>
            {
                var t = await Music.Read(); if (!first && t == shown) return; first = false; shown = t; if (t == null) { host.Child = Empty("\uE8D6", "Rien en lecture"); return; }
                var g = Music.Keys(new Grid { Margin = new Thickness(-12) }, t); var pic = new Border { CornerRadius = new CornerRadius(21) }; if (t.Art != null) pic.Background = new ImageBrush(t.Art) { Stretch = Stretch.UniformToFill }; else pic.SetResourceReference(Border.BackgroundProperty, "Indigo"); g.Children.Add(pic);
                g.Children.Add(new Border { CornerRadius = new CornerRadius(21), Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), 90) });
                var names = Ui.Stack(Ui.Text(t.Title, 13, true).With(x => x.Foreground = Brushes.White), Ui.Text(t.Artist, 11).With(x => { x.Foreground = Brushes.White; x.Opacity = .85; })); var play = new Button { Style = (Style)Application.Current.Resources["Round"], Width = 32, Height = 32, Background = Brushes.White, Focusable = false, Content = Ui.Glyph(t.Playing ? "\uE769" : "\uE768", 14).With(x => x.Foreground = Brushes.Black) }; AutomationProperties.SetName(play, t.Playing ? "Pause" : "Lecture"); play.Click += (s, e) => t.Toggle();
                var foot = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12) }; DockPanel.SetDock(play, Dock.Right); foot.Children.Add(play); foot.Children.Add(names); g.Children.Add(foot); host.Child = g;
            });
        }
        static (UIElement, Action) Player()
        {
            var host = new Border(); Track shown = null; bool first = true;
            return (host, async () =>
            {
                var t = await Music.Read(); if (!first && t == shown) return; first = false; shown = t; var d = new DockPanel(); d.Children.Add(Music.Keys(Music.Picture(t, 128, 14), t)); var side = new DockPanel { Margin = new Thickness(14, 2, 0, 2), LastChildFill = false }; d.Children.Add(side); host.Child = d;
                void Add(FrameworkElement x, Dock where) { DockPanel.SetDock(x, where); side.Children.Add(x); }
                if (t == null) { d.Children.Remove(side); d.Children.Add(Ui.Text("Rien en lecture", 13, false, "Fg2").With(x => x.Margin = new Thickness(16, 0, 0, 0))); return; }
                Add(Ui.Text(t.Title, 15, true).With(x => { x.TextWrapping = TextWrapping.Wrap; x.MaxHeight = 42; x.Margin = new Thickness(0, 4, 0, 0); }), Dock.Top); Add(Ui.Text(t.Artist, 13, false, "Fg2").With(x => x.Margin = new Thickness(0, 3, 0, 0)), Dock.Top); Add(Music.Buttons(t, 40), Dock.Bottom);
            });
        }
    }
}
