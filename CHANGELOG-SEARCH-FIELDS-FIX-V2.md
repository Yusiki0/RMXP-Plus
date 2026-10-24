# Correctif des champs de recherche — v2

- Branche le filtrage directement sur le `PART_EditableTextBox` du template WPF, après chargement du contrôle, plutôt que de dépendre uniquement du routage `TextChanged` du `ComboBox`.
- Le filtre est appliqué à la vue locale de chaque sélecteur et s'ouvre automatiquement pendant la saisie.
- La sélection native (ID de variable/interrupteur) est conservée pendant le filtrage puis restaurée lorsque la liste est fermée.
- Ajoute des couleurs explicites de sélection de texte et de curseur pour éviter l'effet de texte sélectionné blanc sur fond clair dans le thème sombre.
- Détache l'événement de saisie quand le contrôle est déchargé.

Validation effectuée : inspection du code et du XAML modifiés. La compilation et l'exécution WPF n'ont pas été possibles dans cet environnement ; tester sous Windows reste nécessaire.
