using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Docks
{
    /// <summary>Le partage avec le téléphone, façon AirDrop : un QR code à scanner, rien à installer. Ce qui arrive demande un accord dans l'île.</summary>
    static class Phone
    {
        public const string Open_ = "--telephone"; const int First = 53900, Doors = 10; const string Rule = "Docks : telephone";
        static Settings S => Settings.Current; static PhoneServer server; static readonly List<(string id, string path)> shared = new List<(string, string)>(); static readonly HashSet<string> taken = new HashSet<string>(); static Action changed;
        public static bool On => server != null;
        static string Address { get { var ip = Share.Ip; return ip == null || server == null ? null : $"http://{ip}:{server.Port}/{S.PhoneKey}/"; } }

        static string NewKey() { const string set = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"; using (var r = RandomNumberGenerator.Create()) { var b = new byte[200]; r.GetBytes(b); return new string(b.Where(x => x < 256 / set.Length * set.Length).Take(20).Select(x => set[x % set.Length]).ToArray()); } }
        static void UI(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

        /// <summary>Au lancement : reprend si c'était allumé.</summary>
        public static void Start() { if (S.Phone) Turn(true); }
        static bool Turn(bool on)
        {
            server?.Close(); server = null; if (!on) return true; if (string.IsNullOrEmpty(S.PhoneKey)) { S.PhoneKey = NewKey(); Settings.Save(); }
            string page; using (var r = new StreamReader(typeof(Phone).Assembly.GetManifestResourceStream("telephone.html"), Encoding.UTF8)) page = r.ReadToEnd();
            for (int i = 0; i < Doors && server == null; i++) try { server = new PhoneServer(First + i, S.PhoneKey, page); } catch (SocketException e) { if (i == Doors - 1) { Log.Write("Partage avec le téléphone", e); return false; } }
            server.Host = Environment.MachineName; server.Fail = Log.Write; server.Asked = o => UI(() => Island.Ask(o)); server.Ended = o => UI(() => Island.End(o));
            server.Shared = () => { lock (shared) return shared.ToList(); }; server.Picture = Small; server.Taken = id => UI(() => { taken.Add(id); changed?.Invoke(); }); return true;
        }
        static byte[] Small(string path) { try { if (!(Icons.Preview(path, 96) is BitmapSource b)) return null; var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b)); using (var m = new MemoryStream()) { png.Save(m); return m.ToArray(); } } catch (Exception e) { Log.Write("Image pour le téléphone", e); return null; } }

        // ---- Le pare-feu de Windows : une seule fois, avec l'accord de l'utilisateur ; ce programme, ces portes, et seulement le réseau de la maison
        static string Exe => typeof(App).Assembly.Location;
        static bool Allow()
        {
            if (S.PhoneDoor == Exe) return true;
            try { using (var p = Process.Start(new ProcessStartInfo(Exe, Open_) { UseShellExecute = true, Verb = "runas" })) if (!p.WaitForExit(60000) || p.ExitCode != 0) return false; }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return false; }
            S.PhoneDoor = Exe; Settings.Save(); return true;
        }
        /// <summary>Le côté administrateur : un court passage de Docks.exe, qui ne fait que ça.</summary>
        public static int Admin()
        {
            int Net(string args) { using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall " + args) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; } }
            try { Net($"delete rule name=\"{Rule}\""); return Net($"add rule name=\"{Rule}\" dir=in action=allow protocol=TCP localport={First}-{First + Doors - 1} remoteip=localsubnet profile=any program=\"{Exe}\""); } catch (Exception e) { Log.Write("Pare-feu", e); return 1; }
        }

        /// <summary>Propose des fichiers au téléphone, et montre la page.</summary>
        public static void Send(IEnumerable<string> paths) { Add(paths); DockWindow.Here.ShowPhone(); }
        static void Add(IEnumerable<string> paths) { lock (shared) foreach (var p in paths.Where(File.Exists)) { shared.RemoveAll(x => string.Equals(x.path, p, StringComparison.OrdinalIgnoreCase)); shared.Insert(0, (Guid.NewGuid().ToString("N").Substring(0, 12), p)); } changed?.Invoke(); }

        // ------------------------------------------------------------------ La page du panneau

        public static UIElement Page(PanelWindow w)
        {
            const double Wide = 290; var root = new StackPanel { Width = Wide, Background = Brushes.Transparent, AllowDrop = true }; bool busy = false; Draw(); Action mine = Draw; changed = mine; w.Leaves += () => { if (changed == mine) changed = null; };
            root.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }; root.Drop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) { e.Handled = true; Add(f); } }; return root;

            async void Set(bool on) { if (busy) return; busy = true; try { bool ok = !on || await Task.Run((Func<bool>)Allow) && Turn(true); if (!on) Turn(false); if (ok) { S.Phone = on; Settings.Save(); } } catch (Exception e) { Log.Write("Partage avec le téléphone", e); } busy = false; Draw(); }
            void Draw()
            {
                root.Children.Clear(); root.Children.Add(Ui.Title("Téléphone")); var url = Address;
                if (!On)
                {
                    var g = Ui.Glyph("\uE8EA", 62, "Fg2"); g.Margin = new Thickness(0, 26, 0, 24); root.Children.Add(g); root.Children.Add(Ui.Pill("Activer le partage", () => Set(true), "Accent").With(b => { b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 0, 0, 14); AutomationProperties.SetAutomationId(b, "phone-on"); }));
                    return;
                }
                if (url == null) root.Children.Add(Ui.Text("Pas de réseau", 13, false, "Fg2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 30, 0, 30); }));
                else root.Children.Add(new Border { Width = 212, Height = 212, CornerRadius = new CornerRadius(Metric.Tile), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 12), Child = new Code(Qr.Make(url)) { Width = 180, Height = 180 } }.With(b => { AutomationProperties.SetName(b, "QR code"); }));
                List<(string id, string path)> all; lock (shared) all = shared.ToList();
                if (all.Count > 0)
                {
                    var list = new StackPanel(); foreach (var f in all) { var x = f; var i = new Image { Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0) }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Show(i, x.path); var d = new DockPanel { Margin = new Thickness(8, 4, 4, 4) }; var less = Ui.Cross("Retirer " + Path.GetFileName(x.path), () => { lock (shared) shared.RemoveAll(y => y.id == x.id); Draw(); }); less.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(less, System.Windows.Controls.Dock.Right); d.Children.Add(i); d.Children.Add(less); d.Children.Add(Ui.Stack(Ui.Text(Path.GetFileName(x.path)).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; AutomationProperties.SetAutomationId(t, "phone-file"); }), taken.Contains(x.id) ? Ui.Text("Pris", 11, false, "Fg2") : null).With(s => { s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(0, 0, 8, 0); })); list.Children.Add(d); }
                    var card = new Border { CornerRadius = new CornerRadius(Metric.Card), Child = new ScrollViewer { MaxHeight = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list }, Padding = new Thickness(4), Margin = new Thickness(0, 0, 0, 8) }; card.SetResourceReference(Border.BackgroundProperty, "Card"); root.Children.Add(card);
                }
                root.Children.Add(Ui.Row("\uE898", "Donner des fichiers…", () => { w.Dismiss(); var d = new Microsoft.Win32.OpenFileDialog { Title = "Donner au téléphone", Multiselect = true }; if (d.ShowDialog(DockWindow.Here) == true) Send(d.FileNames); }).With(r => AutomationProperties.SetAutomationId(r, "phone-give")));
                root.Children.Add(Ui.Row("\uE72C", "Changer le code", () => { S.PhoneKey = NewKey(); Settings.Save(); Turn(true); Draw(); }).With(r => AutomationProperties.SetAutomationId(r, "phone-new")));
                root.Children.Add(Ui.Row("\uE711", "Arrêter le partage", () => Set(false)).With(r => AutomationProperties.SetAutomationId(r, "phone-off")));
            }
            async void Show(Image i, string path) { try { i.Source = await Task.Run(() => Icons.Preview(path, 64)); } catch (Exception e) { Log.Write("Fichier pour le téléphone", e); } }
        }

        /// <summary>Le QR code dessiné sans trou entre ses cases.</summary>
        class Code : FrameworkElement
        {
            readonly Geometry all; readonly int n;
            public Code(bool[,] g) { n = g.GetLength(0); var s = new StreamGeometry { FillRule = FillRule.Nonzero }; using (var c = s.Open()) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (!g[x, y]) continue; int to = x; while (to + 1 < n && g[to + 1, y]) to++; c.BeginFigure(new Point(x, y), true, true); c.LineTo(new Point(to + 1, y), false, false); c.LineTo(new Point(to + 1, y + 1), false, false); c.LineTo(new Point(x, y + 1), false, false); x = to; } s.Freeze(); all = s; }
            protected override void OnRender(DrawingContext d) { double k = ActualWidth / n; d.PushTransform(new ScaleTransform(k, k)); d.DrawGeometry(Brushes.Black, null, all); d.Pop(); }
        }
    }
}
