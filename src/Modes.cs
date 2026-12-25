using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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
        [DataMember] public bool? Dnd, Awake; [DataMember(EmitDefaultValue = false)] public bool? Dark;
        /// <summary>Chaque jour, le mode vient tout seul à cette heure et s'en va à l'autre (minutes depuis minuit) ; From null : jamais.</summary>
        [DataMember(EmitDefaultValue = false)] public int? From, Until;
        /// <summary>Le début de la plage où il a été quitté à la main : il ne revient pas avant la suivante.</summary>
        [DataMember(EmitDefaultValue = false)] public string Left;
        public int Start => From ?? 22 * 60; public int End => Until ?? 7 * 60; public static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";
        /// <summary>Vient tout seul quand un jeu est ouvert, et s'en va avec lui. Absent : le mode Jeu, oui.</summary>
        [DataMember(EmitDefaultValue = false)] public bool? Games;
        public bool IsGame => Glyph == "\uE7FC"; public bool ForGames => Games ?? IsGame;
        /// <summary>Animations des paroles pendant ce mode, comme « LyricsStyle » ; -1 : ne pas changer. Absent, le mode Jeu n'en a aucune.</summary>
        [DataMember(EmitDefaultValue = false)] public int? Lyrics;
        public int LyricsNow => Lyrics ?? (IsGame ? 2 : -1);
    }

    /// <summary>Comment c'était avant le mode en cours : gardé sur le disque, pour que tout revienne même si le PC a été éteint pendant.</summary>
    [DataContract]
    class Before
    {
        [DataMember(EmitDefaultValue = false)] public string Output, OutputSet; [DataMember(EmitDefaultValue = false)] public float? Volume; [DataMember(EmitDefaultValue = false)] public float VolumeSet; [DataMember(EmitDefaultValue = false)] public bool Muted;
        /// <summary>Ce que le mode a mis : l'inverse revient.</summary>
        [DataMember(EmitDefaultValue = false)] public bool? Dnd, Dark;
        /// <summary>La luminosité, écran par écran : elle revient toujours, même baissée à la main entre-temps.</summary>
        [DataMember(EmitDefaultValue = false)] public Dictionary<string, int> Lights;
        static string File_ => Path.Combine(Log.Dir, "mode.json");
        public void Save()
        {
            try
            {
                if (Output == null && Volume == null && Dnd == null && Dark == null && Lights == null) { File.Delete(File_); return; }
                using (var s = File.Create(File_)) new DataContractJsonSerializer(typeof(Before), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).WriteObject(s, this);
            }
            catch (Exception e) { Log.Write("Réglages d'avant le mode", e); }
        }
        public static Before Load()
        {
            try { if (!File.Exists(File_)) return null; using (var s = File.OpenRead(File_)) return (Before)new DataContractJsonSerializer(typeof(Before), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(s); }
            catch (Exception e) { Log.Write("Réglages d'avant le mode", e); return null; }
        }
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
        static Before before = new Before();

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
                foreach (var u in Enumerable.Reverse(undo).ToList()) await u(); undo.Clear(); var calm = Quiet(m?.Dnd); if (m == null) { await Light(null); before.Save(); await calm; return; }
                if (m.Output != null)
                {
                    string Now() => Audio.Devices().FirstOrDefault(o => o.Default)?.Id;
                    var was = Now(); if (was != m.Output && Audio.Devices().Any(o => o.Id == m.Output)) { Audio.SetDevice(m.Output); await Task.Delay(150); before.Output = was; before.OutputSet = m.Output; undo.Add(Heard); }
                }
                if (m.Volume != null && Audio.Volume >= 0)
                {
                    float was = Audio.Volume, want = m.Volume.Value / 100f; bool muted = Audio.Muted; Audio.Volume = want; Audio.Muted = false;
                    before.Volume = was; before.VolumeSet = want; before.Muted = muted; undo.Add(Loud);
                }
                if (m.Awake is bool on && Docks.Awake.Active != on) { Docks.Awake.Set(on); undo.Add(() => { if (Docks.Awake.Active == on) Docks.Awake.Set(!on); return Task.CompletedTask; }); }
                if (m.Dark is bool dark && Theme.Dark != dark) { before.Dark = dark; undo.Add(Shade); await Task.Run(() => Theme.SetDark(dark)); }
                await Light(m.Light); before.Save(); await calm;
            }
            catch (Exception e) { Log.Write("Mode " + m?.Name, e); }
        }
        // Chaque retour en arrière ne défait que ce qui n'a pas été changé à la main depuis.
        static async Task Heard() { var (was, set) = (before.Output, before.OutputSet); before.Output = before.OutputSet = null; if (was == null || Audio.Devices().FirstOrDefault(o => o.Default)?.Id != set) return; Audio.SetDevice(was); await Task.Delay(150); }
        static Task Loud() { if (before.Volume is float was && Math.Abs(Audio.Volume - before.VolumeSet) < .015) { Audio.Volume = was; Audio.Muted = before.Muted; } before.Volume = null; return Task.CompletedTask; }
        static Task Shade() { var set = before.Dark; before.Dark = null; return set == null || Theme.Dark != set ? Task.CompletedTask : Task.Run(() => Theme.SetDark(!set.Value)); }

        // ---- Tous les jours, à son heure
        static readonly DateTime born = DateTime.UtcNow; static bool resumed; static Mode was; static readonly Dictionary<Mode, DateTime> began = new Dictionary<Mode, DateTime>(); static DateTime edited;
        /// <summary>Une heure vient d'être changée : on attend qu'elle ne bouge plus.</summary>
        public static void Edited() { edited = DateTime.UtcNow; Settings.Save(); }
        /// <summary>Appelé chaque seconde.</summary>
        public static void Tick()
        {
            if (busy || (DateTime.UtcNow - born).TotalSeconds < 4) return; // le son et les écrans ont le temps de répondre
            if (!resumed)
            {
                resumed = true; if (Active == null && Before.Load() is Before left) { before = left; undo.Add(Heard); undo.Add(Loud); undo.Add(Shade); _ = Use(null); return; }
            }
            if (WithGame()) return;
            if ((DateTime.UtcNow - edited).TotalSeconds < 2.5) return; var now = DateTime.Now;
            foreach (var m in Settings.Current.Modes)
            {
                if (m.From == null) { began.Remove(m); continue; }
                int lasts = (m.End - m.Start + 1440) % 1440; var start = now.Date.AddMinutes(m.Start); if (start > now) start = start.AddDays(-1); bool inside = now < start.AddMinutes(lasts == 0 ? 1440 : lasts); var stamp = start.ToString("s", CultureInfo.InvariantCulture);
                if (began.TryGetValue(m, out var had) && !(inside && had == start)) { began.Remove(m); if (Active == m && !inside) { was = null; _ = Use(null); return; } }
                if (!inside || m.Left == stamp) continue;
                if (Active == m) began[m] = start;
                else if (Active == null)
                {
                    if (was == m && began.Remove(m)) { m.Left = stamp; Settings.Save(); continue; } // quitté à la main
                    began[m] = start; was = m; _ = Use(m); DockWindow.Here?.Notify(() => Toast.Badge(m.Glyph, "Accent"), "Mode " + m.Name, "Jusqu'à " + Mode.Clock(m.End), keep: false); return;
                }
            }
            was = Active;
        }

        static Mode played; static uint skip;
        /// <summary>Un jeu s'ouvre ou se ferme : vrai si le mode vient de changer.</summary>
        static bool WithGame()
        {
            uint game = Playing.Game;
            if (played != null)
            {
                if (Active != played) { played = null; skip = game; return false; } // changé à la main : pas de retour pendant ce jeu
                if (game != 0 && played.ForGames) return false;
                played = null; was = null; _ = Use(null); return true;
            }
            if (game == 0) { skip = 0; return false; }
            if (Active != null || game == skip || !(Settings.Current.Modes.FirstOrDefault(m => m.ForGames) is Mode mine)) return false;
            played = mine; _ = Use(mine); return true;
        }

        static Task quiet = Task.CompletedTask;
        /// <summary>Ne pas déranger, à part : le service de Windows met parfois plusieurs secondes à répondre, et le reste ne doit pas l'attendre.</summary>
        static Task Quiet(bool? want)
        {
            quiet = quiet.ContinueWith(_ =>
            {
                var time = System.Diagnostics.Stopwatch.StartNew(); var had = before.Dnd; if (had is bool set && want != set) { if (Docks.Dnd.Get() == set) Docks.Dnd.Set(!set); before.Dnd = null; }
                if (want is bool on && Docks.Dnd.Get() != on && Docks.Dnd.Set(on)) before.Dnd = on;
                if (time.Elapsed.TotalSeconds > 5) Log.Write($"Ne pas déranger : Windows a mis {time.Elapsed.TotalSeconds:0} s à répondre");
                if (before.Dnd != had) Application.Current?.Dispatcher.BeginInvoke(new Action(before.Save));
            }, TaskScheduler.Default);
            return Task.WhenAny(quiet, Task.Delay(2500));
        }
        /// <summary>Met les écrans à cette luminosité, ou à celle d'avant le mode (null).</summary>
        static async Task Light(int? percent)
        {
            var all = await Brightness.Read(); bool leaving = Active == null; if (leaving && before.Lights == null) return;
            // Au retour d'un jeu, un écran met parfois un instant à répondre.
            for (int i = 0; leaving && i < 4 && before.Lights.Keys.Any(k => all.All(s => s.Name != k)); i++) { await Task.Delay(700); all = await Brightness.Read(); }
            var lights = before.Lights = before.Lights ?? new Dictionary<string, int>();
            foreach (var s in all)
            {
                if (!lights.TryGetValue(s.Name, out var was)) { if (leaving) continue; lights[s.Name] = was = s.Value; }
                int want = percent is int p ? s.Min + (int)Math.Round((s.Max - s.Min) * p / 100.0) : was; if (s.Value != want) Brightness.Set(s, want);
            }
            if (leaving) before.Lights = null; Brightness.Stamp++;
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
            root.Children.Add(Ui.Row("\uE823", m.From == null ? "Tous les jours, à une heure…" : $"Tous les jours, {Mode.Clock(m.Start)} – {Mode.Clock(m.End)}", () => { w.Dismiss(); Prefs.Mode_(DockWindow.Here, m); }));
            Choice("Ne pas déranger", () => m.Dnd, v => m.Dnd = v); Choice("Écran toujours allumé", () => m.Awake, v => m.Awake = v); Choice("Mode sombre", () => m.Dark, v => m.Dark = v);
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
