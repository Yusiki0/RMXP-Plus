# Protocole d'audit

1. Travailler sur une copie du projet.
2. Vérifier les métadonnées `Game.rxproj` et `Game.ini`.
3. Inventorier les fichiers et calculer SHA-256.
4. Vérifier l'en-tête Ruby Marshal (`04 08`) des RXDATA. Décoder structurellement `Data/System.rxdata`, `Data/MapInfos.rxdata` et `Data/Map001.rxdata` sans instancier de classes Ruby; relever les références et les structures personnalisées non interprétées.
5. Exporter le rapport hors du dossier du projet.
6. Ne jamais réécrire les fichiers du projet. Le lecteur n'est pas un codec de réencodage et les données personnalisées restent signalées sans être exécutées.

## Vérifications recommandées
- Tester les types primitifs et composites, les références circulaires, les symboles liés et les en-têtes ou contenus tronqués.
- Vérifier les diagnostics sur des fichiers de référence produits par RPG Maker XP 1.03.
- Comparer les empreintes SHA-256 avant et après l'audit afin de confirmer que les sources n'ont pas été modifiées.
