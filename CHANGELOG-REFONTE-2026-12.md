# Refonte — décembre 2026

## Rendu de la carte

- Les tuiles sont composées en mémoire par des threads d'arrière-plan, en images de 512 × 512 pixels et sur quatre niveaux de détail. Le nombre d'images affichées ne dépend plus de la taille de la carte ni du zoom.
- Défilement et zoom animés, inertie, barres de défilement, pavé tactile de précision, aucun calcul au repos.
- Table des 48 formes d'autotiles corrigée (formes 22, 23, 25, 26 et 34 à 46) : coins et bords étaient mal assemblés.

Mesures, même machine et même jeu d'essai (tuiles aléatoires sur trois couches, 400 événements) :

| | Avant | Après |
|---|---:|---:|
| Affichage initial, carte 200 × 200 | 2,6 s | 0,15 s |
| Affichage initial, carte 500 × 500 | 6,2 s | 0,14 s |
| Attente du thread d'interface pendant le défilement, 200 × 200 à 100 % (médiane) | 40 ms | 0,2 ms |
| Même mesure, 500 × 500 à 25 % (médiane) | 3 720 ms | 0,2 ms |

La cadence mesurée (environ 40 images par seconde) était identique avec la carte entièrement masquée : elle venait de la machine de test, pas du moteur.

## Format natif

- Les paramètres d'une cinquantaine de commandes ne suivaient pas RMXP (« Message » utilisait le format de RPG Maker VX). Ils suivent maintenant les scripts `Interpreter 1` à `7`.
- Conditions, boucles et combats contiennent la commande vide que RMXP place à la fin de chaque branche.
- La cible d'un itinéraire distinguait mal le héros (−1) et « Cet événement » (0).
- Un accent tapé dans un nom auparavant sans accent est écrit en UTF-8.
- Les anciens messages, commandes d'argent, combats et effets d'écran écrits par cet éditeur sont réparés à l'ouverture de leur liste de commandes.

## Fenêtres

Nouvelles : base de données (13 onglets), propriétés de carte, gestionnaire de ressources, importation d'image, éditeur de scripts, test audio, nouveau projet, titre du jeu, interrupteurs et variables, itinéraire, courbes de caractéristiques et d'expérience, test de combat, formes d'autotile.
Réécrites : événement, commandes, apparence, images, destination.

« Annuler » dans la fenêtre d'événement abandonne réellement toutes les modifications, commandes comprises.

## Vérifications effectuées

- 127 tests automatisés.
- Relecture et réécriture de 323 fichiers issus de quatre projets : 319 sont identiques octet pour octet, les quatre autres encodaient leurs entiers sous une forme non canonique. Plus de 25 000 lignes de commandes décodées sans anomalie.
- Exécution par `Game.exe` (RGSS104E) des cent commandes produites par les formulaires, puis affichage de la carte : aucune erreur.

## Correctifs — 28 décembre 2026

- Les événements réduits à des marqueurs blancs par un fort dézoom reprennent leur apparence dès le rezoom.
- Affichage de la carte exact au pixel, y compris sur un écran à 125 % : le zoom suit des échelles entières (100 à 800 %) ou des réductions par deux. « 100 % » signifie désormais un pixel d'écran par pixel de carte.
- Choix de commande simplifié : plus d'identifiants, une description par commande, insertion en un clic, recherche insensible aux accents.

## Interface — 29 décembre 2026

- Texte net : l'éditeur imposait un rendu calé sur les pixels entiers (`TextFormattingMode.Display`), qui déforme la police Outfit. Il utilise maintenant le rendu standard, à la résolution réelle de chaque écran, sans texte de moins de 12 px.
- Barre d'outils sur une seule ligne : icônes au trait, outils de dessin visibles seulement sur une couche de tuiles, affichage et zoom regroupés dans deux menus.
- Inspecteur masqué par défaut (Ctrl+I, bouton à droite de la barre d'outils ou menu Affichage). Le choix est conservé. Une pastille signale les images manquantes.
- Thèmes sombre et clair en gris neutres, barre de titre comprise ; champs, boutons, onglets, listes et cadres harmonisés dans toutes les fenêtres.
- Raccourcis de RMXP : F2 (couche active et inférieures), F3 (toutes les couches), F4 (assombrir les autres couches). En mode Événements, F4 assombrit désormais toute la carte. Les touches F de la fenêtre principale acceptent aussi Alt et AltGr ; avec un projet ouvert, Alt+F4 assombrit donc les couches au lieu de quitter.
- Lignes de commandes d'un événement : icône et couleur par catégorie, nom et réglages en deux colonnes, message ou commentaire entier sur une seule ligne, traits continus pour les blocs, une étape d'itinéraire par ligne, « + » discret dans les branches.
- Choix d'une commande : cartes plus grandes, avec une icône propre à chaque commande.
- Aperçu audio identique à RMXP, réglé sur des enregistrements de `RGSS104E.dll` : le tempo d'un OGG, MP3 ou WAV change aussi sa hauteur ; celui d'un MIDI ne change que la hauteur, batterie comprise. Volume (0,35 dB par point), synthétiseur, instruments et réverbération sont ceux de RMXP.

## Langues

- Éditeur traduit en anglais et en espagnol. La langue se choisit dans **Fichier → Préférences…** (Ctrl+,) et change sans redémarrage ; au premier lancement elle suit Windows.
- Les noms de commandes anglais reprennent ceux de RPG Maker XP. Les textes du projet ne sont jamais traduits.

## Passages des tilesets

- Mode « 4 directions » : une flèche sur chaque bord ouvert, une barre rouge sur chaque bord fermé. Le côté visé s'éclaire ; le centre ouvre ou ferme les quatre côtés.
- Le bouton maintenu applique le même réglage aux tuiles voisines, dans les six modes.
- Tuiles affichées en grand, symboles vectoriels à contour sombre, légende à droite.

## Page d'accueil

- Projets récents en cartes, avec un aperçu de la dernière carte vue, le nombre de cartes et la date d'ouverture. Épingler, ouvrir le dossier ou retirer de la liste depuis « ••• » ou le clic droit.
- Zone de dépôt, lien vers le dépôt GitHub, signalement de bug et choix de la langue. Le RTP n'est mentionné que s'il est introuvable.
- Un projet rouvre sur la dernière carte vue.

## Mises à jour

- Bannière sur l'accueil quand une version plus récente est publiée sur GitHub : télécharger, vérifier, installer et rouvrir l'éditeur en un clic. « Plus tard » masque cette version. Recherche manuelle en bas de l'accueil.
- Installateur en français, anglais et espagnol.
