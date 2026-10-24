# RPG Maker XP Plus — État initial de l'implémentation

Date d'audit : 2026-10-23
Dépôt : `RPGMakerXP.Modern` (C# .NET 8.0, WPF + Windows Forms pour les dialogues de dossier)

---

## 1. Synthèse de l'existant

Le dépôt contient actuellement un embryon d'inspecteur / auditeur de projet en lecture seule :
- **Projet unique** : `RPGMakerXP.Modern.App` (WPF, .NET 8.0).
- **Architecture actuelle** :
  - `MainWindow.xaml` / `MainWindow.xaml.cs` : code-behind monolithique contenant un sélecteur de dossier, un calcul de SHA-256 de fichiers, une génération de rapport Markdown et un arbre de fichiers basique.
  - `RubyMarshalReader.cs` : un analyseur de flux Ruby Marshal 4.8 limité à un décompte de types de balises pour l'audit. **Il ne conserve pas les valeurs des objets** (les chaînes sont ignorées via `SkipBytes`, les Fixnums ne sont pas mémorisés dans les nœuds, et les charges utiles `u` / User-defined de `Table` sont ignorées).
- **Tests unitaires** : Aucun projet de test unitaire n'est présent.
- **Rendu graphique** : Inexistant (aucun composant de rendu, aucun affichage de carte, ni décodage de tuiles).

---

## 2. Problèmes identifiés

1. **Lecteur Ruby Marshal incomplet pour l'usage métier** :
   - `RubyMarshalReader` effectue une analyse purement statistique (`RubyMarshalAnalysis`) sans produire d'arbre d'objets Ruby typés (`RubyObject`, `RubyHash`, `RubyArray`, `RubyString`, `RubyFixnum`, etc.) manipulable par les services.
   - Les données personnalisées (`u`) telles que la structure RGSS `Table` de `MapXXX.rxdata` ou de `Tilesets.rxdata` sont ignorées et traitées comme non supportées (`SkipBytes`).
2. **Absence de modèles et décodeurs RGSS** :
   - Aucun modèle pour `MapInfo`, `MapData`, `TilesetData`, ni pour la structure 3D `Table`.
   - Aucun décodeur pour `MapInfos.rxdata`, `Map001.rxdata`, `Tilesets.rxdata`.
3. **Absence de résolution des ressources (Asset Resolver)** :
   - Aucune détection du RTP configuré dans `Game.ini` (`RTP1=Standard`).
   - Aucune résolution de chemin pour les graphismes (`Graphics/Tilesets/`, `Graphics/Autotiles/`).
4. **Absence de moteur de rendu de carte** :
   - Aucun contrôle WPF de rendu de tuiles (DrawingVisual / WriteableBitmap).
   - Pas de gestion du zoom, pan, sélection de couches (couches 1, 2, 3), ni des événements.
5. **Absence de tests** :
   - Pas de validation automatisée de la conformité Ruby Marshal 4.8, du parsing RGSS Table, ni des données de carte.

---

## 3. Plan d'implémentation ciblé

1. **Socle Ruby Marshal 4.8 complet & typé** :
   - Conception d'un moteur de désérialisation Ruby Marshal 4.8 complet (`RubyMarshalDecoder`) capable de retourner des objets typés (`RubyValue`, `RubyFixnum`, `RubyString`, `RubySymbol`, `RubyArray`, `RubyHash`, `RubyObject`, `RubyUserDefined`, `RubyNil`, `RubyBool`).
   - Support des tables de symboles et de références d'objets indépendantes.
   - Préservation des octets bruts pour les structures binaires (`u`).
2. **Décodeur de données RGSS** :
   - Implémentation de `RgssTable` (support 1D, 2D, 3D avec coordonnées `x, y, z`, taille de tuiles, contrôles de bornes).
   - Décodeur de `MapInfo` depuis `MapInfos.rxdata`.
   - Décodeur de `MapData` et `MapEvent` depuis `MapXXX.rxdata`.
   - Décodeur de `TilesetData` depuis `Tilesets.rxdata`.
3. **Résolveur de ressources & RTP** :
   - Analyse de `Game.ini` (`RTP1`, `RTP2`, etc.).
   - Détection automatique dans le Registre Windows (`HKLM`/`HKCU` `...Enterbrain\RGSS\RTP\Standard`) avec fallback sur sélection manuelle.
   - Résolution locale au projet puis fallback RTP pour les tilesets et autotiles.
4. **Moteur de rendu de carte WPF haute performance** :
   - Composant dédié `MapCanvas` (`FrameworkElement` avec rendu `DrawingVisual` / `DrawingContext` optimisé).
   - Découpage et assemblage des autotiles XP (format 32x32 avec découpage en mini-tuiles 16x16 selon les 48 règles d'assemblage standard RPG Maker XP).
   - Rendu multi-couche (couche 1, couche 2, couche 3).
   - Affichage des événements sous forme de marqueurs lisibles.
   - Support complet du pan (glisser-déposer), zoom molette centré sur le curseur, ajustement fenêtre et grille.
   - Diagnostic visuel clair en cas de ressource manquante sans planter.
5. **Interface utilisateur moderne & réactive** :
   - Barre supérieure : ouverture de projet (`Game.rxproj`, dossier, `Game.ini`), rechargement, chemin RTP, état.
   - Panneau gauche : arborescence hiérarchique des maps avec ID et nom réel.
   - Panneau central : canevas de carte avec barre d'outils (zoom, couches 1/2/3, grille, événements).
   - Panneau droit : inspecteur de carte et d'événement avec propriétés détaillées.
   - Barre inférieure : barre d'état avec coordonnées de la souris `(X, Y)`, tile IDs, zoom, et diagnostics.
6. **Tests unitaires exhaustifs** :
   - Projet de test `RPGMakerXP.Modern.Tests` (xUnit).
   - Validation de Marshal 4.8 (fixnums, strings, hashes, arrays, symboles, refs, instances, user-defined).
   - Validation de `RgssTable` et des décodeurs `MapInfos`, `Map`, `Tileset`.
   - Validation des calculs d'autotiles et de bornes.


## Note d’actualisation — 2026-10-23

Ce document décrit l’état initial du prototype et contient donc des informations historiques désormais dépassées. Le code actuel comporte un rendu de carte WPF, un modèle Ruby Marshal, des services d’édition d’événements et des tests. Pour l’état actuel et la feuille de route, consulter `performance-and-event-editor-audit.md` et `event-editing-implementation.md`.
