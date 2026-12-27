# RMXP Plus — éditeur moderne pour RPG Maker XP

Application Windows (WPF, C#/.NET 8) qui ouvre et enregistre directement les projets RPG Maker XP 1.03 : fichiers `Data/*.rxdata` (Ruby Marshal 4.8), sans conversion ni format intermédiaire.

## Fonctionnalités

- **Carte** : trois couches, crayon, rectangle, ellipse, remplissage, sélection sur trois couches, pipette, raccord automatique des autotiles (Maj pour l'ignorer, double-clic dans la palette pour choisir une forme), couches estompées, position de départ.
- **Arborescence** : créer, modifier, redimensionner, copier, supprimer, glisser-déposer.
- **Événements** : pages (créer, copier, coller, vider, supprimer), conditions, apparence (charset ou tuile), itinéraire personnalisé, liste de commandes avec copier-coller entre fenêtres et historique.
- **Commandes** : un formulaire par commande, écrit dans la disposition de paramètres de l'interpréteur RGSS. Les commandes inconnues (scripts tiers) sont conservées et modifiables telles quelles.
- **Base de données** (F9) : les treize onglets de RMXP, dont les animations, les tilesets, les groupes et le test de combat.
- **Outils** : gestionnaire de ressources (F10), éditeur de scripts (F11), test audio, test du jeu (F12), titre, RTP, export `.zip`.

Rien n'est écrit sur le disque avant **Ctrl+S**. Chaque fichier remplacé est d'abord copié en `.bak` à côté de l'original.

## Raccourcis principaux

| Touche | Action |
|---|---|
| F5 à F8 | Couches 1, 2, 3, événements |
| P, R, E, F, S | Crayon, rectangle, ellipse, remplir, sélection |
| Molette, Maj + molette | Défilement vertical, horizontal |
| Ctrl + molette, Ctrl + 0 | Zoom, ajuster |
| Clic du milieu ou Espace + glisser | Déplacer la vue, avec inertie |
| Clic droit (couches) | Prélever une tuile ou une zone |

La molette peut zoomer au lieu de défiler : menu Affichage.

## Compiler

Windows 10/11 et SDK .NET 8 ou plus récent :

```powershell
dotnet build RPGMakerXP.Modern.sln -c Release
dotnet test tests/RPGMakerXP.Modern.Tests
dotnet run --project src/RPGMakerXP.Modern.App
```

## Organisation du code

| Dossier | Rôle |
|---|---|
| `Core/RubyMarshal`, `Core/Rgss` | Lecture et écriture Marshal 4.8, `Table`, `Color`, `Tone` |
| `Core/Services/ProjectStaging` | Modifications en attente et enregistrement atomique de tous les fichiers |
| `Core/Services/EventCommandList` | Opérations sur les listes de commandes et leurs blocs |
| `Core/Services/TilePainter` | Outils de dessin et raccord des autotiles |
| `App/Rendering`, `App/Controls/MapCanvas` | Moteur de rendu et de défilement de la carte |
| `App/Ui` | Fenêtres, formulaires de commandes, base de données |

Le détail de la dernière refonte et de ses vérifications se trouve dans [CHANGELOG-REFONTE-2026-12.md](CHANGELOG-REFONTE-2026-12.md).

## Limites connues

- L'export produit un `.zip` ; l'archive chiffrée `.rgssad` de RMXP n'est pas prise en charge.
- Les autotiles animés sont affichés sur leur première image dans l'éditeur.
- Les documents de `docs/` antérieurs à décembre 2026 décrivent l'ancienne interface.
