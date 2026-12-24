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
        [DataMember] public string Title = "", Text = ""; [DataMember] public long When; [DataMember(EmitDefaultValue = false)] public string Id = Guid.NewGuid().ToString("N"); [DataMember(EmitDefaultValue = false)] public List<Alert> Alerts;
        public bool Empty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Text);
        public string Name => !string.IsNullOrWhiteSpace(Title) ? Title.Trim() : Line(0) ?? "Nouvelle note";
        public string Line(int n) => (Text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "").Skip(n).FirstOrDefault();
    }

    /// <summary>Les notes, comme dans l'app Notes du Mac : la liste à gauche, la note à droite, enregistrée toute seule.</summary>
    class Notes : Pane
    {
        public static readonly string File_ = Path.Combine(Log.Dir, "notes.json"); static Notes open; static Settings S => Settings.Current;
        public static IntPtr Shown => open?.Handle ?? IntPtr.Zero;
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
                var here = All.FirstOrDefault(x => x.Id == m.Id || x.Title == m.Title && x.Text == m.Text); if (here != null && here.When >= m.When) continue;
                if (here != null) all.Remove(here); all.Add(m);
            }
            Changed();
        }

        protected override bool Full { get => S.NotesFull; set => S.NotesFull = value; }
        readonly WrapPanel alerts = new WrapPanel { Margin = new Thickness(33, 0, 24, 4) }; string shown = ""; readonly StackPanel list = new StackPanel { Margin = new Thickness(8, 0, 8, 8) }; readonly TextBox search = new TextBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(8, 0, 8, 10) };
        readonly TextBox title = Plain("note-title", "Titre", 22), text = Plain("note-text", "Note", 15); readonly TextBlock when = Ui.Text("", 12, false, "Fg2"), hint = Ui.Text("Titre", 22, true, "Fg2"); readonly Button undo, trash;
        Memo now, gone; bool filling;

        static TextBox Plain(string id, string name, double size)
        {
            var b = new TextBox { FontSize = size, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0) }; b.SetResourceReference(ForegroundProperty, "Fg"); b.SetResourceReference(TextBoxBase.CaretBrushProperty, "Accent"); b.SetResourceReference(TextBoxBase.SelectionBrushProperty, "Accent");
            AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); return b;
        }

        Notes(DockWindow dock) : base(dock, "Notes", "notes", "notes-", 260)
        {
            MinWidth = 640; MinHeight = 380; _ = All;
            var plus = Ui.Icon("\uE70F", "Nouvelle note", New, 16); AutomationProperties.SetAutomationId(plus, "note-new"); WindowChrome.SetIsHitTestVisibleInChrome(plus, true); plus.Margin = new Thickness(0, 7, 8, 9); plus.HorizontalAlignment = HorizontalAlignment.Right;
            var top = plus;
            var look = new Grid(); var ask = Ui.Text("Rechercher", 13, false, "Fg2"); ask.IsHitTestVisible = false; ask.Margin = new Thickness(20, 0, 0, 10); look.Children.Add(search); look.Children.Add(ask); AutomationProperties.SetName(search, "Rechercher une note");
            search.TextChanged += (s, e) => { ask.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            undo = Ui.Row("\uE7A7", "Annuler la suppression", () => { all.Add(gone); var back = gone; gone = null; undo.Visibility = Visibility.Collapsed; Changed(); Show(back); }, null, "Accent"); undo.Margin = new Thickness(12, 0, 12, 12); undo.Visibility = Visibility.Collapsed;
            var column = new DockPanel(); foreach (var (e, d) in new (UIElement, Dock)[] { (top, Dock.Top), (look, Dock.Top), (undo, Dock.Bottom) }) { DockPanel.SetDock(e, d); column.Children.Add(e); } column.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.NoWrap; text.AcceptsReturn = text.AcceptsTab = true; text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); hint.Opacity = .6; trash = Ui.Icon("\uE74D", "Supprimer la note", Delete, 15); AutomationProperties.SetAutomationId(trash, "note-delete"); WindowChrome.SetIsHitTestVisibleInChrome(trash, true);
            var line = new DockPanel { Margin = new Thickness(33, 0, 24, 6) }; DockPanel.SetDock(trash, Dock.Right); line.Children.Add(trash); line.Children.Add(when);
            var head = new Grid { Margin = new Thickness(30, 0, 24, 8) }; head.Children.Add(hint); head.Children.Add(title); text.Margin = new Thickness(30, 0, 8, 20);
            var page = new DockPanel { Margin = new Thickness(0, 14, 0, 0) }; DockPanel.SetDock(line, Dock.Top); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(alerts, Dock.Top); page.Children.Add(line); page.Children.Add(head); page.Children.Add(alerts); page.Children.Add(text); Frame(column, page);

            title.TextChanged += (s, e) => Typed(); text.TextChanged += (s, e) => Typed();
            title.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Down) { e.Handled = true; text.Focus(); text.CaretIndex = 0; } };
            DataObject.AddPastingHandler(title, (s, e) => // plusieurs lignes collées dans le titre : la suite va dans la note
            {
                if (!(e.DataObject.GetData(DataFormats.UnicodeText) is string p) || !p.Trim().Contains("\n")) return; e.CancelCommand();
                var parts = p.Trim().Split(new[] { '\n' }, 2); title.SelectedText = parts[0].Trim(); text.Text = parts[1] + (text.Text == "" ? "" : "\r\n" + text.Text); text.Focus(); text.CaretIndex = parts[1].Length;
            });
            PreviewKeyDown += (s, e) => { if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; New(); } };
            Closed += (s, e) => { Store(); open = null; all.RemoveAll(m => m.Empty); };
        }
        void Start() { Fill(); if (all.Count == 0) New(); else { Show(all[0]); text.Focus(); text.CaretIndex = text.Text.Length; } }

        void New() { search.Text = ""; var m = all.FirstOrDefault(x => x.Empty); if (m == null) { m = new Memo(); all.Insert(0, m); } m.When = DateTime.Now.Ticks; now = null; Show(m); title.Focus(); }
        void Show(Memo m)
        {
            if (now != m && now?.Empty == true) all.Remove(now); // une note laissée vide ne reste pas
            bool other = now != m; now = m; filling = true; title.IsUndoEnabled = text.IsUndoEnabled = false; title.Text = m.Title ?? ""; text.Text = m.Text ?? ""; title.IsUndoEnabled = text.IsUndoEnabled = true; filling = false; text.ScrollToHome();
            Tell(); Fill(); if (other && IsLoaded) { Anim.Enter(title, 0, 8); Anim.Enter(text, 0, 14); }
        }
        void Tell() { hint.Visibility = title.Text == "" ? Visibility.Visible : Visibility.Collapsed; when.Text = new DateTime(now.When).ToString("d MMMM yyyy 'à' HH:mm", Day.French); trash.Visibility = now.Empty ? Visibility.Hidden : Visibility.Visible; Remind(); }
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
            if (now == null || now.Empty) return; var m = now; all.Remove(m); gone = m; undo.Visibility = Visibility.Visible; Anim.Enter(undo, 0, 10); now = null; Changed(); if (all.Count == 0) New(); else Show(all.OrderByDescending(x => x.When).First());
        }

        void Fill()
        {
            all.Sort((a, b) => b.When.CompareTo(a.When)); var words = Search.Words(search.Text); var seen = all.Where(m => words.All(x => Search.Has((m.Title ?? "") + " " + (m.Text ?? ""), x))).ToList(); int i = 0;
            // Les lignes déjà là sont gardées : la liste ne clignote pas pendant qu'on écrit.
            foreach (var m in seen)
            {
                var b = list.Children.OfType<Button>().FirstOrDefault(x => x.Tag == m); if (b == null) list.Children.Insert(i, b = Line(m)); else if (list.Children.IndexOf(b) != i) { list.Children.Remove(b); list.Children.Insert(i, b); Anim.Enter(b, 0, 8); } i++;
                var s = (StackPanel)b.Content; var head = (DockPanel)s.Children[0]; head.Children[0].Visibility = Reminders.Of(m).Count > 0 ? Visibility.Visible : Visibility.Collapsed; ((TextBlock)head.Children[1]).Text = m.Name; ((TextBlock)s.Children[1]).Text = Ago(new DateTime(m.When)) + "   " + (string.IsNullOrWhiteSpace(m.Title) ? m.Line(1) : m.Line(0)); AutomationProperties.SetName(b, m.Name);
                AutomationProperties.SetItemStatus(b, m == now ? "affiché" : ""); if (m == now) b.SetResourceReference(BackgroundProperty, "FillHover"); else b.ClearValue(BackgroundProperty);
            }
            while (list.Children.Count > i) list.Children.RemoveAt(i);
        }
        Button Line(Memo m)
        {
            var b = new Button { Tag = m, Content = Ui.Stack(new DockPanel { Children = { Ui.Glyph("\uEA8F", 11, "Orange").With(g => { DockPanel.SetDock(g, Dock.Right); g.Margin = new Thickness(6, 0, 0, 0); AutomationProperties.SetAutomationId(g, "note-bell"); }), Ui.Text("", 13, true) } }, Ui.Text("", 12, false, "Fg2").With(t => t.Margin = new Thickness(0, 3, 0, 0))), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(12, 8, 12, 9), Margin = new Thickness(0, 0, 0, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(b, "note"); b.Click += (s, e) => { Show(m); text.Focus(); text.CaretIndex = text.Text.Length; }; return b;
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
                    try { return Parse(File.ReadAllBytes(f)); }
                    catch (Exception e) { Log.Write("Notes illisibles, copie gardée", e); try { File.Copy(f, f + ".illisible", true); } catch { } }
            return new List<Memo>();
        }
    }
}
