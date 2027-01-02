using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Devices.Radios;

namespace Docks
{
    class Order { public string Title, Glyph; public Action Run; }

    /// <summary>Ce qu'on peut demander au PC depuis la recherche : « volume 30 », « wifi off », « mode sombre »…</summary>
    static class Orders
    {
        static readonly HashSet<string> small = new HashSet<string> { "le", "la", "les", "l", "un", "de", "du", "des", "a", "au", "en", "mon", "ma", "mes", "pc", "ordi", "ordinateur", "mets", "met", "mettre", "mise", "regle", "regler", "%" },
            yes = new HashSet<string> { "on", "active", "activer", "allume", "allumer", "remets", "remettre" }, no = new HashSet<string> { "off", "coupe", "couper", "desactive", "desactiver", "eteins", "eteint", "eteindre", "arrete", "arreter", "stop" };

        /// <summary>Celles qui sont demandées clairement, puis celles dont on n'a écrit que le début ou le nom.</summary>
        public static async Task<(List<Order> sure, List<Order> maybe)> Find(string text, DockWindow dock)
        {
            var sure = new List<Order>(); var maybe = new List<Order>(); var plain = Units.Plain(text).Replace("wi-fi", "wifi").Replace('\'', ' ');
            bool? want = null; int? level = null; var left = new List<string>();
            foreach (var w in Regex.Replace(plain, @"(\d) ?%", "$1").Split(' '))
                if (small.Contains(w) || w == "") continue; else if (yes.Contains(w)) want = true; else if (no.Contains(w)) want = false;
                else if (Regex.IsMatch(w, @"^\d{1,3}$") && level == null && int.Parse(w) <= 100) level = int.Parse(w); else if (w == "max") level = 100; else left.Add(w);
            var what = string.Join(" ", left); bool clear = want != null || level != null || left.Count > 1;
            if (what == "") { if (want == false && level == null && plain != "off" && !plain.StartsWith("stop") && !plain.StartsWith("coupe") && !plain.StartsWith("desactive")) sure.Add(Off()); return (sure, maybe); }

            // 2 : un de ses noms ; 1 : le début d'un de ses noms, à partir de trois lettres.
            int Like(string names) { int best = 0; foreach (var n in names.Split(',')) if (n == what) return 2; else if (what.Length > 2 && want == null && level == null && n.StartsWith(what)) best = 1; return best; }
            void Add(int like, string title, string glyph, Action run) { if (like > 0) (like == 2 && clear ? sure : maybe).Add(new Order { Title = title, Glyph = glyph, Run = run }); }
            // Un interrupteur : ce qui est demandé, sinon l'inverse de maintenant.
            void Turn(string names, Func<bool> now, string on, string off, string glyph, Action<bool> set) { int k = level == null ? Like(names) : 0; if (k == 0) return; bool to = want ?? !now(); Add(k, to ? on : off, glyph, () => set(to)); }
            void Say(string glyph, string color, string said) => dock.Notify(() => Toast.Badge(glyph, color), said, "", keep: false);
            Order Off() => new Order { Title = "Éteindre le PC…", Glyph = "\uE7E8", Run = () => dock.Ask("Éteindre le PC ?", Lost, "Éteindre", Power.Shutdown) };

            const string sound = "volume,vol,son,audio", light = "luminosite,lumi,lum,ecran,ecrans";
            if (level is int v && want != false)
            {
                Add(Like(sound), $"Volume à {v} %", "\uE995", () => { Audio.Volume = v / 100f; Audio.Muted = false; LoudBubble.Tell(v / 100.0, false, Audio.Head, Audio.Set); });
                Add(Like(light), $"Luminosité à {v} %", "\uE706", async () => { try { if (!await Glow.All(v / 100.0)) Say("\uE706", "Red", "Aucun écran réglable"); } catch (Exception e) { Log.Write("Luminosité demandée", e); } });
                return (sure, maybe);
            }
            Turn(sound, () => !Audio.Muted, "Remettre le son", "Couper le son", "\uE74F", on => { Audio.Muted = !on; LoudBubble.Tell(Audio.Volume, !on, Audio.Head, Audio.Set); });
            if (Like("muet,mute") is int m && m > 0) Turn("muet,mute", () => Audio.Muted, "Couper le son", "Remettre le son", "\uE74F", cut => { Audio.Muted = cut; LoudBubble.Tell(Audio.Volume, cut, Audio.Head, Audio.Set); });
            if (Like("micro,microphone,mic") > 0 && Audio.HasMic) Turn("micro,microphone,mic", () => !Audio.MicMuted, "Remettre le micro", "Couper le micro", "\uE720", on => { Audio.MicMuted = !on; Say(on ? "\uE720" : "\uF781", on ? "Green" : "Red", on ? "Micro actif" : "Micro coupé"); });
            foreach (var (names, kind, name, glyph) in new[] { ("wifi", RadioKind.WiFi, "Wi-Fi", "\uE701"), ("bluetooth,bt", RadioKind.Bluetooth, "Bluetooth", "\uE702") })
                if (level == null && Like(names) > 0)
                {
                    var ask = Radio.Get(kind); if (await Task.WhenAny(ask, Task.Delay(600)) != ask || !(ask.Result is bool now)) continue; // ce PC n'en a pas
                    Turn(names, () => now, "Activer le " + name, "Couper le " + name, glyph, async on => { bool ok = await Radio.Set(kind, on); Say(glyph, ok ? on ? "Accent" : "Fg2" : "Red", ok ? name + (on ? " activé" : " coupé") : "Refusé par Windows"); });
                }
            Turn("mode sombre,sombre,dark,dark mode,theme sombre", () => Theme.Dark, "Mode sombre", "Mode clair", "\uE793", on => Task.Run(() => Theme.SetDark(on)));
            Turn("mode clair,clair,light mode,theme clair", () => !Theme.Dark, "Mode clair", "Mode sombre", "\uE793", on => Task.Run(() => Theme.SetDark(!on)));
            Turn("ne pas deranger,pas deranger,dnd,silence", () => Dnd.Now, "Ne pas déranger", "Arrêter « Ne pas déranger »", "\uE708", async on => { if (!await Task.Run(() => Dnd.Set(on))) Shell.Open("ms-settings:notifications"); });
            Turn("paroles sur bureau,paroles bureau,paroles ecran accueil", () => Concert.On, "Paroles sur le bureau", "Retirer les paroles du bureau", "\uE7F4", on => { if (on != Concert.On) Concert.Toggle(dock); });
            Turn("garder ecran,garder eveille,eveille", () => Awake.Active, "Garder l'écran allumé", "Ne plus garder l'écran allumé", "\uE7F4", on => Awake.Set(on));
            foreach (var k in Settings.Current.Modes ?? new List<Mode>()) { var x = k; int like = Like("mode " + Units.Plain(x.Name ?? "")); if (like > 0) Turn("mode " + Units.Plain(x.Name), () => Modes.Active == x, "Mode " + x.Name, "Quitter le mode " + x.Name, x.Glyph, on => { if (on) _ = Modes.Use(x); else if (Modes.Active == x) _ = Modes.Use(null); }); }

            if (level != null) return (sure, maybe);
            if (want == false && (what == "ecran" || what == "ecrans")) sure.Add(new Order { Title = "Éteindre les écrans", Glyph = "\uE7F4", Run = () => Power.ScreensOff(dock.Handle) });
            if (want == false && (what == "musique" || what == "lecture")) sure.Add(Track("Mettre en pause", "\uE769", t => { if (t.Playing) t.Toggle(); }));
            if (want != null) return (sure, maybe);
            void Music_(string names, Order o) { int k = Like(names); if (k > 0) (k == 2 && clear ? sure : maybe).Add(o); }
            Music_("pause,play,lecture,lecture pause,musique,musique pause,pause musique", Track("Lecture ou pause", "\uE768", t => t.Toggle()));
            Music_("suivant,suivante,next,musique suivante,piste suivante,chanson suivante,titre suivant", Track("Titre suivant", "\uE893", t => t.Next()));
            Music_("precedent,precedente,musique precedente,piste precedente,chanson precedente,titre precedent", Track("Titre précédent", "\uE892", t => t.Previous()));
            foreach (var (names, kind) in new[] { ("etendre,etendre ecran,etendre ecrans", Displays.Wide), ("dupliquer,dupliquer ecran,dupliquer ecrans", Displays.Same) }) { int to = kind; Add(Like(names), to == Displays.Wide ? "Étendre les écrans" : "Dupliquer les écrans", "\uEBC6", () => Displays.Use(to)); }
            Add(Like("dictee,dicter"), "Dictée", "\uF8B1", dock.Dictate); Add(Like("telephone,partage telephone,envoyer telephone,airdrop,qr code"), "Partage avec le téléphone", "\uE8EA", dock.ShowPhone);
            Add(Like("verrouiller,verrouille,lock"), "Verrouiller", "\uE72E", Power.Lock);
            // Ce qui arrête le PC n'est proposé que sur le mot entier.
            if (Like("veille,sleep") == 2) maybe.Add(new Order { Title = "Mettre en veille", Glyph = "\uE708", Run = Power.Sleep });
            if (Like("redemarrer,redemarre,restart,reboot") == 2) maybe.Add(new Order { Title = "Redémarrer le PC…", Glyph = "\uE72C", Run = () => dock.Ask("Redémarrer le PC ?", Lost, "Redémarrer", Power.Restart) });
            if (Like("shutdown,extinction") == 2) maybe.Add(Off());
            return (sure, maybe.Take(3).ToList());
        }
        const string Lost = "Les documents non enregistrés seront perdus.";
        static Order Track(string title, string glyph, Action<Track> run) => new Order { Title = title, Glyph = glyph, Run = async () => { try { var t = await Music.Read(); if (t != null) run(t); } catch (Exception e) { Log.Write(title, e); } } };
    }
}
