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
| Paramètres | Ouvre la barre secondaire | |
| Téléchargements, Corbeille | Fichiers récents ; ouvrir | Clic droit : vider. Glisser un fichier dessus : le jeter |

La **barre secondaire** s'ouvre à côté du dock et se ferme en cliquant ailleurs :

| Case | Clic | Autres gestes |
| --- | --- | --- |
| Son | Volume, sortie, micro, musique en cours | Molette : volume. Clic molette : muet |
| Internet | État, Wi-Fi, réseaux à portée | |
| Bluetooth | Marche/arrêt, appareils et leur batterie | |
| Écran | Luminosité, mode sombre, capture, éclairage nocturne | |
| Ne pas déranger | Active ou désactive | Clic droit : réglages |
| Garder l'écran allumé | Active ou désactive | Clic droit : 30 min, 1 h, 2 h, 5 h, sans limite |
| Veille et arrêt | Veille, écran éteint, verrouiller, redémarrer, éteindre | |
| Réglages du dock | Taille, agrandissement, démarrage avec Windows, éléments affichés… | |

**Choisir ses favoris** : bouton **+** dans Applications, clic droit › *Garder dans le dock*, ou glisser une appli, un dossier ou un fichier depuis l'Explorateur. Glisse une icône de haut en bas pour la déplacer, vers la gauche pour la retirer. Une appli retirée ne revient pas, même ouverte ; pour la revoir : *Réglages du dock › Applications retirées*. Pour n'afficher que tes favoris, désactive *Montrer les applications ouvertes*.

Le dock se cache tout seul quand un jeu ou une vidéo est en plein écran.

## Batterie de la souris

Le dock lit la batterie des souris ATK et VXE directement sur le récepteur USB ou le câble. Les deux générations sont prises en charge, dont l'A9 Pro Max 2.0 et ses dongles 8K et NANO. Les autres souris sont lues par Bluetooth si Windows connaît leur niveau.

Si la batterie n'apparaît pas : clic sur la case › **Diagnostic…**. Un fichier texte s'ouvre avec les périphériques détectés.

## Compiler

```
dotnet build src/Docks.csproj -c Release
```

`test/ui.ps1` lance le dock sur un vrai bureau Windows, ouvre chaque panneau, teste le glisser-déposer et prend des captures. GitHub Actions le fait à chaque envoi.

Réglages et journal : `%APPDATA%\Docks`.
