# Notes UX — intégrations du 27/10/2026

- **Dialogue événementiel** : les lignes de dialogue utilisent désormais une carte bleu pétrole avec un liseré distinct des panneaux Ruby, pour que le contenu narratif se distingue du code.
- **Actions de fenêtre** : Valider / Appliquer / Annuler sont regroupés dans le pied de fenêtre, à droite, tandis que l’ajout de page est placé dans l’en-tête.
- **Navigation des pages** : après un changement de page, la liste de commandes est liée à la page courante du modèle rechargé; l’ajout de page utilise le service natif `EventMapEditor.AddPage` et recharge la carte mise en attente.
- **Téléportation** : un sélecteur modal affiche les cartes à gauche et une prévisualisation cliquable de la grille à droite. La prévisualisation colorise les identifiants de tuile afin de rester légère et ne nécessite pas de charger chaque texture de tileset. Le clic renvoie les coordonnées et la carte au formulaire.
- **Thème** : le choix sombre/clair est enregistré dans `%LOCALAPPDATA%/RPGMakerXP.Modern/settings.json`; un fichier invalide retombe sur le thème sombre sans bloquer le démarrage.
- **Formulaires** : le sélecteur de destination de téléportation gagne une sélection spatiale. Les sélecteurs existants d’interrupteurs/variables et d’audio conservent leur recherche et leurs sélecteurs de ressources pour ne pas ajouter de changements redondants.

La compilation WPF nécessite le SDK .NET sur Windows (ou un environnement configuré avec les packs de ciblage Windows). Elle n’a pas pu être exécutée dans l’environnement de préparation actuel.
