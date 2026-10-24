# Audit et feuille de route — éditeur d'événements RPG Maker XP

> Pour le diagnostic de performances de la carte, l’état du rendu et les priorités révisées, voir [l’audit performance et éditeur d’événements](performance-and-event-editor-audit.md). Les notes historiques ci-dessous doivent être lues comme un journal d’implémentation, pas comme une description toujours actuelle de l’interface.

Date de l'audit : 2026-10-23

## État constaté dans le dépôt

L'application dispose déjà d'un socle d'édition : modèle `EventEdit`, modèle `EventPageEdit`, fenêtre WPF d'édition d'événement, édition de plusieurs propriétés de page, sélection de graphisme, décodage des commandes d'événement et sauvegarde avec copie de secours. Les tests existants couvrent notamment des changements d'événement, la préservation de champs inconnus et quelques commandes structurées.

Ce socle ne signifie pas que toutes les commandes sont éditables. L'édition de propriétés de page et d'événement est distincte de l'édition de la liste `RPG::EventCommand`.

## Modification livrée dans cette itération

- Le formatage des paramètres accepte maintenant les objets Ruby `RPG::AudioFile` et expose leur nom, volume et tonalité dans le texte de présentation.
- Les objets Ruby inconnus peuvent afficher quelques champs scalaires utiles au lieu d'une simple représentation opaque.
- Un test de régression couvre l'affichage du nom d'un BGM et de ses paramètres.
- Cette modification concerne la présentation uniquement : elle ne change ni la structure des commandes ni la sérialisation.

## Plan de travail priorisé

### P0 — Exhaustivité de lecture et fidélité des données

1. Constituer une matrice des codes `RPG::EventCommand` de RPG Maker XP 1.03 : code, nom français, paramètres, type de paramètres, texte de résumé, éventuelles commandes de continuation et statut pris en charge.
2. Vérifier chaque code standard à partir de données de référence XP, pas uniquement à partir de noms supposés.
3. Afficher correctement les paramètres de commandes audio : `RPG::AudioFile` (nom, volume, pitch), fondu, mémorisation/restauration, arrêt SE. Traiter aussi les sons de déplacement et les autres références audio présentes dans les paramètres de commandes.
4. Regrouper les commandes multi-lignes (messages, commentaires, scripts, choix, déplacement forcé, boutique) sans perdre l'ordre ni les paramètres d'origine.
5. Afficher clairement les paramètres inconnus, les codes non reconnus et les données mal formées. Ne jamais les supprimer lors d'une sauvegarde.
6. Ajouter des tests de fixture pour chaque famille de commandes et comparer les résultats avec des projets XP réels.
7. Contrôler les commandes actuellement omises par le dictionnaire de noms et les commandes qui tombent dans la catégorie générique `Other`.

### P1 — Modifications de commandes essentielles

Créer une représentation éditable qui préserve le code d'origine, l'indentation, l'ordre et les paramètres inconnus. Éviter de convertir toute commande en texte libre.

Commencer par les familles les plus utilisées :
- Messages : afficher un message et ses lignes de continuation, options de texte.
- Choix : choix, branches de choix, annulation et fin.
- Attente, commentaire et étiquette / saut vers étiquette.
- Conditions, sinon, fin de condition, boucles et commandes de sortie.
- Interrupteurs, interrupteurs locaux et variables.
- Téléportation et positionnement d'événement.
- Lecture/fondu/mémorisation/restauration audio.
- Déplacement forcé et attente de fin de déplacement.
- Effets d'écran courants : fondu, teinte, flash, secousse.
- Appel d'événement commun.

Chaque éditeur de commande doit valider les valeurs, expliquer les paramètres et conserver les paramètres non édités. Les commandes avancées non encore éditables doivent rester visibles et explicitement en lecture seule.

### P2 — Ajout, suppression et réorganisation

- Ajouter une commande avant/après la sélection via un catalogue organisé par catégories.
- Afficher un aperçu du nom et des paramètres avant insertion.
- Supprimer une commande avec confirmation appropriée.
- Dupliquer une commande.
- Déplacer une commande vers le haut/bas.
- Gérer les blocs structurés en tant qu'unités : `Condition / Sinon / Fin`, `Boucle / Répéter`, `Choix / Cas / Annulation / Fin`.
- Empêcher les modifications produisant des structures manifestement invalides, ou avertir sans détruire les données.
- Fournir annuler/rétablir pour les modifications en mémoire.

### P3 — Sauvegarde sûre

- Appliquer les changements au modèle en mémoire avant d'écrire.
- Créer une sauvegarde de secours avant écriture, avec stratégie claire si elle existe déjà.
- Écrire vers un fichier temporaire puis remplacer atomiquement le fichier cible lorsque possible.
- Ne pas réécrire les pages ou champs qui n'ont pas changé.
- Recharger le fichier après sauvegarde et vérifier les valeurs.
- Ajouter des tests de round-trip pour les commandes et paramètres connus et inconnus.
- Signaler explicitement les erreurs de sauvegarde et préserver l'original.

### P4 — Ergonomie et finition

- Sélection clavier, insertion, duplication, suppression et déplacement.
- Indentation et repères visuels des blocs.
- Commandes multi-lignes compactes et développables.
- Recherche dans les commandes.
- Affichage d'un diagnostic pour les commandes inconnues.
- Confirmation des modifications non enregistrées à la fermeture ou au changement de map.
- Vérification de l'accessibilité, du contraste et de la navigation clavier.

## Critères d'acceptation pour « opérationnel »

- Tous les codes standards XP présents dans le corpus de référence sont identifiés ou explicitement signalés comme non pris en charge.
- Les noms des ressources audio sont visibles lorsque les données `RPG::AudioFile` sont disponibles.
- Les commandes essentielles listées en P1 peuvent être modifiées et ajoutées.
- Les structures de contrôle conservent leur indentation et leur ordre.
- Un cycle ouvrir → modifier → sauvegarder → recharger préserve les commandes et données non modifiées.
- Les tests de décodage, d'édition, de sauvegarde et de compatibilité passent.
- Les fonctionnalités non prises en charge sont identifiables et ne sont jamais présentées comme éditables.

## Limites de cette livraison

Cette itération améliore l'affichage des paramètres d'objets Ruby, en particulier les références audio. Elle ne rend pas encore l'ensemble des commandes modifiables et n'est pas présentée comme une prise en charge exhaustive des commandes XP. Une compilation et l'exécution des tests doivent être réalisées dans un environnement disposant du SDK .NET adapté.


## Incremental implementation update — database names

`ProjectService.LoadProject` now attempts to load database labels from `System.rxdata`,
`Items.rxdata`, `Weapons.rxdata`, `Armors.rxdata`, `Skills.rxdata` and `States.rxdata`.
`RpgMakerProject.DatabaseNames` exposes the original one-based IDs and their names;
switches and variables are read from `RPG::System` arrays. Missing files are tolerated
and reported through diagnostics.

This is groundwork for readable command parameters, not yet a complete command editor.
The current `EventCommand` presentation path still needs to consume these lookup tables,
and command insertion/editing/reordering must be wired to the RGSS object tree and
verified by save/reload round-trip tests before being advertised as supported.
