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
