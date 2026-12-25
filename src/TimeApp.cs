using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Docks
{
    /// <summary>L'application Temps d'écran : les applis à gauche, de la plus utilisée à la moins utilisée ; à droite, les sept jours de celle qu'on choisit, ou de toutes.</summary>
    class TimeApp : Pane
    {
        static Settings S => Settings.Current; static TimeApp open; const double Pad = 22, Gap = 12;
        protected override bool Full { get => S.TimeFull; set => S.TimeFull = value; }
        /// <summary>L'ouvre, la ramène devant, ou la réduit si elle y est déjà.</summary>
        /// <param name="stay">Ne la réduit jamais.</param>
        public static void Open(DockWindow dock, bool stay = false)
        {
            if (open == null) { open = new TimeApp(dock); open.Appear(980, 640); } else if (!stay && Native.GetForegroundWindow() == open.Handle) Moves.Minimize(open.Handle); else open.Come();
        }

        int day = ScreenTime.Days - 1; bool week; string only; (string, DateTime, bool) seen; readonly double[] tall = new double[ScreenTime.Days];
        readonly StackPanel apps = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }; readonly TextBlock title = Ui.Text("", 22, true), when = Ui.Text("", 13, false, "Fg2"), total = Ui.Text("", 26, true); readonly Border tools = new Border { Margin = new Thickness(0, 0, Pad, 0) }, plot = new Border { Margin = new Thickness(0, 14, 0, 0) }, page = new Border { Margin = new Thickness(Pad, 0, Pad, Pad) }; readonly Grid facts = new Grid(), main = new Grid();

        TimeApp(DockWindow dock) : base(dock, "Temps d'écran", "time", "time-", 292)
        {
            MinWidth = 780; MinHeight = 500; Icon = Mark; var side = new Border { Padding = new Thickness(0, 44, 0, 0), Child = new ScrollViewer { Content = apps, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };
            title.Margin = new Thickness(Pad, 0, 14, 0); AutomationProperties.SetAutomationId(title, "time-title"); AutomationProperties.SetAutomationId(total, "time-total"); total.SetResourceReference(TextBlock.FontFamilyProperty, "FontNum"); total.HorizontalAlignment = HorizontalAlignment.Left;
            var bar = new DockPanel { Height = 60 }; DockPanel.SetDock(tools, Dock.Right); bar.Children.Add(tools); bar.Children.Add(title); DockPanel.SetDock(bar, Dock.Top);
            var inside = new DockPanel(); var head = Ui.Stack(when, total); DockPanel.SetDock(head, Dock.Top); inside.Children.Add(head); inside.Children.Add(plot); var card = new Border { CornerRadius = new CornerRadius(Metric.Card), Padding = new Thickness(18, 14, 10, 12), Child = inside }; card.SetResourceReference(Border.BackgroundProperty, "Card");
            main.RowDefinitions.Add(new RowDefinition()); main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(facts, 1); main.Children.Add(card); main.Children.Add(facts); page.Child = main; var all = new DockPanel(); all.Children.Add(bar); all.Children.Add(page); Frame(side, all);
            plot.SizeChanged += (s, e) => { if (e.HeightChanged) Draw(e.PreviousSize.Height < 1); }; Fill();
            Refresh += () => { if (IsVisible && !Now().Equals(seen)) Fill(); }; Closed += (s, e) => open = null; PreviewKeyDown += (s, e) => { if (e.Key != Key.Escape) return; e.Handled = true; if (page.Child != main) page.Child = main; else if (only != null) Pick(null); else Close(); };
        }

        static (string, DateTime, bool) Now() => (string.Join(" ", ScreenTime.Apps(DateTime.Today).Select(a => ScreenTime.Say(a.Seconds))), DateTime.Today, S.Times);
        void Pick(string app) { only = app; Fill(); }
        void Fill()
        {
            seen = Now(); var days = ScreenTime.Week; var shown = week ? days : new[] { days[day] }; var used = ScreenTime.Apps(shown);
            if (only != null && !used.Any(a => a.Name == only)) { var had = ScreenTime.Apps(days).FirstOrDefault(a => a.Name == only); if (had == null) only = null; else { had.Seconds = 0; used.Add(had); } } // pas ouverte ce jour-là : elle reste choisie
            title.Text = only ?? "Toutes les applis"; when.Text = week ? "7 derniers jours" : day == ScreenTime.Days - 1 ? "Aujourd'hui" : Day.Cap(days[day].ToString("dddd d MMMM", Day.French)); double sum = shown.Sum(d => ScreenTime.Total(d, only)); total.Text = ScreenTime.Say(sum);

            apps.Children.Clear(); var row = new DockPanel(); row.Children.Add(new Border { Width = 28, Child = Ui.Glyph("\uE71D", 16), Margin = new Thickness(0, 0, 12, 0) }); row.Children.Add(Ui.Text("Toutes les applis", 13, only == null)); var every = new Button { Content = row, Style = (Style)Application.Current.Resources["Row"], MinHeight = 40, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 0, 2) };
            AutomationProperties.SetName(every, "Toutes les applis"); AutomationProperties.SetAutomationId(every, "time-all"); every.Click += (s, e) => Pick(null); Lit(every, only == null); apps.Children.Add(every);
            foreach (var a in used) { var b = ScreenTime.Line(a, used[0].Seconds, a.Name == only, () => Pick(a.Name)); b.Margin = new Thickness(0, 0, 0, 2); Lit(b, a.Name == only); apps.Children.Add(b); }

            var each = days.Select(d => ScreenTime.Total(d, only)).ToArray(); int busy = each.Count(x => x >= 60); facts.Children.Clear(); facts.ColumnDefinitions.Clear(); facts.Margin = new Thickness(0, busy > 0 ? Gap : 0, 0, 0);
            if (busy > 0)
            {
                Fact("Moyenne par jour", ScreenTime.Say(each.Sum() / busy), "mean"); Fact("Jour le plus long", Day.Cap(days[Array.IndexOf(each, each.Max())].ToString("dddd d", Day.French)), "top");
                double whole = shown.Sum(d => ScreenTime.Total(d)); if (only == null) Fact("Applications utilisées", used.Count.ToString(), "part"); else Fact("Part du total", whole < 1 ? "0 %" : Math.Round(100 * sum / whole) + " %", "part");
            }
            Tools(); Draw(true);
        }
        static void Lit(Button b, bool on) { if (on) b.SetResourceReference(BackgroundProperty, "FillHover"); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); }
        void Fact(string text, string value, string id)
        {
            int i = facts.ColumnDefinitions.Count; if (i > 0) { facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) }); i++; } facts.ColumnDefinitions.Add(new ColumnDefinition());
            var v = Ui.Text(value, 17, true); v.Margin = new Thickness(0, 3, 0, 0); AutomationProperties.SetAutomationId(v, "time-" + id); var c = new Border { CornerRadius = new CornerRadius(Metric.Card), Padding = new Thickness(18, 11, 14, 12), Child = Ui.Stack(Ui.Text(text, 12, false, "Fg2"), v) }; c.SetResourceReference(Border.BackgroundProperty, "Card"); Grid.SetColumn(c, i); facts.Children.Add(c);
        }
        /// <param name="move">Les barres vont de leur ancienne hauteur à la nouvelle.</param>
        void Draw(bool move)
        {
            double high = plot.ActualHeight - 34; if (high < 60) return; if (!move) for (int i = 0; i < tall.Length; i++) tall[i] = double.NaN;
            plot.Child = ScreenTime.Chart(only, week ? -1 : day, Math.Floor(high), i => { week = false; day = i; Fill(); }, tall);
        }

        bool? paused;
        void Tools()
        {
            // Le choix Jour / Semaine glisse : il n'est refait que si un clic sur un jour l'a changé.
            if (paused == !S.Times && (tools.Tag as bool?) == week) return; paused = !S.Times; tools.Tag = week;
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; if (!S.Times) line.Children.Add(Ui.Pill("Reprendre", () => Count(true), "Accent").With(b => b.Margin = new Thickness(0, 0, 10, 0)));
            line.Children.Add(new Segments(new[] { "Jour", "Semaine" }, week ? 1 : 0, i => { week = i == 1; tools.Tag = week; Fill(); }, n => (n, "time-" + n))); line.Children.Add(Ui.Bunch(Reels.Tool("\uE712", "Plus", null, More).With(b => AutomationProperties.SetAutomationId(b, "time-more"))).With(b => b.Margin = new Thickness(10, 0, 0, 0)));
            WindowChrome.SetIsHitTestVisibleInChrome(line, true); tools.Child = line;
        }
        void More() => PanelWindow.AtMouse(w =>
        {
            var s = new StackPanel { MinWidth = 220 }; s.Children.Add(Ui.Row(null, "Compter le temps par appli", () => { w.Dismiss(); Count(!S.Times); }, Ui.Tick(S.Times)));
            if (ScreenTime.Apps(ScreenTime.Week).Count > 0) { s.Children.Add(Ui.Line()); s.Children.Add(Ui.Row(null, "Tout effacer…", () => { w.Dismiss(); Erase(); })); } return Ui.AsMenu(s);
        });
        void Count(bool on) { S.Times = on; Settings.Save(); dock.SettingsChanged(); Fill(); }
        void Erase()
        {
            var both = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            both.Children.Add(Ui.Pill("Annuler", () => page.Child = main).With(b => b.Margin = new Thickness(0, 0, 8, 0))); both.Children.Add(Ui.Pill("Effacer", () => { ScreenTime.Clear(); only = null; page.Child = main; Fill(); }, "Red"));
            var ask = Ui.Stack(Ui.Text("Effacer le temps des 7 derniers jours ?", 17, true).With(t => t.HorizontalAlignment = HorizontalAlignment.Center), both); ask.VerticalAlignment = VerticalAlignment.Center; page.Child = ask; Anim.Enter(ask, 0, 14);
        }

        // ------------------------------------------------------------------ L'icône : un sablier

        public static readonly ImageSource Mark = Sign();
        static ImageSource Sign()
        {
            var g = new DrawingGroup(); g.Children.Add(new GeometryDrawing(new LinearGradientBrush(Color.FromRgb(0x8E, 0x8B, 0xFF), Color.FromRgb(0x4B, 0x3F, 0xE0), 60), null, new RectangleGeometry(new Rect(0, 0, 64, 64), 15, 15)));
            var pen = new Pen(Brushes.White, 3.2) { LineJoin = PenLineJoin.Round }; g.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M21.5,17 H42.5 V20.5 C42.5,27.5 35.2,28.6 35.2,32 C35.2,35.4 42.5,36.5 42.5,43.5 V47 H21.5 V43.5 C21.5,36.5 28.8,35.4 28.8,32 C28.8,28.6 21.5,27.5 21.5,20.5 Z")));
            foreach (var y in new[] { 12.5, 46.5 }) g.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(16.5, y, 31, 5), 2.5, 2.5)));
            g.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse("M26.4,23.6 H37.6 C36.3,26.6 33.2,27.4 32,29.8 C30.8,27.4 27.7,26.6 26.4,23.6 Z M25,46 C25,40.6 29.4,38.4 32,38.4 C34.6,38.4 39,40.6 39,46 Z"))); var i = new DrawingImage(g); i.Freeze(); return i;
        }
    }
}
