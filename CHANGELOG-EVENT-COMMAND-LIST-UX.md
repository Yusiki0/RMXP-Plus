# Amélioration visuelle de la liste des commandes

- Ajout d’une alternance subtile de couleur une ligne sur deux dans la liste des commandes, dans l’esprit de l’éditeur d’événements de RPG Maker MV.
- Ajout d’un séparateur discret en bas de chaque ligne.
- Amélioration de la visibilité de « Double-cliquez ici pour ajouter une commande » : texte accentué, fond sombre dédié, marge intérieure et poids semi-gras.
- Ajout d’états visuels cohérents au survol et à la sélection.
- Les changements restent purement visuels : ils ne modifient pas les commandes Ruby Marshal ni leur ordre.

Validation : le XAML de `EventEditorWindow.xaml` a été analysé avec succès. La compilation WPF n’a pas pu être exécutée, car le SDK .NET n’est pas installé dans l’environnement.
