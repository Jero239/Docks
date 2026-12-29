using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Docks
{
    /// <summary>La recherche au milieu de l'écran : une application, un fichier, un calcul, une conversion, une commande, un réglage du dock ou de Windows, ce qui a été copié, ou le web.</summary>
    static class Search
    {
        static readonly string[] kinds = { "Tout", "Applis", "Fichiers", "Actions", "Web" };
        class Hit { public string Title, Sub, Glyph, Short; public Func<ImageSource> Icon; public Action Run; public string Id; public bool Sum => Id == "find-sum" || Id == "find-unit"; }

        /// <param name="below">Ce qui va sous la zone de saisie, autour des résultats et de leurs genres ; seulement eux si absent.</param>
        public static UIElement Panel(PanelWindow w, DockWindow dock, double wide = 616, Func<StackPanel, TextBox, FrameworkElement, UIElement> below = null)
        {
            var root = new StackPanel { Width = wide }; var rows = new StackPanel(); List<Hit> now = new List<Hit>(); int at = 0, turn = 0, kind = 0; string whole = null; Hit shown = null;
            var box = new TextBox { FontSize = 22, Height = 40, BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = null }; box.SetResourceReference(Control.ForegroundProperty, "Fg"); box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg");
            AutomationProperties.SetName(box, "Rechercher"); AutomationProperties.SetAutomationId(box, "find");
            var hint = Ui.Text("Rechercher", 22, false, "Fg2"); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 1); var field = new Grid(); field.Children.Add(hint); field.Children.Add(box);
            // La suite, en gris derrière ce qui est écrit : le nom entier du résultat choisi et ce qu'Entrée va faire. La flèche droite l'écrit.
            var typed = new System.Windows.Documents.Run { Foreground = Brushes.Transparent }; var rest = new System.Windows.Documents.Run(); var ghost = Ui.Text("", 22, false, "Fg2"); ghost.Inlines.Clear(); ghost.Inlines.Add(typed); ghost.Inlines.Add(rest); ghost.IsHitTestVisible = false; ghost.Opacity = .7; ghost.TextTrimming = TextTrimming.CharacterEllipsis; ghost.Margin = hint.Margin; ghost.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetAutomationId(ghost, "find-ghost"); field.Children.Insert(0, ghost);
            var mark = new Border { Width = 30, Height = 30, Margin = new Thickness(12, 0, 6, 0) };
            var top = new DockPanel(); DockPanel.SetDock(mark, System.Windows.Controls.Dock.Right); top.Children.Add(Ui.Glyph("\uE721", 20, "Fg2").With(g => g.Margin = new Thickness(8, 0, 12, 0))); top.Children.Add(mark); top.Children.Add(field); root.Children.Add(top);
            Task<List<AppInfo>> apps = Apps.All(); var usage = Usage.Read(); _ = Apps.All(true); // la prochaine recherche verra les applications installées depuis

            // Les genres de résultats, quand on cherche. Tab passe au suivant.
            Segments bar = null; bar = new Segments(kinds, 0, i => { kind = i; Look(); }, n => (n, "find-in-" + n), 12) { Margin = new Thickness(6, 8, 6, 8) }; bar.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => box.Focus()), true); bar.Visibility = Visibility.Collapsed;
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; bar.Visibility = box.Text.Trim() == "" ? Visibility.Collapsed : Visibility.Visible; Follow(false); Look(); };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && now.Count > 0) { e.Handled = true; Go(now[at]); }
                else if (e.Key == Key.Tab && bar.IsVisible) { e.Handled = true; bar.Take((kind + (Keyboard.Modifiers == ModifierKeys.Shift ? kinds.Length - 1 : 1)) % kinds.Length); }
                else if (e.Key == Key.Right && whole != null && box.SelectionLength == 0 && box.CaretIndex == box.Text.Length && whole != box.Text) { e.Handled = true; box.Text = whole; box.CaretIndex = whole.Length; }
                else if ((e.Key == Key.Down || e.Key == Key.Up) && now.Count > 0) { e.Handled = true; at = (at + (e.Key == Key.Down ? 1 : now.Count - 1)) % now.Count; Mark(); }
            };
            box.Loaded += (s, e) => box.Focus(); root.Children.Add(below?.Invoke(rows, box, bar) ?? Ui.Stack(bar, rows)); return root;

            void Go(Hit h) { w.Dismiss(); h.Run(); }
            void Mark() { int i = 0; foreach (var b in rows.Children.OfType<Button>()) { if (i == at) b.SetResourceReference(Control.BackgroundProperty, "Fill"); else b.Background = Brushes.Transparent; AutomationProperties.SetItemStatus(b, i == at ? "choisi" : ""); i++; } Follow(true); }
            // Tant que les nouveaux résultats n'y sont pas, la suite ne reste que si elle convient encore.
            void Follow(bool fresh)
            {
                var h = now.Count > 0 && box.Text.Trim() != "" ? now[at] : null; var raw = box.Text; bool goes = h != null && !h.Sum && h.Title.Length >= raw.Length && Starts(h.Title, raw);
                whole = goes ? h.Title : null; if (!goes && !fresh || box.ExtentWidth > box.ViewportWidth && box.ViewportWidth > 0) h = null;
                string verb = h?.Id == "find-clip" ? "Coller" : h?.Id == "find-do" ? "Lancer" : "Ouvrir"; typed.Text = raw; rest.Text = h == null ? "" : h.Sum ? " " + h.Title : h.Id == "find-web" ? "  —  " + h.Short : goes ? h.Title.Substring(raw.Length) + "  —  " + verb : "  —  " + h.Title; AutomationProperties.SetName(ghost, h == null ? "" : raw + rest.Text);
                if (h == null || shown == null || h.Title != shown.Title || h.Id != shown.Id) { mark.Child = h == null ? null : Picture(h); shown = h; }
            }
            FrameworkElement Picture(Hit h)
            {
                if (h.Glyph != null) return Ui.Glyph(h.Glyph, 18, "Accent").With(g => { g.Width = 30; g.TextAlignment = TextAlignment.Center; g.VerticalAlignment = VerticalAlignment.Center; });
                var i = new Image { Width = 30, Height = 30 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Show(i, h.Icon, h.Id == "find-app"); return i;
            }
            async void Look()
            {
                int me = ++turn; var text = box.Text.Trim(); if (text == "") { at = 0; Fill(new List<Hit>()); return; }
                var first = new List<Hit>(); var sum = Calc.Solve(text);
                if (sum != null) first.Add(new Hit { Id = "find-sum", Title = "= " + sum, Sub = text, Glyph = "\uE8EF", Run = () => dock.CopyNumber(sum) });
                var made = Units.Solve(text, out bool money); if (made is var (n, unit, from)) first.Add(new Hit { Id = "find-unit", Title = "= " + n + " " + unit, Sub = from + (money ? $"  ·  taux du {Rates.Day.ToString("d MMMM", Day.French)}" : ""), Glyph = "\uE8AB", Run = () => dock.CopyNumber(n) });
                if (money) Paid(me);
                var orders = Orders.Find(text, dock); var all = await apps; var used = await usage; var (sure, maybe) = await orders; if (me != turn) return;
                Hit Do(Order o) => new Hit { Id = "find-do", Title = o.Title, Glyph = o.Glyph, Run = o.Run }; first.AddRange(sure.Select(Do));
                foreach (var a in all.Select(a => (a, r: Rank(a.Name, text))).Where(x => x.r < 9).OrderBy(x => x.r > 2).ThenByDescending(x => Math.Round(used(x.a))).ThenBy(x => x.r).ThenBy(x => x.a.Name.Length).Take(kind == 1 ? 10 : 5)) // les plus utilisées d'abord
                    first.Add(new Hit { Id = "find-app", Title = a.a.Name, Sub = "Application", Icon = () => Icons.Get(a.a.Path, 64), Run = () => { Usage.Opened(a.a); Task.Run(() => Shell.Open(a.a.Path)); } });
                first.AddRange(maybe.Select(Do));
                first.AddRange(Place.Find(Place.Docks, text, 3).Select(p => new Hit { Id = "find-set", Title = p.Name, Sub = p.Part == p.Name ? "Réglages du dock" : "Réglages du dock › " + p.Part, Glyph = p.Glyph, Run = () => Prefs.Point(dock, p.To, p.Label) }));
                first.AddRange(Place.Find(Place.Windows, text, 3).Select(p => new Hit { Id = "find-win", Title = p.Name, Sub = "Réglages de Windows", Glyph = p.Glyph, Run = () => Shell.Open(p.To) }));
                if (text.Length > 2) first.AddRange(Clips.All.Where(c => c.Kind == 't' && Words(text).All(m => Has(c.Text, m))).Take(2).Select(c => new Hit { Id = "find-clip", Title = Around(c.Text, Words(text)[0]), Sub = "Copié", Glyph = "\uE77F", Run = () => dock.Paste(c) }));
                Hit Web(string where, string sign, string url) => new Hit { Id = "find-web", Title = $"Chercher « {text} » sur {where}", Short = "Chercher sur " + where, Glyph = sign, Run = () => Shell.Open(url + Uri.EscapeDataString(text)) };
                var web = new List<Hit> { Web("le web", "\uE774", "https://www.google.com/search?q=") }; if (kind == 4) { web.Add(Web("YouTube", "\uE714", "https://www.youtube.com/results?search_query=")); web.Add(Web("Google Images", "\uE8B9", "https://www.google.com/search?udm=2&q=")); web.Add(Web("Google Maps", "\uE707", "https://www.google.com/maps/search/")); web.Add(Web("Wikipédia", "\uE82D", "https://fr.wikipedia.org/w/index.php?search=")); }
                first.RemoveAll(h => kind != 0 && kind != (h.Id == "find-app" ? 1 : 3)); if (kind != 0 && kind != 4) web.Clear();
                // Les fichiers déjà trouvés pour les lettres d'avant restent s'ils conviennent encore : la liste ne saute pas à chaque lettre.
                var kept = now.Where(h => (kind == 0 || kind == 2) && h.Id == "find-file" && Words(text).All(m => Has(h.Title, m))).ToList(); at = 0; Fill(first.Concat(kept).Concat(web).ToList());
                await Task.Delay(120); if (me != turn || text.Length < 2 || kind != 0 && kind != 2) return;
                var files = await Task.Run(() => Files.Find(text, () => me != turn, kind == 2 ? 12 : 6)); if (me != turn) return;
                Fill(first.Concat(files.Select(p => new Hit { Id = "find-file", Title = Path.GetFileName(p), Sub = Short(Path.GetDirectoryName(p)), Icon = () => Icons.Preview(p, 64), Run = () => dock.OpenFile(p) })).Concat(web).ToList());
            }
            // Les taux de change arrivent un instant après.
            async void Paid(int me) { if (await Rates.Refresh() && me == turn) Look(); }
            void Fill(List<Hit> l)
            {
                bool first = now.Count == 0; now = l; at = Math.Min(at, Math.Max(0, l.Count - 1)); rows.Children.Clear(); if (l.Count == 0 && kind != 0 && box.Text.Trim() != "") rows.Children.Add(Ui.Text("Aucun résultat", 13, false, "Fg2").With(t => t.Margin = new Thickness(12, 8, 12, 12)));
                foreach (var h in l)
                {
                    var d = new DockPanel(); var pic = Picture(h); pic.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(pic);
                    d.Children.Add(Ui.Stack(Ui.Text(h.Title, h.Sum ? 17 : 13, h.Sum), string.IsNullOrEmpty(h.Sub) ? null : Ui.Text(h.Sub, 11, false, "Fg2")).With(s => s.VerticalAlignment = VerticalAlignment.Center));
                    var b = new Button { Content = d, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(8, 5, 10, 5), MinHeight = 42, Focusable = false }; AutomationProperties.SetName(b, h.Title); AutomationProperties.SetAutomationId(b, h.Id); b.Click += (s, e) => Go(h); rows.Children.Add(b);
                }
                Mark(); if (first) Anim.Cascade(rows, 0, -8);
            }
            async void Show(Image i, Func<ImageSource> icon, bool app) { try { if (app) await Tint.Into(i, Task.Run(icon), 64); else i.Source = await Task.Run(icon); } catch (Exception e) { Log.Write("Icône d'un résultat", e); } }
        }

        static readonly CompareInfo compare = CultureInfo.GetCultureInfo("fr-FR").CompareInfo; const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        public static bool Has(string name, string word) => compare.IndexOf(name, word, Loose) >= 0;
        public static bool Starts(string name, string word) => compare.IsPrefix(name, word, Loose);
        /// <summary>Les mots d'un nom, et ceux à trait d'union aussi d'un bloc : « wifi » trouve « Wi-Fi ».</summary>
        public static IEnumerable<string> Parts(string name) => name.Split(' ', '-', '\'', '(', ')', ',').Concat(name.Split(' ').Where(m => m.Contains("-")).Select(m => m.Replace("-", ""))).Where(m => m != "");
        /// <summary>Une ligne de ce texte, celle où ce mot se trouve.</summary>
        static string Around(string text, string word) { var l = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != ""); var s = l.FirstOrDefault(x => Has(x, word)) ?? l.FirstOrDefault() ?? ""; int i = Math.Max(0, compare.IndexOf(s, word, Loose) - 30); s = (i > 0 ? "…" : "") + s.Substring(i); return s.Length > 90 ? s.Substring(0, 90) + "…" : s; }
        public static string[] Words(string t) => t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        /// <summary>0 : même nom ; 1 : commence pareil ; 2 : un des mots commence pareil ; 3 : contient ; 9 : rien à voir.</summary>
        static int Rank(string name, string text)
        {
            if (compare.Compare(name, text, Loose) == 0) return 0; if (compare.IsPrefix(name, text, Loose)) return 1;
            if (name.Split(' ', '-', '_', '.').Any(m => compare.IsPrefix(m, text, Loose))) return 2; return Words(text).All(m => Has(name, m)) ? 3 : 9;
        }
        static string Short(string dir)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); if (dir != null && dir.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase)) dir = dir.Substring(home.Length + 1); return dir?.Replace("\\", " › ");
        }
    }

    /// <summary>Cherche des fichiers par leur nom : dans l'index de Windows, sinon directement dans les dossiers de l'utilisateur.</summary>
    static class Files
    {
        static bool told;

        public static List<string> Find(string text, Func<bool> stale, int most = 6)
        {
            var words = Search.Words(text); List<string> l = null;
            try { l = Index(words, most); } catch (Exception e) { if (!told) { told = true; Log.Write("Index de Windows indisponible, recherche directe", e); } }
            if (l == null || l.Count == 0) l = Walk(words, stale, most);
            return l;
        }

        static List<string> Index(string[] words, int most)
        {
            // Entre guillemets, seuls ces caractères gêneraient ; un mot fait uniquement de signes ne se cherche pas dans l'index.
            var clean = words.Select(m => m.Replace("\"", "").Replace("'", "''")).ToList(); if (clean.Any(m => !m.Any(char.IsLetterOrDigit))) return null;
            using (var c = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'"))
            {
                c.Open(); var q = new OleDbCommand("SELECT TOP 40 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND " + string.Join(" AND ", clean.Select(m => $"CONTAINS(System.FileName, '\"{m}*\"')")) + " ORDER BY System.DateModified DESC", c) { CommandTimeout = 4 };
                var l = new List<string>(); using (var r = q.ExecuteReader()) while (r.Read()) if (r[0] is string p && !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && (File.Exists(p) || Directory.Exists(p))) l.Add(p);
                return l.Distinct(StringComparer.OrdinalIgnoreCase).Take(most).ToList();
            }
        }

        static List<string> Walk(string[] words, Func<bool> stale, int most)
        {
            var S = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic }.Select(Environment.GetFolderPath).ToList();
            S.Insert(1, DockWindow.Downloads); var next = new Queue<string>(S.Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.OrdinalIgnoreCase)); var found = new List<FileSystemInfo>(); var t = Stopwatch.StartNew();
            while (next.Count > 0 && found.Count < 40 && t.ElapsedMilliseconds < 1500 && !stale())
                try
                {
                    foreach (var f in new DirectoryInfo(next.Dequeue()).EnumerateFileSystemInfos())
                    {
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        if (words.All(m => Search.Has(f.Name, m)) && !f.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) found.Add(f);
                        if ((f.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory && f.Name != "node_modules") next.Enqueue(f.FullName);
                    }
                }
                catch (Exception) { } // dossier interdit ou disparu
            return found.OrderByDescending(f => f.LastWriteTime).Select(f => f.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Take(most).ToList();
        }
    }

    /// <summary>Petite calculatrice : + − × ÷ ^, parenthèses, pourcentages (« 80 - 15% », « 15% de 80 »).</summary>
    static class Calc
    {
        /// <summary>Le résultat, ou null si ce n'est pas un calcul.</summary>
        public static string Solve(string text)
        {
            var s = text.Trim().TrimEnd('=').ToLowerInvariant().Replace("\u00a0", "").Replace("\u202f", "").Replace("%de", "% de").Replace("% de ", "% * ").Replace(" ", "").Replace('×', '*').Replace('x', '*').Replace('÷', '/').Replace(':', '/').Replace('−', '-').Replace(',', '.').Replace("²", "^2").Replace("³", "^3");
            if (s.Length < 3 && !s.EndsWith("%") || !s.Any(char.IsDigit) || s.Any(c => !"0123456789.+-*/^%()".Contains(c)) || !s.Skip(1).Any(c => "+-*/^%".Contains(c))) return null;
            try { int i = 0; bool pct = false; double v = Sum(s, ref i, ref pct); if (i != s.Length || double.IsNaN(v) || double.IsInfinity(v)) return null; return Text(v); }
            catch (FormatException) { return null; }
        }
        public static string Text(double v)
        {
            double a = Math.Abs(v); if (a >= 1e15 || a > 0 && a < 1e-9) return v.ToString("0.######E+0", CultureInfo.GetCultureInfo("fr-FR"));
            return Math.Round((decimal)v, 10).ToString("#,0.##########", new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = " ", NegativeSign = "-" });
        }
        static char At(string s, int i) => i < s.Length ? s[i] : '\0';
        static double Sum(string s, ref int i, ref bool pct)
        {
            double v = Product(s, ref i, ref pct);
            while (At(s, i) == '+' || At(s, i) == '-') { int sign = s[i++] == '+' ? 1 : -1; bool part = false; double b = Product(s, ref i, ref part); v += sign * (part ? v * b : b); pct = false; } // 200 + 10% = 220
            return v;
        }
        /// <param name="pct">Vrai si ce n'est qu'un pourcentage, comme « 10% ».</param>
        static double Product(string s, ref int i, ref bool pct)
        {
            double v = Signed(s, ref i, ref pct);
            while (At(s, i) == '*' || At(s, i) == '/' || At(s, i) == '(') { bool div = At(s, i) == '/'; if (s[i] != '(') i++; bool _ = false; double b = Signed(s, ref i, ref _); v = div ? v / b : v * b; pct = false; }
            return v;
        }
        static double Signed(string s, ref int i, ref bool pct) { if (At(s, i) == '-') { i++; return -Signed(s, ref i, ref pct); } if (At(s, i) == '+') { i++; return Signed(s, ref i, ref pct); } return Power(s, ref i, ref pct); }
        static double Power(string s, ref int i, ref bool pct)
        {
            double v; pct = false;
            if (At(s, i) == '(') { i++; bool _ = false; v = Sum(s, ref i, ref _); if (At(s, i) != ')') throw new FormatException(); i++; }
            else { int from = i; while (char.IsDigit(At(s, i)) || At(s, i) == '.') i++; v = double.Parse(s.Substring(from, i - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture); }
            while (At(s, i) == '%') { i++; v /= 100; pct = true; }
            if (At(s, i) == '^') { i++; bool _ = false; v = Math.Pow(v, Signed(s, ref i, ref _)); pct = false; }
            return v;
        }
    }
}
