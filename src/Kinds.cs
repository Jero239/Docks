using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Docks
{
    /// <summary>Range les applications par genre, tout seul. Ce qui a été changé à la main l'emporte toujours.</summary>
    static class Kinds
    {
        public const string Games = "Jeux", Web = "Internet", Talk = "Discussion", Media = "Médias", Make = "Création", Office = "Travail", Code = "Code", Tools = "Utilitaires", Windows = "Windows", Rest = "Autres";
        /// <summary>Dans l'ordre du menu.</summary>
        static readonly (string name, string glyph)[] ours = { (Games, "\uE7FC"), (Web, "\uE774"), (Talk, "\uE8BD"), (Media, "\uE8D6"), (Make, "\uE790"), (Office, "\uE8A5"), (Code, "\uE943"), (Tools, "\uE90F"), (Windows, "\uE770"), (Rest, "\uE71D") };

        /// <summary>L'application (en minuscules) et le genre choisi à la main.</summary>
        static Dictionary<string, string> Mine => Settings.Current.Kinds ?? (Settings.Current.Kinds = new Dictionary<string, string>());
        /// <summary>Tous les genres, ceux ajoutés à la main juste avant « Autres ». Un genre ajouté disparaît avec sa dernière application.</summary>
        public static List<string> All { get { var l = ours.Select(o => o.name).ToList(); l.InsertRange(l.Count - 1, Mine.Values.Except(l).Distinct().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)); return l; } }
        public static string Glyph(string kind) => ours.FirstOrDefault(o => o.name == kind).glyph ?? "\uE8EC";
        public static bool Moved(AppInfo a) => Mine.ContainsKey(Key(a)); static string Key(AppInfo a) => a.Path.ToLowerInvariant();
        /// <param name="kind">null : de nouveau rangée toute seule.</param>
        public static void Put(AppInfo a, string kind)
        {
            if (kind != null) kind = All.FirstOrDefault(k => string.Equals(k, kind, StringComparison.CurrentCultureIgnoreCase)) ?? kind; Mine.Remove(Key(a)); if (kind != null && kind != Guess(a, known)) Mine[Key(a)] = kind; if (Mine.Count == 0) Settings.Current.Kinds = null; Settings.Save();
        }
        public static string Of(AppInfo a) => Settings.Current.Kinds != null && Mine.TryGetValue(Key(a), out var k) ? k : Guess(a, known);

        /// <summary>Le genre de chacune. Hors du fil d'affichage : regarde aussi les fichiers des programmes.</summary>
        public static Dictionary<AppInfo, string> Sort(IEnumerable<AppInfo> all) { known = Playing.Read(); return all.ToDictionary(a => a, Of); }

        // ---- Deviner

        static HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static readonly Dictionary<string, bool> engines = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Une liste de noms : le nom entier, ou l'un d'eux au milieu d'un autre.</summary>
        class Names
        {
            readonly Regex whole, part;
            public Names(string words)
            {
                const RegexOptions How = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant; var all = "(?:" + words.Replace(" ", @"[ _\-]?").Replace(",", "|") + ")";
                whole = new Regex("^" + all + "$", How); part = new Regex(@"(?<![\p{L}\d])" + all + @"(?![\p{L}])", How);
            }
            public bool Is(string name) => name != null && whole.IsMatch(name);
            /// <param name="least">Un nom trop court se trouve par hasard dans d'autres.</param>
            public bool In(string name, int least = 0) => part.Match(name) is Match m && m.Success && m.Length >= least;
        }
        static Names Any(string words) => new Names(words);
        /// <summary>« Microsoft Word 2021 (64-bit) » est « Word ».</summary>
        static readonly Regex extra = new Regex(@"^(microsoft|google|mozilla|adobe) |( |-)+(\(?(x64|x86|64[ -]?bits?|32[ -]?bits?|beta|preview|desktop|app)\)?|v?\d+(\.\d+)*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string Bare(string name) { for (int i = 0; i < 4; i++) { var s = extra.Replace(name, "").Trim(); if (s == name || s == "") break; name = s; } return name; }

        /// <summary>Ce qui s'installe à côté d'une application sans en être une.</summary>
        static readonly Names beside = Any("uninstall,uninstaller,désinstaller,désinstallation,help,aide,read ?me,lisez ?moi,documentation,manual,manuals,manuel,release notes,changelog,web ?site,site web,faq,license,licence,samples,user guide");
        /// <summary>Des noms qui ne trompent pas, regardés avant même le dossier : Steam contient aussi des logiciels.</summary>
        static readonly (string kind, Names names)[] sure =
        {
            (Windows, Any("settings,paramètres,control panel,panneau de configuration,microsoft store,store,windows security,sécurité windows,feedback hub,hub de commentaires,get help,obtenir de l'aide,tips,conseils,get started,prise en main,windows backup,sauvegarde windows,windows tools,outils windows,family,task manager,gestionnaire des tâches,file explorer,explorateur de fichiers,run,exécuter,narrator,narrateur,magnifier,loupe,on screen keyboard,clavier visuel,voice access,live captions")),
            (Make, Any("roblox ?studio,roblox ?studio beta,blender,krita,gimp,inkscape,photoshop,illustrator,lightroom,indesign,after effects,afterfx,premiere,premiere pro,media encoder,adobe .*,creative cloud,davinci resolve,resolve,capcut,filmora,vegas pro,shotcut,kdenlive,openshot,affinity.*,figma,canva,aseprite,paint ?net,paint ?3d,clip studio paint,ibis paint,procreate,sketchup,autocad,fusion 360,fusion360,maya,3ds max,zbrush,cinema 4d,substance .*,unity,unity hub,unreal engine,unreal editor,godot.*,gamemaker.*,rpg maker.*,obs,obs studio,obs64,streamlabs.*,audacity,fl studio,fl64,ableton.*,reaper,cubase.*,bandlab,lmms,musescore.*,clipchamp,cura,ultimaker.*,bambu ?studio,prusa ?slicer,orca ?slicer,blockbench,photopea,topaz.*,photoscape.*,photofiltre.*")),
            (Talk, Any("discord,discord ptb,discord canary,vencord,whatsapp,telegram,signal,messenger,skype,slack,teams,microsoft teams,ms ?teams,zoom,zoom workplace,webex,element,viber,wechat,line,teamspeak.*,ts3client.*,mumble,guilded,snapchat,instagram,tiktok,facebook,twitter,x,reddit,threads,bluesky,mastodon,mail,outlook.*,courrier,thunderbird,proton mail.*,beeper,phone link,mobile connecté,google chat,google meet")),
            (Web, Any("google chrome,chrome,chromium,microsoft edge,edge,msedge,firefox,firefox developer edition,mozilla firefox,opera,opera gx,opera gx browser,opera browser,brave,vivaldi,arc,zen,zen browser,librewolf,waterfox,tor browser,duckduckgo,safari,thorium,internet explorer,iexplore,qbittorrent,utorrent,bittorrent,transmission,deluge,jdownloader.*,free download manager,google drive,onedrive,dropbox,mega,megasync,icloud.*,proton vpn,protonvpn,nordvpn,expressvpn,surfshark,mullvad.*,cyberghost.*,windscribe,tailscale,filezilla.*,winscp,claude,chatgpt,copilot,microsoft copilot,gemini,perplexity,deepl")),
            (Media, Any("spotify,deezer,apple music,itunes,tidal,qobuz,youtube.*,yt ?music,soundcloud,amazon music,netflix,disney.*,prime video,amazon prime video.*,crunchyroll,adn,canal.*,mycanal,twitch,plex.*,jellyfin.*,kodi,stremio.*,vlc,vlc media player,mpv.*,mpc.*,potplayer.*,foobar2000,winamp,musicbee,aimp,media player,lecteur multimédia,windows media player.*,wmplayer,movies tv,films et tv,photos,microsoft photos,handbrake,mp3tag,apple tv,molotov,shazam,audible,popcorn time,lecteur windows media.*")),
            (Office, Any("word,winword,excel,powerpoint,powerpnt,onenote.*,access,publisher,visio,microsoft 365.*,office,microsoft office.*,libreoffice.*,openoffice.*,onlyoffice.*,wps office,notion,notion calendar,obsidian,evernote,trello,todoist,microsoft to do,to do,asana,clickup,adobe acrobat.*,acrobat.*,foxit.*,sumatra ?pdf,pdf.*,google docs,docs,google sheets,sheets,google slides,slides,calendar,calendrier,google calendar,google agenda,sticky notes,pense bêtes,anki,zotero,joplin,logseq,goodnotes,pronote.*,ecole ?directe,geogebra.*")),
            (Code, Any("visual studio.*,vs ?code.*,code,code insiders,cursor,windsurf,intellij.*,pycharm.*,webstorm.*,rider,jetbrains .*,clion.*,goland.*,phpstorm.*,rubymine.*,datagrip.*,android studio.*,sublime.*,notepad\\+\\+,atom,eclipse,eclipse ide.*,netbeans.*,github desktop,github.*,git,git bash,git gui,git cmd,gitkraken,sourcetree,docker.*,postman,insomnia,node\\.?js.*,python.*,idle \\(python.*,anaconda.*,jupyter.*,spyder.*,r gui,rgui.*,rstudio.*,r for windows.*,r [0-9].*,r x64.*,mysql.*,pgadmin.*,dbeaver.*,mongodb.*,sql .*,ssms,cmake.*,strawberry perl.*,perl.*,cpan.*,java.*,wsl.*,ubuntu.*,debian,kali.*,putty.*,arduino.*,wireshark.*,windows kits?.*,windbg.*,blend for visual studio.*,developer .*,debuggable.*,x64 native.*,x86 native.*,x64_x86.*,x86_x64.*,vagrant.*,virtualbox.*,oracle virtualbox.*,vmware.*,rustup.*,ruby.*,interactive ruby,msys2.*,mingw.*,azure.*,application verifier.*,windows app cert.*,ollama,lm studio")),
            (Games, Any("steam,epic games,epic games launcher,epicgameslauncher,ubisoft connect,uplay,ea,ea app,ea desktop,origin,battle net,gog galaxy,riot client,rockstar games launcher,xbox,xbox game bar,game bar,roblox,roblox player,robloxplayerbeta,minecraft.*,fortnite,valorant,league of legends,teamfight tactics,counter strike.*,cs2,rocket league,apex legends,overwatch.*,call of duty.*,genshin impact,hoyoplay,honkai.*,zenless zone zero,fall guys,among us,gta.*,grand theft auto.*,fivem,red dead.*,fifa.*,ea sports.*,the sims.*,les sims.*,terraria,geometry dash,osu,osu!,lunar client,badlion.*,feather client,curseforge,modrinth.*,prism ?launcher,tlauncher,geforce now,nvidia geforce now,playnite,itch,heroic.*,retroarch,dolphin,pcsx2.*,rpcs3,cemu,ryujinx,ppsspp.*,solitaire.*,microsoft solitaire.*,candy crush.*,mahjong.*,chess.*,escape from tarkov,battlestate.*,world of warcraft,world of tanks,war thunder,wargaming.*,hearthstone,diablo.*,dofus.*,ankama.*,wakfu,brawlhalla,dead by daylight,rust client,ark survival.*,sea of thieves,forza.*,halo.*,bluestacks.*,medal,overwolf")),
        };
        static readonly (string kind, Names names)[] likely =
        {
            (Make, Any("paint,photo.*,camera,caméra,appareil photo,draw,sketch,design.*,3d .*,video editor,éditeur vidéo,sound recorder,voice recorder,magnétophone,enregistreur vocal,animator,render.*")),
            (Tools, Any("calculator,calculatrice,notepad,bloc notes,wordpad,snipping tool,outil capture.*,clock,horloge,alarms.*,weather,météo,maps,cartes,terminal,windows terminal,powershell.*,7 zip.*,7zfm,winrar.*,win ?zip.*,peazip,nanazip.*,ccleaner,malwarebytes.*,everything,power ?toys.*,rufus,balenaetcher,ventoy.*,crystal ?disk.*,cpu z,gpu z,hwinfo.*,hwmonitor.*,msi afterburner,rivatuner.*,nvidia .*,geforce experience,amd .*,intel .*,realtek.*,logitech.*,logi .*,g hub,razer.*,corsair.*,icue,steelseries.*,hyperx.*,elgato.*,stream deck,wooting.*,atk.*,voicemeeter.*,vb audio.*,equalizer apo.*,anydesk,teamviewer.*,parsec,rustdesk,moonlight,sunshine,chrome remote desktop,spacedesk.*,docks,lghub,sharex,lightshot,greenshot,flow launcher,autohotkey.*,wallpaper engine,lively wallpaper,winaero.*,bitwarden,1password,keepass.*,dashlane,lastpass,nordpass,proton pass,treesize.*,windirstat,wiztree,revo.*,driver.*,macrium.*,acronis.*,easeus.*,recuva,speccy,game ?input.*,signalrgb,openrgb,fan ?control,aida64.*,quick assist,assistance rapide,character map,table des caractères,epson.*,canon.*,hp .*,brother.*")),
            (Media, Any("music,musique,video,vidéo,player,lecteur,radio,podcasts?,tv")), (Talk, Any("chat,messages?,people,contacts")), (Web, Any("browser,navigateur,vpn,remote desktop.*,bureau à distance.*")), (Games, Any("game,games,jeu,jeux,launcher .*game.*")), (Code, Any("sdk.*,debug.*,compiler,command prompt for.*,ide,ssh.*")), (Office, Any("notes,documents?,pdf")),
        };
        static readonly Regex played = new Regex(@"\\(steamapps\\common|epic games|riot games|xboxgames|gog galaxy\\games|gog games|ea games|rockstar games|ubisoft game launcher\\games|roblox|battle\.net|games|jeux)\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        /// <summary>Les dossiers où les magasins posent leurs jeux, sans leurs propres programmes.</summary>
        static readonly Regex shelf = new Regex(@"\\(steamapps\\common|xboxgames|epic games\\(?!launcher\\|epic online services\\)[^\\]+|riot games\\(?!riot client\\)[^\\]+|gog galaxy\\games|gog games|ea games|rockstar games\\(?!launcher\\|social club\\)[^\\]+|ubisoft game launcher\\games)\\|\\robloxplayer[^\\]*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        /// <summary>Ce programme est un jeu, d'après l'endroit où il est installé. Steam contient aussi des logiciels : leur nom les trahit.</summary>
        public static bool Game(string exe) { if (exe == null || !shelf.IsMatch(exe)) return false; var name = Bare(Path.GetFileNameWithoutExtension(exe)); return !name.StartsWith("wallpaper", StringComparison.OrdinalIgnoreCase) && (sure.FirstOrDefault(s => s.names.Is(name)).kind ?? Games) == Games; }
        static readonly Regex plays = new Regex(@"^(steam|com\.epicgames\.launcher|uplay|origin2?|link2ea|battlenet|goggalaxy|roblox(-player)?|heroic|playnite):", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static string Guess(AppInfo a, HashSet<string> games)
        {
            var id = a.Aumid ?? ""; string file = null; try { file = a.Exe == null ? null : Path.GetFileNameWithoutExtension(a.Exe); } catch (ArgumentException) { }
            if (plays.IsMatch(id)) return Games; var name = a.Name.Trim(); var bare = Bare(name);
            if (sure[0].names.Is(name)) return Windows; if (beside.In(name)) return Rest;
            // Le nom entier, ou celui du programme : « Code Vein » n'est pas « Code ».
            foreach (var (kind, names) in sure) if (names.Is(name) || names.Is(bare)) return kind;
            if (Game(a, id, games)) return Games;
            bool system = a.Exe != null && a.Exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase);
            if (!system) foreach (var (kind, names) in sure) if (names.Is(file)) return kind;
            foreach (var (kind, names) in likely) if (names.Is(name) || names.Is(bare)) return kind;
            if (system || id.StartsWith("Microsoft.Windows", StringComparison.OrdinalIgnoreCase) || id.StartsWith("windows.", StringComparison.OrdinalIgnoreCase) || id.StartsWith("{1AC14E77", StringComparison.OrdinalIgnoreCase) || id.StartsWith("{D65231B0", StringComparison.OrdinalIgnoreCase) || id.StartsWith("{F38BF404", StringComparison.OrdinalIgnoreCase)) return Windows;
            // Un mot seulement : moins sûr, donc en dernier.
            foreach (var (kind, names) in sure) if (names.In(name, 7)) return kind; foreach (var (kind, names) in likely) if (names.In(name)) return kind;
            return Rest;
        }

        static bool Game(AppInfo a, string id, HashSet<string> games)
        {
            int cut = id.IndexOf('_'); if (cut > 0 && id.Contains("!")) { var pack = "\\WindowsApps\\" + id.Substring(0, cut + 1); if (games.Any(g => g.IndexOf(pack, StringComparison.OrdinalIgnoreCase) >= 0)) return true; }
            if (a.Exe == null) return false; if (games.Contains(a.Exe) || played.IsMatch(a.Exe)) return true;
            // Un moteur de jeu à côté du programme.
            lock (engines)
            {
                if (engines.TryGetValue(a.Exe, out var yes)) return yes;
                try { var dir = Path.GetDirectoryName(a.Exe); yes = dir != null && new[] { "UnityPlayer.dll", "steam_api64.dll", "steam_api.dll", "MicrosoftGame.config", "Galaxy64.dll" }.Any(f => File.Exists(Path.Combine(dir, f))); } catch (ArgumentException) { }
                return engines[a.Exe] = yes;
            }
        }
    }
}
