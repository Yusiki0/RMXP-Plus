# Compatibilité RMXP — ergonomie de l'éditeur de commandes

## Modifications de cette itération

- Ajout de lignes d'insertion visuelles, indentées, sous les marqueurs de branche de choix `402` et d'annulation `403`.
- Ces lignes sont des éléments d'interface uniquement : elles ne sont pas sérialisées dans les données Ruby Marshal et ne modifient pas le format natif de RPG Maker XP.
- Le calcul des index visibles/raw tient compte de ces lignes afin que l'insertion, la sélection et le rechargement visent la bonne commande native.
- Lorsqu'une commande est ajoutée depuis une ligne d'insertion de branche, son indentation est conservée au niveau enfant de la branche, comme dans RMXP.
- Le compteur ignore les lignes d'insertion de l'interface.

## Compatibilité et limites

Ce correctif améliore précisément le flux de travail des choix, mais ne signifie pas que tous les formulaires de commandes ont encore l'interface native complète de RMXP. Plusieurs commandes restent éditées à partir de champs structurés génériques. Les prochaines étapes devraient prioriser les commandes courantes avec formulaires dédiés (conditions, interrupteurs, téléportation, audio, effets d'écran, combat et modifications d'acteurs), puis ajouter des tests d'aller-retour sur des projets RMXP 1.03 réels.

Les commandes natives et leurs paramètres restent la source de vérité. Les lignes de branche `402`/`403`/`404` ne doivent pas être transformées en commandes inventées par l'éditeur : les marqueurs natifs et les niveaux d'indentation restent ceux attendus par RMXP.

## Validation

La compilation WPF et les tests automatisés n'ont pas été exécutés dans l'environnement de préparation, car le SDK .NET n'y est pas installé. Une vérification manuelle dans Windows reste nécessaire, notamment pour vérifier l'insertion dans les branches avec annulation, le déplacement/suppression de blocs et le cycle ouvrir → modifier → sauvegarder → recharger dans RPG Maker XP 1.03.
