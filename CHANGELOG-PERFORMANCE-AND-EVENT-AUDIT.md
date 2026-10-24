# Changelog — rendu carte et audit éditeur d’événements

## Changements

- Découpage du rendu de chaque couche de carte en visuels de 16 × 16 cases pour réduire les bornes des visuels et permettre au moteur WPF de mieux écarter les chunks hors écran pendant le pan.
- Conservation du chemin de rendu existant des tuiles, autotiles et diagnostics.
- Ajout de `docs/performance-and-event-editor-audit.md` : analyse de la cause probable des saccades, protocole de profilage et feuille de route P0–P4 pour la suite de l’éditeur d’événements.
- Mise à jour du README et ajout de notes signalant les documents historiques obsolètes.

## Validation

- Analyse statique du code et cohérence des références effectuées.
- Compilation et profilage WPF non exécutés ici : l’environnement courant ne fournit pas le SDK Windows/.NET Desktop nécessaire.
- Le gain de fluidité doit être mesuré en build Release sur Windows, sur plusieurs tailles de carte.
