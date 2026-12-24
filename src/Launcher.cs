using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Le menu Démarrer façon « Apps » de macOS : la recherche en haut, toutes les applications en grille, la session et l'arrêt en bas.</summary>
    static class Launcher
    {
        const int Column = 104, Across = 7, First = 42;

        public static UIElement Panel(PanelWindow w, DockWindow dock) => Search.Panel(w, dock, Column * Across + 24 /*barre de défilement*/, (rows, box) => Home(w, dock, rows, box));

        static UIElement Home(PanelWindow w, DockWindow dock, StackPanel rows, TextBox box)
        {
            double high = Math.Max(200, Math.Min(480, w.MaxHeight - 160)); var grid = new WrapPanel { ItemWidth = Column }; var cells = new List<(Button b, AppInfo a)>(); int at = -1; bool gone = false; w.Leaves += () => gone = true;
            ScrollViewer Roll(UIElement e) => new ScrollViewer { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            var home = Roll(grid); var found = Roll(rows); found.Visibility = Visibility.Collapsed; var both = new Grid { Height = high }; both.Children.Add(home); both.Children.Add(found);

            box.TextChanged += (s, e) => { bool look = box.Text.Trim() != ""; home.Visibility = look ? Visibility.Collapsed : Visibility.Visible; found.Visibility = look ? Visibility.Visible : Visibility.Collapsed; if (look) Mark(-1); };
            box.PreviewKeyDown += (s, e) =>
            {
                if (box.Text.Trim() != "" || cells.Count == 0) return;
                if (e.Key == Key.Enter) { if (at >= 0) { e.Handled = true; Run(cells[at].a); } return; }
                int d = e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : e.Key == Key.Down ? Across : e.Key == Key.Up ? -Across : 0; if (d == 0) return;
                e.Handled = true; Mark(at < 0 ? 0 : Math.Max(0, Math.Min(cells.Count - 1, at + d)));
            };
            Load(); return Ui.Stack(Ui.Line(), both, Ui.Line(), Foot());

            void Run(AppInfo a) { w.Dismiss(); Usage.Opened(a); Task.Run(() => Shell.Open(a.Path)); }
            void Mark(int i)
            {
                if (at >= 0 && at < cells.Count) { cells[at].b.ClearValue(Control.BackgroundProperty); AutomationProperties.SetItemStatus(cells[at].b, ""); }
                at = i; if (i < 0) return; cells[i].b.SetResourceReference(Control.BackgroundProperty, "Fill"); AutomationProperties.SetItemStatus(cells[i].b, "choisi"); cells[i].b.BringIntoView();
            }
            async void Load()
            {
                try
                {
                    var all = await Apps.All(); var pics = new List<(Image i, AppInfo a)>();
                    foreach (var a in all)
                    {
                        if (gone) return; if (cells.Count == First) { Anim.Cascade(grid, 0, 14); await Dispatcher.Yield(DispatcherPriority.Background); } // la première page d'abord, le reste sans la retenir
                        var i = new Image { Width = 52, Height = 52, Margin = new Thickness(0, 0, 0, 7) }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); pics.Add((i, a));
                        var t = Ui.Text(a.Name, 12); t.TextAlignment = TextAlignment.Center; var b = new Button { Content = Ui.Stack(i, t), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(5, 10, 5, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false };
                        AutomationProperties.SetName(b, a.Name); AutomationProperties.SetAutomationId(b, "start-app"); b.Click += (s, e) => Run(a); b.MouseRightButtonUp += (s, e) => { e.Handled = true; Choices(a); }; cells.Add((b, a)); grid.Children.Add(b);
                    }
                    if (cells.Count <= First) Anim.Cascade(grid, 0, 14);
                    foreach (var (i, a) in pics) { if (gone) return; i.Source = await Task.Run(() => Icons.Get(a.Path, 128)); }
                }
                catch (Exception e) { Log.Write("Menu Démarrer", e); }
            }
            void Back() => w.Navigate(x => Panel(x, dock));
            void Under(string from, Func<PanelWindow, UIElement> page) => w.Navigate(x => ControlCenter.Page(x, from, Back, y => ((FrameworkElement)page(y)).With(p => { p.Width = 330; p.HorizontalAlignment = HorizontalAlignment.Left; })));
            void Choices(AppInfo a) => Under("Applications", x =>
            {
                var pin = Settings.Current.MainPins?.FirstOrDefault(f => string.Equals(f.Path, a.Path, StringComparison.OrdinalIgnoreCase)); bool side = a.Pinned;
                return Ui.Stack(Ui.Title(a.Name), Ui.Row("\uE8A7", "Ouvrir", () => Run(a)), a.Exe == null || a.Exe.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) ? null : Ui.Row("\uE7EF", "Ouvrir en administrateur", () => { w.Dismiss(); Task.Run(() => Shell.Admin(a.Exe)); }), Ui.Line(),
                    Ui.Row(pin == null ? "\uE718" : "\uE77A", pin == null ? "Garder dans le dock du bas" : "Retirer du dock du bas", () => { if (pin == null) MainDocks.Pin(a.ToFavorite()); else MainDocks.Unpin(pin); Back(); }),
                    Ui.Row(side ? "\uE77A" : "\uE718", side ? "Retirer du dock de droite" : "Garder dans le dock de droite", () => { if (side) dock.RemoveFavorite(a.Path); else dock.AddFavorite(a.ToFavorite()); Back(); }), Ui.Line(),
                    Ui.Row("\uE74D", "Désinstaller…", () => { w.Dismiss(); Shell.Open("ms-settings:appsfeatures"); }));
            });
            UIElement Foot()
            {
                var who = Environment.UserName; var dot = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 10, 0), Child = Ui.Text(who.Substring(0, 1).ToUpper(), 13, true).With(t => { t.Foreground = Brushes.White; t.HorizontalAlignment = HorizontalAlignment.Center; }) }; dot.SetResourceReference(Border.BackgroundProperty, "Accent");
                var me = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, Ui.Text(who) } }, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(me, "Mon compte"); me.Click += (s, e) => { w.Dismiss(); Shell.Open("ms-settings:yourinfo"); };
                var off = Ui.Icon("\uE7E8", "Veille et arrêt", () => Under("Applications", x => Panels.PowerMenu(x, dock.Handle)), 17); AutomationProperties.SetAutomationId(off, "start-power"); var set = Ui.Icon("\uE713", "Paramètres de Windows", () => { w.Dismiss(); Shell.Open("ms-settings:"); }, 17);
                DockPanel.SetDock(off, Dock.Right); DockPanel.SetDock(set, Dock.Right); return new DockPanel { Children = { off, set, me } };
            }
        }
    }
}
