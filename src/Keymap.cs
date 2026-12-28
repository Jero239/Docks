using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Une touche, et ce qu'elle fait à la place de son rôle habituel.</summary>
    [DataContract]
    class KeyRule
    {
        [DataMember] public int Mods, Key; [DataMember] public string Do;
        /// <summary>Pour « Une autre touche » : laquelle. Pour « Ouvrir » : quoi.</summary>
        [DataMember(EmitDefaultValue = false)] public int ToMods, To; [DataMember(EmitDefaultValue = false)] public string Path, Name;
        /// <summary>Le texte à écrire, ou la page à ouvrir.</summary>
        [DataMember(EmitDefaultValue = false)] public string Text;
        /// <summary>Seulement dans cette application : son fichier, et son nom. Aucune : partout.</summary>
        [DataMember(EmitDefaultValue = false)] public string App, AppName;
    }

    /// <summary>Les touches changées par l'utilisateur. Take est appelé par le crochet clavier, sur son fil : rien n'y attend.</summary>
    static class Keymap
    {
        public const string Other = "key", Start = "open", Nothing = "none", Write = "text", Page = "web";
        public static readonly (string head, (string id, string glyph, string name)[] all)[] Actions =
        {
            ("Musique", new[] { ("next", "\uE893", "Piste suivante"), ("prev", "\uE892", "Piste précédente"), ("play", "\uE768", "Lecture ou pause") }),
            ("Son", new[] { ("up", "\uE995", "Monter le son"), ("down", "\uE993", "Baisser le son"), ("mute", "\uE74F", "Couper le son"), ("mic", "\uF781", "Couper le micro") }),
            ("Écran", new[] { ("light", "\uE706", "Monter la luminosité"), ("dark", "\uEC8A", "Baisser la luminosité") }),
            ("Fenêtres", new[] { ("top", "\uE718", "Garder la fenêtre au premier plan"), ("mission", "\uE7C4", "Voir toutes les fenêtres"), ("find", "\uE721", "Rechercher"), ("snip", "\uE722", "Capture d'écran"), ("last", "\uE81C", "Garder les dernières secondes") }),
            ("Autre", new[] { (Start, "\uE71D", "Ouvrir une application…"), (Page, "\uE774", "Ouvrir une page web…"), (Other, "\uE765", "Faire une autre touche ou un raccourci…"), (Write, "\uE8D2", "Écrire un texte…"), ("dictate", "\uF8B1", "Dictée"), ("lock", "\uE72E", "Verrouiller le PC"), (Nothing, "\uE711", "Ne rien faire") }),
        };
        public static string Say(KeyRule r) => r.Do == null ? "" : r.Do == Other ? Name(r.ToMods, r.To) : r.Do == Start ? "Ouvrir " + r.Name : r.Do == Write || r.Do == Page ? Short(r.Text) : Actions.SelectMany(a => a.all).FirstOrDefault(a => a.id == r.Do).name ?? "";

        static string Short(string t) { t = (t ?? "").Replace("\r", "").Replace('\n', ' '); return t.Length > 32 ? t.Substring(0, 31) + "…" : t; }
        /// <summary>Tape au clavier à la place de l'utilisateur : jamais en jeu, ni devant une application administrateur.</summary>
        public static bool Types(KeyRule r) => r.Do == Other || r.Do == Write;

        // ---- Sur le fil du clavier
        static volatile KeyRule[] rules = new KeyRule[0]; static readonly KeyRule[] doing = new KeyRule[256]; static readonly int[] at = new int[256]; static readonly KeyRule none = new KeyRule { Do = Nothing };
        /// <summary>Marque les touches envoyées par le dock : elles ne sont pas changées une seconde fois.</summary>
        public static readonly IntPtr Sent = new IntPtr(0xD0C6);
        public static KeyRule[] Rules => rules;
        /// <summary>Appuyée devant une application administrateur : c'est l'assistant qui l'a prise.</summary>
        public static void Fire(int key, int mods, bool again) { var r = rules.FirstOrDefault(x => x.Key == key && x.Mods == mods && x.App == null); if (r != null && !Types(r) && (!again || Repeats(r.Do))) Do(r); }
        public static bool Any => rules.Length > 0; public static bool Waiting => grab != null;
        public static void Load() => rules = (Settings.Current.Keymap ?? new List<KeyRule>()).Where(r => r.Do != null && !((r.Do == Write || r.Do == Page) && string.IsNullOrWhiteSpace(r.Text))).OrderBy(r => r.App == null).ToArray(); // celles d'une application d'abord

        /// <summary>Vrai si la touche est prise. En jeu, une touche n'en imite jamais une autre : certains anti-triches n'aiment pas ça.</summary>
        public static bool Take(int key, bool down, Func<int, bool> held, bool game)
        {
            if (key <= 0 || key > 255) return false; int now = Environment.TickCount;
            if (grab != null) return Grab(key, down);
            var r = doing[key];
            if (!down) { if (r == null) return false; doing[key] = null; if (r.Do == Other && r.Mods == 0) Send(r, true); return true; }
            if (r != null && now - at[key] < 1500) { at[key] = now; if (r.Do == Other) { if (r.Mods == 0) Send(r, false); else Swap(r, held); } else if (Repeats(r.Do)) Run(r); return true; } // gardée enfoncée
            doing[key] = null; var all = rules; if (all.Length == 0) return false;
            int mods = (held(0x12) ? 1 : 0) | (held(0x11) ? 2 : 0) | (held(0x10) ? 4 : 0) | (held(0x5B) || held(0x5C) ? 8 : 0);
            if ((mods & 3) == 3 && held(0xA5) && !held(0xA4)) mods = mods & ~3 | 16; // Alt Gr, que Windows annonce comme Ctrl + Alt : il écrit €, @, #…
            string front = null; bool Here(KeyRule x) => x.App == null || string.Equals(x.App, front ?? (front = InFront()), StringComparison.OrdinalIgnoreCase);
            r = all.FirstOrDefault(x => x.Key == key && x.Mods == mods && Here(x));
            // Une touche de son ou de musique reste changée même si une autre est tenue (courir dans un jeu…), sauf Maj + volume, pris par la luminosité.
            if (r == null && key >= 0xA6 && key <= 0xB7 && !(Shortcuts.LightOn && mods == 4 && (key == 0xAE || key == 0xAF))) r = all.FirstOrDefault(x => x.Key == key && x.Mods == 0 && Here(x));
            if (r == null || game && Types(r)) return false; doing[key] = r; at[key] = now;
            if ((mods & 9) != 0) { keybd_event(0xFF, 0, 0, Sent); keybd_event(0xFF, 0, 2, Sent); } // sinon relâcher Win ou Alt ouvrirait un menu
            if (r.Do == Write || r.Do == Other && r.Mods != 0) Swap(r, held); else if (r.Do == Other) Send(r, false); else Run(r); return true;
        }
        static string InFront() { var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) return ""; Native.GetWindowThreadProcessId(h, out var pid); return System.IO.Path.GetFileName(Running.ExeOf(pid) ?? ""); }
        /// <summary>Un raccourci à la place d'un autre : les touches tenues sont relâchées le temps de l'envoyer, puis rendues. Tout part d'un coup, rien ne peut s'y glisser.</summary>
        static void Swap(KeyRule r, Func<int, bool> held)
        {
            var l = new List<Input>(); void K(int k, bool up) => l.Add(new Input { type = 1, key = (ushort)k, scan = (ushort)MapVirtualKey((uint)k, 0), flags = (uint)((up ? 2 : 0) | (Far(k) ? 1 : 0)), extra = Sent });
            var down = new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C }.Where(held).ToList(); foreach (var k in down) K(k, true);
            if (r.Do == Write) foreach (var c in r.Text.Replace("\r\n", "\n")) { if (c == '\n' || c == '\t') { int k = c == '\n' ? 0x0D : 9; K(k, false); K(k, true); } else for (int up = 0; up < 2; up++) l.Add(new Input { type = 1, scan = c, flags = (uint)(4 | up * 2), extra = Sent }); }
            else { var mods = Held_(r.ToMods); foreach (var m in mods) K(m, false); K(r.To, false); K(r.To, true); foreach (var m in Enumerable.Reverse(mods)) K(m, true); }
            foreach (var k in down) K(k, false); if (down.Any(k => k >= 0xA4 || k < 0xA0)) { K(0xFF, false); K(0xFF, true); } // sinon relâcher Win ou Alt ouvrirait un menu
            var a = l.ToArray(); SendInput(a.Length, a, Marshal.SizeOf<Input>());
        }
        /// <summary>Les touches d'un raccourci à tenir. Alt Gr est Ctrl et Alt droite ensemble.</summary>
        static List<int> Held_(int mods) => new[] { (1, 0xA4), (2, 0xA2), (16, 0xA2), (16, 0xA5), (4, 0xA0), (8, 0x5B) }.Where(m => (mods & m.Item1) != 0).Select(m => m.Item2).ToList();
        static bool Repeats(string what) => what == "up" || what == "down" || what == "light" || what == "dark";
        static void Send(KeyRule r, bool up)
        {
            var mods = Held_(r.ToMods);
            if (!up) foreach (var m in mods) Key(m, false); Key(r.To, up); if (up) foreach (var m in Enumerable.Reverse(mods)) Key(m, true);
        }
        static void Key(int k, bool up) => keybd_event((byte)k, (byte)MapVirtualKey((uint)k, 0), (uint)((up ? 2 : 0) | (Far(k) ? 1 : 0)), Sent);
        static bool Far(int k) => k >= 0x21 && k <= 0x2E || k == 0x5B || k == 0x5C || k == 0x5D || k == 0x6F || k == 0x90 || k == 0xA3 || k == 0xA5 || k >= 0xA6 && k <= 0xB7; // celles qui ont un code étendu
        static void Press(int k) { Key(k, false); Key(k, true); }

        // ---- Apprendre une touche : la prochaine enfoncée, sans qu'elle ne fasse rien d'autre
        static volatile Action<int, int> grab; static Action over; static bool lone; static int mods_, first; static DispatcherTimer limit;
        public static void Ask(bool alone, Action<int, int> got, Action stop)
        {
            Quit(); lone = alone; mods_ = first = 0; over = stop; grab = got; Dock.Listen(); if (!Shortcuts.Listening) { Quit(); return; }
            limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; limit.Tick += (s, e) => Quit(); limit.Start();
        }
        /// <summary>On n'attend plus de touche.</summary>
        public static void Quit() { limit?.Stop(); limit = null; if (grab == null) return; grab = null; var o = over; over = null; Dock.Listen(); o?.Invoke(); }
        static bool Grab(int key, bool down)
        {
            int bit = key == 0x12 || key == 0xA4 || key == 0xA5 ? 1 : key == 0x11 || key == 0xA2 || key == 0xA3 ? 2 : key == 0x10 || key == 0xA0 || key == 0xA1 ? 4 : key == 0x5B || key == 0x5C ? 8 : 0;
            if (!down)
            {
                if (doing[key] == null) return false; doing[key] = null; // enfoncée avant : on la laisse se relâcher
                if (bit != 0) { if (lone && first == key) Got(0, key); mods_ &= ~bit; } return true;
            }
            if (doing[key] != null && bit != 0) return true; doing[key] = none; at[key] = Environment.TickCount; if (bit != 0) { mods_ |= bit; first = key; return true; }
            first = 0; if (key == 0x1B && mods_ == 0) UI(Quit); else Got(doing[0xA5] != null && doing[0xA4] == null && (mods_ & 3) == 3 ? mods_ & ~3 | 16 : mods_, key); return true;
        }
        static void Got(int m, int k) { var g = grab; grab = null; UI(() => { limit?.Stop(); limit = null; over = null; Dock.Listen(); g?.Invoke(m, k); }); }
        static void UI(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

        // ---- Sur le fil de l'affichage
        static DockWindow Dock => DockWindow.Here;
        static void Run(KeyRule r) => UI(() => Do(r));
        static async void Do(KeyRule r)
        {
            try
            {
                switch (r.Do)
                {
                    case "next": case "prev": case "play":
                        var t = await Music.Read(); if (t == null) Press(r.Do == "next" ? 0xB0 : r.Do == "prev" ? 0xB1 : 0xB3); else if (r.Do == "next") t.Next(); else if (r.Do == "prev") t.Previous(); else t.Toggle(); break;
                    case "up": case "down": case "mute": int k = r.Do == "up" ? 0xAF : r.Do == "down" ? 0xAE : 0xAD; if (Settings.Current.Loud) LoudBubble.Key(k); else Press(k); break;
                    case "mic": if (!Audio.HasMic) break; bool cut = Audio.MicMuted = !Audio.MicMuted; Dock.Notify(() => Toast.Badge(cut ? "\uF781" : "\uE720", cut ? "Red" : "Green"), cut ? "Micro coupé" : "Micro actif", "", keep: false); break;
                    case "light": case "dark": Glow.Step(r.Do == "light"); break;
                    case "top": Front.Toggle(Native.GetForegroundWindow()); break;
                    case "mission": Dock.ShowMission(); break;
                    case "find": Dock.Find(); break;
                    case "snip": if (!Dock.InPlay) Shortcuts.Snip?.Invoke(); break;
                    case "last": Dock.KeepLast(); break;
                    case "lock": Power.Lock(); break;
                    case "dictate": if (!Dock.InPlay) await Shortcuts.Dictate(); break;
                    case Start: if (r.Path != null) Shell.Open(r.Path); break;
                    case Page: var u = r.Text.Trim(); if (u.IndexOf("://") < 0) u = "https://" + u; if (Uri.TryCreate(u, UriKind.Absolute, out var to) && (to.Scheme == "https" || to.Scheme == "http")) Shell.Open(to.AbsoluteUri); break;
                }
            }
            catch (Exception e) { Log.Write("Touche " + Name(r.Mods, r.Key), e); }
        }

        // ---- Le nom d'une touche
        static readonly Dictionary<int, string> names = new Dictionary<int, string>
        {
            [0xAD] = "Muet", [0xAE] = "Volume moins", [0xAF] = "Volume plus", [0xB0] = "Piste suivante", [0xB1] = "Piste précédente", [0xB2] = "Arrêt", [0xB3] = "Lecture", [0xB4] = "Courrier", [0xB5] = "Lecteur", [0xB6] = "Application 1", [0xB7] = "Calculatrice",
            [0xA6] = "Page précédente", [0xA7] = "Page suivante", [0xA8] = "Actualiser", [0xA9] = "Arrêter", [0xAA] = "Rechercher", [0xAB] = "Favoris", [0xAC] = "Accueil", [0x08] = "Retour arrière", [0x09] = "Tab", [0x0C] = "Pavé 5", [0x0D] = "Entrée", [0x13] = "Pause", [0x14] = "Verr. Maj",
            [0x1B] = "Échap", [0x20] = "Espace", [0x21] = "Page haut", [0x22] = "Page bas", [0x23] = "Fin", [0x24] = "Début", [0x25] = "Gauche", [0x26] = "Haut", [0x27] = "Droite", [0x28] = "Bas", [0x2C] = "Impr. écran", [0x2D] = "Inser", [0x2E] = "Suppr",
            [0x5B] = "Win", [0x5C] = "Win droite", [0x5D] = "Menu", [0x5F] = "Veille", [0x6A] = "Pavé *", [0x6B] = "Pavé +", [0x6D] = "Pavé -", [0x6E] = "Pavé .", [0x6F] = "Pavé /", [0x90] = "Verr. num", [0x91] = "Arrêt défil", [0xA0] = "Maj", [0xA1] = "Maj droite", [0xA2] = "Ctrl", [0xA3] = "Ctrl droite", [0xA4] = "Alt", [0xA5] = "Alt Gr",
        };
        public static string Name(int mods, int key)
        {
            string k = names.TryGetValue(key, out var n) ? n : key >= 0x70 && key <= 0x87 ? "F" + (key - 0x6F) : key >= 0x60 && key <= 0x69 ? "Pavé " + (key - 0x60) : null;
            if (k == null) { var c = (char)(MapVirtualKey((uint)key, 2) & 0x7FFF); k = c > ' ' ? char.ToUpper(c).ToString() : "Touche " + key; }
            return ((mods & 8) != 0 ? "Win + " : "") + ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 16) != 0 ? "Alt Gr + " : "") + ((mods & 1) != 0 ? "Alt + " : "") + ((mods & 4) != 0 ? "Maj + " : "") + k;
        }
        [DllImport("user32")] static extern void keybd_event(byte k, byte scan, uint flags, IntPtr extra);
        [StructLayout(LayoutKind.Explicit, Size = 40)] struct Input { [FieldOffset(0)] public int type; [FieldOffset(8)] public ushort key; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public uint flags; [FieldOffset(24)] public IntPtr extra; }
        [DllImport("user32")] static extern int SendInput(int n, Input[] all, int size);
        [DllImport("user32")] static extern uint MapVirtualKey(uint code, uint how);
    }

    /// <summary>Une fenêtre gardée au-dessus de toutes les autres, jusqu'à ce qu'on l'en retire.</summary>
    static class Front
    {
        public static bool Is(IntPtr h) => (Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0;
        /// <summary>De ces fenêtres, celle qui est devant.</summary>
        static IntPtr Top(IEnumerable<AppWindow> l) { var set = new HashSet<IntPtr>(l.Select(w => w.Hwnd)); var top = IntPtr.Zero; Native.EnumWindows((h, _) => { if (!set.Contains(h)) return true; top = h; return false; }, IntPtr.Zero); return top; }
        /// <summary>La ligne du menu d'une appli ouverte.</summary>
        public static (string, Action) Item(Tile t) { var h = t.Windows.Select(w => w.Hwnd).FirstOrDefault(Is); return h != IntPtr.Zero ? ("Ne plus garder au premier plan", () => Toggle(h)) : ("Toujours au premier plan", (Action)(() => { var top = Top(t.Windows); Toggle(top); if (Is(top)) Running.Activate(top); })); }
        public static void Toggle(IntPtr h)
        {
            if (h == IntPtr.Zero) return; Native.GetWindowThreadProcessId(h, out var pid); using (var me = System.Diagnostics.Process.GetCurrentProcess()) if (pid == me.Id) return; if (new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" }.Contains(Native.Class(h))) return;
            bool on = !Is(h); if (!Assistant.Do(on ? Assistant.Pin : Assistant.Unpin, h)) Native.SetWindowPos(h, new IntPtr(on ? -1 : -2), 0, 0, 0, 0, 3 | Native.SWP_NOACTIVATE); bool ok = Is(h) == on; var name = Native.Text(h); if (!ok) Log.Write("Premier plan refusé : " + Marshal.GetLastWin32Error());
            DockWindow.Here.Notify(() => Toast.Badge(on ? "\uE718" : "\uE77A", ok ? "Accent" : "Red"), !ok ? "Fenêtre protégée par Windows" : on ? "Toujours au premier plan" : "Plus au premier plan", name, keep: false);
        }
    }

    partial class Prefs
    {
        UIElement Remap()
        {
            Keymap.Quit(); var l = S.Keymap ?? (S.Keymap = new List<KeyRule>()); Button add = null; add = Way("\uE710", "Ajouter une touche ou un raccourci", () => Ask(add, false, (m, k) => { var r = l.FirstOrDefault(x => x.Key == k && x.Mods == m && x.App == null) ?? new KeyRule { Mods = m, Key = k }; Navigate(_ => One(r)); }));
            return Group(null, l.Select(r => (UIElement)Way("\uE765", Keymap.Name(r.Mods, r.Key), () => Navigate(_ => One(r)), Tail(Keymap.Say(r) + (r.App == null ? "" : " · " + r.AppName)))).Concat(new UIElement[] { add }).ToArray());
        }
        static UIElement Tail(string text) { var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(Ui.Text(text, 13, false, "Fg2").With(t => t.Margin = new Thickness(0, 0, 10, 0))); s.Children.Add(Arrow()); return s; }
        /// <summary>La ligne attend une touche ; Échap ou un clic ailleurs annule.</summary>
        static void Ask(Button row, bool alone, Action<int, int> got)
        {
            var t = (TextBlock)((Grid)row.Content).Children[1]; var was = t.Text; void Name(string x) { t.Text = x; AutomationProperties.SetName(row, x); }
            Keymap.Ask(alone, got, () => Name(was)); if (Keymap.Waiting) Name("Appuie sur les touches…");
        }
        /// <summary>Tout ce que cette touche peut faire.</summary>
        UIElement One(KeyRule r)
        {
            var host = new StackPanel(); Fill(); return host;
            void Set(string what) { r.Do = what; if (!S.Keymap.Contains(r)) S.Keymap.Add(r); Keep(); Fill(); }
            void Keep() { Settings.Save(); dock.Listen(); }
            void Fill()
            {
                Keymap.Quit(); host.Children.Clear(); var top = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
                var back = Ui.Icon("\uE76B", "Touches et raccourcis", () => Go("remap"), 12); back.SetResourceReference(Control.BackgroundProperty, "Fill"); back.Width = back.Height = 28; top.Children.Add(back);
                if (S.Keymap.Contains(r)) { var off = Ui.Pill("Remettre comme avant", () => { S.Keymap.Remove(r); Settings.Save(); dock.Listen(); Go("remap"); }); DockPanel.SetDock(off, System.Windows.Controls.Dock.Right); top.Children.Add(off); }
                top.Children.Add(Ui.Text(Keymap.Name(r.Mods, r.Key), 17, true).With(t => { t.Margin = new Thickness(12, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; })); host.Children.Add(top);
                Button where = null; where = Way("\uE71D", "Application", () => PanelWindow.AtMouse(w => Where(w)), Tail(r.App == null ? "Toutes" : r.AppName)); host.Children.Add(Group(null, where));
                foreach (var (head, all) in Keymap.Actions) host.Children.Add(Group(head, all.SelectMany(a => new[] { Line(a.id, a.glyph, a.name), r.Do == a.id && (a.id == Keymap.Write || a.id == Keymap.Page) ? Words(a.id) : null }).Where(x => x != null).ToArray()));
            }
            // Les applications ouvertes, et celle déjà choisie.
            UIElement Where(PanelWindow w)
            {
                var apps = Running.Windows().Where(x => x.Exe != null && !x.Exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)).Select(x => (System.IO.Path.GetFileName(x.Exe), Apps.Describe(x.Exe) ?? System.IO.Path.GetFileNameWithoutExtension(x.Exe))).GroupBy(x => x.Item1.ToLowerInvariant()).Select(g => g.First()).OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (r.App != null && apps.All(x => !string.Equals(x.Item1, r.App, StringComparison.OrdinalIgnoreCase))) apps.Insert(0, (r.App, r.AppName)); apps.Insert(0, (null, "Toutes"));
                return Ui.Menu(w, apps.Select(x => (x.Item2, (Action)(() => { r.App = x.Item1; r.AppName = x.Item1 == null ? null : x.Item2; if (S.Keymap.Contains(r)) Keep(); Fill(); }))).ToArray());
            }
            // Le texte à écrire, ou l'adresse de la page.
            UIElement Words(string id)
            {
                var t = new TextBox { Style = (Style)Application.Current.Resources["Field"], Text = r.Text ?? "", Margin = new Thickness(12, 2, 12, 12), MaxLength = 4000 }; if (id == Keymap.Write) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.MinHeight = 76; t.VerticalContentAlignment = VerticalAlignment.Top; }
                AutomationProperties.SetName(t, id == Keymap.Write ? "Texte" : "Adresse"); t.TextChanged += (s, e) => { r.Text = t.Text; Keep(); }; if (string.IsNullOrEmpty(r.Text)) t.Loaded += (s, e) => t.Focus(); return t;
            }
            UIElement Line(string id, string glyph, string name)
            {
                bool on = r.Do == id; Button b = null; var tail = new StackPanel { Orientation = Orientation.Horizontal }; if (on && (id == Keymap.Start || id == Keymap.Other)) tail.Children.Add(Ui.Text(id == Keymap.Start ? r.Name : Keymap.Name(r.ToMods, r.To), 13, false, "Fg2").With(t => t.Margin = new Thickness(0, 0, 10, 0))); if (on) tail.Children.Add(Ui.Glyph("\uE73E", 15, "Accent"));
                b = Way(glyph, name, () =>
                {
                    if (id == Keymap.Start) PanelWindow.AtMouse(w => Panels.AllApps(w, a => { r.Path = a.Path; r.Name = a.Name; w.Dismiss(); Set(id); }));
                    else if (id == Keymap.Other) Ask(b, true, (m, k) => { r.ToMods = m; r.To = k; Set(id); });
                    else Set(id);
                }, tail); AutomationProperties.SetItemStatus(b, on ? "activé" : "désactivé"); return b;
            }
        }
    }
}
