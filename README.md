# Docks

Un dock façon macOS, à droite de l'écran, pour Windows 11. Un seul fichier `Docks.exe`, rien à installer.

## L'utiliser

1. Range `Docks.exe` dans un dossier fixe (par exemple `Documents\Docks`), puis double-clique dessus.
2. Au premier lancement, Windows peut afficher « Windows a protégé votre ordinateur », car le programme n'est pas signé : **Informations complémentaires › Exécuter quand même**.
3. Clic sur **Paramètres** (les curseurs) › **Réglages du dock** › **Ouvrir au démarrage de Windows**.

## Ce qu'il contient

| Case | Clic | Autres gestes |
| --- | --- | --- |
| Applications | Toutes tes applis, avec recherche ; **+** les garde dans le dock | |
| Favoris et applis ouvertes | Ouvre, passe devant, ou réduit | Clic droit : fenêtres, épingler, quitter. Clic molette : nouvelle fenêtre |
| Batterie de la souris | Détail, tension, diagnostic | |
| Paramètres | Ouvre le panneau de réglages | Molette : volume. Clic molette : muet |
| Téléchargements, Corbeille | Fichiers récents ; ouvrir | Clic droit : vider. Glisser un fichier dessus : le jeter |

Le panneau **Paramètres** réunit tout, façon Centre de contrôle du Mac :

| Partie | Ce qu'on y fait |
| --- | --- |
| Wi-Fi ou Ethernet, Bluetooth, Ne pas déranger | Le rond active ou désactive ; le nom ouvre le détail (réseaux, appareils). Par câble, le rond ouvre aussi le détail |
| Éveillé, Micro, Sombre, Verrouiller | Un clic. Clic droit sur Éveillé : choisir une durée |
| Écrans | La luminosité de chaque écran ; éclairage nocturne |
| Son | Volume, muet (le haut-parleur), choix de la sortie (liste repliée, un clic la déplie). Le titre ouvre le détail : musique en cours, micro |
| Volume par appli | Un curseur par application qui utilise le son ; clic sur son icône : muet |
| Processeur, Graphique, Mémoire | L'usage en direct ; un clic ouvre le Gestionnaire des tâches |
| Veille et arrêt | Veille, écran éteint, verrouiller, redémarrer, éteindre |
| Réglages | Taille, agrandissement, opacité du fond, notifications, démarrage avec Windows, éléments affichés… |

**Choisir ses favoris** : bouton **+** dans Applications, clic droit › *Garder dans le dock*, ou glisser une appli, un dossier ou un fichier depuis l'Explorateur. Glisse une icône de haut en bas pour la déplacer, vers la gauche pour la retirer. Une appli retirée ne revient pas, même ouverte ; pour la revoir : *Réglages du dock › Applications retirées*. Pour n'afficher que tes favoris, désactive *Montrer les applications ouvertes*.

**Notifications** : une alerte en haut à droite quand la batterie de la souris passe à 20 %, puis à 10 %, et quand la charge est finie. Elle part seule après 8 secondes, ou d'un clic. Elle s'affiche même en mode *Ne pas déranger* ; pour la couper : *Réglages › Notifications de batterie*.

Le dock et ses notifications se cachent quand un jeu ou une vidéo est en plein écran, même sur un autre écran. Une alerte survenue pendant une partie s'affiche à la sortie du jeu.

## Batterie de la souris

Le dock lit la batterie des souris ATK et VXE directement sur le récepteur USB ou le câble. Les deux générations sont prises en charge, dont l'A9 Pro Max 2.0 et ses dongles 8K et NANO. Les autres souris sont lues par Bluetooth si Windows connaît leur niveau.

Si la batterie n'apparaît pas : clic sur la case › **Diagnostic…**. Un fichier texte s'ouvre avec les périphériques détectés.

## Compiler

```
dotnet build src/Docks.csproj -c Release
```

`test/ui.ps1` lance le dock sur un vrai bureau Windows, ouvre chaque panneau, teste le glisser-déposer et prend des captures. GitHub Actions le fait à chaque envoi.

Réglages et journal : `%APPDATA%\Docks`.
