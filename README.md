# RPG Maker XP Plus — éditeur WPF (prototype en développement)

Application Windows WPF en C#/.NET 8 ciblant les projets RPG Maker XP 1.03, Ruby 1.8.1 et les fichiers `Data/*.rxdata` sérialisés en Ruby Marshal 4.8.

## Fonctionnalités présentes dans le code

- Ouverture d’un dossier de projet RPG Maker XP et résolution de ressources locales/RTP.
- Décodage de données de carte et de tileset pour le rendu des maps.
- Rendu WPF des couches, autotiles, événements, grille, sélection, zoom et panoramique.
- Édition en mémoire des événements, pages et commandes natives via `EventMapEditor`.
- Création, déplacement, duplication et suppression d’événements, et opérations sur les pages/commandes disponibles via les services.
- Historique Undo/Redo pour les mutations de carte prises en charge.
- Sauvegarde explicite des modifications en attente via Ctrl+S/la disquette, avec validation et copie de secours.
- Éditeur de paramètres de commandes et éditeur Ruby dédié.
- Tests automatisés dans `tests/RPGMakerXP.Modern.Tests`.

La présence d’une commande dans le registre ne signifie pas que tous ses paramètres disposent d’un formulaire métier complet ni qu’elle a été validée dans RPG Maker XP.

## Prérequis et compilation

- Windows 10/11
- .NET 8 SDK
- Visual Studio 2022 avec le workload « Développement Desktop .NET », ou `dotnet`

Depuis la racine du dépôt :

```powershell
dotnet restore
dotnet build RPGMakerXP.Modern.sln -c Release
dotnet test RPGMakerXP.Modern.sln -c Release
dotnet run --project src/RPGMakerXP.Modern.App
```

## Documents

- [Audit performance et feuille de route de l’éditeur d’événements](docs/performance-and-event-editor-audit.md)
- [État de l’implémentation des événements](docs/event-editing-implementation.md)
- [Feuille de route de l’éditeur d’événements](docs/event-editor-roadmap.md)

## Limites importantes

- Le support des commandes d’événement est partiel : certaines définitions possèdent des paramètres génériques et demandent encore un éditeur spécifique.
- La fidélité de la sérialisation doit être validée par des tests de round-trip sur des projets RMXP réels, puis par ouverture et exécution dans RPG Maker XP 1.03.
- Le rendu et le pan doivent être profilés sur Windows en build Release, notamment sur de grandes cartes. Le découpage du rendu en chunks est une optimisation à mesurer, pas une garantie de FPS.
- Faire les essais sur une copie du projet et conserver les sauvegardes `.bak`.

Ne considère pas ce prototype comme un remplacement totalement compatible de RPG Maker XP tant que les tests de compatibilité natifs ne sont pas passés.


## Optimisation du rendu de carte

Le rendu de `MapCanvas` utilise des chunks de 32×32 tuiles. Les chunks hors écran sont détachés de l'arbre WPF mais gardés dans un cache borné afin de limiter les reconstructions lors du panoramique. Les chunks vides sont mémorisés, les changements de `BitmapCache` selon le niveau de zoom ont été supprimés et les caches d'images partagés sont bornés.

La compilation et les mesures de performances doivent être exécutées sur Windows avec le SDK .NET 8, en build `Release`. Voir `CHANGELOG-PERFORMANCE-OPTIMIZATION.md` et `docs/performance-and-event-editor-audit.md`.
