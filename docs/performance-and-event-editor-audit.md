# Audit technique — performances de la carte et suite de l’éditeur d’événements

Date : 2026-10-23  
Périmètre : archive `RPGMakerXP.Modern(4).zip`, code source présent dans cette archive.  
Statut de validation : analyse statique ; compilation WPF et profilage sur Windows non exécutés dans cet environnement.

## Synthèse exécutive

Deux chantiers doivent avancer en parallèle :

1. **Rendre le panoramique de carte fluide et prévisible.** `MapCanvas` dessine chaque couche dans un unique `DrawingVisual` contenant potentiellement des dizaines de milliers de commandes de dessin. Pendant le pan, le code ne redessine pas explicitement la carte : il modifie une `MatrixTransform`, regroupée via `DispatcherPriority.Render`. Le coût probable est donc la composition/rasterisation d’un grand visuel, plus le coût des visuels couvrant toute la carte, plutôt qu’un appel explicite à `RedrawLayer` à chaque mouvement.
2. **Terminer l’éditeur d’événements par fidélité native et ergonomie.** Le registre de commandes propose de nombreux codes, mais un code présent dans le registre ne signifie pas que ses paramètres sont réellement édités par un formulaire métier, validés et prouvés compatibles avec RMXP. Le formulaire récursif évite le JSON brut, mais peut encore exposer une structure technique peu lisible.

## Correctif performance inclus dans cette version

`MapCanvas` répartit maintenant chaque couche en **chunks de 32 × 32 cases**, chacun porté par un `DrawingVisual` séparé. Les chunks vides ne sont pas ajoutés. Cela donne au moteur WPF des bornes spatiales plus petites pour l’élimination des éléments hors écran pendant le panoramique.

Le changement est volontairement ciblé :
- il conserve le rendu natif WPF et les règles de tuiles existantes ;
- il ne change pas les données de carte, la sérialisation, la grille ni le modèle d’événement ;
- le pan/zoom continue d’utiliser la transformation du conteneur ; les chunks déjà visités sont réutilisés au lieu d’être systématiquement détruits et recréés ;
- les changements dynamiques de `BitmapCache.RenderAtScale` pendant le zoom ont été retirés : changer cette propriété aux seuils de zoom peut invalider et rasteriser beaucoup de caches en rafale. Les chunks restent en dessin WPF retenu, réutilisés entre les changements de zoom. Le coût initial d’un chunk jamais visité reste synchrone sur le thread UI.

**À mesurer sous Windows avant d’affirmer que le problème est résolu.** Si le ralentissement persiste, mesurer séparément le chargement, le premier rendu, le pan, le zoom et le survol. Ne pas ajouter aveuglément un `BitmapCache` global : sur de grandes cartes, il peut créer un bitmap de très grande taille, augmenter la mémoire et dégrader le zoom.

### Protocole de profilage recommandé

Tester au minimum trois cartes (petite, moyenne, grande), avec les couches et événements habituels :
- mesurer le temps `LoadMap` / `RedrawLayer` ;
- enregistrer le temps entre les événements `MouseMove` et la fin du frame, et observer les FPS ;
- surveiller le CPU, la mémoire privée et les allocations ;
- comparer le pan avec la grille activée/désactivée et avec les événements activés/désactivés ;
- répéter en build `Release`, sans debugger attaché ;
- comparer avant/après le découpage en chunks sur la même machine.

Si nécessaire, ajouter une instrumentation temporaire avec `Stopwatch`, puis la retirer ou la placer derrière un flag de diagnostic.

## État constaté dans le code

### Carte et rendu

- `Controls/MapCanvas.cs` dérive de `FrameworkElement` et utilise une `VisualCollection`, un `ContainerVisual`, plusieurs `DrawingVisual`, un `MatrixTransform` et des caches de bitmaps/tuiles/autotiles.
- Les bitmaps sont chargés avec `BitmapCacheOption.OnLoad` et gelés ; les motifs d’autotiles et les tuiles recadrées sont mis en cache.
- Le pan accumule les deltas et programme un flush à `DispatcherPriority.Render`; le zoom fait de même.
- Les couches étaient auparavant chacune un seul `DrawingVisual` ; elles sont désormais découpées en chunks.
- La grille et la sélection sont encore rendues chacune dans un visuel couvrant la carte. La grille ne coûte que des lignes, mais reste un candidat de mesure si elle contribue au problème.
- Le dessin d’une couche reste synchrone et parcourt l’ensemble de la carte. Une carte immense ou un changement de couche peut donc bloquer l’UI pendant la reconstruction.
- Les collections de caches statiques (`BitmapCache`, `AutotilePatternCache`) sont partagées par toutes les instances et ne sont pas bornées. À long terme, ajouter une politique d’éviction ou documenter le cycle de vie attendu, en tenant compte du fait que les bitmaps WPF doivent être gelés avant partage entre threads.

### Édition des événements

- `EventMapEditor` maintient les cartes modifiées en mémoire, un historique Undo/Redo par chemin et une sauvegarde explicite avec remplacement atomique / copie de secours.
- Les opérations d’événement, de page et de commande passent par le graphe Ruby Marshal, ce qui est préférable à une sérialisation JSON propriétaire.
- Les listes de commandes et pages sont exposées par les fenêtres WPF et rafraîchies après certaines opérations.
- `EventCommandRegistry` comporte 90 entrées de définition dans le code examiné. Plusieurs utilisent encore des paramètres par défaut génériques ; la présence dans le registre ne prouve ni une édition complète ni une validité de tous les paramètres.
- `EventCommandEditorWindow` construit un formulaire récursif selon les types Ruby, et le script 355 possède un éditeur dédié. Le formulaire récursif reste un éditeur de structure technique, pas encore un formulaire sémantique pour chaque code natif.
- Les opérations de contrôle de flux doivent être traitées comme des blocs : choix, conditions, boucles et leurs commandes de continuation/fin ne doivent pas être séparés ou réordonnés arbitrairement.
- Les documents existants décrivent parfois un état antérieur (prototype en lecture seule, JSON encore présent, clic droit pas encore exposé). Il faut les réconcilier avec le code après les prochaines validations.

## Feuille de route de développement — priorités

### P0 — Fiabilité, sauvegarde et compatibilité native

1. **Construire une matrice de compatibilité de chaque code natif RMXP** : code, nom, structure et nombre de paramètres, types attendus, commandes de continuation, statut de lecture/édition/création et référence de test.
2. Distinguer explicitement les statuts `Affichée`, `Modifiable`, `Créable`, `Validée` et `Testée dans RMXP`. Ne pas marquer une commande comme « prise en charge » simplement parce qu’elle possède un nom et un modèle par défaut.
3. Tester la sérialisation/désérialisation Ruby Marshal 4.8 sur des fixtures RMXP réelles, y compris objets référencés, symboles, chaînes binaires, `Table`, valeurs inconnues et références partagées.
4. Pour chaque mutation, vérifier qu’elle n’écrit pas sur disque avant Ctrl+S/la disquette, que Undo/Redo agit sur l’état en mémoire et que l’échec de sauvegarde conserve les données en attente.
5. Tester les commandes avec des listes de continuation (messages, choix, scripts longs, déplacement forcé, conditions et boucles) sans perdre ordre, indentation ni paramètres inconnus.
6. Ajouter des tests de round-trip : ouvrir → éditer → enregistrer → recharger → comparer l’événement modifié et les événements/pages/commandes qui ne l’étaient pas.
7. Vérifier la sauvegarde dans une copie du projet avec RPG Maker XP 1.03, puis lancer une map de test dans le runtime RGSS approprié.

### P1 — Formulaires métier pour les commandes

Remplacer progressivement le formulaire récursif générique par des éditeurs sémantiques, en commençant par :
1. Messages et commentaires multilignes ; choix et options de texte.
2. Conditions, branches `Sinon`, fins de condition, boucles et sortie de boucle.
3. Interrupteurs, variables, interrupteurs locaux, chronomètre, argent et objets.
4. Téléportation, déplacement d’événement, itinéraires forcés et attente.
5. Audio : BGM/BGS/ME/SE, volume, pitch, fondu et mémorisation/restauration.
6. Images, effets d’écran, transitions, météo et effets visuels.
7. Combat, acteurs, équipement, états, groupes et événements communs.
8. Appels de script Ruby avec éditeur sombre, coloration syntaxique et texte conservé exactement.

Chaque formulaire doit utiliser les noms de données du projet (switches, variables, cartes, événements, acteurs, objets, skills, ennemis, audio) quand ils sont disponibles ; afficher un identifiant brut uniquement en fallback ; valider les bornes ; et reconstruire les objets Ruby natifs attendus.

Les paramètres inconnus doivent rester préservés et être signalés. Ne pas convertir les structures inconnues en `nil`, tableau vide ou texte arbitraire.

### P2 — UX classique et cohérence d’édition

- Sélection de commandes au clavier, double-clic/Espace pour éditer, menu contextuel au clic droit.
- Ajouter/insérer avant-après, dupliquer, supprimer, déplacer et copier/coller avec des règles claires.
- Sélection multiple si les opérations restent cohérentes avec les blocs.
- Affichage compact : résumé lisible par commande, paramètres importants en première ligne, détails repliables, indentation visible.
- Commandes de contrôle de flux affichées comme blocs visuels, avec lignes/branches et impossibilité de supprimer isolément un marqueur de fin qui rendrait la liste invalide.
- Gestion des pages : créer, dupliquer, supprimer, réordonner ; toutes les conditions et propriétés natives éditables.
- Confirmations pour suppression ; état modifié non enregistré visible ; confirmation au changement de carte/projet ou fermeture.
- Cohérence des raccourcis et du focus : Ctrl+S global, Ctrl+Z/Ctrl+Y selon l’historique actif, Espace seulement lorsque la liste de commandes a le focus.

### P3 — Performance de l’éditeur

1. Profilage Release avant toute nouvelle optimisation.
2. Mesurer les chunks de 16×16. Comparer éventuellement 8×8 et 32×32 : trop de petits visuels augmentent le coût de composition ; trop de gros visuels réduisent le culling.
3. Rendre les couches hors UI thread uniquement si les données de rendu sont immuables et si toutes les ressources WPF utilisées sont gelées ; publier le résultat sur le Dispatcher.
4. Envisager le redessin différé/annulé lors des changements rapides de carte ou de visibilité de couche.
5. Pour les cartes extrêmement grandes, évaluer un rendu par chunks à la demande ou un cache bitmap **par chunk**, avec limite mémoire et invalidation claire. Éviter un bitmap monolithique global.
6. Ne pas appeler `RedrawLayer` pendant le pan. Si un profil montre que le pan le fait indirectement, tracer la pile d’appels et corriger la cause.
7. Éviter les allocations par tuile (brosses, stylos, `FormattedText`) et partager des ressources gelées pour les tuiles de diagnostic.
8. Ajouter des tests/perf benchmarks reproductibles pour les cartes petites, moyennes et grandes.

### P4 — Livraison et qualité

- Ajouter une page d’état des fonctionnalités réellement supportées.
- Aligner `README.md`, `docs/implementation-status.md`, `docs/event-editing-implementation.md` et `docs/event-editor-roadmap.md` sur le code actuel.
- Compiler en Release et exécuter tous les tests sur Windows avec le SDK .NET 8.
- Tester à la souris, au clavier, à différentes échelles DPI et sur de grandes cartes.
- Tester sur des copies de plusieurs projets RMXP, avec et sans RTP, et comparer le comportement dans RPG Maker XP.
- Publier une liste honnête des commandes créables/modifiables/testées et des limitations restantes.

## Critères de sortie

La phase performance n’est validée qu’après un profilage comparatif sur Windows démontrant que le pan ne bloque plus l’interface sur une grande carte et que l’usage mémoire reste acceptable.

La phase événement n’est validée que si les opérations CRUD, Undo/Redo et Ctrl+S passent des tests automatisés et si le projet modifié s’ouvre dans RPG Maker XP sans perte de données ni erreur de structure.


## Mise à jour optimisation (archive `RPGMakerXP.Modern(5).zip`)

Correctifs supplémentaires appliqués à `MapCanvas` :

- taille des chunks passée de 16×16 à 32×32 pour réduire le nombre de `DrawingVisual` ;
- cache de chunks par couche conservé entre les pans, avec détachement des chunks hors écran et éviction des chunks non visibles au-delà de 128 entrées par couche ;
- résultat vide d'un chunk mémorisé pour ne pas rescanner en boucle les zones vides ;
- suppression des changements de `BitmapCache` dépendant des seuils de zoom, qui pouvaient déclencher des coûts de rasterisation lors des zooms/dézooms ;
- caches partagés des bitmaps et motifs d'autotiles conservés lors du changement de carte, avec limites de 256 bitmaps et 32 jeux de motifs pour éviter le rechargement systématique et une rétention sans borne.

Validation dans cet environnement : analyse statique seulement. `dotnet` n'est pas installé, donc la compilation WPF et les mesures de FPS n'ont pas été exécutées. Ces changements doivent être comparés en build Release sous Windows avec les mêmes cartes et la même machine. Le cache de chunks peut dépasser sa limite tant que plus de 128 chunks sont simultanément visibles ; il ne doit pas évincer un chunk actuellement attaché à l'écran.
