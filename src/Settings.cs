using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

namespace Docks
{
    [DataContract]
    class Favorite
    {
        [DataMember] public string Name;
        /// <summary>Chemin (exe, dossier, fichier, raccourci) ou « shell:AppsFolder\… ».</summary>
        [DataMember] public string Path;
        [DataMember] public string Exe;
        [DataMember] public string Aumid;
    }

    [DataContract]
    class Settings
    {
        [DataMember] public double IconSize = 48;
        [DataMember] public double Zoom = 1.6;
        [DataMember] public bool AutoHide;
        [DataMember] public bool Reserve = true;
        [DataMember] public bool ShowRunning = true;
        /// <summary>Opacité du fond, de 0 à 1 ; -1 : choisie automatiquement selon le thème.</summary>
        [DataMember] public double Opacity = -1;
        /// <summary>Flou derrière le dock, de 0 à 1, indépendant de l'opacité.</summary>
        [DataMember] public double Blur = 1;
        /// <summary>Verre façon iOS, très clair, au bord lumineux ; avec sa propre opacité et son propre flou.</summary>
        [DataMember] public bool Liquid;
        /// <summary>Les nouveaux blocs du panneau Paramètres déjà montrés.</summary>
        [DataMember] public int PanelNews;
        /// <summary>L'île en haut de l'écran pendant un appel.</summary>
        [DataMember] public bool IslandCalls = true;
        /// <summary>Le partage avec le téléphone : allumé, l'adresse secrète, et le programme que le pare-feu laisse passer.</summary>
        [DataMember] public bool Phone; [DataMember] public string PhoneKey, PhoneDoor;
        /// <summary>Notifications coupées : mouse, bt, downloads, disk.</summary>
        [DataMember] public List<string> Muted = new List<string>();
        /// <summary>Notifications de Windows : 2 dans le style du dock, 1 seulement déplacées en haut à droite, 0 laissées à Windows.</summary>
        [DataMember] public int WindowsToasts = 2;
        /// <summary>Pastilles rouges sur les icônes ; Espace montre un fichier en grand ; Win + Tab étale toutes les fenêtres.</summary>
        [DataMember] public bool Badges = true, Glance = true, Mission = true;
        /// <summary>Carré arrondi derrière chaque icône d'application, comme sur Mac.</summary>
        [DataMember] public bool Plates = true;
        /// <summary>La couleur de toutes les icônes (#RRVVBB) ; null : chacune garde les siennes.</summary>
        [DataMember] public string Tint;
        /// <summary>Où montrer la musique en cours : 0 dans Paramètres, 1 dans le dock, 2 les deux, 3 nulle part.</summary>
        [DataMember] public int Music;
        /// <summary>Win + Maj + S passe par le dock, qui range les captures en bas à droite.</summary>
        [DataMember] public bool Captures = true;
        /// <summary>Garde ce qui est copié, d'un démarrage à l'autre ; Win + V ouvre la liste.</summary>
        [DataMember] public bool Clips = true;
        /// <summary>Montre les fenêtres d'une application en petit quand la souris reste sur sa case.</summary>
        [DataMember] public bool Peek = true;
        /// <summary>L'assistant administrateur est installé : raccourcis et fenêtres devant les applications administrateur.</summary>
        [DataMember] public bool Assistant;
        /// <summary>Compter le temps passé dans chaque application.</summary>
        [DataMember] public bool Times = true;
        /// <summary>Retire de la barre de Windows les applications déjà montrées par le dock.</summary>
        [DataMember] public bool ClearTaskbar = true;
        /// <summary>Un dock en bas de chaque écran remplace la barre de Windows (null : oui) ; ses applications épinglées, sa taille, et s'il se masque.</summary>
        [DataMember] public Dictionary<string, int> Dim; [DataMember] public bool? MainDocks; [DataMember] public List<Favorite> MainPins; [DataMember] public List<string> MainOrder; [DataMember] public double MainSize = 42, MainGap = 7; [DataMember] public bool MainHide;
        /// <summary>Réglage de la barre de Windows avant qu'elle soit cachée ; null : elle est à sa place.</summary>
        [DataMember] public int? BarState;
        /// <summary>Disques presque pleins déjà signalés.</summary>
        [DataMember] public List<string> LowDisks = new List<string>();
        /// <summary>Raccourci qui ouvre Paramètres (Ctrl + Alt + D au départ) ; touche 0 : aucun.</summary>
        [DataMember] public int HotkeyMods = 3, HotkeyKey = 0x44;
        /// <summary>Raccourci de la recherche (Alt + Espace au départ) ; touche 0 : aucun.</summary>
        [DataMember] public int SearchMods = 1, SearchKey = 0x20;
        /// <summary>Le programme de chaque jeu dont une vidéo a été gardée, pour son icône.</summary>
        [DataMember(EmitDefaultValue = false)] public Dictionary<string, string> Games;
        /// <summary>Garder les dernières secondes des écrans : en marche, seulement en jeu, combien, et le raccourci (Ctrl + Alt + R au départ).</summary>
        [DataMember] public bool Replay, ReplayGames, ReplayMic, ReplayShow = true; [DataMember] public double ReplayPc = 1, ReplayVoice = 1; [DataMember] public int ReplaySeconds = 30, ReplayMods = 3, ReplayKey = 0x52;
        [DataMember(EmitDefaultValue = false)] bool? Notify; // versions d'avant : un seul interrupteur, pour la batterie
        [DataMember] public string Monitor = "";
        [DataMember] public List<string> Hidden = new List<string>();
        /// <summary>Les blocs du panneau Paramètres et leur place ; null : la disposition de départ.</summary>
        [DataMember] public List<Block> Panel;
        [DataMember] public List<Favorite> Favorites;
        /// <summary>La fenêtre Fichiers : en liste ou en icônes, son tri (nom, date, taille, type), les dossiers ajoutés à gauche ; et si les dossiers et Win + E l'ouvrent.</summary>
        [DataMember] public bool FilesList, FilesDown; [DataMember] public int FilesSort; [DataMember] public List<string> FilesPlaces = new List<string>(); 
        /// <summary>Le Finder ouvre les dossiers, à la place de l'Explorateur (la variable sert aux essais). FinderPut : sa case a été posée une fois.</summary>
        [DataMember] public bool MacFinder = Finds, FinderPut; static bool Finds => Environment.GetEnvironmentVariable("DOCKS_FINDER") != "0";
        /// <summary>La bulle du dock quand le son change, à la place de celle de Windows ; son symbole : 0 selon la sortie, 1 un casque, 2 un haut-parleur.</summary>
        [DataMember] public bool Loud = true, LightKeys = true; [DataMember] public int LoudIcon;
        /// <summary>Les touches changées : ce qu'elles font à la place de leur rôle habituel.</summary>
        [DataMember(EmitDefaultValue = false)] public List<KeyRule> Keymap;
        /// <summary>Le mot de passe du dossier partagé, chiffré pour cet utilisateur de ce PC.</summary>
        [DataMember(EmitDefaultValue = false)] public string ShareKey;
        /// <summary>Secondes pendant lesquelles une notification reste affichée.</summary>
        [DataMember] public double ToastTime = 8;
        /// <summary>Premier jour de la semaine dans les calendriers : 0 dimanche, 1 lundi… 6 samedi.</summary>
        [DataMember] public int FirstDay = 1;
        /// <summary>Secondes avant qu'une capture ou une vidéo rangée en bas à droite s'en aille seule.</summary>
        [DataMember] public double ShotTime = Stay;
        static double Stay => double.TryParse(Environment.GetEnvironmentVariable("DOCKS_VIGNETTES"), out var s) ? s : 20; // les essais prennent leur temps
        /// <summary>Les cases des docks ne se déplacent plus et ne se retirent plus en les glissant.</summary>
        [DataMember] public bool Locked;
        /// <summary>Dans une sauvegarde : le dock s'ouvrait avec Windows.</summary>
        [DataMember(EmitDefaultValue = false)] public bool? WithPc;
        /// <summary>Dossiers de Windows en bleu, façon Mac ; et ce qui était réglé avant, pour y revenir (null : rien n'est changé).</summary>
        [DataMember] public bool MacFolders = true; [DataMember(EmitDefaultValue = false)] public Dictionary<string, string> FoldersWas; [DataMember] public bool FoldersAsked;
        public static string LockText => Current.Locked ? "Débloquer les emplacements" : "Bloquer les emplacements";
        public static void Lock() { Current.Locked = !Current.Locked; Save(); }
        /// <summary>Minutes passées dans chaque application, qui s'effacent avec le temps, et le jour où elles ont été comptées.</summary>
        [DataMember(EmitDefaultValue = false)] public Dictionary<string, double> Used; [DataMember(EmitDefaultValue = false)] public int UsedDay;
        /// <summary>Applications rangées à la main dans une autre catégorie du menu Démarrer.</summary>
        [DataMember(EmitDefaultValue = false)] public Dictionary<string, string> Kinds;
        /// <summary>Ordre des cases du dock, choisi en les glissant ; null : celui de départ.</summary>
        [DataMember(EmitDefaultValue = false)] public List<string> Order;
        /// <summary>Modes en un clic (Jeu, Travail, Nuit au départ).</summary>
        [DataMember] public List<Mode> Modes;
        /// <summary>Dernières couleurs prises à la pipette, de la plus récente à la plus ancienne.</summary>
        [DataMember] public List<string> Colors = new List<string>();
        /// <summary>Ville de la météo ; null : pas de météo.</summary>
        [DataMember] public City City;
        /// <summary>Fichiers posés sur l'étagère.</summary>
        [DataMember] public List<string> Tray = new List<string>();
        /// <summary>Animations des paroles : 0 mot par mot, 1 simples, 2 aucune.</summary>
        [DataMember] public int LyricsStyle;
        /// <summary>Animation des paroles posées sur le bureau (Acts.All).</summary>
        [DataMember] public int StageStyle;
        /// <summary>Son allure complète, et les ambiances gardées.</summary>
        [DataMember(EmitDefaultValue = false)] public Look Stage; [DataMember(EmitDefaultValue = false)] public List<Look> Looks;
        /// <summary>L'identifiant de l'application créée sur le site de Spotify, pour lire les prochains titres.</summary>
        [DataMember(EmitDefaultValue = false)] public string SpotifyId;
        /// <summary>L'étagère est détachée du dock ; si elle est affichée, et où.</summary>
        [DataMember] public bool TrayLoose, TrayShown, PrefsFull, NotesFull, FilesFull, LyricsFull, ReelsFull, TimeFull; [DataMember] public bool AppleStart = true; [DataMember] public Spot TrayAt;
        /// <summary>Ce que gardent les widgets : note, tâches, compte à rebours, villes, photo ou dossier, minuteur, verres d'eau.</summary>
        [DataMember] public string Note, GoalName, GoalDate, Photo, WaterDay; [DataMember] public int TimerMinutes, Water, VmOut = -1, VmMic = -1; [DataMember] public bool Voicemeeter = true; [DataMember] public List<Job> Jobs; [DataMember] public List<string> World;
        /// <summary>Widgets posés sur le bureau.</summary>
        [DataMember] public List<Spot> Widgets = new List<Spot>();
        /// <summary>Les widgets restent où ils sont : ni déplacés, ni agrandis, ni retirés par mégarde.</summary>
        [DataMember] public bool WidgetsLocked; [DataMember] public int WaterGoal;
        /// <summary>Faux dans les réglages d'avant la case Outils : elle remplace alors les cases Pipette et Étagère.</summary>
        [DataMember] public bool Tools;
        /// <summary>Applis retirées du dock : elles n'y reviennent pas quand elles sont ouvertes.</summary>
        [DataMember] public List<Favorite> HiddenApps;

        // Le désérialiseur n'exécute pas les initialiseurs : sans ceci, un champ absent vaudrait 0.
        [OnDeserializing] void Defaults(StreamingContext c) { ReplayShow = true; ReplaySeconds = 30; ReplayMods = 3; ReplayKey = 0x52; ToastTime = 8; FirstDay = 1; ShotTime = Stay; Times = true; MacFinder = Finds; Loud = LightKeys = true; Badges = Glance = Mission = MacFolders = true; AppleStart = true; MainSize = 42; MainGap = 7; IconSize = 48; Zoom = 1.6; Reserve = true; ShowRunning = true; Opacity = -1; Blur = 1; WindowsToasts = 2; Captures = true; Clips = true; Peek = true; ClearTaskbar = true; Voicemeeter = true; VmOut = VmMic = -1; Plates = true; SearchMods = 1; SearchKey = 0x20; HotkeyMods = 3; HotkeyKey = 0x44; Monitor = ""; Hidden = new List<string>(); }

        public static readonly string File_ = System.IO.Path.Combine(Log.Dir, "settings.json"), Before = File_ + ".avant", Kept = System.IO.Path.Combine(Log.Dir, "settings.garde.json");
        public static Settings Current;

        /// <summary>
        /// Une ancienne version efface du fichier les réglages qu'elle ne connaît pas. Si une copie en sait plus que lui, c'est elle la bonne.
        /// </summary>
        static void Recover()
        {
            try
            {
                var names = typeof(Settings).GetFields().Where(f => f.IsDefined(typeof(DataMemberAttribute), false)).Select(f => "\"" + f.Name + "\":").ToArray();
                int Knows(string f) { if (!File.Exists(f)) return 0; var t = File.ReadAllText(f).TrimEnd(); return t.StartsWith("{") && t.EndsWith("}") ? names.Count(t.Contains) : 0; }
                int now = Knows(File_); if (now == 0) return; // absent ou abîmé : Load s'en charge
                var best = new[] { Kept, Before }.OrderByDescending(Knows).First(); if (Knows(best) > now) File.Copy(best, File_, true);
            }
            catch (Exception e) { Log.Write("Réglages d'avant l'ancienne version", e); }
        }
        public static void Load()
        {
            Recover();
            // La copie d'avant sert si l'arrêt du PC a coupé le dernier enregistrement.
            foreach (var f in new[] { File_, Before })
                try
                {
                    if (!File.Exists(f)) continue;
                    if (!File.ReadAllText(f).TrimEnd().EndsWith("}")) throw new InvalidDataException("Fichier incomplet"); // sinon lu quand même, le reste par défaut
                    using (var s = File.OpenRead(f)) Current = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(s);
                    if (Current == null) continue;
                    if (f == Before) File.Copy(Before, File_, true); // sinon le prochain enregistrement garderait le fichier abîmé comme copie d'avant
                    break;
                }
                catch (Exception e)
                {
                    Log.Write("Réglages illisibles, copie gardée dans " + System.IO.Path.GetFileName(f) + ".illisible", e);
                    try { File.Copy(f, f + ".illisible", true); } catch { }
                }
            Current = Current ?? new Settings(); Tidy();
        }
        public static Settings Parse(string json) { using (var s = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))) return (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(s) ?? throw new InvalidDataException("Réglages vides"); }
        /// <summary>Prend ces réglages à la place des autres. Ce qui décrit l'état de ce PC, et non un choix, reste celui d'ici.</summary>
        public static void Adopt(Settings s)
        {
            var c = Current; s.BarState = c.BarState; s.FoldersWas = c.FoldersWas; s.FoldersAsked = c.FoldersAsked; s.Dim = c.Dim; s.LowDisks = c.LowDisks; s.Tray = c.Tray;
            Current = s; Tidy(); Save(); File.Copy(File_, Before, true); // sinon la copie d'avant, si elle en sait plus, reviendrait au lancement
        }
        static void Tidy()
        {
            Current.IconSize = Math.Min(80, Math.Max(28, Current.IconSize));
            Current.MainSize = Math.Min(80, Math.Max(24, Current.MainSize));
            Current.MainGap = Math.Min(16, Math.Max(0, Current.MainGap));
            Current.ToastTime = Math.Min(30, Math.Max(2, Current.ToastTime));
            Current.ShotTime = Math.Min(600, Math.Max(5, Current.ShotTime));
            if (Current.FirstDay < 0 || Current.FirstDay > 6) Current.FirstDay = 1;
            Current.Zoom = Math.Min(2.2, Math.Max(1, Current.Zoom));
            Current.Opacity = Current.Opacity < 0 ? -1 : Math.Min(1, Current.Opacity);
            Current.Blur = Current.Blur < 0 ? 1 : Math.Min(1, Current.Blur); // la 1.2.0 écrivait -1 pour « suit l'opacité »
            Current.Muted = Current.Muted ?? new List<string>(); Current.LowDisks = Current.LowDisks ?? new List<string>();
            if (Current.Notify == false) Current.Muted.Add("mouse");
            Current.Notify = null;
            Current.Hidden = Current.Hidden ?? new List<string>(); Current.Tray = Current.Tray ?? new List<string>(); Current.Colors = Current.Colors ?? new List<string>();
            Current.Widgets = Current.Widgets ?? new List<Spot>(); Current.FilesPlaces = Current.FilesPlaces ?? new List<string>();
            if (!Current.Tools)
            {
                Current.Tools = true; foreach (var id in new[] { "pick", "tray" }) if (!Current.Hidden.Contains(id)) Current.Hidden.Add(id);
                int at = Current.Order?.IndexOf("pick") ?? -1; if (at >= 0) Current.Order.Insert(at, "tools");
            }
            if (Current.Modes == null || Current.Modes.Count == 0) Current.Modes = Docks.Modes.Defaults();
            Explorer.Settle(Current);
            if (Current.Hidden.Remove("music")) Current.Music = 3; // versions d'avant : un interrupteur dans « Éléments affichés »
            if (Current.Music < 0 || Current.Music > 3) Current.Music = 0;
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Log.Dir);
                var tmp = File_ + ".tmp";
                using (var s = File.Create(tmp)) { new DataContractJsonSerializer(typeof(Settings)).WriteObject(s, Current); s.Flush(true); }
                if (File.Exists(File_)) File.Replace(tmp, File_, Before); else File.Move(tmp, File_);
                File.Copy(File_, Kept, true);
            }
            catch (Exception e) { Log.Write("Enregistrement des réglages", e); }
        }

        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static string AutoStartExe { get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return (k?.GetValue("Docks") as string)?.Trim('"'); } }
        public static bool AutoStart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return k?.GetValue("Docks") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Run))
                    if (value) k.SetValue("Docks", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                    else k.DeleteValue("Docks", false);
                Hurry(value);
            }
        }
        /// <summary>À l'ouverture de session, Windows fait attendre les programmes (10 secondes, puis que le PC se calme). On lève cette attente.</summary>
        public static void Hurry(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize"))
                foreach (var n in new[] { "StartupDelayInMSec", "WaitForIdleState" })
                    if (!on) k.DeleteValue(n, false); else if (k.GetValue(n) == null) k.SetValue(n, 0, RegistryValueKind.DWord);
        }
    }
}
