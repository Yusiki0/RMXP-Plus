# Correctifs — recherche des variables et interrupteurs

- Remplacement du filtrage sur `CollectionViewSource.GetDefaultView` par une `ListCollectionView` isolée par ComboBox, pour éviter que le filtre d’un champ contamine un autre champ.
- Stabilisation du texte de recherche, de la sélection et de la restauration de l’élément choisi lorsque la liste est filtrée ou que la liste déroulante se ferme.
- Correction du template WPF du sélecteur : le bouton d’ouverture est placé dans sa propre colonne au lieu de recouvrir le champ de saisie.
- Ajout d’un formulaire dédié à la commande native RMXP `121` (Contrôler les interrupteurs), avec recherche par nom/ID, sélection individuelle ou plage, et opération ON/OFF.
- Les commandes de variables `122` conservent leur formulaire existant et utilisent le composant de recherche corrigé.

## Validation

L’archive a été vérifiée statiquement (structure du projet et fichiers XAML). La compilation WPF n’a pas été exécutée : le SDK .NET n’est pas disponible dans cet environnement. À valider sous Windows en ouvrant les éditeurs de variables et d’interrupteurs, en tapant une recherche, en sélectionnant un résultat puis en sauvegardant/rechargeant l’événement.
