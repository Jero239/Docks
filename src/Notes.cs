using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Docks
{
    [DataContract] class Memo
    {
        [DataMember] public string Title = "", Text = ""; [DataMember] public long When; [DataMember(EmitDefaultValue = false)] public string Id = Guid.NewGuid().ToString("N"); [DataMember(EmitDefaultValue = false)] public List<Alert> Alerts; [DataMember(EmitDefaultValue = false)] public List<string> Images; // les noms des fichiers, gardés par NotePics
        public bool Empty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Text) && !(Images?.Count > 0);
        public string Name => !string.IsNullOrWhiteSpace(Title) ? Title.Trim() : Line(0) ?? (Images?.Count > 0 ? "Image" : "Nouvelle note");
        public string Line(int n) => (Text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "").Skip(n).FirstOrDefault();
    }

    /// <summary>Les notes, comme dans l'app Notes du Mac : la liste à gauche, la note à droite, enregistrée toute seule.</summary>
    class Notes : Pane
    {
        public static readonly string File_ = Path.Combine(Log.Dir, "notes.json"); static Notes open; static Settings S => Settings.Current;
        /// <param name="m">La note à montrer ; sans elle, la dernière.</param>
        public static void Open(DockWindow dock, Memo m = null)
        {
            if (m != null && !all.Contains(m)) m = null; bool born = open == null; if (born) { open = new Notes(dock); open.Appear(900, 620); open.Start(); } else open.Come();
            if (m != null) { open.search.Text = ""; open.Show(m); }
        }
        /// <summary>Le dock se ferme : ce qui vient d'être écrit est enregistré.</summary>
        public static void Finish() => Store();
        static List<Memo> all; static bool dirty; static readonly DispatcherTimer save = Saver(); static DispatcherTimer Saver() { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; t.Tick += (s, e) => Store(); return t; }
        /// <summary>Toutes les notes, lues une seule fois.</summary>
        public static List<Memo> All => all ?? (all = Read());
        /// <summary>Un rappel a changé : la note est enregistrée, et la fenêtre suit.</summary>
        public static void Changed() { dirty = true; save.Stop(); save.Start(); if (open?.now != null) { open.Tell(); open.Fill(); } }
        /// <summary>Ajoute les notes d'une sauvegarde. Rien n'est perdu : d'une note présente des deux côtés, la plus récente reste.</summary>
        public static void Merge(List<Memo> more)
        {
            foreach (var m in more)
            {
                var here = All.FirstOrDefault(x => x.Id == m.Id || x.Title == m.Title && x.Text == m.Text && (x.Images ?? none).SequenceEqual(m.Images ?? none)); if (here != null && here.When >= m.When) continue;
                if (here != null) { all.Remove(here); NotePics.Leave(here.Images?.Except(m.Images ?? none)); } all.Add(m);
            }
            Changed();
        }

        protected override bool Full { get => S.NotesFull; set => S.NotesFull = value; }
        readonly WrapPanel alerts = new WrapPanel { Margin = new Thickness(33, 0, 24, 4) }; string shown = ""; readonly StackPanel list = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }; readonly TextBox search = new TextBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(8, 0, 8, 10) };
        readonly TextBox title = Plain("note-title", "Titre", 22), text = Plain("note-text", "Note", 15); readonly TextBlock when = Ui.Text("", 12, false, "Fg2"), hint = Ui.Text("Titre", 22, true, "Fg2"); readonly Button undo, trash;
        readonly WrapPanel pics = new WrapPanel { Margin = new Thickness(33, 4, 14, 12), Cursor = Cursors.Arrow }; readonly StackPanel body = new StackPanel { Background = Brushes.Transparent, Cursor = Cursors.IBeam }; readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, 8, 8) };
        static readonly List<string> none = new List<string>(); Memo now; Action back; bool filling, dragged;

        static TextBox Plain(string id, string name, double size)
        {
            var b = new TextBox { FontSize = size, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0) }; b.SetResourceReference(ForegroundProperty, "Fg"); b.SetResourceReference(TextBoxBase.CaretBrushProperty, "Accent"); b.SetResourceReference(TextBoxBase.SelectionBrushProperty, "Accent");
            AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); return b;
        }

        Notes(DockWindow dock) : base(dock, "Notes", "notes", "notes-", 260)
        {
            MinWidth = 640; MinHeight = 380; Icon = AppIcon.Of("notes"); _ = All;
            var plus = Ui.Icon("\uE70F", "Nouvelle note", New, 16); AutomationProperties.SetAutomationId(plus, "note-new"); WindowChrome.SetIsHitTestVisibleInChrome(plus, true); plus.Margin = new Thickness(0, 7, 8, 9); plus.HorizontalAlignment = HorizontalAlignment.Right;
            var top = plus;
            var look = new Grid(); var ask = Ui.Text("Rechercher", 13, false, "Fg2"); ask.IsHitTestVisible = false; ask.Margin = new Thickness(20, 0, 0, 10); look.Children.Add(search); look.Children.Add(ask); AutomationProperties.SetName(search, "Rechercher une note");
            search.TextChanged += (s, e) => { ask.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            undo = Ui.Row("\uE7A7", "Annuler la suppression", () => { var b = back; back = null; undo.Visibility = Visibility.Collapsed; b(); }, null, "Accent"); undo.Margin = new Thickness(12, 0, 12, 12); undo.Visibility = Visibility.Collapsed;
            var column = new DockPanel(); foreach (var (e, d) in new (UIElement, Dock)[] { (top, Dock.Top), (look, Dock.Top), (undo, Dock.Bottom) }) { DockPanel.SetDock(e, d); column.Children.Add(e); } column.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.NoWrap; text.AcceptsReturn = text.AcceptsTab = true; text.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; // la note entière défile, avec ses images
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); hint.Opacity = .6; trash = Ui.Icon("\uE74D", "Supprimer la note", Delete, 15); AutomationProperties.SetAutomationId(trash, "note-delete"); WindowChrome.SetIsHitTestVisibleInChrome(trash, true);
            var line = new DockPanel { Margin = new Thickness(33, 0, 24, 6) }; var photo = Ui.Icon("\uE91B", "Ajouter des images", Choose, 15); AutomationProperties.SetAutomationId(photo, "note-image"); WindowChrome.SetIsHitTestVisibleInChrome(photo, true);
            foreach (var b in new[] { trash, photo }) { DockPanel.SetDock(b, Dock.Right); line.Children.Add(b); } line.Children.Add(when);
            var head = new Grid { Margin = new Thickness(30, 0, 24, 8) }; head.Children.Add(hint); head.Children.Add(title); text.Margin = new Thickness(30, 0, 8, 8);
            var page = new DockPanel { Margin = new Thickness(0, 14, 0, 0) }; DockPanel.SetDock(line, Dock.Top); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(alerts, Dock.Top); page.Children.Add(line); page.Children.Add(head); page.Children.Add(alerts); page.Children.Add(scroll); Frame(column, page);
            body.Children.Add(text); body.Children.Add(pics); scroll.Content = body; scroll.ScrollChanged += (s, e) => { if (e.ViewportHeightChange != 0) body.MinHeight = e.ViewportHeight; };
            body.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource != body) return; e.Handled = true; text.Focus(); text.CaretIndex = text.Text.Length; }; // sous le texte : on continue d'écrire

            title.TextChanged += (s, e) => Typed(); text.TextChanged += (s, e) => Typed();
            title.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Down) { e.Handled = true; text.Focus(); text.CaretIndex = 0; } };
            DataObject.AddPastingHandler(title, (s, e) => // plusieurs lignes collées dans le titre : la suite va dans la note
            {
                if (!(e.DataObject.GetData(DataFormats.UnicodeText) is string p) || !p.Trim().Contains("\n")) return; e.CancelCommand();
                var parts = p.Trim().Split(new[] { '\n' }, 2); title.SelectedText = parts[0].Trim(); text.Text = parts[1] + (text.Text == "" ? "" : "\r\n" + text.Text); text.Focus(); text.CaretIndex = parts[1].Length;
            });
            // Une image se colle partout sauf dans la recherche, et se dépose n'importe où dans la fenêtre.
            bool Paste(ICommand c) => c == ApplicationCommands.Paste && !search.IsKeyboardFocusWithin && NotePics.Waiting();
            CommandManager.AddPreviewCanExecuteHandler(this, (s, e) => { if (Paste(e.Command)) e.CanExecute = e.Handled = true; }); CommandManager.AddPreviewExecutedHandler(this, (s, e) => { if (Paste(e.Command)) { e.Handled = true; Stick(); } }); CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste));
            AllowDrop = true; void Over(object s, DragEventArgs e) { if (Fits(e.Data)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } } PreviewDragEnter += Over; PreviewDragOver += Over; PreviewDrop += (s, e) => { if (!Fits(e.Data)) return; e.Handled = true; var f = Drops.Files(e.Data).Where(NotePics.Is).ToList(); Activate(); Add(f); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; New(); } };
            Closed += (s, e) => { Store(); open = null; all.RemoveAll(m => m.Empty); };
        }
        void Start() { Fill(); if (all.Count == 0) New(); else { Show(all[0]); text.Focus(); text.CaretIndex = text.Text.Length; } }

        void New() { search.Text = ""; var m = all.FirstOrDefault(x => x.Empty); if (m == null) { m = new Memo(); all.Insert(0, m); } m.When = DateTime.Now.Ticks; now = null; Show(m); title.Focus(); }
        void Show(Memo m)
        {
            if (now != m && now?.Empty == true) all.Remove(now); // une note laissée vide ne reste pas
            bool other = now != m; now = m; filling = true; title.IsUndoEnabled = text.IsUndoEnabled = false; title.Text = m.Title ?? ""; text.Text = m.Text ?? ""; title.IsUndoEnabled = text.IsUndoEnabled = true; filling = false; scroll.ScrollToTop();
            Tell(); Fill(); if (other && IsLoaded) { Anim.Enter(title, 0, 8); Anim.Enter(text, 0, 14); }
        }
        void Tell() { hint.Visibility = title.Text == "" ? Visibility.Visible : Visibility.Collapsed; when.Text = new DateTime(now.When).ToString("d MMMM yyyy 'à' HH:mm", Day.French); trash.Visibility = now.Empty ? Visibility.Hidden : Visibility.Visible; Remind(); Draw(); }
        /// <summary>Les rappels de la note, chacun avec une croix pour le retirer.</summary>
        void Remind()
        {
            var due = Reminders.Of(now); var key = now.Id + string.Join("|", due.Select(a => a.Due + a.What)); if (key == shown) return; bool more = due.Count > alerts.Children.Count; shown = key; alerts.Children.Clear();
            foreach (var a in due)
            {
                var say = When.Say(new DateTime(a.Due), DateTime.Now); var bell = Ui.Glyph("\uEA8F", 12, "Orange"); var t = Ui.Text(say, 12); t.Margin = new Thickness(6, 0, 8, 0); var x = Ui.Cross("Retirer le rappel " + say, () => { a.Off = true; Changed(); }); AutomationProperties.SetAutomationId(x, "note-alert-off");
                var c = new Capsule { Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { bell, t, x } }, Height = 28, Padding = new Thickness(11, 0, 4, 0), Margin = new Thickness(0, 0, 8, 6) }; c.SetResourceReference(Border.BackgroundProperty, "Fill"); AutomationProperties.SetAutomationId(t, "note-alert"); alerts.Children.Add(c); if (more && a == due.Last()) Anim.Enter(c, 0, 6);
            }
        }
        void Typed()
        {
            if (filling || now == null) return; var before = Reminders.Lines(now); now.Title = title.Text; now.Text = text.Text; now.When = DateTime.Now.Ticks; Reminders.Follow(now, before); Changed();
        }
        void Delete()
        {
            if (now == null || now.Empty) return; var m = now; all.Remove(m); NotePics.Leave(m.Images); Offer(() => { all.Add(m); Changed(); Show(m); }); now = null; Changed(); if (all.Count == 0) New(); else Show(all.OrderByDescending(x => x.When).First());
        }

        /// <summary>Propose d'annuler ce qui vient d'être supprimé.</summary>
        void Offer(Action b) { back = b; undo.Visibility = Visibility.Visible; Anim.Enter(undo, 0, 10); }

        // ------------------------------------------------------------------ Les images

        void Choose() { var d = new Microsoft.Win32.OpenFileDialog { Title = "Ajouter des images", Multiselect = true, Filter = "Images|" + string.Join(";", NotePics.Kinds.Select(x => "*" + x)) }; if (d.ShowDialog(this) == true) Add(d.FileNames); }
        bool Fits(IDataObject d) => !dragged && Drops.Any(d) && (!d.GetDataPresent(DataFormats.FileDrop) || d.GetData(DataFormats.FileDrop) is string[] f && f.Any(NotePics.Is));
        void Stick()
        {
            try { var d = Clipboard.GetDataObject(); if (d.GetData(DataFormats.FileDrop) is string[] f) Add(f.Where(NotePics.Is).ToList()); else if (Clips.Picture(d).png is byte[] png) Put(now, new[] { NotePics.Keep(png) }); }
            catch (Exception e) { Log.Write("Image collée dans une note", e); }
        }
        async void Add(IList<string> files)
        {
            var m = now; var bad = new List<string>();
            var names = await System.Threading.Tasks.Task.Run(() => { var l = new List<string>(); foreach (var f in files) try { l.Add(NotePics.Keep(f)); } catch (Exception e) { Log.Write("Image ajoutée à une note", e); bad.Add(f); } return l; });
            if (names.Count > 0) Put(m, names); if (bad.Count > 0) dock.Notify(() => Toast.Badge("\uE783", "Red"), "Image illisible", string.Join(", ", bad.Select(Path.GetFileName)), keep: false);
        }
        void Put(Memo m, IEnumerable<string> names, int at = -1)
        {
            if (!all.Contains(m)) all.Add(m); if (m.Images == null) m.Images = new List<string>(); m.Images.InsertRange(at < 0 ? m.Images.Count : Math.Min(at, m.Images.Count), names); m.When = DateTime.Now.Ticks;
            Changed(); if (at < 0 && m == now) Dispatcher.BeginInvoke(new Action(() => pics.Children.OfType<FrameworkElement>().LastOrDefault()?.BringIntoView()), DispatcherPriority.Background);
        }
        void Take(string name)
        {
            var m = now; int i = m.Images.IndexOf(name); if (i < 0) return; m.Images.RemoveAt(i); if (m.Images.Count == 0) m.Images = null; m.When = DateTime.Now.Ticks; NotePics.Leave(new[] { name }); Offer(() => { Put(m, new[] { name }, i); if (now != m) Show(m); }); Changed();
        }
        /// <summary>Les images sous le texte. Celles déjà là restent en place ; seule, une image est plus grande.</summary>
        void Draw()
        {
            var l = now.Images ?? none; int i = 0; foreach (var o in pics.Children.OfType<Grid>().Where(x => !l.Contains((string)x.Tag)).ToList()) pics.Children.Remove(o);
            foreach (var n in l) { var g = pics.Children.OfType<Grid>().FirstOrDefault(x => (string)x.Tag == n); if (g == null) pics.Children.Insert(i, g = Picture(n)); g.MaxHeight = l.Count == 1 ? 380 : 210; i++; }
            pics.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Grid Picture(string name)
        {
            var img = new Image { StretchDirection = StretchDirection.DownOnly }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); img.SizeChanged += (s, e) => img.Clip = new RectangleGeometry(new Rect(e.NewSize), Metric.Card, Metric.Card);
            var b = new Button { Content = img, Style = (Style)Application.Current.Resources["Bare"], Cursor = Cursors.Hand, Visibility = Visibility.Collapsed }; AutomationProperties.SetName(b, "Image"); AutomationProperties.SetAutomationId(b, "note-picture"); b.Click += (s, e) => Glance.Show(NotePics.At(name));
            var x = Ui.Cross("Retirer l'image", () => Take(name)); x.Width = x.Height = 24; x.Margin = new Thickness(8); x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Opacity = 0; x.Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)); ((TextBlock)x.Content).Foreground = Brushes.White; AutomationProperties.SetAutomationId(x, "note-picture-off");
            var g = new Grid { Tag = name, Margin = new Thickness(0, 0, 10, 10), HorizontalAlignment = HorizontalAlignment.Left, Children = { b, x } }; void See(object s, EventArgs e) => Anim.Glide(x, OpacityProperty, g.IsMouseOver || x.IsKeyboardFocused ? 1 : 0, 160); g.MouseEnter += See; g.MouseLeave += See; x.GotKeyboardFocus += See; x.LostKeyboardFocus += See;
            Point? press = null; b.PreviewMouseLeftButtonDown += (s, e) => press = e.GetPosition(this); b.PreviewMouseLeftButtonUp += (s, e) => press = null;
            b.PreviewMouseMove += (s, e) => { if (press == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press.Value).Length < 6) return; press = null; b.ReleaseMouseCapture(); dragged = true; try { Dragging.File(this, NotePics.At(name), img.Source, DragDropEffects.Copy); } finally { dragged = false; } };
            async void Load() { var i = await NotePics.Load(name, 1400); if (i == null) { x.Visibility = Visibility.Collapsed; return; } img.Source = i; img.MaxWidth = i.PixelWidth; b.Visibility = Visibility.Visible; Anim.Grow(b, .96); }
            Load(); return g;
        }

        void Fill()
        {
            all.Sort((a, b) => b.When.CompareTo(a.When)); var words = Search.Words(search.Text); var seen = all.Where(m => words.All(x => Search.Has((m.Title ?? "") + " " + (m.Text ?? ""), x))).ToList(); int i = 0;
            // Les lignes déjà là sont gardées : la liste ne clignote pas pendant qu'on écrit.
            foreach (var m in seen)
            {
                var b = list.Children.OfType<Button>().FirstOrDefault(x => x.Tag == m); if (b == null) list.Children.Insert(i, b = Line(m)); else if (list.Children.IndexOf(b) != i) { list.Children.Remove(b); list.Children.Insert(i, b); Anim.Enter(b, 0, 8); } i++;
                var row = (DockPanel)b.Content; Thumb((Border)row.Children[0], m.Images?.FirstOrDefault()); var s = (StackPanel)row.Children[1]; var head = (DockPanel)s.Children[0]; head.Children[0].Visibility = Reminders.Of(m).Count > 0 ? Visibility.Visible : Visibility.Collapsed; ((TextBlock)head.Children[1]).Text = m.Name; ((TextBlock)s.Children[1]).Text = Ago(new DateTime(m.When)) + "   " + (string.IsNullOrWhiteSpace(m.Title) ? m.Line(1) : m.Line(0)); AutomationProperties.SetName(b, m.Name);
                AutomationProperties.SetItemStatus(b, m == now ? "affiché" : ""); if (m == now) b.SetResourceReference(BackgroundProperty, "FillHover"); else b.ClearValue(BackgroundProperty);
            }
            while (list.Children.Count > i) list.Children.RemoveAt(i);
        }
        Button Line(Memo m)
        {
            var b = new Button { Tag = m, Content = new DockPanel { Children = { new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 0, 0, 0), Visibility = Visibility.Collapsed }.With(p => { DockPanel.SetDock(p, Dock.Right); AutomationProperties.SetAutomationId(p, "note-thumb"); }), Ui.Stack(new DockPanel { Children = { Ui.Glyph("\uEA8F", 11, "Orange").With(g => { DockPanel.SetDock(g, Dock.Right); g.Margin = new Thickness(6, 0, 0, 0); AutomationProperties.SetAutomationId(g, "note-bell"); }), Ui.Text("", 13, true) } }, Ui.Text("", 12, false, "Fg2").With(t => t.Margin = new Thickness(0, 3, 0, 0))) } }, Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(12, 8, 12, 9), Margin = new Thickness(0, 0, 0, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(b, "note"); b.Click += (s, e) => { Show(m); text.Focus(); text.CaretIndex = text.Text.Length; }; return b;
        }
        /// <summary>La première image de la note, au bout de sa ligne.</summary>
        static async void Thumb(Border b, string name)
        {
            if ((string)b.Tag == name) return; b.Tag = name; if (name == null) { b.Visibility = Visibility.Collapsed; b.Background = null; return; }
            var i = await NotePics.Load(name, 160); if ((string)b.Tag != name) return; b.Background = i == null ? null : new ImageBrush(i) { Stretch = Stretch.UniformToFill }; b.Visibility = i == null ? Visibility.Collapsed : Visibility.Visible;
        }
        static string Ago(DateTime d) => d.Date == DateTime.Today ? d.ToString("HH:mm") : d.Date == DateTime.Today.AddDays(-1) ? "Hier" : d.ToString(d.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy", Day.French);

        static void Store()
        {
            save.Stop(); if (!dirty) return;
            try
            {
                Directory.CreateDirectory(Log.Dir); var tmp = File_ + ".tmp"; using (var s = File.Create(tmp)) { new DataContractJsonSerializer(typeof(List<Memo>)).WriteObject(s, all.Where(m => !m.Empty).ToList()); s.Flush(true); }
                if (File.Exists(File_)) File.Replace(tmp, File_, File_ + ".avant"); else File.Move(tmp, File_); dirty = false;
            }
            catch (Exception e) { Log.Write("Enregistrement des notes", e); }
        }
        public static List<Memo> Parse(byte[] json)
        {
            using (var s = new MemoryStream(json))
            {
                var l = (List<Memo>)new DataContractJsonSerializer(typeof(List<Memo>)).ReadObject(s) ?? throw new InvalidDataException("Notes vides"); l.RemoveAll(m => m == null);
                foreach (var m in l.Where(m => m.Id == null)) { m.Id = Guid.NewGuid().ToString("N"); dirty = true; } return l; // notes d'avant les sauvegardes
            }
        }
        static List<Memo> Read()
        {
            foreach (var f in new[] { File_, File_ + ".avant" })
                if (File.Exists(f))
                    try { var l = Parse(File.ReadAllBytes(f)); var used = new HashSet<string>(l.Where(m => m.Images != null).SelectMany(m => m.Images)); System.Threading.Tasks.Task.Run(() => NotePics.Clean(used)); return l; }
                    catch (Exception e) { Log.Write("Notes illisibles, copie gardée", e); try { File.Copy(f, f + ".illisible", true); } catch { } }
            return new List<Memo>();
        }
    }
}
