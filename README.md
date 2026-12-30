# Docks

Des docks façon macOS pour Windows 11 : un à droite de l'écran, et un en bas de chaque écran à la place de la barre de Windows. Un seul fichier `Docks.exe`, rien à installer.

## L'utiliser

1. Range `Docks.exe` dans un dossier fixe (par exemple `Documents\Docks`), puis double-clique dessus.
2. Au premier lancement, Windows peut afficher « Windows a protégé votre ordinateur », car le programme n'est pas signé : **Informations complémentaires › Exécuter quand même**.
3. Clic sur **Paramètres** (les curseurs) › **Réglages du dock** › **Dock** › **Ouvrir au démarrage de Windows**. Cette option lève aussi l'attente d'une dizaine de secondes que Windows impose à tous les programmes à l'ouverture de session (valeurs `StartupDelayInMSec` et `WaitForIdleState` de `HKCU\…\Explorer\Serialize`) ; la couper remet tout comme avant.

S'il reste plusieurs copies de `Docks.exe` sur le PC, la plus récente prend toujours la place des autres, au démarrage de Windows aussi. Ouvert directement depuis le zip, le dock se range dans `%LOCALAPPDATA%\Programs\Docks`. Il s'ajoute aussi au menu Démarrer. Les réglages survivent même si une ancienne version a été lancée entre-temps. Si la carte graphique redémarre, le dock se relance tout seul.

## Ce qu'il contient

| Case | Clic | Autres gestes |
| --- | --- | --- |
| Applications | Toutes tes applis, avec recherche ; **+** les garde dans le dock | |
| Favoris et applis ouvertes | Ouvre, passe devant, ou réduit | Clic droit : fenêtres, épingler, quitter. Clic avec `Maj`, ou clic molette : nouvelle fenêtre. Y tenir un fichier ou une image : sa fenêtre passe devant, pour l'y déposer |
| Heure (quand elle n'est pas déjà dans un dock du bas) | L'heure en grand, les minutes dessous, puis la date et la météo si une ville est choisie ; un clic montre la météo des prochains jours et le calendrier | Molette sur le calendrier : changer de mois |
| Notifications | Celles des sept derniers jours ; un clic ouvre l'application. La cloche est rouge s'il y en a que tu n'as pas vues | |
| Batterie de la souris | Détail, tension, diagnostic | |
| Paramètres | Ouvre le panneau de réglages | Molette : volume. Clic molette : muet. S'enlève dans *Réglages › Éléments affichés* ; il reste au clic droit sur le dock et avec `Ctrl + Alt + D` |
| Outils | Tout ce qui sert de temps en temps, dans une seule fenêtre : pipette, presse-papiers, notes, étagère, mémoire, widgets du bureau, recherche, et les 12 dernières couleurs prises (un clic recopie le code) | Glisser des fichiers dessus : les poser sur l'étagère |
| Téléchargements, Corbeille | Les 12 fichiers les plus récents en grandes vignettes, à glisser où tu veux ; la liste se met à jour toute seule ; ouvrir | Clic droit : vider. Glisser un fichier dessus : le jeter |

La **pipette** : un clic sur une couleur copie son code. L'**étagère** garde les fichiers et les images que tu y poses (sur la case du dock ou dans sa fenêtre, y compris une image prise dans un navigateur), à ressortir un par un ou tous ensemble ; ils restent dans leur dossier en attendant. Elle se **détache** du dock (bouton en haut de sa fenêtre, ou en la tirant par son titre) : elle reste alors ouverte au-dessus des autres fenêtres, là où tu la poses ; *Remettre dans le dock* la range. Toutes deux peuvent aussi avoir leur propre case : *Réglages › Éléments affichés*.

**Mémoire** : *Libérer* demande à Windows de reprendre ce que les programmes gardent sans s'en servir ; rien n'est fermé, et l'application que tu utilises n'est pas touchée. En dessous, les dix applications les plus lourdes : la croix les ferme comme d'habitude (elles peuvent proposer d'enregistrer) ; celles qui restent cachées en mémoire peuvent être forcées.

Le panneau **Paramètres** réunit tout en blocs, façon Centre de contrôle du Mac. Le **crayon**, en bas à gauche, permet de le modifier : glisser un bloc le déplace (les autres lui font de la place), tirer un de ses côtés ou de ses coins change sa taille, de 1 à 4 cases en largeur comme en hauteur (un simple clic sur le coin en bas à droite passe à la taille suivante), le rond « − » l'enlève, et ceux qu'on peut ajouter sont en dessous. *Disposition de départ* remet tout comme au début. Tout est gardé, dans la sauvegarde des réglages aussi.

| Partie | Ce qu'on y fait |
| --- | --- |
| Wi-Fi ou Ethernet, Bluetooth, Ne pas déranger | Le rond active ou désactive ; le nom ouvre le détail (réseaux, appareils). Par câble, le rond ouvre aussi le détail |
| Petits ronds | Éveillé (clic droit : choisir une durée), Micro, Sombre, Partage avec le téléphone, Dictée (celle de Windows, dans la fenêtre où l'on était), Écrans (étendre, dupliquer, un seul), Éteindre les écrans (dès que la souris ne bouge plus ; un mouvement ou une touche les rallume) ; le nom se lit sous la souris ; et à ajouter avec le crayon : Verrouiller, Veille, Muet, Éclairage nocturne, Capture, Pipette, Performances |
| Modes | Jeu, Travail, Nuit : règle d'un clic la sortie du son, le volume, la luminosité, Ne pas déranger, l'écran allumé et les animations des paroles (aucune en mode Jeu, au départ). Le mode Jeu vient tout seul quand un jeu est ouvert et s'en va quand il se ferme (un film ou un navigateur en plein écran ne compte pas) ; quitté à la main, il ne revient pas pendant cette partie. Un deuxième clic remet comme avant. Clic droit : choisir ce que fait le mode. *Réglages › Modes › Tous les jours* : un mode vient tout seul à une heure et s'en va à une autre (la nuit, de 22 h à 7 h par exemple) ; quitté à la main, il ne revient que le lendemain |
| Luminosité | La barre debout règle tous les écrans ensemble ; agrandie, une barre par écran, même ceux que Windows ne sait pas régler (un voile les assombrit alors). Le soleil ouvre le détail |
| Son | La barre debout règle le volume, le haut-parleur en bas le coupe. *Sortie du son* ouvre le choix de la sortie, le micro et la musique en cours |
| Musique | Pochette, titre, pause, précédent, suivant |
| Volume par appli | Une barre par application qui utilise le son ; clic sur son icône : muet. Le titre ouvre la liste entière |
| Voicemeeter | S'il est ouvert, le volume, la sourdine et le micro du dock agissent directement sur lui : la liste des sorties montre A1, A2… et le curseur règle celle choisie. Titre *Son* : niveau du micro, choix du micro, et *Régler Voicemeeter* pour revenir au son de Windows |
| Bulle du volume | Quand le son change (touches, molette du casque, autre application, Voicemeeter), une bulle montre le niveau, avec un casque ou un haut-parleur selon la sortie. Sa barre se règle à la souris. *Réglages › Raccourcis et captures › Son* : la couper, ou choisir son symbole |
| Bulle de la luminosité | `Maj` avec les touches du volume, ou `Maj` avec la molette sur *Paramètres*, règle l'écran où est la souris et montre la même bulle, avec un soleil |
| Touches et raccourcis changés | *Réglages › Touches et raccourcis* : on appuie sur une touche ou un raccourci (`Ctrl + Alt + K`…), puis on choisit ce qu'il fait : musique, son, micro, luminosité, fenêtres, ouvrir une application ou une page web, un autre raccourci, écrire un texte, ou rien. Partout, ou dans une seule application. En jeu, une touche n'en imite jamais une autre |
| Temps d'écran | La case *Temps d'écran* du dock (ou *Outils*, ou son widget) ouvre une application à part : les applis à gauche, de la plus utilisée à la moins utilisée, et à droite les sept jours, ou les douze derniers mois (*Année*), de celle qu'on choisit, avec sa moyenne, son jour le plus long et sa part du total. Le bouton « … » arrête de compter ou efface tout. Seule celle qui est devant compte, et plus rien après 5 minutes sans clavier ni souris (sauf plein écran ou vidéo). Tout reste sur le PC, chiffré |
| Partage avec le téléphone | *Activer le partage*, puis scanner le QR code avec l'appareil photo du téléphone, sur le même Wi-Fi : rien à y installer. Le téléphone envoie des photos et des fichiers, à accepter dans l'île ; ils arrivent dans Téléchargements. Dans l'autre sens, *Donner des fichiers* (ou les glisser sur la page, ou *Envoyer au téléphone* dans le Finder). L'adresse contient un secret, *Changer le code* le remplace ; seul le réseau de la maison est servi, sans chiffrement. Windows demande une fois l'accord pour le pare-feu (ce programme, ports 53900 à 53909) |
| Île | En haut de l'écran principal, seulement s'il se passe quelque chose : un appel (Discord, Teams, Zoom, WhatsApp…) avec sa durée, puis sous la souris couper le micro de tout le PC et revenir à l'appli ; un fichier qui arrive du téléphone ou de l'autre PC. Jamais en jeu. *Réglages › Notifications* : la couper pour les appels |
| Dossier partagé | *Réglages › Partage* : un dossier de ce PC, ouvert depuis un PC Linux du même réseau. « Fichier pour Linux » donne `partage-linux.sh`, à lancer une fois là-bas (`sh partage-linux.sh`, ou `--enlever`) : le dossier s'y ouvre ensuite tout seul, dans `~/Partage`. Il a son propre compte Windows, `docks-partage`, sans droit d'ouvrir une session ; éteindre l'interrupteur enlève tout, sauf les fichiers |
| Applications administrateur | *Réglages › Raccourcis et captures › Assistant administrateur* : les raccourcis du dock, les touches changées, et fermer, réduire ou garder une fenêtre au premier plan marchent aussi devant une application lancée en administrateur. Windows demande l'accord une fois. Un petit programme à part (`src/assistant/assistant.c`) le fait : le dock, lui, reste un programme normal. Il ne lance rien, ne lit aucun fichier et ne transmet jamais ce qu'on tape |
| Toujours au premier plan | Clic droit sur une appli ouverte, ou avec une touche changée : sa fenêtre reste au-dessus des autres |
| Processeur, Graphique, Mémoire | L'usage en direct ; un clic ouvre le Gestionnaire des tâches |
| Veille et arrêt | Veille, écran éteint, verrouiller, redémarrer, éteindre |
| Réglages | Une grande fenêtre, avec ses rubriques à gauche : apparence, dock, éléments affichés, widgets, heure et météo, musique, notifications, modes, raccourcis, alléger Windows, sauvegarde, mise à jour |

**Choisir ses favoris** : bouton **+** dans Applications, clic droit › *Garder dans le dock*, ou glisser une appli, un dossier ou un fichier depuis l'Explorateur. **Ranger le dock** : glisse n'importe quelle case vers le haut ou vers le bas, même d'un groupe à l'autre (*Réglages › Dock › Remettre l'ordre de départ* annule tout). Glisse une appli vers la gauche pour la retirer. **Tout bloquer** : clic droit sur le dock › *Bloquer les emplacements* ; plus rien ne bouge ni ne part en glissant, dans les deux docks. Une appli retirée ne revient pas, même ouverte ; pour la revoir : *Réglages › Dock*. Pour n'afficher que tes favoris, désactive *Montrer les applications ouvertes*.

**Rechercher** : `Alt + Espace` ouvre une barre au milieu de l'écran. La suite du mot s'écrit en gris (flèche droite : la prendre), et une barre trie par genre : applis, fichiers, actions, web (`Tab` passe au suivant). Écris le début d'une application, un mot d'un nom de fichier, un calcul (`1250*3`, `80 - 15%`), une conversion (`5 km en miles`, `70 °F`, `20 $ en €`) ou une commande (`volume 30`, `luminosité 40`, `wifi off`, `mode sombre`, `mode jeu`, `titre suivant`, `verrouiller`, `éteindre`…), un réglage du dock ou de Windows (`flou`, `fond d'écran`, `imprimante`) ou un mot de ce que tu as copié, puis `Entrée` ; les flèches choisissent un autre résultat, et le dernier cherche sur le web. Les applications que tu utilises le plus passent en premier. Le raccourci se change dans *Réglages › Raccourcis*, et il est rendu aux jeux pendant une partie. Les taux de change sont ceux du jour de la Banque centrale européenne : le dock les demande seulement quand on convertit une monnaie, sans rien envoyer d'autre.

**Capture qui défile** : `Win + Maj + S`, puis *Défiler*, puis la zone ou la fenêtre. La page descend toute seule et tout est réuni dans une seule grande image ; une conversation déjà en bas est prise en remontant. *Terminer*, ou bouger la souris, arrête en gardant ce qui est fait ; `Échap` annule.

**Widgets du bureau** : *Réglages › Widgets* (ou *Outils › Widgets*) les montre tous, rangés par thème ; un clic pose le widget sur le bureau, un deuxième le retire. On les déplace en les glissant (ils s'alignent entre eux et sur les bords), clic droit pour la taille ou les retirer. Clic droit › *Modifier…* choisit ce qu'ils contiennent (les applis, les boutons rapides, la ville, la photo…) ; clic droit › *Bloquer les widgets* les fixe tous en place. Ils restent derrière les fenêtres et visibles avec `Win + D`, avec la même opacité et le même flou que le dock.

| Thème | Widgets |
|---|---|
| Temps | Heure, horloge à aiguilles, heures du monde, calendrier, date, minuteur, chronomètre, compte à rebours, temps écoulé, jour férié. Premier jour de la semaine : *Réglages › Apparence › Calendrier* |
| Météo | Météo, heure par heure, vent et humidité, lever et coucher du soleil, lune |
| Mon PC | Performances, processeur, carte graphique, mémoire, disques, débit internet, batteries, PC allumé depuis, temps d'écran |
| Commandes | Musique, volume, luminosité, boutons rapides, modes, calculatrice |
| Fichiers | Applis favorites, téléchargements, captures, étagère, copies récentes, corbeille |
| Perso | Photo ou diaporama d'un dossier, note, à faire, notifications, couleurs, verres d'eau, proverbe, dé |

**Météo** : clic sur l'heure › *Choisir ma ville*. Elle vient d'Open-Meteo, gratuit et sans compte ; seule la position de la ville choisie lui est envoyée, et rien tant qu'aucune ville n'est choisie.

**Filmer l'écran** : `Win + Maj + S`, puis *Vidéo*, puis la zone (ou une fenêtre, ou `Entrée` pour tout l'écran). Le son du PC est pris aussi, pas le micro. *Arrêter* (ou `Win + Maj + S`) range la vidéo en bas à droite, prête à glisser dans Discord ; elle est gardée dans *Vidéos › Enregistrements*, dans le dossier de sa date.

**Aperçu des fenêtres** : laisse la souris sur une appli ouverte, ses fenêtres s'affichent en petit et en direct. Un clic y va, la croix la ferme.

**Garder les dernières secondes** : *Réglages › Raccourcis et captures › Derniers instants › Enregistrer en continu*. Une fois allumé, le dock garde toujours en réserve les 30 dernières secondes (ou 1, 2, 5 minutes) de chaque écran, avec le son du PC, et ta voix si *Avec mon micro* est allumé. *Seulement pendant un jeu* attend qu'un jeu soit lancé, pour ne rien consommer le reste du temps. *Volume du PC* et *Volume du micro* règlent l'un par rapport à l'autre, même après coup : ils s'appliquent au moment de garder. `Ctrl + Alt + R` (ou *Outils › Garder*) les enregistre, même en plein jeu : une vidéo par écran, dans *Vidéos › Enregistrements* et en bas à droite. Chaque date y a son dossier, et chaque capture le sien dedans, avec les vidéos de tous les écrans : `2026-12-25\15.44.07 Nom du jeu\Écran 1…`. Pendant un jeu, elle se montre quelques secondes par-dessus (réglable) et revient à la fin de la partie. Un jeu en plein écran exclusif cache tout : choisis « plein écran fenêtré » dans ses options. La carte graphique compresse l'image : 60 images par seconde sur l'écran du jeu, 30 sur les autres, et bien moins quand rien ne bouge. Ce qui n'est pas gardé s'efface tout seul. L'image vient des fonctions de Windows, comme avec OBS : le dock n'entre jamais dans le jeu.

**Clips**, façon Medal : la case *Clips* du dock (ou *Outils › Clips*) montre toutes les captures, triées par date. Chacune est une pile : un clic l'ouvre sur ses vidéos, une par écran, avec leurs coupes. La colonne filtre par jeu (le dock reconnaît celui qui est devant) ou par date. Un clic sur une vidéo l'ouvre ; sous elle, les deux poignées de la pellicule choisissent le bon moment et *Enregistrer la coupe* en fait une nouvelle vidéo, sans toucher à l'ancienne. *Alléger pour Discord* en fait une copie de moins de 10 Mo, déjà copiée, prête à coller. On peut aussi glisser une vignette directement dans une conversation. Clavier : `Espace` lecture, `←` `→` une seconde (cinq avec `Maj`), `I` et `O` début et fin de la coupe, `Suppr` corbeille, `Échap` retour. Tout reste sur le PC.

**Coup d'œil** : dans l'Explorateur ou sur le bureau, `Espace` montre en grand le fichier choisi sans l'ouvrir : photo, vidéo, son, PDF, texte, et pour le reste sa taille et sa date. Les flèches passent au suivant, `Espace` ou `Échap` referme. Dans Téléchargements et l'étagère, `Espace` montre le fichier survolé.

**Toutes les fenêtres** : `Win + Tab`, ou *Outils › Fenêtres*, étale les fenêtres ouvertes de chaque écran, en direct. Un clic, ou les flèches puis `Entrée`, va sur la bonne ; la croix ou un clic molette la ferme ; `Échap` ou un clic à côté ne change rien.

**Pastilles rouges** : le nombre de messages non lus sur l'icône, quand l'application l'écrit dans le titre de sa fenêtre ; sinon le nombre de notifications arrivées depuis la dernière fois que tu l'as regardée. *Réglages › Notifications* les coupe.

**Notes** : *Outils › Notes* ouvre une fenêtre façon Notes du Mac : la liste et sa recherche à gauche, la note à droite. Tout s'enregistre au fur et à mesure, dans `%APPDATA%\Docks\notes.json`. `Ctrl + N` : nouvelle note. Une note peut avoir des images : collées avec `Ctrl + V`, glissées dans la fenêtre, ou choisies avec le bouton en haut à droite. Un clic les montre en grand, on peut les glisser vers une autre application, et une image retirée se remet avec *Annuler la suppression*.

**Rappels** : une ligne d'une note qui dit une heure devient un rappel : `appeler Paul à 18 h`, `demain à 8 h 30 : poubelles`, `lundi matin appeler la banque`, `le 3 janvier à 10 h dentiste`, `dans 10 min sortir le gâteau`. Il s'affiche sous le titre de la note ; la croix le retire. À l'heure dite, une notification reste affichée jusqu'à ce que tu t'en occupes : un clic ouvre la note, *Dans 10 min* la fait revenir. Pendant un jeu, ou si le dock est fermé, elle attend. *Réglages › Notifications* coupe les rappels.

**Menu Démarrer** : la touche `Windows` ou la case Démarrer ouvrent toutes les applications, rangées toutes seules par catégorie (Jeux, Internet, Discussion, Médias, Création, Travail, Code, Utilitaires, Windows, Autres), les plus utilisées d'abord ; les onglets n'en montrent qu'une. Pour changer une application de catégorie : la glisser sur un onglet, ou clic droit › *Catégorie*, où l'on peut aussi en créer. La recherche, le compte et l'arrêt sont là aussi. Clic droit sur une application : l'ouvrir en administrateur, la garder dans un dock, la désinstaller. *Réglages › Docks principaux* permet de reprendre celui de Windows . Il s'ouvre aussi pendant un jeu.

**Docks principaux** : un dock en bas de chaque écran remplace la barre de Windows. Il contient le menu Démarrer (clic droit : son menu rapide), la recherche, les applications épinglées (écran principal seulement) et celles ouvertes sur cet écran. Tout à droite, dans leur propre barre : les applications en arrière-plan, le réseau et le son (molette : volume), la météo, l'heure et la date.
- *Applications* : clic pour ouvrir, passer devant ou réduire ; clic droit pour garder, retirer ou fermer ; glisser pour ranger, ou loin vers le haut pour retirer. Un point orange : elle demande ton attention. Un programme ou un raccourci glissé dessus s'épingle ; un fichier tenu un instant sur une application la fait passer devant.
- La *flèche* (écran principal) ouvre la petite fenêtre des icônes de Windows (applis en arrière-plan), sans faire revenir la barre.
- Il s'efface devant un jeu ou une vidéo en plein écran, sur l'écran concerné seulement.
- Sur un même écran, une application n'a son logo que dans un seul dock : celui de droite d'abord, sinon celui du bas. L'épingler dans l'autre l'y déplace. Un autre écran montre toujours les applications ouvertes dessus, même celles épinglées ailleurs. *Réglages › Dock › Pas de doublon entre les barres* permet de l'avoir partout.
- *Réglages › Docks principaux* : hauteur de la barre, espace autour, masquage automatique, et retour à la barre de Windows. Elle revient aussi dès que Docks se ferme, même brutalement : un second `Docks.exe`, minuscule, ne sert qu'à ça.

**Barre de Windows sans doublon** (quand elle n'est pas remplacée) : une appli montrée par le dock n'a plus de bouton dans la barre de Windows ; il y revient si l'appli quitte le dock ou si le dock se ferme. `Alt + Tab` et `Win + Tab` montrent toujours toutes les fenêtres : les boutons reviennent dans la barre le temps du choix, et aussi pendant un jeu ou devant une application lancée en administrateur. Une appli *épinglée* à la barre y garde son icône : clic droit › *Désépingler de la barre des tâches*. Les deux se coupent dans *Réglages*.

**Finder** : il prend la place de l'Explorateur de Windows. Sa case est dans les docks et le menu Démarrer, `Win + E` l'ouvre, et tout dossier ouvert ailleurs (bureau, navigateur, autre application) arrive chez lui. Les lieux, la corbeille et les disques à gauche, les fichiers en grandes vignettes ou en liste à droite, le chemin en bas. `Espace` montre en grand, `F2` renomme, `Suppr` met à la corbeille, `Ctrl + C / X / V` copient et déplacent, `Ctrl + Maj + N` crée un dossier, `Ctrl + F` cherche jusque dans les sous-dossiers, `Ctrl + N` ouvre une autre fenêtre. On glisse les fichiers d'un dossier à l'autre, vers la colonne de gauche ou une autre application. Un double clic sur un `.zip` le déplie à côté ; dans la corbeille, clic droit pour remettre un fichier d'où il vient. Le panneau de configuration, un téléphone branché et les fenêtres « Ouvrir » et « Enregistrer » des applications restent ceux de Windows. *Réglages › Raccourcis et captures* rend tout à l'Explorateur.

**Dossiers façon Mac** : Bureau, Documents, Téléchargements, Images, Musique et Vidéos deviennent bleus, avec leur symbole. Pour tous les autres dossiers, une notification le propose une fois : le réglage vaut pour tout l'ordinateur, Windows demande donc l'accord d'un administrateur. *Réglages › Apparence › Dossiers de Windows façon Mac* remet les icônes d'origine.

**Liquid Glass** : *Réglages › Apparence › Style du verre* donne à tout le verre du dock l'allure de celui d'iOS, comme une goutte : ses bords sont épais et bombés, et ce qu'il y a derrière s'y voit en direct, grossi et dévié comme sous une loupe, avec un reflet qui prend la couleur du fond et se tourne vers la souris quand elle approche. Le panneau Paramètres n'a plus de fond : chaque bloc est son propre morceau de verre, blanc quand il est allumé. Le verre s'adapte tout seul à ce qui est derrière : devant une page blanche il devient clair et l'écriture passe en noir, devant du sombre il devient sombre et l'écriture passe en blanc, chaque dock et chaque fenêtre de son côté. Les docks sont presque transparents ; les fenêtres, où on lit, sont givrées. Tout est calculé par la carte graphique, seulement quand quelque chose bouge derrière, et rien pendant un jeu. Il se règle tout seul : l'opacité et le flou ne se choisissent que pour le verre *Classique*.

**Barres à choix** : dans les réglages, le menu Démarrer, les widgets, les modes et *Temps d'écran*, le mot choisi est dans une bulle de verre, comme sur iPhone. Un clic la fait glisser jusqu'au mot voulu ; on peut aussi l'attraper et la tirer, à la souris ou au doigt.

**Transparence et flou** : les réglages *Opacité du fond* et *Flou* valent pour tout : le dock, les panneaux, les notifications, les captures rangées et l'éditeur. Là où il y a du texte, un minimum d'opacité reste pour qu'il se lise.

**Fond derrière les icônes** : un carré arrondi de la couleur du dock, noir en mode sombre, blanc en mode clair. Une icône qui y serait invisible (noire sur noir, blanche sur blanc) garde le fond inverse. Se coupe dans *Réglages*.

**Couleur des icônes** : comme sur iPhone, toutes les applis d'une seule couleur. *Réglages › Apparence › Icônes* : une pastille (rouge, bleu, vert, noir…), puis *Teinte* pour n'importe quelle autre, ou *Transparent* pour des carrés de verre au dessin blanc. Le fond prend la couleur, le dessin devient blanc, dans les docks, le menu Démarrer, la recherche, Mission Control et le widget des favoris. La première pastille rend à chacune ses couleurs.

**Applis mises à jour** : quand une appli change d’icône ou de dossier en se mettant à jour, le dock suit dans la demi-minute.

**Raccourci clavier** : `Ctrl + Alt + D` ouvre et ferme Paramètres depuis n'importe où. Pour le changer : *Réglages › Raccourcis*, puis appuie sur les touches voulues (`Suppr` : aucun). Les touches `F13` à `F24` marchent seules, pratiques pour un Stream Deck. Le raccourci est rendu aux jeux pendant une partie.

**Notifications**, en haut à droite, quatre à la fois au plus :

- batterie de la souris à 20 %, puis 10 %, et charge finie ;
- batterie d'un appareil Bluetooth à 20 %, puis 10 % ;
- téléchargement terminé (un clic montre le fichier) ;
- disque presque plein (moins de 15 Go, ou moins de 10 % pour un petit disque), une seule fois par disque ;
- rappels écrits dans les notes, qui restent affichés.

Les autres partent seules après 8 secondes (*Réglages › Notifications › Durée d'affichage*, de 2 à 30), ou d'un clic, et s'affichent même en mode *Ne pas déranger*. Chacune se coupe dans *Réglages › Notifications*.

**Notifications de Windows** : le dock reprend celles de toutes les applications, dans son style, en haut à droite. Un clic ouvre l'application. *Réglages › Notifications* propose aussi de garder celles de Windows, simplement déplacées en haut à droite (avec leurs boutons), ou de ne pas y toucher. Elles respectent *Ne pas déranger*, et celles arrivées pendant un jeu ou en *Ne pas déranger* se retrouvent derrière la cloche. Si Windows refuse la lecture : *Paramètres de Windows › Confidentialité et sécurité › Notifications*. Les applications qui dessinent leurs propres notifications (Steam, par exemple) ne sont pas concernées.

**Musique en cours** : *Réglages › Musique* la place dans le dock, dans Paramètres, aux deux endroits ou nulle part. Dans le dock, c'est la pochette du titre : un clic ouvre un petit lecteur, avec une barre pour avancer dans le titre. Elle disparaît quand plus rien n'est ouvert. **Paroles** : la case *Paroles* du dock (ou le bouton du petit lecteur) ouvre les paroles du titre en cours, dans le style de [Spicy Lyrics](https://github.com/Spikerko/spicy-lyrics) : la pochette en grand à gauche, et les paroles qui défilent en rythme sur ses couleurs, qui coulent comme un liquide. Les mots grandissent, se remplissent et brillent l'un après l'autre, un mot tenu le fait lettre par lettre, et les lignes sont de plus en plus floues en s'éloignant. Les boutons de lecture apparaissent sur la pochette, sous la souris. Quand le service ne donne que l'heure de la ligne, celle des mots est estimée. *Réglages › Musique* : animations mot par mot, simples ou aucune ; *Réglages › Modes* les change le temps d'un mode. Un clic sur une ligne y va, la molette parcourt, Espace met en pause, et « − / + » recale une vidéo en avance ou en retard. Sous le titre, un curseur règle le volume de l'application qui joue, sans toucher à celui du jeu (la molette sur la pochette aussi), le haut-parleur la coupe, et *Ouvrir Spotify* (ou le navigateur, ou un autre lecteur) la ramène devant. Elles viennent de [LRCLIB](https://lrclib.net), un service libre : le dock ne lui envoie que le titre, l'artiste et la durée, et seulement quand cette fenêtre est ouverte. Tous les titres n'y sont pas. *Réglages › Éléments affichés* enlève la case.

Sur la pochette, partout où elle se montre (dock, Paramètres, petit lecteur, widgets) : le clic molette met en pause, la molette règle le volume, les boutons de côté de la souris passent au titre précédent ou suivant.

**Captures d'écran** : `Win + Maj + S` fige l'écran. Glisse pour choisir une zone, clique sur une fenêtre pour la prendre, `Entrée` prend tout l'écran, `Échap` annule. La capture est copiée, enregistrée dans *Images › Captures d'écran*, et rangée dans un petit cadre en bas à droite (quatre au plus). De là, glisse-la où tu veux : Discord, le bureau, un dossier… Une fois déposée, elle s'en va ; le fichier, lui, reste dans tes Images. *Ouvrir* lance l'éditeur : dessiner, surligner, flécher, encadrer, écrire, flouter, recadrer. Enregistrer crée une copie « (modifié) » et garde l'original. Les captures faites avec `Impr. écran` ou pendant un jeu s'y rangent aussi, si Windows les enregistre. Se coupe dans *Réglages* ; le raccourci redevient alors celui de Windows, comme pendant un jeu. Collée avec `Ctrl + V`, elle s'en va aussi. Sans qu'on y touche, une capture ou une vidéo rangée part toute seule après 20 secondes (5 à 60 dans *Réglages › Raccourcis et captures*) ; son fichier reste, et la souris dessus la retient. Une capture rangée ou une notification s'en va en la tenant et en la poussant vers la droite.

**Texte et couleur** : la barre en haut du sélecteur (`Win + Maj + S`) choisit ce qu'on prend. *Texte* copie ce qui est écrit dans la zone, lu sur ce PC par Windows ; le même bouton existe sur les captures rangées. *Couleur* montre une loupe, et un clic copie le code du point visé (`#1E90FF`). Le sélecteur s'ouvre aussi d'un clic droit sur le dock.

**Presse-papiers** : tout ce que tu copies (texte, images, fichiers) est gardé, même après un redémarrage. `Win + V` ouvre la liste : un clic, ou les flèches puis `Entrée`, colle là où tu étais ; glisser une copie la dépose dans une autre fenêtre ; `Suppr` ou la croix retire. L'épingle garde une copie en haut pour toujours, et écrire cherche dans la liste. Au retour d'un redémarrage, `Ctrl + V` colle de nouveau la dernière copie. Le dock garde les 50 dernières (200 Mo au plus), chiffrées, sur ce PC seulement, et ignore ce que les gestionnaires de mots de passe marquent comme secret. Un mot de passe copié ailleurs, lui, est gardé : la croix le retire. Se coupe dans *Réglages* ; `Win + V` rouvre alors l'historique de Windows. Devant une application lancée en administrateur, c'est aussi celui de Windows qui répond.

**Alléger Windows** (*Réglages › Alléger Windows*) : la mémoire et le processeur que prennent les widgets, la recherche, la barre de Windows et chaque application lancée avec le PC, avec un interrupteur pour couper ce qui ne sert pas. Rien n'est supprimé, tout peut être remis.

**Sauvegarde** (*Réglages › Sauvegarde*) : un seul fichier `.docks` garde tous les réglages, les favoris, les widgets, les modes et les notes avec leurs images, à remettre ici ou sur un autre PC. Le dock en fait aussi une copie par jour et garde les dix dernières (sans les images des notes, gardées à part ; celles retirées y restent un mois). Remettre une sauvegarde copie d'abord l'état actuel, et n'efface aucune note. L'historique du presse-papiers et des notifications n'y est pas : Windows le chiffre pour ce PC.

**Mise à jour** : le dock cherche une nouvelle version au démarrage puis toutes les 6 heures, sur la page *Releases* de ce dépôt (s'il est public) et dans Téléchargements (`Docks.zip`). Il propose alors de l'installer ; un clic sur la notification suffit, et rien ne s'installe sans ce clic. Aussi dans *Réglages › Mise à jour*. Pour un `Docks.zip` trouvé dans Téléchargements, n'accepte que si tu viens de le télécharger toi-même : le programme n'est pas signé, le dock ne peut pas vérifier d'où il vient.

**Version d'essai** : *Réglages › Mise à jour › Version* passe de la version normale à celle d'essai, et inversement, avec les mêmes réglages. L'essai contient ce qui n'est pas encore sûr ; en ce moment, des fenêtres transparentes que Windows compose directement, sans recopier chaque image. Après l'installation, le dock demande si tout s'affiche bien : sans réponse au bout de 45 secondes, la version normale revient toute seule. Elle reste sur le PC, avec un raccourci *Docks, version normale* dans le menu Démarrer de Windows.

Le dock et ses notifications se cachent quand un jeu ou une vidéo est en plein écran, même sur un autre écran. La touche `Windows` fait venir les docks par-dessus, avec leur menu Démarrer ; `Windows` à nouveau, `Échap` ou un clic dans le jeu les renvoie. Une alerte survenue pendant une partie s'affiche à la sortie du jeu.

## Batterie de la souris

Le dock lit la batterie des souris ATK et VXE directement sur le récepteur USB ou le câble. Les deux générations sont prises en charge, dont l'A9 Pro Max 2.0 et ses dongles 8K et NANO. Les autres souris sont lues par Bluetooth si Windows connaît leur niveau.

Si la batterie n'apparaît pas : clic sur la case › **Diagnostic…**. Un fichier texte s'ouvre avec les périphériques détectés.

## Compiler

```
dotnet build src/Docks.csproj -c Release
```

Augmente `Version` dans `src/Docks.csproj` à chaque version livrée, sinon la mise à jour ne la proposera pas.

La version d'essai est compilée du même code avec `-p:Version=X.Y.Z.N`, où `N` est `Essai` dans `src/Docks.csproj` ; `Updater.Trial` y est vrai. `[essai]` dans le message d'un commit lui fait passer tous les essais, et `[publier]` en plus la publie à part (`vX.Y.Z-essai.N`).

`test/ui.ps1` lance le dock sur un vrai bureau Windows, ouvre chaque panneau, teste le glisser-déposer et prend des captures. GitHub Actions le fait à chaque envoi.

Réglages et journal : `%APPDATA%\Docks`.
