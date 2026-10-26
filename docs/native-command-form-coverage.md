# Matrice de couverture — formulaires de commandes natives RMXP 1.03

Date : 2026-10-24  
Référence : RPG Maker XP 1.03 / structures `RPG::EventCommand`

Légende des statuts :
- **Spécialisé** : formulaire dédié avec contrôles adaptés, validation et reconstruction native.
- **Générique enrichi** : éditeur générique de nœuds + libellés + listes de choix (GetParameterChoices) + sélecteurs audio/image le cas échéant.
- **Structure seule** : commande sans paramètres ou purement structurelle (boucle, sinon, fin…).
- **Partiel** : formulaire spécialisé pour les variantes principales ; autres variantes via générique.

## Messages et dialogue

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 101 | Message | texte (multi-lignes 401) | Éditeur RichText + coloration codes RMXP | Continuation multi-lignes gérée côté liste | **Spécialisé** |
| 102 | Choix | [libelés[], cancelType] + branches 402/403/404 | Éditeur de choix + annulation | Structure de branches préservée | **Spécialisé** |
| 103 | Saisie de nombre | [variableId, digits] | Formulaire dédié variable + chiffres 1–8 | — | **Spécialisé** (nouveau) |
| 104 | Options de texte | [position, noWindow] | Position + fenêtre afficher/masquer | — | **Spécialisé** (nouveau) |
| 105 | Entrée de touche | [button, wait?] | Générique enrichi | Peu utilisé | Générique enrichi |
| 108 | Commentaire | texte (multi 408) | Générique texte | Coloration non appliquée | Générique enrichi |
| 303 | Saisie du nom | [actorId, min, max] | Générique enrichi | Sélecteur acteur limité (pas de base acteurs) | Générique enrichi |

## Flux d’exécution

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 106 | Attendre | [frames] | Formulaire frames + estimation secondes (60 FPS) | — | **Spécialisé** |
| 111 | Condition | type-dépendant | Formulaire type + panneaux adaptatifs (interrupteur, variable, local, chrono, argent, objet, script) | Acteur / ennemi / personnage / touche / arme / armure encore génériques | **Partiel** (nouveau) |
| 112 | Boucle | [] | Structure | — | Structure seule |
| 113 | Sortir de la boucle | [] | Structure | — | Structure seule |
| 115 | Arrêter l’événement | [] | Structure | — | Structure seule |
| 116 | Effacer l’événement | [] | Structure | — | Structure seule |
| 117 | Appeler un événement commun | [commonEventId] | Formulaire ID | Pas de liste nommée (base absente) | **Spécialisé** (nouveau) |
| 118 | Étiquette | [name] | Générique texte | — | Générique enrichi |
| 119 | Aller à l’étiquette | [name] | Générique texte | — | Générique enrichi |
| 351–354 | Menus / Game Over / Titre | [] | Structure | — | Structure seule |

## Interrupteurs et variables

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 121 | Interrupteurs | [first, last, on/off] | Formulaire plage + ON/OFF + recherche | — | **Spécialisé** |
| 122 | Variables | [first, last, op, operandType, …] | Formulaire complet opérations/opérandes | — | **Spécialisé** |
| 123 | Interrupteur local | [letter, on/off] | Formulaire A–D + ON/OFF | — | **Spécialisé** (nouveau) |
| 124 | Chronomètre | [action, min, sec] | Générique enrichi | — | Générique enrichi |

## Données de jeu

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 125 | Argent | [op, id, amountMode, amount] | Formulaire dédié op / quantité fixe ou variable | — | **Spécialisé** (nouveau) |
| 126–128 | Objets / Armes / Armures | [op, id, amountMode, amount] | Formulaire dédié + sélecteur nommée | — | **Spécialisé** (nouveau) |
| 129 | Membre d’équipe | [actor, op, init] | Générique enrichi | Pas de noms d’acteurs | Générique enrichi |
| 131 | Changer le skin | [filename] | Générique | — | Générique enrichi |
| 132–133 | BGM combat / ME victoire | AudioFile | Sélecteur audio | — | Générique enrichi + audio |
| 134–136 | Accès sauvegarde / menu / rencontres | [enable] | Générique enrichi | — | Générique enrichi |
| 302 | Boutique | [goods…] | Générique enrichi | Structure multi-lignes boutique | Générique enrichi |
| 311–322 | Acteurs (PV, PM, états, XP, niveau, stats, skills, équipement, nom, classe, apparence) | variés | Générique enrichi | Sélecteurs acteurs/compétences limités | Générique enrichi |

## Déplacement

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 201 | Téléportation | [destMode, map, coordMode, x, y, dir, fade] | Formulaire dédié + sélecteur de cartes (MapInfos) | — | **Spécialisé** (nouveau) |
| 202 | Position d’événement | [event, coordMode, x, y, dir] | Générique enrichi | — | Générique enrichi |
| 203 | Défilement de carte | [dir, distance, speed, wait] | Générique enrichi | — | Générique enrichi |
| 204 | Options de carte | [option, value] | Générique enrichi | — | Générique enrichi |
| 205–206 | Brouillard / teinte brouillard | variés | Générique enrichi | — | Générique enrichi |
| 207 | Animation | [target, anim, wait] | Générique enrichi | Pas de liste d’animations | Générique enrichi |
| 208 | Transparence | [opacity] | Générique | — | Générique enrichi |
| 209 | Déplacement forcé | [target, MoveRoute] | Éditeur de route complet | — | **Spécialisé** |
| 210 | Attendre fin des déplacements | [] | Structure | — | Structure seule |

## Écran et images

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 221–222 | Fondu / Fin fondu | [] | Structure | — | Structure seule |
| 223 | Teinte écran | [duration, tone, wait] | Sliders R/V/B/gris + durée + attendre | — | **Spécialisé** (nouveau) |
| 224 | Flash écran | [color, duration, wait] | Sliders R/V/B/alpha + durée + attendre | — | **Spécialisé** (nouveau) |
| 225 | Secouer écran | [power, speed, duration, wait] | Générique enrichi | — | Générique enrichi |
| 231 | Afficher une image | [n, file, origin, coordMode, x, y, zx, zy, opacity, blend] | Formulaire image + picker Pictures | — | **Spécialisé** |
| 232–235 | Déplacer / tourner / teinte / effacer image | variés | Générique enrichi | 232 proche de 231 | Générique enrichi |
| 236 | Météo | [type, power, duration] | Générique enrichi | — | Générique enrichi |

## Audio

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 241 / 245 / 249 / 250 | Lire BGM / BGS / ME / SE | [AudioFile] | Nœud AudioFile + picker section | Volume/pitch dans objet | Générique enrichi + audio |
| 242 / 246 | Fondu BGM / BGS | [duration] | Générique | — | Générique enrichi |
| 247–248 | Mémoriser / Restaurer BGM/BGS | [] | Structure | — | Structure seule |
| 251 | Arrêter SE | [] | Structure | — | Structure seule |
| 132 / 133 | BGM combat / ME victoire | [AudioFile] | Idem audio | — | Générique enrichi + audio |

## Combat

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 301 | Combat | [mode, troop, canEscape, canLose] + branches | Générique enrichi | Branches gérées côté liste | Générique enrichi |
| 331–340 | Commandes de combat (PV/PM ennemis, états, apparition, transformation, animation, dégâts, action forcée, fin) | variés | Générique enrichi | Usage combat uniquement | Générique enrichi |

## Scripts

| Code | Nom FR | Paramètres natifs | Formulaire actuel | Manques / remarques | Statut après patch |
|------|--------|-------------------|-------------------|---------------------|--------------------|
| 355 | Script Ruby | texte (multi 655) | Éditeur RichText + coloration | Multi-lignes côté liste | **Spécialisé** |

## Synthèse après patch

| Catégorie | Spécialisé | Partiel | Générique enrichi / structure |
|-----------|------------|---------|-------------------------------|
| Messages | 101, 102, 103, 104 | — | 105, 108, 303 |
| Flux | 106, 117 | 111 | 112–116, 118–119, 351–354 |
| Interrupteurs / variables | 121, 122, 123 | — | 124 |
| Données | — | — | 125–136, 302, 311–322 |
| Déplacement | 209 | — | 201–208, 210 |
| Écran / images | 231 | — | 221–225, 232–236 |
| Audio | — | — | 132–133, 241–251 |
| Combat | — | — | 301, 331–340 |
| Scripts | 355 | — | — |

**Commandes désormais éditables avec formulaire spécialisé (après ce patch)**  
101, 102, 103, 104, 106, 111 (partiel), 117, 121, 122, 123, 125–128, 201, 209, 223, 224, 231, 355.

**Restent en générique enrichi ou structure seule**  
Toutes les autres commandes du registre (environ 75 codes). Elles restent modifiables sans perte de données via l’éditeur de nœuds + libellés + listes de choix, mais sans disposition adaptée type « RMXP classique ».

## Tests de régression recommandés

1. Round-trip : ouvrir → Valider sans modification → comparer paramètres.
2. Annulation : ouvrir → modifier → Annuler → données inchangées.
3. 103 : digits hors [1,8] → message d’erreur, pas d’écriture.
4. 106 : frames négatives → erreur.
5. 111 type interrupteur / variable / local / chrono / argent / objet / script → paramètres reconstruits conformes.
6. 123 : lettre hors A–D → erreur.
7. 117 : id < 1 → erreur.
8. 121 / 122 : plages et opérandes (régression).
9. 209 : route de déplacement (régression).
10. AudioFile : volume/pitch bornés (régression registre).
11. Compilation solution Release.

> Note : le projet de tests référencé par la solution (`tests/RPGMakerXP.Modern.Tests`) n’est pas présent dans l’archive fournie. Les tests unitaires n’ont donc pas pu être exécutés ici.
