# Édition native des événements — état d'implémentation

## Plan réalisé

1. Les mutations utilisent le graphe `RubyValue` Marshal 4.8 déjà chargé, plutôt qu'un DTO JSON ou une copie de présentation.
2. Les actions d'événement, de page et de commande sont transactionnelles en mémoire : elles modifient le graphe natif d'une carte en attente et alimentent Undo/Redo. Les mutations ne doivent pas écrire immédiatement sur le fichier d'origine ; `SavePendingMaps` effectue la sauvegarde explicite et atomique à la demande de l'utilisateur, avec une copie de secours.
3. Les définitions de commandes réellement créables sont centralisées dans `EventCommandRegistry`.

## API métier disponible

`EventMapEditor` fournit : création, déplacement, duplication et suppression d'événements ; création, suppression, duplication et déplacement de pages ; insertion, remplacement, suppression, duplication et déplacement de commandes ; création atomique de blocs conditionnels (`111`/`412`) et de boucles (`112`/`413`).

Les pages créées possèdent les objets natifs `RPG::Event::Page::Condition` et `RPG::Event::Page::Graphic`, ainsi que les valeurs par défaut RGSS attendues et une liste de commandes vide.

## Création et édition des commandes

- `101` Message, `108` Commentaire et `355` Script Ruby : un paramètre texte Ruby.
- `106` Attendre : une durée entière positive ou nulle.
- `121` Interrupteurs : plage d'IDs positive, ordonnée, état 0/1.
- `122` Variables : opération native 0..5 validée ; les opérandes sont éditables en JSON afin de préserver les formes à un ou deux arguments.
- `123` Interrupteur local : A/B/C/D et état 0/1.
- Le registre expose aussi les autres commandes natives RPG Maker XP de premier niveau avec un jeu de paramètres par défaut.
- Les commandes avancées affichent leurs paramètres sous forme de tableau JSON typé. Les valeurs simples sont représentées directement ; les objets, structures, symboles, tables et chaînes non UTF-8 utilisent des marqueurs `$object`, `$struct`, `$symbol`, `$hash` et `$string` afin de préserver leur type Ruby.
- `102` Choix, `111` Condition et `112` Boucle : la création passe par une opération de bloc qui écrit aussi les marqueurs de branche/fin nécessaires.

Les marqueurs de continuation internes (par exemple `402`, `404`, `412`, `413` et `655`) ne sont pas proposés comme commandes autonomes. Les codes inconnus déjà présents sont conservés sans conversion ; ils restent duplicables, déplaçables et éditables avec le même éditeur JSON.

## Interface WPF des commandes

La liste de commandes de l'éditeur d'événement est reliée à `EventMapEditor`. Elle permet désormais d'ajouter, modifier (double-clic ou bouton), dupliquer, supprimer et déplacer une commande. Après chaque opération, la carte est redécodée et les deux vues sont actualisées.

Les formulaires dédiés couvrent texte/script, attente, interrupteurs et interrupteurs locaux. Les commandes avancées, dont les variables, sont modifiables via leurs paramètres JSON natifs. Les choix, conditions et boucles sont insérés avec leurs marqueurs de fin associés.

La création/suppression de pages et la création depuis le clic droit de la carte ne sont pas encore exposées par l'interface WPF historique.

## Vérification manuelle recommandée

1. Travaillez sur une copie d'un projet RMXP 1.03 et conservez les `.bak` créés dans `Data`.
2. Utilisez les méthodes `EventMapEditor` depuis l'hôte/les futurs ViewModels, puis rouvrez la carte avec `ProjectService.LoadMap`.
3. Ouvrez ensuite le projet dans RPG Maker XP et vérifiez l'événement, ses pages et ses commandes ; lancez une carte de test.
4. Pour les commandes avancées, vérifiez que le tableau JSON suit la structure de paramètres attendue par le code natif avant de lancer l'événement dans RPG Maker XP.


## Mise à jour — formulaires de commandes et création depuis la carte

- L’éditeur de paramètres ne demande plus de JSON : il construit des champs imbriqués à partir des types Ruby natifs (chaînes, entiers, flottants, booléens, tableaux, hashes, objets et structs). Les structures et variables d’instance sont conservées lors de la reconstruction.
- Le code de commande 355 ouvre un éditeur Ruby sombre avec coloration syntaxique.
- Le double-clic sur une case sans événement crée un événement natif et ouvre son éditeur après rechargement de la carte.
- Le clic droit sur une case affiche un menu contextuel « Nouvel événement »; lorsqu’un événement est présent, le menu propose aussi de l’ouvrir. Le panoramique se fait désormais avec le bouton du milieu ou Ctrl + clic gauche.
- Les nouveaux événements reçoivent une page par défaut dont la liste de commandes se termine par la commande native 0.

Validation effectuée dans cet environnement : XAML analysé comme XML valide. Le SDK .NET/WPF n’étant pas installé, la compilation et les tests de bout en bout restent à exécuter sur Windows.


## Actualisation du statut

La feuille de route actuelle et l'audit des performances sont dans `performance-and-event-editor-audit.md`. Les descriptions ci-dessus indiquent le socle implémenté, pas une garantie que chaque commande soit entièrement éditable ou testée dans RPG Maker XP. Les formulaires métier, les tests de round-trip exhaustifs et le profilage Release sous Windows restent des critères de validation.
