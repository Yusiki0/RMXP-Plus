# CHANGELOG — Formulaires de commandes natives

Date : 2026-10-24

## Résumé

Complément des formulaires spécialisés de l’éditeur de commandes d’événements pour se rapprocher de l’ergonomie classique de RPG Maker XP 1.03, sans altérer la sémantique ni les structures Ruby Marshal.

## Fichiers modifiés

- `src/RPGMakerXP.Modern.App/EventCommandEditorWindow.xaml.cs`
- `docs/native-command-form-coverage.md` (nouveau)
- `CHANGELOG-NATIVE-COMMAND-FORMS.md` (ce fichier)

## Formulaires ajoutés

### 103 — Saisie de nombre
- Champ variable cible (entier ≥ 1)
- Nombre maximal de chiffres (1–8) avec validation
- Reconstruction native `[variableId, digits]`

### 104 — Options de texte
- Position de la fenêtre : Haut / Milieu / Bas
- Afficher ou masquer la fenêtre
- Reconstruction native `[position, noWindow]`

### 106 — Attendre
- Durée en frames avec indication approximative en secondes (40 frames ≈ 1 s)
- Validation des valeurs négatives
- Reconstruction native `[frames]`

### 111 — Condition (partiel)
- Sélecteur de type : Interrupteur, Variable, Interrupteur local, Chronomètre, Argent, Objet, Script
- Panneaux adaptatifs selon le type
- Comparaisons, constantes / variables, lettres A–D, montants, objets nommés (si base disponible)
- Types avancés (acteur, ennemi, personnage, touche, arme, armure) restent accessibles via le formulaire générique
- Reconstruction native respectant l’ordre et les types RMXP

### 117 — Appeler un événement commun
- Identifiant numérique (≥ 1)
- Message d’aide explicite (pas de liste nommée faute de base d’événements communs dans `ProjectDatabaseNames`)

### 123 — Interrupteur local
- Lettre A / B / C / D
- Activer (ON) / Désactiver (OFF)
- Reconstruction native `[letter, 0|1]`

## Formulaires déjà spécialisés (inchangés)

- 101 Message (RichText + codes de contrôle)
- 102 Choix (libellés + annulation)
- 121 Interrupteurs (plage + recherche + ON/OFF)
- 122 Variables (opérations + opérandes complets)
- 209 Déplacement forcé (route éditable)
- 231 Afficher une image (picker Pictures + paramètres)
- 355 Script Ruby (coloration)

## Compatibilité

- Codes numériques et ordre des paramètres inchangés
- Objets Ruby (`RPG::AudioFile`, `RPG::MoveRoute`, etc.) préservés
- Annulation du dialogue : aucune écriture sur le modèle
- Validation explicite avant acceptation ; en cas d’erreur, message et conservation des données d’origine
- Indentation toujours éditable (sauf choix 102, comportement historique)

## Limites documentées

- Pas de sélecteurs nommés pour acteurs, événements communs, cartes, animations, troupes (données absentes de `ProjectDatabaseNames`)
- Condition 111 : variantes acteur / ennemi / personnage / bouton / arme / armure non couvertes par le formulaire dédié
- Projet de tests `RPGMakerXP.Modern.Tests` absent de l’archive fournie
- SDK `dotnet` non disponible dans l’environnement d’exécution de cette session : compilation non vérifiée ici

## Prochaines priorités recommandées

1. Téléportation (201) avec sélecteur de carte si les MapInfos sont exposés
2. Argent / objets (125–128) en formulaires dédiés avec quantités et modes
3. Teinte / flash (223–224) avec contrôles couleur
4. Enrichir `ProjectDatabaseNames` (acteurs, common events, maps)
5. Réintroduire le projet de tests et les fixtures round-trip


## Mise à jour — téléportation, ressources, teinte/flash (même session)

### Correction
- Attente (106) : équivalence **60 frames = 1 seconde** (RMXP à 60 FPS), au lieu de 40.

### Nouveaux formulaires
- **201 Téléportation** : mode direct / variables, sélecteur de carte (noms MapInfos via `ProjectDatabaseNames.Maps`), coordonnées directes ou variables, direction, transition.
- **125–128 Argent / Objets / Armes / Armures** : opération augmenter/diminuer, sélecteur d’identifiant nommé (items/armes/armures), quantité fixe ou variable.
- **223 Teinte écran** : sliders R/V/B (−255…255) et gris (0…255), aperçu, durée, attendre la fin. Ordre natif `[duration, tone, wait]`.
- **224 Flash écran** : sliders R/V/B/alpha (0…255), aperçu, durée, attendre la fin. Ordre natif `[color, duration, wait]`.

### Infrastructure
- `ProjectDatabaseNames.Maps` peuplé depuis `MapInfos.rxdata` dans `ProjectService`.
- Fichiers touchés : `ProjectDatabaseNames.cs`, `ProjectService.cs`, `EventCommandEditorWindow.xaml.cs`, docs.

### Fidélité
- Paramètres et types Ruby inchangés.
- Lecture tolérante de la teinte si l’ordre des paramètres d’origine est inversé ; écriture toujours dans l’ordre du registre.
