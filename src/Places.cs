using System;
using System.Collections.Generic;
using System.Linq;

namespace Docks
{
    /// <summary>Un réglage qu'on peut trouver en l'écrivant : ceux du dock, et les pages de réglages de Windows.</summary>
    class Place
    {
        public string Name, Words, Glyph; /// <summary>La rubrique des réglages du dock, ou l'adresse « ms-settings: ».</summary>
        public string To;
        /// <summary>Le nom de la rubrique, et le mot écrit sur la ligne du réglage.</summary>
        public string Part, Label;

        /// <summary>Les plus proches de ce qui est écrit d'abord : le début du nom, le début d'un de ses mots, puis un mot voisin.</summary>
        public static List<Place> Find(IEnumerable<Place> all, string text, int most)
        {
            var words = Search.Words(text); if (words.Length == 0 || text.Trim().Length < 2) return new List<Place>();
            int Rank(Place p)
            {
                if (Search.Starts(p.Name, text)) return 0; var names = Search.Parts(p.Name); if (words.All(w => names.Any(n => Search.Starts(n, w)))) return 1;
                var near = names.Concat(Search.Parts(p.Words ?? "")).ToList(); return words.All(w => w.Length > 1 && near.Any(n => Search.Starts(n, w))) ? 2 : 9;
            }
            return all.Select(p => (p, r: Rank(p))).Where(x => x.r < 9).OrderBy(x => x.r).ThenBy(x => x.p.Name.Length).Take(most).Select(x => x.p).ToList();
        }

        static Place[] docks; public static Place[] Docks => docks ?? (docks = Prefs.Sections.SelectMany(s => new[] { new Place { Name = s.name, Part = s.name, To = s.id, Glyph = s.glyph } }.Concat(Inside(s.id).Select(x => new Place { Name = x.name, Label = x.label, Part = s.name, Words = x.words, To = s.id, Glyph = s.glyph }))).ToArray());
        static IEnumerable<(string name, string label, string words)> Inside(string id)
        {
            string l = ""; // un réglage par morceau ; derrière « = », ce qui est écrit sur sa ligne si ce n'est pas pareil ; derrière « : », d'autres mots pour le trouver
            switch (id)
            {
                case "look": l = "Taille des icônes:grandeur|Agrandissement au survol:zoom loupe|Style du verre:liquid glass transparent apparence|Opacité du fond:transparence|Flou:transparence|Couleur des icônes=Couleur:teinte|Fond derrière les icônes|Premier jour de la semaine:calendrier lundi dimanche|Mode sombre:clair thème noir blanc|Dossiers de Windows façon Mac:bleu icônes"; break;
                case "dock": l = "Ouvrir au démarrage de Windows:lancer|Masquer automatiquement:cacher|Garder l'espace libre sous le dock:place|Bloquer les emplacements:verrouiller déplacer|Montrer les applications ouvertes|Aperçu des fenêtres au survol|Pas de doublon entre les barres:double"; break;
                case "main": l = "Remplacer la barre de Windows:taskbar tâches|Menu Démarrer façon Apple:start|Hauteur de la barre:taille|Espace autour:marge|Applications épinglées"; break;
                case "music": l = "Musique en cours:pochette lecteur spotify|Paroles:lyrics chanson|Animations des paroles=Animations|Prochains titres Spotify=Identifiant client:compte relier"; break;
                case "stage": l = "Ambiances:artiste heure garder|Fond des paroles=Fond:planète vagues blocs aurore orage météores animé|Animation des mots=Animation:mosaïque journal|Police des paroles=Police:écriture|Couleur des mots|Ce qui suit la musique=Les basses:aigus rythme réagit"; break;
                case "weather": l = "Ma ville:température"; break;
                case "notifs": l = "Notifications de Windows:bannières|Durée d'affichage:temps secondes|Pastilles rouges sur les icônes:badges|Alertes du dock"; break;
                case "keys": l = "Raccourcis clavier:touches|Derniers instants:clips replay|Voir toutes les fenêtres (Win + Tab):mission control|Finder à la place de l'Explorateur (Win + E):fichiers|Voir un fichier en grand (Espace):coup d'œil|Assistant administrateur|Bulle du volume façon Mac:son|Luminosité (Maj + touches du volume):écran|Captures d'écran (Win + Maj + S):screenshot|Captures et vidéos affichées|Garder ce que je copie (Win + V):presse-papiers"; break;
                case "modes": l = "Mode Jeu:gaming|Mode Nuit"; break;
                case "light": l = "Lancées avec le PC:démarrage|Widgets (météo, actualités)|Images et actus dans la recherche"; break;
                case "saves": l = "Enregistrer dans un fichier…:exporter|Remettre depuis un fichier…:importer"; break;
                case "update": l = "Version Normale ou Essai=Version:nouvelle"; break;
            }
            foreach (var x in l.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) { var both = x.Split(':'); var names = both[0].Split('='); yield return (names[0], names[names.Length - 1], both.Length > 1 ? both[1] : ""); }
        }

        static Place[] windows; public static Place[] Windows => windows ?? (windows = @"
Affichage|display|E7F4|écran résolution échelle hdr moniteur
Éclairage nocturne|nightlight|E793|lumière bleue
Fréquence d'actualisation|display-advanced|E7F4|hz écran
Carte graphique|display-advancedgraphics|E7FC|gpu jeux performances
Son|sound|E767|audio haut-parleur casque micro sortie entrée
Mélangeur de volume|apps-volume|E767|son applications
Notifications|notifications|EA8F|bannières
Alimentation et veille|powersleep|E7E8|batterie écran énergie
Stockage|storagesense|EDA2|disque espace place nettoyer
Multitâche|multitasking|E7C4|fenêtres ancrer bureaux snap
Presse-papiers|clipboard|E77F|copier historique
Bureau à distance|remotedesktop|E8AF|
À propos du PC|about|E946|système nom processeur mémoire version windows
Bluetooth et appareils|bluetooth|E702|connecter casque
Imprimantes et scanners|printers|E749|imprimer
Souris|mousetouchpad|E962|vitesse pointeur sensibilité
Clavier|typing|E765|saisie correction
Wi-Fi|network-wifi|E701|réseau internet
Ethernet|network-ethernet|E839|réseau câble internet ip
VPN|network-vpn|E705|réseau
Point d'accès mobile|network-mobilehotspot|EC05|partage connexion hotspot
État du réseau|network-status|E774|internet connexion
Proxy|network-proxy|E774|
Arrière-plan du bureau|personalization-background|E91B|fond d'écran image wallpaper
Couleurs|personalization-colors|E790|accent thème transparence effets
Écran de verrouillage|lockscreen|E72E|
Thèmes|themes|E771|
Démarrer|personalization-start|E782|menu
Barre des tâches|taskbar|E90D|
Polices|fonts|E8D2|
Applications installées|appsfeatures|E71D|désinstaller supprimer programme
Applications par défaut|defaultapps|E71D|navigateur ouvrir avec
Applications au démarrage|startupapps|E945|lancer
Lecture vidéo|videoplayback|E714|hdr
Votre compte|yourinfo|E77B|profil photo utilisateur
Options de connexion|signinoptions|E8D7|mot de passe code pin empreinte windows hello
Comptes de messagerie|emailandaccounts|E715|mail
Autres utilisateurs|otherusers|E716|famille compte
Date et heure|dateandtime|E823|fuseau horaire horloge
Langue et région|regionlanguage|F2B7|clavier
Mode Jeu de Windows|gaming-gamemode|E7FC|gaming performances
Game Bar|gaming-gamebar|E7FC|xbox manette
Captures de jeux|gaming-gamedvr|E7FC|enregistrer vidéo xbox
Taille du texte|easeofaccess-display|E8E9|accessibilité police grand
Effets visuels|easeofaccess-visualeffects|E790|animations transparence accessibilité
Pointeur de la souris|easeofaccess-mousepointer|E962|curseur couleur taille
Loupe|easeofaccess-magnifier|E71E|zoom accessibilité
Contrastes|easeofaccess-highcontrast|E7B3|accessibilité
Narrateur|easeofaccess-narrator|E776|accessibilité voix
Autorisations du micro|privacy-microphone|E720|confidentialité microphone
Autorisations de la caméra|privacy-webcam|E722|confidentialité webcam
Localisation|privacy-location|E707|position gps confidentialité
Windows Update|windowsupdate|E895|mise à jour mettre
Sécurité Windows|windowsdefender|E83D|antivirus defender virus
Résolution des problèmes|troubleshoot|E90F|dépannage
Récupération|recovery|E777|réinitialiser réparer
Activation|activation|E8D7|licence clé
Optimisation de la distribution|delivery-optimization|E896|téléchargement bande passante
Espace développeurs|developers|E943|".Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('|')).Select(x => new Place { Name = x[0], To = "ms-settings:" + x[1], Glyph = ((char)Convert.ToInt32(x[2], 16)).ToString(), Words = x[3] }).ToArray());
    }
}
