# Mise à jour de l'interface des commandes d'événement

- La liste des commandes possède maintenant une sélection visible et focalisable.
- Espace ouvre l'éditeur de la commande sélectionnée (sans intercepter la saisie dans les champs texte).
- Le clic droit sélectionne la commande visée et ouvre un menu contextuel pour ajouter, modifier, dupliquer, supprimer et déplacer.
- Le bouton « Ajouter une commande » est remplacé par un sélecteur dédié en trois panneaux : catégories, commandes, détails, avec recherche et double-clic pour choisir.

## Catalogue et paramètres

Le sélecteur est alimenté par `EventCommandRegistry.Supported` et inclut les commandes natives RPG Maker XP de premier niveau. Les marqueurs internes de continuation et de branche ne sont pas proposés seuls ; les choix, conditions et boucles sont créés comme blocs avec leurs marqueurs de fin.

Les commandes courantes gardent leurs formulaires dédiés. Les autres paramètres s'éditent dans un tableau JSON qui conserve les types Ruby, notamment les objets et tableaux imbriqués. Les valeurs par défaut servent de point de départ : les commandes avancées doivent conserver la structure attendue par le code natif RPG Maker XP.
