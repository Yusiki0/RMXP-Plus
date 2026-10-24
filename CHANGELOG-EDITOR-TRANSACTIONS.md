# Changements de cette version

## Enregistrement explicite

- Les mutations de `EventMapEditor` sont désormais conservées en mémoire au lieu d'écrire immédiatement dans `Data/MapXXX.rxdata`.
- `Ctrl+S` et la disquette déclenchent l'enregistrement des cartes en attente et des propriétés d'événements.
- Les modifications de commandes sont relues depuis la version en mémoire de la carte, ce qui permet d'éditer plusieurs commandes sans écraser les changements précédents.
- Une sauvegarde `.bak` est créée lors de l'enregistrement explicite.

## Grille et événements

- Le menu contextuel d'un événement propose sa suppression après confirmation.
- `Ctrl+Z` / `Ctrl+Y` annulent/rétablissent les mutations natives de la carte lorsque la grille a le focus (création, suppression, déplacement et commandes natives modifiées via le service).
- La grille est noire, semi-transparente et pointillée.

## Ergonomie des paramètres

- Les objets/tableaux Ruby imbriqués sont présentés dans des sections repliables afin de limiter la longueur des formulaires.
- Les groupes affichent un résumé de structure plutôt que des informations techniques comme contenu principal.

## Vérifications

- Les fichiers XAML ont été analysés avec un parseur XML.
- Les tests unitaires ont été adaptés pour vérifier que les modifications restent en mémoire jusqu'à l'appel explicite à `SavePendingMaps`.
- La compilation WPF et l'exécution des tests doivent encore être réalisées sur une machine avec le SDK .NET installé.
