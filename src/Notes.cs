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
        [DataMember] public string Title = "", Text = ""; [DataMember] public long When;
        public bool Empty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Text);
        public string Name => !string.IsNullOrWhiteSpace(Title) ? Title.Trim() : Line(0) ?? "Nouvelle note";
        public string Line(int n) => (Text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "").Skip(n).FirstOrDefault();
    }

    /// <summary>Les notes, comme dans l'app Notes du Mac : la liste à gauche, la note à droite, enregistrée toute seule.</summary>
    class Notes : Pane
    {
        static readonly string File_ = Path.Combine(Log.Dir, "notes.json"); static Notes open; static Settings S => Settings.Current;
        public static IntPtr Shown => open?.Handle ?? IntPtr.Zero;
        public static void Open(DockWindow dock) { if (open != null) { open.Come(); return; } open = new Notes(dock); open.Appear(900, 620); open.Start(); }
        /// <summary>Le dock se ferme : ce qui vient d'être écrit est enregistré.</summary>
        public static void Finish() => open?.Store();

        protected override bool Full { get => S.NotesFull; set => S.NotesFull = value; }
        readonly List<Memo> all; readonly StackPanel list = new StackPanel { Margin = new Thickness(12, 0, 12, 12) }; readonly TextBox search = new TextBox { Style = (Style)Application.Current.Resources["Field"], Margin = new Thickness(12, 0, 12, 10) };
        readonly TextBox title = Plain("note-title", "Titre", 24), text = Plain("note-text", "Note", 15); readonly TextBlock when = Ui.Text("", 12, false, "Fg2"), hint = Ui.Text("Titre", 24, true, "Fg2"); readonly Button undo, trash;
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; Memo now, gone; bool filling, dirty;

        static TextBox Plain(string id, string name, double size)
        {
            var b = new TextBox { FontSize = size, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0) }; b.SetResourceReference(ForegroundProperty, "Fg"); b.SetResourceReference(TextBoxBase.CaretBrushProperty, "Accent"); b.SetResourceReference(TextBoxBase.SelectionBrushProperty, "Accent");
            AutomationProperties.SetName(b, name); AutomationProperties.SetAutomationId(b, id); return b;
        }

        Notes(DockWindow dock) : base(dock, "Notes", "notes", "notes-", 260)
        {
            MinWidth = 640; MinHeight = 380; all = Read();
            var plus = Ui.Icon("\uE70F", "Nouvelle note", New, 16); AutomationProperties.SetAutomationId(plus, "note-new"); WindowChrome.SetIsHitTestVisibleInChrome(plus, true); plus.Margin = new Thickness(0, 10, 12, 8);
            var top = new DockPanel(); DockPanel.SetDock(plus, Dock.Right); top.Children.Add(plus); top.Children.Add(Ui.Text("Notes", 17, true).With(t => t.Margin = new Thickness(22, 2, 0, 0)));
            var look = new Grid(); var ask = Ui.Text("Rechercher", 13, false, "Fg2"); ask.IsHitTestVisible = false; ask.Margin = new Thickness(24, 0, 0, 10); look.Children.Add(search); look.Children.Add(ask); AutomationProperties.SetName(search, "Rechercher une note");
            search.TextChanged += (s, e) => { ask.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            undo = Ui.Row("\uE7A7", "Annuler la suppression", () => { all.Add(gone); var back = gone; gone = null; undo.Visibility = Visibility.Collapsed; Changed(); Show(back); }, null, "Accent"); undo.Margin = new Thickness(12, 0, 12, 12); undo.Visibility = Visibility.Collapsed;
            var column = new DockPanel(); foreach (var (e, d) in new (UIElement, Dock)[] { (top, Dock.Top), (look, Dock.Top), (undo, Dock.Bottom) }) { DockPanel.SetDock(e, d); column.Children.Add(e); } column.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.NoWrap; text.AcceptsReturn = text.AcceptsTab = true; text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); hint.Opacity = .6; trash = Ui.Icon("\uE74D", "Supprimer la note", Delete, 15); AutomationProperties.SetAutomationId(trash, "note-delete");
            var line = new DockPanel { Margin = new Thickness(33, 0, 24, 6) }; DockPanel.SetDock(trash, Dock.Right); line.Children.Add(trash); line.Children.Add(when);
            var head = new Grid { Margin = new Thickness(30, 0, 24, 8) }; head.Children.Add(hint); head.Children.Add(title); text.Margin = new Thickness(30, 0, 8, 20);
            var page = new DockPanel { Margin = new Thickness(0, 46, 0, 0) }; DockPanel.SetDock(line, Dock.Top); DockPanel.SetDock(head, Dock.Top); page.Children.Add(line); page.Children.Add(head); page.Children.Add(text); Frame(column, page);

            title.TextChanged += (s, e) => Typed(); text.TextChanged += (s, e) => Typed(); save.Tick += (s, e) => Store();
            title.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Down) { e.Handled = true; text.Focus(); text.CaretIndex = 0; } };
            DataObject.AddPastingHandler(title, (s, e) => // plusieurs lignes collées dans le titre : la suite va dans la note
            {
                if (!(e.DataObject.GetData(DataFormats.UnicodeText) is string p) || !p.Trim().Contains("\n")) return; e.CancelCommand();
                var parts = p.Trim().Split(new[] { '\n' }, 2); title.SelectedText = parts[0].Trim(); text.Text = parts[1] + (text.Text == "" ? "" : "\r\n" + text.Text); text.Focus(); text.CaretIndex = parts[1].Length;
            });
            PreviewKeyDown += (s, e) => { if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; New(); } };
            Closed += (s, e) => { Store(); open = null; };
        }
        void Start() { Fill(); if (all.Count == 0) New(); else { Show(all[0]); text.Focus(); text.CaretIndex = text.Text.Length; } }

        void New() { search.Text = ""; var m = all.FirstOrDefault(x => x.Empty); if (m == null) { m = new Memo(); all.Insert(0, m); } m.When = DateTime.Now.Ticks; now = null; Show(m); title.Focus(); }
        void Show(Memo m)
        {
            if (now != m && now?.Empty == true) all.Remove(now); // une note laissée vide ne reste pas
            bool other = now != m; now = m; filling = true; title.IsUndoEnabled = text.IsUndoEnabled = false; title.Text = m.Title ?? ""; text.Text = m.Text ?? ""; title.IsUndoEnabled = text.IsUndoEnabled = true; filling = false; text.ScrollToHome();
            Tell(); Fill(); if (other && IsLoaded) { Anim.Enter(title, 0, 8); Anim.Enter(text, 0, 14); }
        }
        void Tell() { hint.Visibility = title.Text == "" ? Visibility.Visible : Visibility.Collapsed; when.Text = new DateTime(now.When).ToString("d MMMM yyyy 'à' HH:mm", Day.French); trash.Visibility = now.Empty ? Visibility.Hidden : Visibility.Visible; }
        void Typed()
        {
            if (filling || now == null) return; now.Title = title.Text; now.Text = text.Text; now.When = DateTime.Now.Ticks; Tell(); Changed(); Fill();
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
                var s = (StackPanel)b.Content; ((TextBlock)s.Children[0]).Text = m.Name; ((TextBlock)s.Children[1]).Text = Ago(new DateTime(m.When)) + "   " + (string.IsNullOrWhiteSpace(m.Title) ? m.Line(1) : m.Line(0)); AutomationProperties.SetName(b, m.Name);
                AutomationProperties.SetItemStatus(b, m == now ? "affiché" : ""); if (m == now) b.SetResourceReference(BackgroundProperty, "FillHover"); else b.ClearValue(BackgroundProperty);
            }
            while (list.Children.Count > i) list.Children.RemoveAt(i);
        }
        Button Line(Memo m)
        {
            var b = new Button { Tag = m, Content = Ui.Stack(Ui.Text("", 14, true), Ui.Text("", 12, false, "Fg2").With(t => t.Margin = new Thickness(0, 3, 0, 0))), Style = (Style)Application.Current.Resources["Row"], Padding = new Thickness(12, 8, 12, 9), Margin = new Thickness(0, 0, 0, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(b, "note"); b.Click += (s, e) => { Show(m); text.Focus(); text.CaretIndex = text.Text.Length; }; return b;
        }
        static string Ago(DateTime d) => d.Date == DateTime.Today ? d.ToString("HH:mm") : d.Date == DateTime.Today.AddDays(-1) ? "Hier" : d.ToString(d.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy", Day.French);

        void Changed() { dirty = true; save.Stop(); save.Start(); }
        void Store()
        {
            save.Stop(); if (!dirty) return;
            try
            {
                Directory.CreateDirectory(Log.Dir); var tmp = File_ + ".tmp"; using (var s = File.Create(tmp)) { new DataContractJsonSerializer(typeof(List<Memo>)).WriteObject(s, all.Where(m => !m.Empty).ToList()); s.Flush(true); }
                if (File.Exists(File_)) File.Replace(tmp, File_, File_ + ".avant"); else File.Move(tmp, File_); dirty = false;
            }
            catch (Exception e) { Log.Write("Enregistrement des notes", e); }
        }
        static List<Memo> Read()
        {
            foreach (var f in new[] { File_, File_ + ".avant" })
                if (File.Exists(f))
                    try { using (var s = File.OpenRead(f)) if (new DataContractJsonSerializer(typeof(List<Memo>)).ReadObject(s) is List<Memo> l) return l; }
                    catch (Exception e) { Log.Write("Notes illisibles, copie gardée", e); try { File.Copy(f, f + ".illisible", true); } catch { } }
            return new List<Memo>();
        }
    }
}
