using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Docks
{
    /// <summary>Un ensemble de réglages à appliquer d'un clic. Ce qui est absent (null) n'est pas touché.</summary>
    [DataContract]
    class Mode
    {
        [DataMember] public string Name, Glyph;
        /// <summary>Sortie du son, et son nom pour l'afficher même débranchée.</summary>
        [DataMember] public string Output, OutputName;
        /// <summary>En pourcentage.</summary>
        [DataMember] public int? Volume, Light;
        [DataMember] public bool? Dnd, Awake;
        /// <summary>Animations des paroles pendant ce mode, comme « LyricsStyle » ; -1 : ne pas changer. Absent, le mode Jeu n'en a aucune.</summary>
        [DataMember(EmitDefaultValue = false)] public int? Lyrics;
        public int LyricsNow => Lyrics ?? (Glyph == "\uE7FC" ? 2 : -1);
    }

    static class Modes
    {
        public static List<Mode> Defaults() => new List<Mode>
        {
            new Mode { Name = "Jeu", Glyph = "\uE7FC", Dnd = true, Awake = true },
            new Mode { Name = "Travail", Glyph = "\uE821", Dnd = false, Volume = 30 },
            new Mode { Name = "Nuit", Glyph = "\uEC46", Dnd = true, Volume = 20, Light = 20 },
        };

        public static Mode Active { get; private set; }
        /// <summary>Les animations des paroles : celles du mode en cours s'il en décide, sinon celles des réglages.</summary>
        public static int LyricsStyle => Active?.LyricsNow is int v && v >= 0 ? v : Settings.Current.LyricsStyle;
        public static readonly (int value, string name)[] LyricsStyles = { (0, "Mot par mot"), (1, "Simples"), (2, "Aucune") };
        // Pour revenir comme avant ; ce que l'utilisateur a changé entre-temps n'est pas défait.
        static readonly List<Func<Task>> undo = new List<Func<Task>>(); static bool busy;
        // La luminosité d'avant le mode, écran par écran : elle revient toujours, même baissée à la main entre-temps.
        static Dictionary<string, int> lights;

        /// <summary>Passe à ce mode, ou le quitte (null). À appeler depuis le fil de l'interface.</summary>
        public static async Task Use(Mode m)
        {
            Active = m; if (busy) return; busy = true; // un clic pendant le changement est pris en compte juste après
            try { do { m = Active; await Apply(m); } while (Active != m); }
            finally { busy = false; }
        }
        static async Task Apply(Mode m)
        {
            try
            {
                foreach (var u in Enumerable.Reverse(undo).ToList()) await u(); undo.Clear(); var calm = Quiet(m?.Dnd); if (m == null) { await Light(null); await calm; return; }
                if (m.Output != null)
                {
                    string Now() => Audio.Devices().FirstOrDefault(o => o.Default)?.Id;
                    var was = Now(); if (was != m.Output && Audio.Devices().Any(o => o.Id == m.Output)) { Audio.SetDevice(m.Output); await Task.Delay(150); undo.Add(async () => { if (Now() != m.Output) return; Audio.SetDevice(was); await Task.Delay(150); }); }
                }
                if (m.Volume != null && Audio.Volume >= 0)
                {
                    float was = Audio.Volume, want = m.Volume.Value / 100f; bool muted = Audio.Muted; Audio.Volume = want; Audio.Muted = false;
                    undo.Add(() => { if (Math.Abs(Audio.Volume - want) < .015) { Audio.Volume = was; Audio.Muted = muted; } return Task.CompletedTask; });
                }
                if (m.Awake is bool on && Docks.Awake.Active != on) { Docks.Awake.Set(on); undo.Add(() => { if (Docks.Awake.Active == on) Docks.Awake.Set(!on); return Task.CompletedTask; }); }
                await Light(m.Light); await calm;
            }
            catch (Exception e) { Log.Write("Mode " + m?.Name, e); }
        }
        static Task quiet = Task.CompletedTask; static bool? hushed;
        /// <summary>Ne pas déranger, à part : le service de Windows met parfois plusieurs secondes à répondre, et le reste ne doit pas l'attendre.</summary>
        static Task Quiet(bool? want)
        {
            quiet = quiet.ContinueWith(_ =>
            {
                if (hushed is bool set && want != set) { if (Docks.Dnd.Get() == set) Docks.Dnd.Set(!set); hushed = null; }
                if (want is bool on && Docks.Dnd.Get() != on && Docks.Dnd.Set(on)) hushed = on;
            }, TaskScheduler.Default);
            return Task.WhenAny(quiet, Task.Delay(2500));
        }
        /// <summary>Met les écrans à cette luminosité, ou à celle d'avant le mode (null).</summary>
        static async Task Light(int? percent)
        {
            var all = await Brightness.Read(); bool leaving = Active == null; if (leaving && lights == null) return;
            // Au retour d'un jeu, un écran met parfois un instant à répondre.
            for (int i = 0; leaving && i < 4 && lights.Keys.Any(k => all.All(s => s.Name != k)); i++) { await Task.Delay(700); all = await Brightness.Read(); }
            if (lights == null) lights = new Dictionary<string, int>();
            foreach (var s in all)
            {
                if (!lights.TryGetValue(s.Name, out var was)) { if (leaving) continue; lights[s.Name] = was = s.Value; }
                int want = percent is int p ? s.Min + (int)Math.Round((s.Max - s.Min) * p / 100.0) : was; if (s.Value != want) Brightness.Set(s, want);
            }
            if (leaving) lights = null; Brightness.Stamp++;
        }

        /// <summary>La rangée de boutons du panneau Paramètres.</summary>
        public static UIElement Row(PanelWindow w, Action<Func<PanelWindow, UIElement>> go)
        {
            var list = Settings.Current.Modes; var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 }; var all = new List<(Mode m, Button b)>();
            foreach (var m in list)
            {
                var c = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; c.Children.Add(Ui.Glyph(m.Glyph, 14)); c.Children.Add(Ui.Text(m.Name, 12).With(t => t.Margin = new Thickness(7, 0, 0, 0)));
                var b = Ui.Pill("", async () => { var done = Use(Active == m ? null : m); Show(); await done; Show(); }); b.Content = c; b.Padding = new Thickness(6, 4, 6, 4); b.Margin = new Thickness(row.Children.Count == 0 ? 0 : 3, 0, row.Children.Count == list.Count - 1 ? 0 : 3, 0);
                AutomationProperties.SetName(b, "Mode " + m.Name); AutomationProperties.SetAutomationId(b, "cc-mode-" + row.Children.Count); b.MouseRightButtonUp += (s, e) => { e.Handled = true; go(x => Edit(x, m)); };
                all.Add((m, b)); row.Children.Add(b);
            }
            void Show()
            {
                foreach (var (m, b) in all)
                {
                    bool on = Active == m; b.SetResourceReference(Control.BackgroundProperty, on ? "Accent" : "Fill"); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé");
                    foreach (TextBlock t in ((StackPanel)b.Content).Children) if (on) t.Foreground = Brushes.White; else t.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
                }
            }
            Show(); return row;
        }

        static UIElement Edit(PanelWindow w, Mode m)
        {
            var root = new StackPanel { Width = Ui.Wide, Margin = new Thickness(0, 0, 6, 0) }; root.Children.Add(Ui.Title("Mode " + m.Name));
            var name = new TextBox { Style = (Style)Application.Current.Resources["Field"], Text = m.Name, MaxLength = 14, Margin = new Thickness(0, 0, 0, 4) }; AutomationProperties.SetName(name, "Nom du mode");
            name.TextChanged += (s, e) => { if (name.Text.Trim() != "") { m.Name = name.Text.Trim(); Settings.Save(); } }; root.Children.Add(name);
            Choice("Ne pas déranger", () => m.Dnd, v => m.Dnd = v); Choice("Écran toujours allumé", () => m.Awake, v => m.Awake = v);
            Amount("Volume", () => m.Volume, v => m.Volume = v); Amount("Luminosité", () => m.Light, v => m.Light = v);
            root.Children.Add(Ui.Head("Animations des paroles")); var moves = new StackPanel(); root.Children.Add(moves); Moves();
            root.Children.Add(Ui.Head("Sortie du son")); var outs = new StackPanel(); root.Children.Add(outs); Outs();
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            void Choice(string text, Func<bool?> get, Action<bool?> set)
            {
                var all = new bool?[] { null, true, false }; root.Children.Add(Ui.Head(text));
                root.Children.Add(new Segments(new[] { "Ne pas changer", "Oui", "Non" }, Array.IndexOf(all, get()), i => { set(all[i]); Settings.Save(); }, n => (text + " : " + n, null), 4, true) { Margin = new Thickness(8, 0, 8, 4) });
            }
            void Amount(string text, Func<int?> get, Action<int?> set)
            {
                Slider s = null; CheckBox c = null; string Label() => text + (get() is int v ? $" : {v} %" : "");
                c = Ui.Switch(Label(), get() != null, on => { set(on ? (int)Math.Round(s.Value) : (int?)null); Settings.Save(); Show(); }); s = Ui.Slider(text, 0, 100, get() ?? 50, v => { if (get() == null) return; set((int)Math.Round(v)); Settings.Save(); Show(); });
                root.Children.Add(c); root.Children.Add(s); Show();
                void Show() { ((TextBlock)c.Content).Text = Label(); s.Visibility = get() == null ? Visibility.Collapsed : Visibility.Visible; }
            }
            void Moves()
            {
                moves.Children.Clear(); foreach (var (v, text) in new[] { (-1, "Ne pas changer") }.Concat(LyricsStyles)) moves.Children.Add(Ui.Row(v < 0 ? "\uE711" : "\uE8D6", text, () => { m.Lyrics = v; Settings.Save(); Moves(); }, Ui.Tick(v == m.LyricsNow)));
            }
            void Outs()
            {
                outs.Children.Clear(); var l = Audio.Devices().Select(o => (id: o.Id, name: o.Name)).ToList(); if (m.Output != null && l.All(o => o.id != m.Output)) l.Add((m.Output, m.OutputName + " (débranché)"));
                l.Insert(0, (null, "Ne pas changer"));
                foreach (var (id, text) in l) outs.Children.Add(Ui.Row(id == null ? "\uE711" : "\uE767", text, () => { m.Output = id; m.OutputName = text; Settings.Save(); Outs(); }, Ui.Tick(id == m.Output)));
            }
        }
    }
}
