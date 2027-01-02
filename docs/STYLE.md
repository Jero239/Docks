# Le style du dock

Tout ce que montre le dock suit ces règles, y compris ce qui sera ajouté plus tard.
Elles viennent des « Human Interface Guidelines » d'Apple (images et textes de macOS 26) et des demandes faites pour ce dock.
Les mesures sont dans `src/Kit.cs`, les couleurs dans `src/Theme.cs`, les contrôles dans `src/App.xaml` et la classe `Ui` : on s'en sert, on n'en refait pas.

## Verre
- Une fenêtre, un panneau, un menu, une notification : une seule couche de verre (`Metric.Glass`), avec l'opacité et le flou réglés pour la barre (fixes en *Liquid Glass*, dans `Theme`). Jamais de verre sur du verre (la bulle d'un choix est seulement peinte). Son bord intérieur est un `Lens`, qui dessine la lumière du *Liquid Glass* quand ce style est choisi. La courbure, le flou, la teinte et la lumière viennent de `Liquid` (dans `Backdrop`) : `Prism` les calcule pour chaque pixel. C'est une goutte : tout son bord est bombé et grossit comme une loupe, avec une lumière qui prend la couleur du fond et suit un peu la souris ; `Behind` redemande l'image quand une fenêtre bouge derrière. Si la carte graphique ne le permet pas, le verre en neuf morceaux et le trait du `Lens` reprennent. Un verre ne montre jamais les fenêtres posées dessus, ni celles dont il dépend (`Liquid.Own`).
- En *Liquid Glass*, chaque verre est clair devant du clair et sombre devant du sombre, quel que soit le mode de Windows (`Prism.Darkens`), et ce qui est posé dessus prend ses couleurs : une nouvelle fenêtre de verre appelle `Backdrop.Wear`. On y met donc les couleurs par leur nom (`SetResourceReference`, `DynamicResource`), jamais d'après `Theme.Dark`, qui n'est que le mode de Windows. Une icône passe par `Tint.Into` ou `Tint.Show`, ce qui se peint à la main se lie à `Theme.Ink`. Un dock est presque clair, une fenêtre où on lit est givrée.
- En *Liquid Glass*, un panneau fait de blocs n'a pas de fond : chaque bloc est son propre morceau de verre (`PanelWindow.Stones`).
- Fond noir en sombre, blanc en clair, comme la barre.
- Dedans, on groupe avec un fond léger (`Card`), jamais avec un cadre.

## Coins : concentriques
Le rayon du dedans est celui du dehors moins la marge.

| Quoi | Rayon | Marge |
|---|---|---|
| Fenêtre (Réglages, Fichiers, Notes, éditeur, Coup d'œil) | 20 | 6 autour de la colonne de gauche |
| Colonne de gauche | 14 | 6 |
| Panneau, notification, étagère, widget | 22 | 10 |
| Panneau *Paramètres* (`Metric.Board`), ses blocs (`Metric.Tile`) | 28, 18 | 10 |
| Groupe dans un panneau ou une page | 12 | 4 |
| Menu | 13 | 5 |
| Ligne, case survolée | 8 | |
| Bouton, champ, choix | gélule | |

## Texte
- Police : Segoe UI Variable, le remplaçant de San Francisco sur Windows.
- Tailles de macOS, et aucune autre pour l'interface : **26** grand titre, **22** titre de page, **17**, **15** titre de panneau, **13** texte, **12** note, **11** détail, **10** minimum. Les grands chiffres (heure, minuteur…) et les paroles, en gras et à la taille de la fenêtre, sont à part.
- Deux graisses : normale et demi-grasse.
- Deux gris : `Fg`, et `Fg2` pour ce qui est secondaire. Majuscule au premier mot seulement.
- Pas de phrase d'aide ni de commentaire.

## Couleurs
- Le bleu (`Accent`) montre ce qui est actif, choisi, ou le bouton principal ; une ou deux fois par vue. Tout le reste est neutre. En *Liquid Glass*, un bouton allumé est blanc avec son symbole en couleur, comme sur iPhone (`Metric.Lit`).
- Rouge : supprimer ou forcer. Vert, orange : un état.
- Symboles d'une seule couleur, sans fond derrière, sauf dans le rond d'un bouton du centre de contrôle et les pastilles des rubriques.

## Icônes des applications
- Une application du dock (Clips, Paroles, Temps d'écran, Notes, Fichiers…) a une vraie icône : carré arrondi en dégradé, dessin en relief avec ombre et reflet, lisible à 48. Un simple outil garde son symbole.
- Transparentes, elles sont en verre épais (`Plate.Slice`) : la tranche dépasse en bas et prend la lumière.
- Elles se dessinent dans `tools/icones.js` (`node tools/icones.js planche.png` pour les voir toutes) et se prennent avec `AppIcon.Of`.

## Contrôles
- **Bouton** (`Ui.Pill`) : gélule grise ; bleue pour l'action principale, rouge pour ce qui ne se rattrape pas. Annuler à gauche, l'action à droite.
- **Bouton à symbole** (`Ui.Icon`) : rond au survol. Dans une barre d'outils, ceux qui vont ensemble partagent une gélule (`Ui.Bunch`).
- **Fermer un élément** (`Ui.Cross`) : petit rond gris avec une croix.
- **Retour** (`ControlCenter.Page`) : un rond avec le chevron, puis le titre de la page.
- **Un choix parmi 2 à 6 mots** (`Segments`) : une seule barre (38 de haut, marge 3), et le mot choisi toujours dans une bulle de verre, posée comme en route. Au clic elle se soulève, glisse avec des ressorts, puis se pose ; on peut l'attraper et la glisser. Rien ne tourne au repos ; sans les animations de Windows, elle change de place d'un coup. Les onglets du menu Démarrer peuvent en avoir plus : un seul mot chacun. Ailleurs, au-delà de 6, une liste avec une coche bleue à droite (`Ui.Tick`) ; le symbole de la ligne ne change pas.
- **Interrupteur** : à droite de la ligne, bleu quand il est actif, bouton en gélule.
- **Curseur** : la grosse barre bleue à rond blanc, partout le même.
- **Barre de défilement** : un trait arrondi, sans rail, là quand on défile ; plus large sous la souris, puis elle s'efface.
- Taille à viser : 28 ; jamais moins de 20.

## Fenêtres
- Trois ronds en haut à gauche (`Lights`) : fermer, réduire, agrandir ; gris quand la fenêtre n'est pas devant.
- Colonne de gauche posée dans la fenêtre avec une marge. Le titre est celui de la page.

## L'île (`Island`)
- Une pastille noire en haut de l'écran, en clair comme en sombre, avec du texte blanc. Elle n'existe que s'il se passe quelque chose, une seule chose à la fois, et jamais en jeu.
- Petite au repos, elle s'ouvre sous la souris, et d'elle-même seulement s'il y a une réponse à donner. Elle ne prend jamais le clavier.

## Les paroles sur le bureau (`Concert`)
- Tout est blanc, sur un fond toujours assombri ; les couleurs fortes viennent de la pochette (`Hues`), jamais d'une liste fixe.
- Chaque fond montre la pochette, ou une scène dans ses couleurs (`Worlds`, dessinée par `World` dans une fenêtre juste derrière). Jamais de décor à la couleur fixe.
- Une ambiance (`Look`) est remplacée, jamais modifiée sur place : la scène compare les objets pour savoir quoi refaire. Un changement fait pendant une ambiance automatique s'oublie à l'artiste suivant.
- Une animation (`Act`) et un fond (`Scenery`) se calculent depuis l'instant du titre : avancer, reculer ou sauter ne casse rien. Un mot est dessiné une fois (`Mot`), puis seulement déplacé, grossi ou estompé.
- Seuls le fond et les mots battent avec la musique. L'heure, la liste et la barre ne bougent pas.
- La liste est un panneau dans l'espace, tourné autour de son bord gauche : tout ce qui s'y ajoute est tourné avec. Le titre en cours est dans une tuile de verre, les autres à nu.
- Rien ne se calcule quand une fenêtre la cache, écran éteint ou en pause.

## Menus
- `Ui.Menu` ou `Ui.AsMenu` : lignes de 26, la ligne survolée devient bleue avec le texte blanc, traits entre les groupes, « … » si une fenêtre suit.
- Dans un groupe, toutes les lignes ont un symbole ou aucune.

## Mouvement
- Une image plus petite que sa place garde sa taille exacte, au milieu : agrandie, elle devient floue. Avant cela, chercher la grande version dans les fichiers de l'appli (`Icons.Larger`).
- Une fenêtre apparaît une fois rangée : rien ne s'y déplace après coup.
- Court (140 à 320 ms), avec ralenti à la fin. Ce qui est au bord droit arrive et repart par la droite. Rien ne bouge si Windows coupe les animations.
- Une grande fenêtre passe par `Moves` : elle s'ouvre et se ferme en grandissant ou rétrécissant un peu, se réduit dans sa case du dock, et s'étire pour s'agrandir.

## Avant d'ajouter un écran
1. Prendre les briques ci-dessus. S'il en manque une, l'ajouter au socle, pas à l'écran.
2. Regarder l'image en clair et en sombre.
3. Une information à un seul endroit.

## Le panneau Paramètres

Un quadrillage de 4 cases de 78, espacées de 8 (`Board`). Un bloc d'une case est un rond (`Metric.Disc`) : le symbole seul, tout le rond coloré quand il est actif, le nom sous la souris. En large : rond coloré, titre, état. En grand : le rond en haut à gauche, les mots en bas (`Ui.Corners`). Un bloc doit être beau de 1 × 1 à 4 × 4 cases. Le son et la luminosité sont des barres (`Pillar`), debout ou couchées si le bloc est plus large que haut, qui se remplissent de blanc ; c'est le seul endroit où un curseur n'est pas bleu. Clic droit : le détail.
