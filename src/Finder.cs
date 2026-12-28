using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Docks
{
    /// <summary>Un fichier ou un dossier de la liste.</summary>
    class Entry
    {
        public string Path, Name, From /*d'où il vient, dans la corbeille*/; public bool Dir, Plain; public long Size; public DateTime When;
        public Entry(FileSystemInfo f)
        {
            Path = f.FullName; Dir = (f.Attributes & FileAttributes.Directory) != 0; Name = Dir && (f.Attributes & FileAttributes.ReadOnly) != 0 ? Finder.Called(f.FullName) : f.Name; When = f.LastWriteTime; Size = f is FileInfo i ? i.Length : -1;
            Plain = Dir && (f.Attributes & (FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.ReparsePoint)) == 0; // Windows ne lit une icône à part que dans les dossiers marqués ainsi
        }
        public bool Like(Entry e) => Path == e.Path && Name == e.Name && When == e.When && Size == e.Size && Dir == e.Dir && Plain == e.Plain;
        public string Kind => Dir ? "Dossier" : System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
        public string Weight => Dir ? "" : Size < 1000 ? Size + " o" : Size < 1e6 ? (Size / 1e3).ToString("0") + " Ko" : Size < 1e9 ? (Size / 1e6).ToString("0.#") + " Mo" : (Size / 1e9).ToString("0.##") + " Go";
    }

    /// <summary>Les dossiers, comme dans le Finder du Mac : les lieux à gauche, les fichiers en grand à droite, dans le verre du dock.</summary>
    class Finder : Pane
    {
        static Settings S => Settings.Current; static readonly List<Finder> open = new List<Finder>(); static string last;
        /// <summary>Les fenêtres ouvertes, pour les docks du bas et la vue des fenêtres.</summary>
        static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        /// <summary>Ouvre ce dossier, ou ramène la fenêtre qui le montre déjà.</summary>
        /// <param name="unzip">Le fichier est une archive : elle est dépliée là où elle est.</param>
        public static void Open(DockWindow dock, string dir, string choose = null, bool unzip = false)
        {
            dir = Clean(dir); var f = open.FirstOrDefault(x => Same(x.here, dir)); if (f != null) { f.Come(); if (choose != null) f.Go(dir, choose); }
            else f = New(dock, dir, choose); if (unzip) f.Unzip(choose);
        }
        static Finder New(DockWindow dock, string dir, string choose = null)
        {
            var f = new Finder(dock); open.Add(f); f.Go(dir, choose); System.Windows.Forms.Screen at = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position); f.Appear(1040, 680, (open.Count - 1) % 8 * 28, at); mine[f.Handle] = true; f.field.Focus(); return f;
        }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, bool> mine = new System.Collections.Concurrent.ConcurrentDictionary<IntPtr, bool>();
        /// <summary>Une de ses fenêtres : les docks les rangent ensemble, dans sa case.</summary>
        public static bool Owns(IntPtr h) => mine.ContainsKey(h);
        /// <summary>Win + E : la fenêtre déjà ouverte revient devant ; si elle y est, une autre s'ouvre.</summary>
        /// <param name="more">Toujours une fenêtre de plus.</param>
        public static void Call(DockWindow dock, bool more = false)
        {
            var front = Native.GetForegroundWindow(); var f = open.LastOrDefault(); if (!more && f != null && !open.Any(x => x.Handle == front)) { f.Come(); return; }
            New(dock, last != null && Directory.Exists(last) ? last : Home);
        }
        static string Clean(string d) { if (Same(d, Bin.Path)) return Bin.Path; try { d = Path.GetFullPath(d); } catch (Exception) { return Home; } return d.Length > 3 ? d.TrimEnd('\\') : d; }
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        protected override bool Full { get => S.FilesFull; set => S.FilesFull = value; }

        // ---- Ce qui est montré
        string here; bool Binned => here == Bin.Path; List<Entry> all = new List<Entry>(), seen = new List<Entry>(); readonly List<string> past = new List<string>(), next = new List<string>(); int turn, hunt; bool hunting; List<Entry> far = new List<Entry>();
        // ---- Ce qui est choisi : des chemins, pour que le choix survive à une relecture
        readonly HashSet<string> picked = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int at = -1, from = -1; static HashSet<string> cut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        readonly StackPanel places = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }, crumbs = new StackPanel { Orientation = Orientation.Horizontal }; readonly TextBlock title = Ui.Text("", 15, true), count = Ui.Text("", 12, false, "Fg2"), note = Ui.Text("", 15, false, "Fg2");
        readonly TextBox search = new TextBox { Style = (Style)Application.Current.Resources["Field"], Width = 190 }; readonly Button back, forth, look, fresh, clear;
        readonly ScrollViewer view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; readonly Canvas field = new Canvas { Background = Brushes.Transparent, Focusable = true, FocusVisualStyle = null, AllowDrop = true, ClipToBounds = true };
        readonly Dictionary<int, Cell> cells = new Dictionary<int, Cell>(); readonly Grid heads = new Grid { Height = 28, Margin = new Thickness(Pad + 8, 0, Pad + 24, 0) };
        FileSystemWatcher watch; readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }, find = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        Finder(DockWindow dock) : base(dock, "Finder", "files", "files-", 214)
        {
            MinWidth = 720; MinHeight = 380; Icon = AppIcon.Of("fichiers");
            Button Tool(string glyph, string name, string id, Action click) { var b = Ui.Icon(glyph, name, click, 14); b.Focusable = false; b.ToolTip = name; AutomationProperties.SetAutomationId(b, "files-" + id); WindowChrome.SetIsHitTestVisibleInChrome(b, true); return b; }
            var side = new Border { Padding = new Thickness(0, 38, 0, 0), Child = new ScrollViewer { Content = places, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };

            back = Tool("\uE76B", "Précédent", "back", () => Step(past, next)); forth = Tool("\uE76C", "Suivant", "next", () => Step(next, past)); look = Tool("\uE8FD", "Liste", "view", () => { S.FilesList = !S.FilesList; Settings.Save(); foreach (var f in open) f.Looks(); });
            var hint = Ui.Text("Rechercher", 13, false, "Fg2"); hint.IsHitTestVisible = false; hint.Margin = new Thickness(12, 0, 0, 0); var ask = new Grid { Margin = new Thickness(10, 0, 0, 0) }; ask.Children.Add(search); ask.Children.Add(hint); AutomationProperties.SetName(search, "Rechercher dans ce dossier"); AutomationProperties.SetAutomationId(search, "files-find"); WindowChrome.SetIsHitTestVisibleInChrome(ask, true);
            var bar = new DockPanel { Height = 48, Margin = new Thickness(14, 4, 14, 0) }; bar.Children.Add(Ui.Bunch(back, forth));
            foreach (var b in new UIElement[] { ask, Ui.Bunch(look, fresh = Tool("\uE8F4", "Nouveau dossier", "new", NewFolder), Tool("\uE712", "Plus", "more", () => Menu(null))), clear = Ui.Pill("Vider", Empty) }) { DockPanel.SetDock(b, Dock.Right); bar.Children.Add(b); }
            clear.Focusable = false; clear.VerticalAlignment = VerticalAlignment.Center; clear.Margin = new Thickness(0, 0, 10, 0); AutomationProperties.SetAutomationId(clear, "files-empty"); WindowChrome.SetIsHitTestVisibleInChrome(clear, true);
            title.Margin = new Thickness(14, 0, 14, 0); AutomationProperties.SetAutomationId(title, "files-title"); bar.Children.Add(title);

            var foot = new DockPanel { Height = 32, Margin = new Thickness(14, 0, 18, 0) }; DockPanel.SetDock(count, Dock.Right); foot.Children.Add(count); foot.Children.Add(crumbs); crumbs.ClipToBounds = true; AutomationProperties.SetAutomationId(count, "files-count");
            Heads(); view.Content = field; note.HorizontalAlignment = HorizontalAlignment.Center; note.IsHitTestVisible = false; var middle = new Grid(); middle.Children.Add(view); middle.Children.Add(note);
            var page = new DockPanel(); foreach (var (e, d) in new (UIElement, Dock)[] { (bar, Dock.Top), (heads, Dock.Top), (foot, Dock.Bottom) }) { DockPanel.SetDock(e, d); page.Children.Add(e); } page.Children.Add(middle); Frame(side, page);

            search.TextChanged += (s, e) => { hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed; find.Stop(); hunt++; hunting = false; picked.Clear(); at = from = -1; var w = Search.Words(search.Text); far = w.Length == 0 ? new List<Entry>() : far.Where(x => w.All(m => Search.Has(x.Name, m))).ToList(); Sift(); if (search.Text.Trim().Length > 1) find.Start(); };
            find.Tick += (s, e) => { find.Stop(); Deeper(); }; soon.Tick += (s, e) => { soon.Stop(); Again(); };
            view.ScrollChanged += (s, e) => Lay(); view.SizeChanged += (s, e) => { Lay(); Crumbs(); };
            field.MouseLeftButtonDown += Press; field.MouseMove += Band; field.MouseLeftButtonUp += (s, e) => EndBand(); field.LostMouseCapture += (s, e) => EndBand();
            field.MouseRightButtonUp += (s, e) => { field.Focus(); if (picked.Count > 0) { picked.Clear(); Marks(); } Menu(null); };
            Accept(field, () => here); PreviewKeyDown += Keys_; field.TextInput += Typed; Activated += (s, e) => { Places(); if (Binned) Again(); };
            PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) Step(past, next); else if (e.ChangedButton == MouseButton.XButton2) Step(next, past); };
            Looks(); Closed += (s, e) => { open.Remove(this); mine.TryRemove(Handle, out _); watch?.Dispose(); watch = null; soon.Stop(); find.Stop(); turn++; hunt++; if (Glance.On) Glance.Close(); if (open.Count == 0) Thumbs.Forget(); };
        }

        // ------------------------------------------------------------------ Aller quelque part

        void Go(string dir, string choose = null, bool keep = true)
        {
            dir = Clean(dir); bool other = !Same(dir, here); if (other && here != null && keep) { past.Add(here); next.Clear(); }
            here = last = dir; if (other) { picked.Clear(); at = from = -1; all = new List<Entry>(); far = new List<Entry>(); hunt++; hunting = false; trouble = null; loading = true; if (search.Text != "") search.Text = ""; else Sift(); view.ScrollToHome(); }
            title.Text = Title_(dir); Title = title.Text; fresh.Visibility = Binned ? Visibility.Collapsed : Visibility.Visible; back.IsEnabled = past.Count > 0; forth.IsEnabled = next.Count > 0; Crumbs(); Places(); Watch(); Load(other, choose);
        }
        void Step(List<string> a, List<string> b) { if (a.Count == 0) return; var to = a[a.Count - 1]; a.RemoveAt(a.Count - 1); b.Add(here); var was = here; Go(to, was, false); }
        void Up() { if (Binned) return; var p = Path.GetDirectoryName(here); if (p != null) Go(p, here); }
        /// <summary>Le nom que Windows donne à un dossier : « Bureau » pour Desktop, « Programmes » pour Program Files.</summary>
        public static string Called(string dir)
        {
            if (dir == Bin.Path) return "Corbeille"; var n = Path.GetFileName(dir); if (n == "") return dir.TrimEnd('\\'); if (dir.StartsWith("\\\\")) return n; if (named_.TryGetValue(dir, out var had)) return had;
            var k = Known().FirstOrDefault(x => Same(x.path, dir)); var i = new SHFILEINFO(); string got = k.name != null && !Same(dir, Home) ? k.name : SHGetFileInfo(dir, 0, ref i, Marshal.SizeOf<SHFILEINFO>(), 0x200 /*DISPLAYNAME*/) != IntPtr.Zero && i.szDisplayName != "" ? i.szDisplayName : n;
            return named_[dir] = got;
        }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> named_ = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName; }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, int size, uint flags);
        static string Title_(string dir)
        {
            if (dir == Bin.Path) return "Corbeille"; var k = Known().FirstOrDefault(x => Same(x.path, dir)); if (k.name != null) return k.name; return Path.GetFileName(dir) != "" ? Called(dir) : Disk(dir);
        }
        static string Disk(string root) { try { var d = new DriveInfo(root); var n = d.IsReady && d.VolumeLabel != "" ? d.VolumeLabel : d.DriveType == DriveType.Removable ? "Clé USB" : "Disque local"; return n + " (" + root.TrimEnd('\\') + ")"; } catch (Exception) { return root; } }

        async void Load(bool fresh, string choose)
        {
            int me = ++turn; string dir = here; string bad = null;
            var l = await Task.Run(() =>
            {
                try { if (dir == Bin.Path) return Bin.Read(); return new DirectoryInfo(dir).EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 || (f.Attributes & FileAttributes.Hidden) == 0 && f is DirectoryInfo).Select(f => new Entry(f)).ToList(); }
                catch (UnauthorizedAccessException) { bad = "Accès refusé"; } catch (IOException) { bad = "Dossier introuvable"; } catch (Exception e) { Log.Write("Lecture de " + dir, e); bad = "Dossier illisible"; }
                return new List<Entry>();
            });
            if (me != turn) return;
            if (bad == "Dossier introuvable" && !fresh) { var p = dir; while ((p = Path.GetDirectoryName(p)) != null && !Directory.Exists(p)) { } if (p != null) { Go(p, null, false); return; } } // effacé pendant qu'on le regardait
            loading = false; trouble = bad; all = l; picked.IntersectWith(l.Concat(far).Select(e => e.Path)); Sift(); if (search.Text.Trim().Length > 1 && !fresh && !hunting) find.Start();
            if (choose != null) { int i = seen.FindIndex(e => Same(e.Path, choose)); if (i >= 0) Pick(i, false, false); }
            if (fresh && IsLoaded) Anim.Enter(field, 0, 10, 220);
        }
        string trouble;
        void Again() => Load(false, null);

        void Watch()
        {
            watch?.Dispose(); watch = null;
            try
            {
                var w = new FileSystemWatcher(Binned ? Bin.Folders().FirstOrDefault() : here) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size }; void Tell() => Dispatcher.BeginInvoke(new Action(() => { if (watch == w && !soon.IsEnabled) soon.Start(); }));
                w.Created += (s, e) => Tell(); w.Deleted += (s, e) => Tell(); w.Renamed += (s, e) => Tell(); w.Changed += (s, e) => Tell(); w.Error += (s, e) => Tell(); w.EnableRaisingEvents = true; watch = w;
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException) { /* dossier absent ou lecteur réseau : relu avec F5 */ }
        }

        // ------------------------------------------------------------------ Trier, filtrer, chercher

        [System.Runtime.InteropServices.DllImport("shlwapi", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        void Sift()
        {
            var words = Search.Words(search.Text); Set(Sorted(words.Length == 0 ? all : all.Where(e => words.All(w => Search.Has(e.Name, w))).Concat(far)));
        }
        static List<Entry> Sorted(IEnumerable<Entry> e)
        {
            var l = e.ToList(); int way = S.FilesDown ? -1 : 1;
            l.Sort((a, b) =>
            {
                if (a.Dir != b.Dir) return a.Dir ? -1 : 1; int c = S.FilesSort == 1 ? b.When.CompareTo(a.When) : S.FilesSort == 2 ? b.Size.CompareTo(a.Size) : S.FilesSort == 3 ? string.Compare(a.Kind, b.Kind, StringComparison.OrdinalIgnoreCase) : 0;
                return c != 0 ? c * way : StrCmpLogicalW(a.Name, b.Name) * (S.FilesSort == 0 ? way : 1);
            });
            return l;
        }
        /// <summary>Les cases qui n'ont pas changé restent : sinon chaque fichier écrit ici les ferait clignoter, et couperait un glisser.</summary>
        void Set(List<Entry> l, bool anew = false)
        {
            var on = at >= 0 && at < seen.Count ? seen[at].Path : null; seen = l; at = on == null ? -1 : l.FindIndex(e => Same(e.Path, on)); if (at < 0) from = -1;
            foreach (var c in cells.Values.ToList()) if (anew || c.At >= l.Count || !c.E.Like(l[c.At])) { field.Children.Remove(c); cells.Remove(c.At); } Lay(); Marks();
            note.Text = trouble ?? (search.Text != "" ? "Aucun résultat" : Binned ? "Corbeille vide" : "Dossier vide"); clear.Visibility = Binned && all.Count > 0 ? Visibility.Visible : Visibility.Collapsed; note.Visibility = l.Count == 0 && !loading ? Visibility.Visible : Visibility.Collapsed;
        }
        bool loading = true;
        /// <summary>Ce qui correspond dans les sous-dossiers. Ce qui était trouvé reste affiché pendant qu'on relit.</summary>
        async void Deeper()
        {
            var dir = here; var words = Search.Words(search.Text); if (words.Length == 0 || Binned) return; int me = ++hunt; hunting = true;
            var got = await Task.Run(() =>
            {
                var l = new List<Entry>(); var q = new Queue<string>(); q.Enqueue(dir); var t = System.Diagnostics.Stopwatch.StartNew(); bool first = true;
                while (q.Count > 0 && l.Count < 300 && t.ElapsedMilliseconds < 4000 && me == hunt)
                {
                    try
                    {
                        foreach (var f in new DirectoryInfo(q.Dequeue()).EnumerateFileSystemInfos())
                        {
                            if ((f.Attributes & FileAttributes.Hidden) != 0) continue; if (!first && words.All(w => Search.Has(f.Name, w))) l.Add(new Entry(f));
                            if ((f.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory) q.Enqueue(f.FullName);
                        }
                    }
                    catch (Exception) { } // interdit ou disparu
                    first = false;
                }
                return l;
            });
            if (me != hunt) return; hunting = false; far = got; Sift();
        }

        // ------------------------------------------------------------------ Les cases : seules celles qu'on voit existent

        const double Pad = 14, BoxW = 116, BoxH = 124, LineH = 28;
        double wide; int across = 1; bool List_ => S.FilesList;
        Rect Spot_(int i) => List_ ? new Rect(Pad, i * LineH + 2, Math.Max(100, wide - 2 * Pad), LineH) : new Rect(Pad + i % across * (wide - 2 * Pad) / across, 4 + i / across * BoxH, (wide - 2 * Pad) / across, BoxH);

        void Lay()
        {
            if (view.ViewportWidth < 1) return; bool resized = wide != view.ViewportWidth; wide = view.ViewportWidth; across = List_ ? 1 : Math.Max(1, (int)((wide - 2 * Pad) / BoxW)); double high = List_ ? LineH : BoxH;
            field.Height = Math.Max(view.ViewportHeight, Math.Ceiling(seen.Count / (double)across) * high + 16);
            int first = Math.Max(0, (int)(view.VerticalOffset / high) - 1) * across, end = Math.Min(seen.Count, ((int)((view.VerticalOffset + view.ViewportHeight) / high) + 2) * across);
            foreach (var i in cells.Keys.Where(i => i < first || i >= end).ToList()) { if (cells[i].IsMouseCaptured) continue; field.Children.Remove(cells[i]); cells.Remove(i); }
            for (int i = first; i < end; i++)
            {
                bool born = !cells.TryGetValue(i, out var c); if (born) { c = new Cell(this, seen[i], i, List_); cells[i] = c; field.Children.Add(c); Mark(c); }
                if (!born && !resized) continue; var r = Spot_(i); Canvas.SetLeft(c, r.X); Canvas.SetTop(c, r.Y); c.Width = r.Width; c.Height = r.Height;
            }
            if (band.Parent != null) Panel.SetZIndex(band, 9);
        }
        void Looks()
        {
            ((TextBlock)look.Content).Text = List_ ? "\uECA5" : "\uE8FD"; look.ToolTip = List_ ? "Icônes" : "Liste"; AutomationProperties.SetName(look, (string)look.ToolTip); heads.Visibility = List_ ? Visibility.Visible : Visibility.Collapsed; Heads();
            Set(Sorted(seen), true); if (at >= 0) Reveal(at); if (IsLoaded) Anim.Enter(field, 0, 8, 220);
        }
        void Heads()
        {
            heads.Children.Clear(); heads.ColumnDefinitions.Clear(); foreach (var w in new[] { new GridLength(1, GridUnitType.Star), new GridLength(150), new GridLength(80), new GridLength(90) }) heads.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            int n = 0; foreach (var (text, sort) in new[] { ("Nom", 0), ("Modifié", 1), ("Taille", 2), ("Type", 3) })
            {
                var b = new Button { Content = Ui.Text(text + (S.FilesSort == sort ? S.FilesDown ? "  ↓" : "  ↑" : ""), 12, S.FilesSort == sort, "Fg2"), Style = (Style)Application.Current.Resources["Row"], MinHeight = 24, Padding = new Thickness(6, 0, 6, 0), Focusable = false }; AutomationProperties.SetName(b, "Trier par " + text.ToLower());
                b.Click += (s, e) => Order(sort); Grid.SetColumn(b, n++); heads.Children.Add(b);
            }
            heads.Visibility = List_ ? Visibility.Visible : Visibility.Collapsed;
        }
        static void Order(int by) { if (S.FilesSort == by) S.FilesDown = !S.FilesDown; else { S.FilesSort = by; S.FilesDown = false; } Settings.Save(); foreach (var f in open) { f.Heads(); f.Set(Sorted(f.seen)); } }

        /// <summary>Une case : la vignette et le nom, ou une ligne avec la date, la taille et le type.</summary>
        class Cell : Button
        {
            public readonly Entry E; public readonly int At; public readonly TextBlock Name_; public readonly Border Back, Tag_; public ImageSource Picture; readonly Finder f;
            public Cell(Finder f, Entry e, int at, bool line)
            {
                this.f = f; E = e; At = at; Style = (Style)Application.Current.Resources[line ? "Row" : "Bare"]; Focusable = false; MinHeight = 0; AutomationProperties.SetName(this, e.Name); AutomationProperties.SetAutomationId(this, "file");
                if (line)
                {
                    Padding = new Thickness(8, 0, 16, 0); var g = new Grid(); foreach (var w in new[] { new GridLength(1, GridUnitType.Star), new GridLength(150), new GridLength(80), new GridLength(90) }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
                    var pic = new Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); Name_ = Ui.Text(e.Name, 13); var n = new DockPanel(); n.Children.Add(pic); n.Children.Add(Name_); g.Children.Add(n); Small(pic);
                    int c = 1; foreach (var t in new[] { e.When.ToString("d MMM yyyy  HH:mm", Day.French), e.Weight, e.Kind }) { var b = Ui.Text(t, 12, false, "Fg2"); b.Margin = new Thickness(6, 0, 6, 0); Grid.SetColumn(b, c++); g.Children.Add(b); }
                    Content = g;
                }
                else
                {
                    const double Room = 100; Padding = new Thickness(0, 5, 0, 0); VerticalContentAlignment = VerticalAlignment.Top; HorizontalContentAlignment = HorizontalAlignment.Center; ToolTip = e.Name.Length > 24 ? e.Name : null; Own(out var own);
                    FrameworkElement pic; if (own != null) { Picture = own; var i = new Image { Source = own, Width = 68, Height = 66 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); pic = i; } else pic = Thumbs.Show(e.Path, i => Picture = i, () => Parent != null);
                    // Comme sur Mac : un fond gris derrière l'image, et le nom dans une pastille bleue.
                    Back = new Border { CornerRadius = new CornerRadius(Metric.Row), Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 0, 0, 2), Child = pic, HorizontalAlignment = HorizontalAlignment.Center };
                    Name_ = Ui.Text(Thumbs.Short(e.Name, Room, 12), 12).With(t => { t.MaxWidth = Room; t.LineHeight = 16; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; });
                    Tag_ = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 0, 5, 1), Child = Name_, HorizontalAlignment = HorizontalAlignment.Center }; Content = Ui.Stack(Back, Tag_);
                }
                PreviewMouseLeftButtonDown += (s, a) => { a.Handled = true; f.Down(this, a); }; PreviewMouseLeftButtonUp += (s, a) => f.Up_(this); PreviewMouseMove += (s, a) => f.Pull(this, a);
                PreviewMouseRightButtonDown += (s, a) => { f.field.Focus(); if (!f.picked.Contains(E.Path)) f.Pick(At, false, false); }; MouseRightButtonUp += (s, a) => { a.Handled = true; f.Menu(E); };
                Click += (s, a) => f.Launch(E); if (e.Dir && e.From == null) f.Accept(this, () => E.Path);
            }
            void Own(out ImageSource s) => s = E.Dir ? FolderIcons.For(E.Path, E.Plain) : null;
            async void Small(Image pic)
            {
                Own(out var own); if (own != null) { pic.Source = Picture = own; return; }
                try { var l = Thumbs.Known(E.Path) ?? await Task.Run(() => Thumbs.Get(E.Path)); pic.Source = Picture = l.Image; } catch (Exception e) { Log.Write("Vignette de " + E.Path, e); }
            }
        }

        // ------------------------------------------------------------------ Choisir

        void Pick(int i, bool add, bool span)
        {
            if (i < 0 || i >= seen.Count) return; if (span && from >= 0) { if (!add) picked.Clear(); for (int n = Math.Min(from, i); n <= Math.Max(from, i); n++) picked.Add(seen[n].Path); }
            else if (add) { if (!picked.Remove(seen[i].Path)) picked.Add(seen[i].Path); from = i; } else { picked.Clear(); picked.Add(seen[i].Path); from = i; }
            at = i; Reveal(i); Marks(); if (Glance.On) Glance.Show(seen[i].Path);
        }
        void Reveal(int i)
        {
            var r = Spot_(i); if (r.Top < view.VerticalOffset) view.ScrollToVerticalOffset(r.Top - 4); else if (r.Bottom > view.VerticalOffset + view.ViewportHeight) view.ScrollToVerticalOffset(r.Bottom + 6 - view.ViewportHeight);
        }
        void Marks()
        {
            foreach (var c in cells.Values) Mark(c); int n = picked.Count; count.Text = n > 0 ? n + (n > 1 ? " choisis" : " choisi") + " sur " + seen.Count : seen.Count + (seen.Count > 1 ? " éléments" : " élément");
        }
        void Mark(Cell c)
        {
            bool on = picked.Contains(c.E.Path); void Paint(FrameworkElement e, DependencyProperty p, string key) { if (on) e.SetResourceReference(p, key); else e.ClearValue(p); }
            if (c.Back == null) Paint(c, BackgroundProperty, "Accent"); else { Paint(c.Back, Border.BackgroundProperty, "FillHover"); Paint(c.Tag_, Border.BackgroundProperty, "Accent"); } c.Opacity = cut.Contains(c.E.Path) ? .45 : 1; AutomationProperties.SetItemStatus(c, on ? "choisi" : "");
            if (on) { c.Name_.Foreground = Brushes.White; } else c.Name_.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        }
        List<Entry> Chosen => seen.Where(e => picked.Contains(e.Path)).ToList();

        // ---- À la souris : choisir, ouvrir d'un double clic, glisser ailleurs
        Point? press; bool later;
        void Down(Cell c, MouseButtonEventArgs e)
        {
            field.Focus(); EndName(true); bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (e.ClickCount == 2 && !ctrl && !shift) { press = null; Launch(c.E); return; }
            press = e.GetPosition(field); later = !ctrl && !shift && picked.Contains(c.E.Path); if (!later) Pick(c.At, ctrl, shift); // sur un groupe déjà choisi, on attend de savoir s'il va être glissé
        }
        void Up_(Cell c) { if (press != null && later) Pick(c.At, false, false); press = null; later = false; }
        void Pull(Cell c, MouseEventArgs e)
        {
            if (press == null) return; if (e.LeftButton != MouseButtonState.Pressed) { press = null; return; } if ((e.GetPosition(field) - press.Value).Length < 6) return;
            press = null; later = false; e.Handled = true; if (Binned || !picked.Contains(c.E.Path)) return; Dragging.Files(field, Chosen.Select(x => x.Path).ToArray(), c.Picture, DragDropEffects.Copy | DragDropEffects.Move);
        }

        // ---- Un rectangle tiré dans le vide
        readonly Rectangle band = new Rectangle { StrokeThickness = 1, RadiusX = 4, RadiusY = 4, IsHitTestVisible = false }; Point? start; HashSet<string> before;
        void Press(object s, MouseButtonEventArgs e)
        {
            field.Focus(); EndName(true); if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) picked.Clear(); at = from = -1; Marks(); before = new HashSet<string>(picked, StringComparer.OrdinalIgnoreCase); start = e.GetPosition(field); field.CaptureMouse();
        }
        void Band(object s, MouseEventArgs e)
        {
            if (start == null) return; var p = e.GetPosition(field); if (band.Parent == null) { if ((p - start.Value).Length < 5) return; band.SetResourceReference(Shape.StrokeProperty, "Accent"); band.SetResourceReference(Shape.FillProperty, "Fill"); field.Children.Add(band); Panel.SetZIndex(band, 9); }
            double y = e.GetPosition(view).Y; if (y < 0) view.ScrollToVerticalOffset(view.VerticalOffset + y / 3); else if (y > view.ViewportHeight) view.ScrollToVerticalOffset(view.VerticalOffset + (y - view.ViewportHeight) / 3);
            var r = new Rect(start.Value, new Point(Math.Max(0, Math.Min(wide, p.X)), Math.Max(0, Math.Min(field.Height, p.Y)))); Canvas.SetLeft(band, r.X); Canvas.SetTop(band, r.Y); band.Width = r.Width; band.Height = r.Height;
            picked.Clear(); picked.UnionWith(before); double high = List_ ? LineH : BoxH; int a = Math.Max(0, (int)(r.Top / high) - 1) * across, z = Math.Min(seen.Count, ((int)(r.Bottom / high) + 2) * across);
            for (int i = a; i < z; i++) { var b = Spot_(i); if (!List_) b.Inflate(-10, -8); if (b.IntersectsWith(r)) picked.Add(seen[i].Path); }
            Marks();
        }
        void EndBand() { if (start == null) return; start = null; field.ReleaseMouseCapture(); field.Children.Remove(band); if (picked.Count > 0) at = from = seen.FindIndex(e => picked.Contains(e.Path)); }

        // ------------------------------------------------------------------ Au clavier

        void Keys_(object s, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox t) { if (t == search && (e.Key == Key.Escape || e.Key == Key.Down || e.Key == Key.Enter)) { e.Handled = true; if (e.Key == Key.Escape) search.Text = ""; field.Focus(); if (e.Key != Key.Escape && at < 0) Pick(0, false, false); } return; }
            var m = Keyboard.Modifiers; bool ctrl = m == ModifierKeys.Control, shift = m.HasFlag(ModifierKeys.Shift), alt = m == ModifierKeys.Alt; var k = e.Key == Key.System ? e.SystemKey : e.Key; e.Handled = true; int page = Math.Max(1, (int)(view.ViewportHeight / (List_ ? LineH : BoxH))) * across;
            if (alt) { if (k == Key.Left) Step(past, next); else if (k == Key.Right) Step(next, past); else if (k == Key.Up) Up(); else if (k == Key.Enter) Info(); else e.Handled = false; return; }
            if (m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.N) { NewFolder(); return; }
            if (ctrl)
                switch (k)
                {
                    case Key.A: foreach (var x in seen) picked.Add(x.Path); Marks(); return;
                    case Key.C: if (!Binned) Copy(false); return; case Key.X: if (!Binned) Copy(true); return; case Key.V: if (!Binned) Paste(here); return; case Key.F: search.Focus(); search.SelectAll(); return;
                    case Key.N: Another(here); return; case Key.W: Close(); return; case Key.Up: Up(); return; case Key.Down: OpenAll(); return; case Key.R: Again(); return; default: e.Handled = false; return;
                }
            switch (k)
            {
                case Key.Right: Move(1); return; case Key.Left: Move(-1); return; case Key.Down: Move(across); return; case Key.Up: Move(-across); return; case Key.PageDown: Move(page); return; case Key.PageUp: Move(-page); return;
                case Key.Home: Pick(0, false, shift); return; case Key.End: Pick(seen.Count - 1, false, shift); return;
                case Key.Enter: OpenAll(); return; case Key.Back: if (past.Count > 0) Step(past, next); else Up(); return; case Key.F2: Rename(); return; case Key.Delete: Trash(); return; case Key.F5: Again(); return;
                case Key.Escape: if (cut.Count > 0) { cut.Clear(); foreach (var f in open) f.Marks(); } else if (picked.Count > 0) { picked.Clear(); Marks(); } else if (search.Text != "") search.Text = ""; return;
                case Key.Space: if (S.Glance && !e.IsRepeat && at >= 0) Glance.Show(seen[at].Path); return;
                default: e.Handled = false; return;
            }
            void Move(int by)
            {
                if (seen.Count == 0) return; if (at < 0) { Pick(by > 0 ? 0 : seen.Count - 1, false, false); return; }
                int to = at + by; if (to >= seen.Count) { if (Math.Abs(by) == across && at / across == (seen.Count - 1) / across) return; to = seen.Count - 1; } else if (to < 0) { if (Math.Abs(by) == across) return; to = 0; } Pick(to, false, shift);
            }
        }
        /// <summary>Les premières lettres tapées choisissent le fichier.</summary>
        void Typed(object s, TextCompositionEventArgs e)
        {
            if (e.OriginalSource is TextBox || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return; int now = Environment.TickCount; typed = now - typedAt > 900 ? e.Text : typed + e.Text; typedAt = now;
            int i = seen.FindIndex(x => x.Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)); if (i >= 0) Pick(i, false, false);
        }
        string typed = ""; int typedAt;

        // ------------------------------------------------------------------ Agir

        void Launch(Entry e) { if (Binned) Glance.Show(e.Path); else if (!e.Dir && Explorer.On && FileJobs.IsZip(e.Path)) Unzip(e.Path); else if (e.Dir) { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) Another(e.Path); else Go(e.Path); } else Task.Run(() => Shell.Open(e.Path)); }
        void OpenAll() { var l = Chosen; if (l.Count == 1 || Binned && l.Count > 0) Launch(l[0]); else foreach (var e in l.Take(20)) if (e.Dir) Another(e.Path); else Task.Run(() => Shell.Open(e.Path)); }
        void Another(string dir) => New(dock, dir);
        async void Unzip(string zip)
        {
            try { var to = await FileJobs.Unzip(zip); if (Same(Path.GetDirectoryName(to), here)) Load(false, to); }
            catch (Exception e) { Log.Write("Archive " + zip, e); Explorer.Leave(zip); } // protégée par un mot de passe, abîmée, ou dossier interdit : Windows dira quoi
        }
        async void Restore(List<Entry> l)
        {
            string bad = null; await Task.Run(() => { foreach (var e in l) try { Bin.Back(e); } catch (Exception x) { Log.Write("Remettre " + e.From, x); bad = e.Name; } }); Load(false, null);
            if (bad != null) dock.Notify(() => Toast.Badge("\uE783", "Red"), "Impossible à remettre", bad, keep: false);
        }
        void Empty() => PanelWindow.AtMouse(w => Ui.Confirm(w, "Vider la corbeille ?", "Les éléments seront supprimés définitivement.", "Vider la corbeille", async () => { await Docks.Trash.Emptied(); Load(false, null); }));
        void Erase() { var l = Chosen; if (l.Count == 0) return; PanelWindow.AtMouse(w => Ui.Confirm(w, l.Count == 1 ? "Supprimer « " + l[0].Name + " » ?" : "Supprimer " + l.Count + " éléments ?", "Impossible de revenir en arrière.", "Supprimer", async () => { await Bin.Erase(Handle, l); Load(false, null); })); }
        void Info() { var e = Chosen.FirstOrDefault(); FileJobs.Info(Handle, e?.Path ?? here); }

        void Copy(bool move)
        {
            var l = Chosen; if (l.Count == 0) return; if (!FileJobs.ToClipboard(l.Select(e => e.Path), move)) return; cut.Clear(); if (move) cut.UnionWith(l.Select(e => e.Path)); foreach (var f in open) f.Marks();
        }
        async void Paste(string to)
        {
            var (files, move) = FileJobs.FromClipboard(); if (files.Length == 0) return; await Bring(files, to, move); if (move && files.All(f => !File.Exists(f) && !Directory.Exists(f))) { FileJobs.EmptyClipboard(); cut.Clear(); foreach (var f in open) f.Marks(); }
        }
        /// <summary>Copie ou déplace ici, puis montre ce qui vient d'arriver.</summary>
        async Task Bring(string[] files, string to, bool move)
        {
            if (to == Bin.Path) { await FileJobs.Trash(Handle, files); Load(false, null); return; }
            files = files.Where(f => !Same(f, to) && !(to + "\\").StartsWith(f + "\\", StringComparison.OrdinalIgnoreCase) && !(move && Same(Path.GetDirectoryName(f), to))).ToArray(); if (files.Length == 0) return; // ni dans lui-même, ni là où il est déjà
            var had = new HashSet<string>(all.Select(e => e.Path), StringComparer.OrdinalIgnoreCase); await FileJobs.Bring(Handle, files, to, move); if (!Same(to, here)) return;
            await Task.Delay(50); Load(false, null); await Task.Delay(250); var born = seen.Where(e => !had.Contains(e.Path)).ToList(); if (born.Count == 0) return; picked.Clear(); foreach (var e in born) picked.Add(e.Path); at = from = seen.IndexOf(born[0]); Reveal(at); Marks();
        }
        async void Trash() { if (Binned) { Erase(); return; } var l = Chosen; if (l.Count == 0) return; if (Glance.On) Glance.Close(); int i = seen.IndexOf(l[0]); await FileJobs.Trash(Handle, l.Select(e => e.Path).ToArray()); Load(false, null); await Task.Delay(250); if (picked.Count == 0 && seen.Count > 0) Pick(Math.Min(i, seen.Count - 1), false, false); }

        async void NewFolder()
        {
            if (Binned) return;
            var p = Path.Combine(here, "Nouveau dossier"); for (int i = 2; Directory.Exists(p) || File.Exists(p); i++) p = Path.Combine(here, "Nouveau dossier " + i);
            try { Directory.CreateDirectory(p); } catch (Exception e) { trouble = null; dock.Notify(() => Toast.Badge("\uE8F4", "Red"), "Nouveau dossier", e is UnauthorizedAccessException ? "Windows ne permet pas d'écrire ici." : e.Message, keep: false); return; }
            if (search.Text != "") search.Text = ""; Load(false, p); for (int i = 0; i < 20 && !(at >= 0 && at < seen.Count && Same(seen[at].Path, p)); i++) await Task.Delay(50); Rename();
        }

        // ---- Changer un nom, sur place
        TextBox name; Entry named;
        void Rename()
        {
            if (Binned || at < 0 || at >= seen.Count || picked.Count != 1) return; EndName(false); if (Glance.On) Glance.Close(); Reveal(at); Lay(); view.UpdateLayout(); if (!cells.TryGetValue(at, out var c)) return; named = c.E; var r = Spot_(at);
            name = new TextBox { Text = Path.GetFileName(named.Path), FontSize = List_ ? 13 : 12, Style = (Style)Application.Current.Resources["Field"], Height = 28, Width = List_ ? Math.Min(420, r.Width - 380) : r.Width + 24 }; name.SetResourceReference(BackgroundProperty, "Bubble"); AutomationProperties.SetName(name, "Nouveau nom"); AutomationProperties.SetAutomationId(name, "files-name");
            Canvas.SetLeft(name, Math.Max(2, List_ ? r.X + 34 : Math.Min(wide - r.Width - 28, r.X - 12))); Canvas.SetTop(name, List_ ? r.Y + 2 : r.Y + 80); Panel.SetZIndex(name, 10); field.Children.Add(name); var box = name;
            box.LostKeyboardFocus += (s, e) => { if (name == box) EndName(true); }; box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; EndName(e.Key == Key.Enter); field.Focus(); } };
            box.Focus(); int dot = named.Dir ? -1 : box.Text.LastIndexOf('.'); box.Select(0, dot > 0 ? dot : box.Text.Length);
        }
        async void EndName(bool keep)
        {
            if (name == null) return; var b = name; var e = named; name = null; field.Children.Remove(b); if (!keep) return;
            var n = new string(b.Text.Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim().TrimEnd('.'); if (n == "" || n == Path.GetFileName(e.Path)) return; var to = Path.Combine(Path.GetDirectoryName(e.Path), n);
            if (await FileJobs.Rename(Handle, e.Path, to)) Load(false, to); field.Focus();
        }

        // ---- Recevoir des fichiers : sur la page, un dossier ou un lieu de la colonne
        void Accept(FrameworkElement on, Func<string> to)
        {
            on.AllowDrop = true;
            DragDropEffects How(DragEventArgs e)
            {
                var dir = to(); if (!Drops.Any(e.Data)) return DragDropEffects.None; if (!(e.Data.GetData(DataFormats.FileDrop) is string[] f) || f.Length == 0) return DragDropEffects.Copy;
                if (dir == Bin.Path) return e.AllowedEffects & DragDropEffects.Move; if (f.Any(x => Same(x, dir))) return DragDropEffects.None; bool copy = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) || !e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey) && !Same(Path.GetPathRoot(f[0]), Path.GetPathRoot(dir)) || !e.AllowedEffects.HasFlag(DragDropEffects.Move);
                return !copy && f.All(x => Same(Path.GetDirectoryName(x), dir)) ? DragDropEffects.None : copy ? DragDropEffects.Copy : DragDropEffects.Move;
            }
            void Over(object s, DragEventArgs e) { e.Effects = How(e); e.Handled = true; if (on != field && on is Button b && e.Effects != DragDropEffects.None) b.SetResourceReference(BackgroundProperty, "FillHover"); }
            void Off() { if (on is Cell c) Mark(c); else if (on is Button b) Tint(b); }
            on.DragOver += Over; on.DragEnter += Over; on.DragLeave += (s, e) => Off();
            on.Drop += async (s, e) =>
            {
                e.Handled = true; var how = How(e); Off(); if (how == DragDropEffects.None) { e.Effects = how; return; } var files = Drops.Files(e.Data);
                e.Effects = how == DragDropEffects.Move ? DragDropEffects.None : how; // déplacés d'ici : l'application d'où ils viennent n'a rien à effacer
                Native.SetForegroundWindow(Handle); Activate(); await Bring(files, to(), how == DragDropEffects.Move);
            };
        }

        // ------------------------------------------------------------------ La colonne de gauche, le chemin en bas

        static IEnumerable<(string name, string glyph, string path)> Known()
        {
            yield return ("Bureau", "\uE7F4", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); yield return ("Documents", "\uE8A5", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); yield return ("Téléchargements", "\uE896", DockWindow.Downloads.TrimEnd('\\'));
            yield return ("Images", "\uE8B9", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)); yield return ("Musique", "\uE8D6", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)); yield return ("Vidéos", "\uE8B2", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)); yield return ("Dossier personnel", "\uE80F", Home);
        }
        string placed;
        async void Places()
        {
            var disks = await Task.Run(() => DriveInfo.GetDrives().Where(d => { try { return d.IsReady; } catch (Exception) { return false; } }).Select(d => (Disk(d.Name), d.DriveType == DriveType.Removable ? "\uE88E" : d.DriveType == DriveType.Network ? "\uE8CE" : "\uEDA2", d.Name)).ToList());
            var mine = S.FilesPlaces.Where(Directory.Exists).Select(p => (Called(p), "\uE8B7", p)).ToList(); var now = string.Join("|", disks.Select(d => d.Item1 + d.Name).Concat(mine.Select(m => m.p)));
            if (now != placed)
            {
                placed = now; places.Children.Clear(); places.Children.Add(Ui.Head("Favoris")); foreach (var k in Known()) if (Directory.Exists(k.path)) Add(k.name, k.glyph, k.path, false); foreach (var m in mine) Add(m.Item1, m.Item2, m.p, true);
                Add("Corbeille", "\uE74D", Bin.Path, false); places.Children.Add(Ui.Head("Disques")); foreach (var d in disks) Add(d.Item1, d.Item2, d.Name, false);
            }
            foreach (var b in places.Children.OfType<Button>()) Tint(b);

            void Add(string name, string glyph, string path, bool own)
            {
                var b = Ui.Row(glyph, name, () => { Go(path); field.Focus(); }, null, "Accent"); b.Tag = path; b.Focusable = false; b.MinHeight = 30; b.Margin = new Thickness(0, 0, 0, 1); AutomationProperties.SetAutomationId(b, "place"); Accept(b, () => Clean(path)); places.Children.Add(b);
                b.MouseRightButtonUp += (s, e) => { e.Handled = true; var l = new List<(string, Action)> { ("Ouvrir", () => Go(path)), ("Ouvrir dans une nouvelle fenêtre", () => Another(path)) }; if (own) { l.Add((null, null)); l.Add(("Retirer des favoris", () => { S.FilesPlaces.RemoveAll(p => Same(p, path)); Settings.Save(); foreach (var f in open) f.Places(); })); } PanelWindow.AtMouse(w => Ui.Menu(w, l.ToArray())); };
            }
        }
        void Tint(Button b) { if (Same(Clean((string)b.Tag), here)) b.SetResourceReference(BackgroundProperty, "FillHover"); else b.ClearValue(BackgroundProperty); }
        void Crumbs()
        {
            crumbs.Children.Clear(); var parts = new List<string>(); if (Binned) parts.Add(here); else for (var p = here; p != null && parts.Count < 12; p = Path.GetDirectoryName(p)) parts.Insert(0, p); double room = Math.Max(200, view.ActualWidth - 200);
            while (parts.Count > 1 && parts.Sum(p => Math.Min(160, 26 + 7 * Name(p).Length)) > room) parts.RemoveAt(0);
            foreach (var p in parts)
            {
                if (crumbs.Children.Count > 0) crumbs.Children.Add(Ui.Glyph("\uE76C", 8, "Fg2")); var b = new Button { Content = Ui.Text(Name(p), 12, false, "Fg2").With(t => t.MaxWidth = 150), Style = (Style)Application.Current.Resources["Row"], MinHeight = 24, Padding = new Thickness(6, 0, 6, 0), Focusable = false }; AutomationProperties.SetName(b, Name(p)); b.Click += (s, e) => Go(p, here); Accept(b, () => p); b.Tag = p; crumbs.Children.Add(b);
            }
            string Name(string p) => Called(p);
        }

        // ------------------------------------------------------------------ Clic droit

        /// <param name="e">Ce qui est sous la souris ; null : la page elle-même.</param>
        void Menu(Entry e)
        {
            var l = new List<(string, Action)>(); void Add(string t, Action a) => l.Add((t, a)); void Line() => l.Add((null, null)); bool paste = FileJobs.CanPaste;
            if (Binned)
            {
                if (e != null) { var l2 = Chosen; Add("Remettre", () => Restore(l2)); if (l2.Count == 1) Add("Voir en grand", () => Glance.Show(e.Path)); Line(); Add("Supprimer définitivement…", Erase); }
                else { if (all.Count > 0) { Add("Tout remettre", () => Restore(all)); Add("Vider la corbeille…", Empty); Line(); } Sorts(); }
            }
            else if (e != null)
            {
                var all = Chosen; bool one = all.Count == 1; Add("Ouvrir", OpenAll); if (one && e.Dir) Add("Ouvrir dans une nouvelle fenêtre", () => Another(e.Path)); if (one && !e.Dir) Add("Ouvrir avec…", () => FileJobs.With(e.Path)); if (one) Add("Voir en grand", () => Glance.Show(e.Path)); if (all.All(x => !x.Dir)) Add("Envoyer au téléphone", () => Phone.Send(all.Select(x => x.Path))); Line();
                if (one) Add("Renommer", () => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Rename))); Add("Copier", () => Copy(false)); Add("Couper", () => Copy(true)); if (one && e.Dir && paste) Add("Coller dans ce dossier", () => Paste(e.Path)); Add("Copier le chemin", () => Shots.Copy(string.Join("\r\n", all.Select(x => x.Path)))); Line();
                if (one) Add("Garder dans le dock", () => dock.AddFavorite(Apps.FromFile(e.Path))); if (one && e.Dir && !S.FilesPlaces.Contains(e.Path, StringComparer.OrdinalIgnoreCase)) Add("Ajouter aux favoris", () => { S.FilesPlaces.Add(e.Path); Settings.Save(); foreach (var f in open) f.Places(); });
                if (one) Add("Informations", Info); Line(); Add("Mettre à la corbeille", Trash);
            }
            else
            {
                Add("Nouveau dossier", NewFolder); if (paste) Add("Coller", () => Paste(here)); Line(); Sorts();
                Line(); Add("Ouvrir une nouvelle fenêtre", () => Another(here)); Add("Informations", () => FileJobs.Info(Handle, here));
            }
            void Sorts() { int n = 0; foreach (var t in new[] { "nom", "date", "taille", "type" }) { int sort = n++; Add((S.FilesSort == sort ? "✓  " : "") + "Trier par " + t, () => Order(sort)); } }
            PanelWindow.AtMouse(w => Ui.Menu(w, l.Select(x => (x.Item1, x.Item2 == null ? null : (Action)(() => { Native.SetForegroundWindow(Handle); Activate(); field.Focus(); x.Item2(); }))).ToArray()));
        }
    }
}
