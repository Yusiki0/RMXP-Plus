using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>État d'édition d'une commande : ses paramètres natifs et ce qui vit dans ses lignes associées.</summary>
public sealed class CommandState
{
    public required int Code { get; init; }
    public required List<RubyValue> P { get; init; }
    public bool HasElse { get; set; }
    public List<(int Kind, int Id)> Goods { get; init; } = [];
}

/// <summary>Un formulaire par commande, écrit directement dans la disposition de paramètres lue par l'interpréteur RGSS.</summary>
public static class CommandForms
{
    private const int Huge = 99_999_999;
    private static KeyValuePair<int, string>[] DirectionChoices => [new(2, L.T("Bas")), new(4, L.T("Gauche")), new(6, L.T("Droite")), new(8, L.T("Haut"))];

    public static IEnumerable<KeyValuePair<int, string>> Characters(EditorContext c) =>
        new KeyValuePair<int, string>[] { new(-1, L.T("Héros")), new(0, L.T("Cet événement")) }.Concat(c.MapEvents.OrderBy(e => e.Key).Select(e => new KeyValuePair<int, string>(e.Key, $"{e.Key:D3} : {e.Value}")));
    private static IEnumerable<KeyValuePair<int, string>> EnemyIndexes(EditorContext c, bool all) =>
        (all ? new KeyValuePair<int, string>[] { new(-1, L.T("Tout le groupe")) } : []).Concat(Enumerable.Range(0, 8).Select(i => new KeyValuePair<int, string>(i, $"{i + 1}. {c.TroopMembers.ElementAtOrDefault(i) ?? L.T("Ennemi")}")));
    private static IEnumerable<KeyValuePair<int, string>> PartyIndexes => new KeyValuePair<int, string>[] { new(-1, L.T("Toute l'équipe")) }.Concat(Enumerable.Range(0, 4).Select(i => new KeyValuePair<int, string>(i, L.F($"Allié n°{i + 1}"))));

    public static bool HasForm(int code) => code is not (112 or 113 or 115 or 116 or 210 or 221 or 247 or 248 or 251 or 340 or 351 or 352 or 353 or 354);

    public static string Hint(int code) => code switch
    {
        101 => L.T("Quatre lignes au plus par fenêtre : au-delà, le texte continue dans un nouveau message."),
        102 => L.T("Jusqu'à quatre réponses. Chaque réponse ouvre sa propre branche de commandes."),
        104 => L.T("S'applique à tous les messages suivants."),
        105 => L.T("Attend une touche et enregistre son numéro : 2 bas, 4 gauche, 6 droite, 8 haut, 11 à 18 pour A, B, C, X, Y, Z, L, R."),
        106 => L.T("L'interpréteur compte 20 frames par seconde."),
        111 => L.T("Les commandes placées dans la branche s'exécutent si la condition est remplie."),
        119 => L.T("Reprend l'exécution à l'étiquette du même nom dans cette liste."),
        202 => L.T("Le déplacement est immédiat et ne dure que jusqu'à la sortie de la carte."),
        222 => L.T("Sans fichier, la transition est un fondu simple. À placer après « Préparer une transition »."),
        209 => L.T("Compose un itinéraire pour le héros ou un événement."),
        301 => L.T("Les branches Victoire, Fuite et Défaite apparaissent si la fuite ou la défaite est autorisée."),
        >= 331 and <= 340 => L.T("Utilisable uniquement dans les événements de combat."),
        355 => L.T("Exécuté dans le contexte de l'interpréteur d'événements."),
        _ => ""
    };

    public static FrameworkElement Build(CommandState s, EditorContext c)
    {
        var p = s.P;
        Ref R(int i) => Ref.At(p, i);
        FrameworkElement Num(string label, int i, int min, int max) => Form.Field(label, Form.Number(R(i), min, max, 110));
        FrameworkElement Var(string label, int i) => Form.Field(label, Form.Variable(R(i), c, 300));
        FrameworkElement Actor(int i, bool party) => Form.Field(L.T("Acteur"), Form.Entry(R(i), c.Names.Actors, L.T("acteur"), party ? L.T("Toute l'équipe") : null, 300));
        FrameworkElement Enemy(int i, bool all = true) => Form.Field(L.T("Ennemi"), Form.Combo(R(i), EnemyIndexes(c, all), 300));
        FrameworkElement Entry(string label, int i, IReadOnlyDictionary<int, string> names, string? none = null) => Form.Field(label, Form.Entry(R(i), names, label.ToLowerInvariant(), none, 340));
        FrameworkElement Frames(int i, int max = 999) => Form.Field(L.T("Durée en frames (20 = 1 s)"), Form.Number(R(i), 0, max, 110));

        // Valeur constante ou variable : [type, valeur]
        FrameworkElement Operand(int type, int value, int min, int max)
        {
            int constant = R(type).Int == 0 ? R(value).Int : Math.Max(min, 1), variable = R(type).Int == 1 ? R(value).Int : 1;
            var boxes = new RubyArray();
            boxes.Elements.AddRange([new RubyFixnum(constant), new RubyFixnum(variable)]);
            void Store() => R(value).Int = boxes[R(type).Int == 0 ? 0 : 1].AsInt();
            return Form.Options(R(type).Int == 0 ? 0 : 1, i => { R(type).Int = i; Store(); },
                (L.T("Constante"), Form.Number(Ref.At(boxes.Elements, 0), min, max, 130, Store)),
                (L.T("Variable"), Form.Variable(Ref.At(boxes.Elements, 1), c, 300, Store)));
        }
        // [opération, type, valeur]
        FrameworkElement Amount(int i, int max, string plus = "Augmenter", string minus = "Diminuer") => Form.Stack(
            Form.Group(L.T("Opération"), Form.Radios(R(i), L.T(plus), L.T(minus))), Form.Group(L.T("Quantité"), Operand(i + 1, i + 2, 0, max)));
        // [mode, x, y] constantes ou variables
        FrameworkElement Position(int mode, int x, int y, int min, int max)
        {
            var constants = RpgFactory.Ints(R(mode).Int == 0 ? R(x).Int : 0, R(mode).Int == 0 ? R(y).Int : 0);
            var variables = RpgFactory.Ints(R(mode).Int == 1 ? R(x).Int : 1, R(mode).Int == 1 ? R(y).Int : 1);
            void Store() { var source = R(mode).Int == 0 ? constants : variables; R(x).Int = source[0].AsInt(); R(y).Int = source[1].AsInt(); }
            return Form.Options(R(mode).Int == 0 ? 0 : 1, i => { R(mode).Int = i; Store(); },
                (L.T("Constantes"), Form.Line(Form.Text("X"), Form.Number(Ref.At(constants.Elements, 0), min, max, 90, Store), Form.Text("Y"), Form.Number(Ref.At(constants.Elements, 1), min, max, 90, Store))),
                (L.T("Variables"), Form.Line(Form.Text("X"), Form.Variable(Ref.At(variables.Elements, 0), c, 210, Store), Form.Text("Y"), Form.Variable(Ref.At(variables.Elements, 1), c, 210, Store))));
        }
        FrameworkElement Battler(int kind, int index)
        {
            var host = new ContentControl { Focusable = false };
            void Refresh() => host.Content = Form.Combo(R(index), R(kind).Int == 0 ? EnemyIndexes(c, true) : PartyIndexes, 300);
            Refresh();
            return Form.Group(L.T("Cible"), Form.Stack(Form.Radios(R(kind), () => { R(index).Int = -1; Refresh(); }, L.T("Ennemi"), L.T("Acteur")), host));
        }
        FrameworkElement Picture(bool move) => Form.Stack(
            Form.Fields(2, Num(L.T("Numéro d'image"), 0, 1, 50), move ? Frames(1) : Form.Field(L.T("Image"), Form.Asset(R(1), c, "Pictures"))),
            Form.Group(L.T("Position"), Form.Stack(Form.Radios(R(2), L.T("Origine en haut à gauche"), L.T("Origine au centre")), Position(3, 4, 5, -9999, 9999))),
            Form.Columns([1, 1], Form.Group(L.T("Zoom"), Form.Fields(2, Num(L.T("Largeur %"), 6, 0, 2000), Num(L.T("Hauteur %"), 7, 0, 2000))),
                Form.Group(L.T("Affichage"), Form.Fields(2, Num(L.T("Opacité"), 8, 0, 255), Form.Field(L.T("Fusion"), Form.Combo(R(9), CommandSummary.BlendTypes))))));

        FrameworkElement? form = s.Code switch
        {
            101 => Message(R(0), c),
            102 => Choices(p),
            103 => Form.Stack(Var(L.T("Variable qui reçoit le nombre"), 0), Num(L.T("Nombre de chiffres"), 1, 1, 8)),
            104 => Form.Stack(Form.Group(L.T("Position de la fenêtre"), Form.Radios(R(0), L.T("Haut", "position"), L.T("Milieu"), L.T("Bas", "position"))), Form.Group(L.T("Cadre de la fenêtre"), Form.Radios(R(1), L.T("Afficher"), L.T("Masquer")))),
            105 => Var(L.T("Variable qui reçoit le numéro de la touche"), 0),
            106 => Form.Field(L.T("Durée en frames (20 = 1 s)"), Form.Number(R(0), 1, 999, 110)),
            108 => Form.Field(L.T("Commentaire"), Form.TextInput(R(0), lines: 6)),
            111 => Condition(s, c),
            117 => Entry(L.T("Événement commun"), 0, c.Names.CommonEvents),
            118 or 119 => Form.Field(L.T("Nom de l'étiquette"), Form.TextInput(R(0), 340)),
            121 => Form.Stack(Range(p, c, false), Form.Group(L.T("Opération"), Form.Radios(R(2), L.T("Activer (ON)"), L.T("Désactiver (OFF)")))),
            122 => Variables(p, c),
            123 => Form.Stack(Form.Group(L.T("Interrupteur local"), Letters(R(0))), Form.Group(L.T("Opération"), Form.Radios(R(1), L.T("Activer (ON)"), L.T("Désactiver (OFF)")))),
            124 => Form.Options(R(0).Int, i => R(0).Int = i, (L.T("Démarrer"), Duration(R(1))), (L.T("Arrêter"), null)),
            125 => Amount(0, 9_999_999),
            126 => Form.Stack(Entry(L.T("Objet"), 0, c.Names.Items), Amount(1, 99)),
            127 => Form.Stack(Entry(L.T("Arme"), 0, c.Names.Weapons), Amount(1, 99)),
            128 => Form.Stack(Entry(L.T("Armure"), 0, c.Names.Armors), Amount(1, 99)),
            129 => PartyMember(),
            131 => Form.Field(L.T("Habillage de fenêtre"), Form.Asset(R(0), c, "Windowskins", preview: 140, width: 340)),
            132 => Form.Field(L.T("Musique de combat (BGM)"), Form.Audio(R(0), c, "BGM", 420)),
            133 => Form.Field(L.T("Musique de fin de combat (ME)"), Form.Audio(R(0), c, "ME", 420)),
            134 => Form.Group(L.T("Accès à la sauvegarde"), Form.Radios(R(0), L.T("Interdire"), L.T("Autoriser"))),
            135 => Form.Group(L.T("Accès au menu"), Form.Radios(R(0), L.T("Interdire"), L.T("Autoriser"))),
            136 => Form.Group(L.T("Rencontres aléatoires"), Form.Radios(R(0), L.T("Désactiver"), L.T("Activer"))),
            201 => Transfer(p, c),
            202 => EventLocation(),
            203 => Form.Fields(3, Form.Field(L.T("Direction"), Form.Combo(R(0), DirectionChoices)), Num(L.T("Distance en cases"), 1, 0, 100), Form.Field(L.T("Vitesse"), Form.Combo(R(2), [L.T("1 : Très lente"), L.T("2 : Lente"), L.T("3 : Modérée"), L.T("4 : Normale"), L.T("5 : Rapide"), L.T("6 : Très rapide")], first: 1))),
            204 => MapSettings(p, c),
            205 => Form.Stack(Form.Group(L.T("Teinte du brouillard"), Form.Tone(R(0))), Frames(1)),
            206 => Form.Fields(2, Num(L.T("Opacité (0 à 255)"), 0, 0, 255), Frames(1)),
            207 => Form.Stack(Form.Field(L.T("Personnage"), Form.Combo(R(0), Characters(c), 340)), Entry(L.T("Animation"), 1, c.Names.Animations)),
            208 => Form.Group(L.T("Apparence du héros"), Form.Radios(R(0), L.T("Transparent"), L.T("Normal"))),
            222 => Form.Field(L.T("Transition"), Form.Asset(R(0), c, "Transitions", preview: 180, width: 340)),
            223 => Form.Stack(Form.Group(L.T("Teinte de l'écran"), Form.Tone(R(0))), Frames(1)),
            224 => Form.Stack(Form.Group(L.T("Couleur du flash"), Form.ColorSliders(R(0))), Frames(1)),
            225 => Form.Fields(3, Num(L.T("Puissance (1 à 9)"), 0, 1, 9), Num(L.T("Vitesse (1 à 9)"), 1, 1, 9), Frames(2)),
            231 => Picture(false),
            232 => Picture(true),
            233 => Form.Fields(2, Num(L.T("Numéro d'image"), 0, 1, 50), Form.Field(L.T("Vitesse (+ gauche, − droite)"), Form.Number(R(1), -90, 90, 110))),
            234 => Form.Stack(Num(L.T("Numéro d'image"), 0, 1, 50), Form.Group(L.T("Teinte"), Form.Tone(R(1))), Frames(2)),
            235 => Num(L.T("Numéro d'image"), 0, 1, 50),
            236 => Form.Stack(Form.Group(L.T("Météo"), Form.Radios(R(0), CommandSummary.Weathers)), Form.Fields(2, Num(L.T("Puissance (0 à 9)"), 1, 0, 9), Frames(2))),
            241 => Form.Field(L.T("Musique de fond (BGM)"), Form.Audio(R(0), c, "BGM", 420)),
            245 => Form.Field(L.T("Ambiance sonore (BGS)"), Form.Audio(R(0), c, "BGS", 420)),
            249 => Form.Field(L.T("Effet musical (ME)"), Form.Audio(R(0), c, "ME", 420)),
            250 => Form.Field(L.T("Effet sonore (SE)"), Form.Audio(R(0), c, "SE", 420)),
            242 or 246 => Form.Field(L.T("Durée du fondu en secondes"), Form.Number(R(0), 1, 60, 110)),
            301 => Form.Stack(Entry(L.T("Groupe d'ennemis"), 0, c.Names.Troops), Form.Group(L.T("Options"), Form.Stack(Form.Check(L.T("Fuite possible"), R(1)), Form.Check(L.T("Continuer après une défaite"), R(2))))),
            302 => Shop(s, c),
            303 => Form.Fields(2, Actor(0, false), Num(L.T("Nombre maximum de caractères"), 1, 1, 16)),
            311 => Form.Stack(Actor(0, true), Amount(1, 9999), Form.Check(L.T("Peut mettre K.O."), R(4))),
            312 => Form.Stack(Actor(0, true), Amount(1, 9999)),
            313 => Form.Stack(Actor(0, true), Form.Group(L.T("Opération"), Form.Radios(R(1), L.T("Infliger"), L.T("Soigner"))), Entry(L.T("État"), 2, c.Names.States)),
            314 => Actor(0, true),
            315 => Form.Stack(Actor(0, true), Amount(1, 9_999_999)),
            316 => Form.Stack(Actor(0, true), Amount(1, 98)),
            317 => Form.Stack(Form.Fields(2, Actor(0, false), Form.Field(L.T("Caractéristique"), Form.Combo(R(1), CommandSummary.BaseParameters))), Amount(2, 9999)),
            318 => Form.Stack(Actor(0, false), Form.Group(L.T("Opération"), Form.Radios(R(1), L.T("Apprendre"), L.T("Oublier"))), Entry(L.T("Compétence"), 2, c.Names.Skills)),
            319 => Equipment(),
            320 => Form.Fields(2, Actor(0, false), Form.Field(L.T("Nouveau nom"), Form.TextInput(R(1)))),
            321 => Form.Fields(2, Actor(0, false), Entry(L.T("Classe"), 1, c.Names.Classes)),
            322 => Form.Stack(Actor(0, false), Form.Fields(2, Form.Field(L.T("Personnage"), Form.Asset(R(1), c, "Characters", R(2), 110)), Form.Field(L.T("Combattant"), Form.Asset(R(3), c, "Battlers", R(4), 110)))),
            331 => Form.Stack(Enemy(0), Amount(1, 99999), Form.Check(L.T("Peut tuer l'ennemi"), R(4))),
            332 => Form.Stack(Enemy(0), Amount(1, 9999)),
            333 => Form.Stack(Enemy(0), Form.Group(L.T("Opération"), Form.Radios(R(1), L.T("Infliger"), L.T("Soigner"))), Entry(L.T("État"), 2, c.Names.States)),
            334 => Enemy(0),
            335 => Enemy(0, false),
            336 => Form.Stack(Enemy(0, false), Entry(L.T("Transformer en"), 1, c.Names.Enemies)),
            337 => Form.Stack(Battler(0, 1), Entry(L.T("Animation"), 2, c.Names.Animations)),
            338 => Form.Stack(Battler(0, 1), Form.Group(L.T("Dégâts"), Operand(2, 3, 0, 9999))),
            339 => ForceAction(),
            355 => new CodeField(R(0)) { Height = 380 },
            _ => null
        };
        return form ?? Generic(p);

        FrameworkElement PartyMember()
        {
            var initialize = Form.Check(L.T("Réinitialiser l'acteur à son état de départ"), new Ref(() => RpgFactory.B(R(2).Int == 1), v => R(2).Int = v.AsBool() ? 1 : 0));
            initialize.IsEnabled = R(1).Int == 0;
            return Form.Stack(Actor(0, false), Form.Group(L.T("Opération"), Form.Stack(Form.Radios(R(1), () => initialize.IsEnabled = R(1).Int == 0, L.T("Ajouter à l'équipe"), L.T("Retirer de l'équipe")), initialize)));
        }

        FrameworkElement EventLocation()
        {
            var constants = RpgFactory.Ints(R(1).Int == 0 ? R(2).Int : 0, R(1).Int == 0 ? R(3).Int : 0);
            var variables = RpgFactory.Ints(R(1).Int == 1 ? R(2).Int : 1, R(1).Int == 1 ? R(3).Int : 1);
            var other = RpgFactory.Ints(R(1).Int == 2 ? R(2).Int : 0);
            void Store()
            {
                R(2).Int = (R(1).Int switch { 0 => constants, 1 => variables, _ => other })[0].AsInt();
                R(3).Int = R(1).Int switch { 0 => constants[1].AsInt(), 1 => variables[1].AsInt(), _ => 0 };
            }
            NumberBox x = Form.Number(Ref.At(constants.Elements, 0), 0, 499, 90, Store), y = Form.Number(Ref.At(constants.Elements, 1), 0, 499, 90, Store);
            var pick = Form.Button(L.T("Choisir sur la carte…"), () =>
            {
                if (PickPosition(c, c.MapId, x.Value, y.Value, false) is not { } spot) return;
                (x.Value, y.Value) = (spot.X, spot.Y);
            });
            pick.IsEnabled = c.MapId > 0;
            return Form.Stack(
                Form.Field(L.T("Événement"), Form.Combo(R(0), Characters(c).Where(k => k.Key >= 0), 340)),
                Form.Group(L.T("Destination"), Form.Options(R(1).Int, i => { R(1).Int = i; Store(); },
                    (L.T("Constantes"), Form.Line(Form.Text("X"), x, Form.Text("Y"), y, pick)),
                    (L.T("Variables"), Form.Line(Form.Text("X"), Form.Variable(Ref.At(variables.Elements, 0), c, 210, Store), Form.Text("Y"), Form.Variable(Ref.At(variables.Elements, 1), c, 210, Store))),
                    (L.T("Échanger avec"), Form.Combo(Ref.At(other.Elements, 0), Characters(c).Where(k => k.Key >= 0), 300, Store)))),
                Form.Field(L.T("Direction"), Form.Combo(R(4), DirectionChoices.Prepend(new(0, L.T("Inchangée"))), 200)));
        }

        FrameworkElement Equipment()
        {
            var host = new ContentControl { Focusable = false };
            void Refresh() => host.Content = Form.Entry(R(2), R(1).Int == 0 ? c.Names.Weapons : c.Names.Armors, L.T("équipement"), L.T("(aucun)"), 340);
            Refresh();
            return Form.Stack(Actor(0, false), Form.Field(L.T("Emplacement"), Form.Combo(R(1), CommandSummary.EquipSlots, 200, () => { R(2).Int = 0; Refresh(); })), Form.Field(L.T("Équipement"), host));
        }

        FrameworkElement ForceAction()
        {
            var host = new ContentControl { Focusable = false };
            void Refresh() => host.Content = R(2).Int == 0 ? Form.Combo(R(3), CommandSummary.BasicActions, 300) : Form.Entry(R(3), c.Names.Skills, L.T("compétence"), null, 300);
            Refresh();
            return Form.Stack(Battler(0, 1),
                Form.Group(L.T("Action"), Form.Stack(Form.Radios(R(2), () => { R(3).Int = R(2).Int == 0 ? 0 : 1; Refresh(); }, L.T("De base"), L.T("Compétence")), host)),
                Form.Field(L.T("Cible de l'action"), Form.Combo(R(4), new KeyValuePair<int, string>[] { new(-2, L.T("Dernière cible")), new(-1, L.T("Au hasard")) }.Concat(Enumerable.Range(0, 8).Select(i => new KeyValuePair<int, string>(i, L.F($"N°{i + 1}")))), 200)),
                Form.Group(L.T("Exécution"), Form.Radios(R(5), L.T("À son tour"), L.T("Immédiatement"))));
        }
    }

    // ---- Messages ----
    private static FrameworkElement Message(Ref r, EditorContext c)
    {
        var box = new TextBox { Text = r.Text.Replace("\n", "\r\n", StringComparison.Ordinal), AcceptsReturn = true, Height = 170, VerticalContentAlignment = VerticalAlignment.Top, FontFamily = new FontFamily("Consolas"), FontSize = 14, FontWeight = FontWeights.Normal, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var info = Form.Muted("");
        void Refresh()
        {
            r.Text = box.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            var lines = r.Text.Split('\n');
            var windows = (lines.Length + EventCommandList.MessageLinesPerWindow - 1) / EventCommandList.MessageLinesPerWindow;
            var longest = lines.Max(l => System.Text.RegularExpressions.Regex.Replace(l, @"\\[vncVNC]\[\d+\]|\\[gG]", "").Length);
            info.Text = L.F($"{lines.Length} ligne(s) · {windows} fenêtre(s) de message") + (longest > 48 ? L.F($" · une ligne de {longest} caractères risque d'être coupée à l'écran") : "");
        }
        box.TextChanged += (_, _) => Refresh();
        void Insert(string text) { box.SelectedText = text; box.CaretIndex = box.SelectionStart + text.Length; box.SelectionLength = 0; box.Focus(); }
        var colors = new WrapPanel();
        foreach (var (name, index, color) in new (string, int, Color)[] { (L.T("Blanc"), 0, Colors.White), (L.T("Bleu"), 1, Color.FromRgb(128, 128, 255)), (L.T("Rouge"), 2, Color.FromRgb(255, 128, 128)), (L.T("Vert"), 3, Color.FromRgb(128, 255, 128)), (L.T("Cyan"), 4, Color.FromRgb(128, 255, 255)), (L.T("Magenta"), 5, Color.FromRgb(255, 128, 255)), (L.T("Jaune"), 6, Color.FromRgb(255, 255, 128)), (L.T("Gris"), 7, Color.FromRgb(192, 192, 192)) })
        {
            var button = new Button { Content = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(color), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) }, Padding = new Thickness(6, 4, 6, 4), ToolTip = $"{name} — \\c[{index}]", Margin = new Thickness(0, 0, 3, 0) };
            System.Windows.Automation.AutomationProperties.SetName(button, L.F($"Couleur {name}"));
            button.Click += (_, _) => Insert($"\\c[{index}]");
            colors.Children.Add(button);
        }
        var codes = Form.Line(
            Form.Button(L.T("Variable…"), () => { var w = new SwitchVariableWindow(c, true, 1); if (w.ShowFor(Window.GetWindow(box))) Insert($"\\v[{w.SelectedId}]"); }, L.T("\\v[n] : valeur d'une variable")),
            Form.Button(L.T("Nom d'acteur…"), () =>
            {
                var actor = RpgFactory.Ints(c.Names.Actors.Keys.DefaultIfEmpty(1).Min());
                if (new ContentWindow(L.T("Nom d'acteur"), Form.Field(L.T("Acteur"), Form.Entry(Ref.At(actor.Elements, 0), c.Names.Actors, L.T("acteur"))), 420, 220).ShowFor(Window.GetWindow(box))) Insert($"\\n[{actor[0].AsInt()}]");
            }, L.T("\\n[n] : nom d'un acteur")),
            Form.Button(L.T("Argent"), () => Insert("\\g"), L.T("\\g : ouvre la fenêtre d'argent")), colors);
        box.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        Refresh();
        return Form.Stack(codes, box, info);
    }

    private static FrameworkElement Choices(List<RubyValue> p)
    {
        var texts = (p.ElementAtOrDefault(0) as RubyArray)?.Elements.Select(e => e.AsText()).ToList() ?? [];
        while (texts.Count < 4) texts.Add("");
        var group = Form.NewGroup();
        var cancel = Ref.At(p, 1);
        var radios = new List<(RadioButton Button, int Value)>();
        void Store()
        {
            var last = texts.FindLastIndex(t => t.Trim().Length > 0);
            p[0] = RpgFactory.A(texts.Take(last + 1).Select(t => (RubyValue)new RubyString(t)).ToArray());
            foreach (var (button, value) in radios) button.IsEnabled = value is 0 or 5 || value <= last + 1;
            if (cancel.Int is >= 1 and <= 4 && cancel.Int > last + 1) radios[0].Button.IsChecked = true;
        }
        var inputs = new StackPanel();
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            var box = new TextBox { Text = texts[i], MinHeight = 30, Margin = new Thickness(0, 0, 0, 8) };
            box.TextChanged += (_, _) => { texts[index] = box.Text; Store(); };
            inputs.Children.Add(Form.Field(L.F($"Choix {i + 1}"), box));
            if (i == 0) box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        }
        var options = new StackPanel();
        foreach (var (label, value) in new[] { (L.T("Interdire"), 0), (L.T("Choix 1"), 1), (L.T("Choix 2"), 2), (L.T("Choix 3"), 3), (L.T("Choix 4"), 4), (L.T("Branche dédiée"), 5) })
        {
            var radio = Form.Radio(label, group, cancel.Int == value, () => cancel.Int = value);
            radio.Margin = new Thickness(0, 3, 0, 3);
            radios.Add((radio, value));
            options.Children.Add(radio);
        }
        Store();
        return Form.Columns([1, 200], inputs, Form.Group(L.T("En cas d'annulation"), options));
    }

    // ---- Interrupteurs et variables ----
    private static UIElement Range(List<RubyValue> p, EditorContext c, bool variables)
    {
        Ref first = Ref.At(p, 0), last = Ref.At(p, 1);
        var kind = variables ? L.T("variable") : L.T("interrupteur");
        var single = RpgFactory.Ints(first.Int);
        var range = RpgFactory.Ints(first.Int, last.Int);
        var ranged = first.Int != last.Int;
        void Store()
        {
            first.Int = ranged ? range[0].AsInt() : single[0].AsInt();
            last.Int = ranged ? Math.Max(range[0].AsInt(), range[1].AsInt()) : single[0].AsInt();
        }
        UIElement Pick(RubyArray source, int i, double width) => variables ? Form.Variable(Ref.At(source.Elements, i), c, width, Store) : Form.Switch(Ref.At(source.Elements, i), c, width, Store);
        return Form.Group(variables ? L.T("Variables") : L.T("Interrupteurs"), Form.Options(ranged ? 1 : 0, i => { ranged = i == 1; Store(); },
            (variables ? L.T("Une seule") : L.T("Un seul"), Pick(single, 0, 320)), (L.T("Plusieurs"), Form.Line(Pick(range, 0, 220), Form.Text(L.T("à")), Pick(range, 1, 220)))));
    }

    private static FrameworkElement Variables(List<RubyValue> p, EditorContext c)
    {
        while (p.Count < 5) p.Add(new RubyFixnum(0));
        Ref type = Ref.At(p, 3), a = Ref.At(p, 4), b = Ref.At(p, 5);
        // Une valeur mémorisée par type d'opérande, pour ne rien perdre en changeant d'option.
        var memory = Enumerable.Range(0, 8).Select(t => t switch { 1 or 3 or 4 => RpgFactory.Ints(1, 0), 6 => RpgFactory.Ints(-1, 0), _ => RpgFactory.Ints(0, 0) }).ToArray();
        memory[Math.Clamp(type.Int, 0, 7)] = RpgFactory.Ints(a.Int, b.Int);
        void Store()
        {
            var current = memory[type.Int];
            a.Int = current[0].AsInt();
            b.Int = type.Int == 2 ? Math.Max(current[0].AsInt(), current[1].AsInt()) : current[1].AsInt();
            // Seuls ces types ont une seconde valeur dans les données de RMXP.
            if (type.Int is not (2 or 4 or 5 or 6)) p.RemoveRange(5, p.Count - 5);
        }
        Ref M(int t, int i) => Ref.At(memory[t].Elements, i);
        return Form.Stack(Range(p, c, true),
            Form.Group(L.T("Opération"), Form.Radios(Ref.At(p, 2), "=", "+", "−", "×", "÷", L.T("Reste"))),
            Form.Group(L.T("Opérande"), Form.Options(type.Int, i => { type.Int = i; Store(); },
                (L.T("Constante"), Form.Number(M(0, 0), -Huge, Huge, 130, Store)),
                (L.T("Variable"), Form.Variable(M(1, 0), c, 300, Store)),
                (L.T("Nombre aléatoire"), Form.Line(Form.Text(L.T("de")), Form.Number(M(2, 0), -Huge, Huge, 120, Store), Form.Text(L.T("à")), Form.Number(M(2, 1), -Huge, Huge, 120, Store))),
                (L.T("Objets possédés"), Form.Entry(M(3, 0), c.Names.Items, L.T("objet"), null, 300, Store)),
                (L.T("Acteur"), Form.Line(Form.Entry(M(4, 0), c.Names.Actors, L.T("acteur"), null, 220, Store), Form.Combo(M(4, 1), CommandSummary.ActorParameters, 180, Store))),
                (L.T("Ennemi"), Form.Line(Form.Combo(M(5, 0), EnemyIndexes(c, false), 220, Store), Form.Combo(M(5, 1), CommandSummary.EnemyParameters, 180, Store))),
                (L.T("Personnage"), Form.Line(Form.Combo(M(6, 0), Characters(c), 220, Store), Form.Combo(M(6, 1), CommandSummary.CharacterParameters, 180, Store))),
                (L.T("Autre"), Form.Combo(M(7, 0), CommandSummary.OtherValues, 220, Store)))));
    }

    private static StackPanel Letters(Ref r)
    {
        var group = Form.NewGroup();
        if (r.Text.Length == 0) r.Text = "A";
        return Form.Line(new[] { "A", "B", "C", "D" }.Select(l => (UIElement)Form.Radio(l, group, r.Text == l, () => r.Text = l)).ToArray());
    }

    /// <summary>Durée totale en secondes, saisie en minutes et secondes.</summary>
    private static StackPanel Duration(Ref r)
    {
        var minutes = new NumberBox(r.Int / 60, 0, 99, 80);
        var seconds = new NumberBox(r.Int % 60, 0, 59, 80);
        void Store(int _) => r.Int = minutes.Value * 60 + seconds.Value;
        minutes.ValueChanged += Store;
        seconds.ValueChanged += Store;
        return Form.Line(minutes, Form.Text("min"), seconds, Form.Text("s"));
    }

    // ---- Condition ----
    private static FrameworkElement Condition(CommandState s, EditorContext c)
    {
        var p = s.P;
        var type = Math.Clamp(p.ElementAtOrDefault(0).AsInt(), 0, 12);
        // Les paramètres de chaque type sont conservés pendant l'édition ; seul le type actif est enregistré.
        var memory = new List<RubyValue>[13];
        RubyValue N(int v) => new RubyFixnum(v);
        RubyValue T(string v) => new RubyString(v);
        RubyValue[][] defaults =
        [
            [N(1), N(0)], [N(1), N(0), N(0), N(0)], [T("A"), N(0)], [N(60), N(0)], [N(1), N(0), N(0)], [N(0), N(0), N(1)], [N(-1), N(2)], [N(0), N(0)], [N(1)], [N(1)], [N(1)], [N(2)], [T("")]
        ];
        for (var i = 0; i < 13; i++) memory[i] = [.. defaults[i]];
        if (p.Count > 1) memory[type] = [.. p.Skip(1)];
        void Store()
        {
            p.Clear();
            p.Add(N(type));
            // « Dans l'équipe » et « est présent » n'ont pas de troisième valeur.
            p.AddRange(type is 4 or 5 && memory[type][1].AsInt() == 0 ? memory[type].Take(2) : memory[type]);
        }
        // Chaque écriture dans la mémoire recopie les paramètres du type actif.
        Ref M(int t, int i) => new(() => i < memory[t].Count ? memory[t][i] : null, v => { while (memory[t].Count <= i) memory[t].Add(N(0)); memory[t][i] = v; Store(); });
        UIElement OnOff(int t, int i) => Form.Combo(M(t, i), [L.T("est activé"), L.T("est désactivé")], 150);

        // Variable : [id, 0 constante | 1 variable, valeur, comparaison]
        UIElement VariableTest()
        {
            var values = RpgFactory.Ints(M(1, 1).Int == 0 ? M(1, 2).Int : 0, M(1, 1).Int == 1 ? M(1, 2).Int : 1);
            void Update() => M(1, 2).Int = values[M(1, 1).Int].AsInt();
            return Form.Stack(Form.Line(Form.Variable(M(1, 0), c, 280), Form.Combo(M(1, 3), CommandSummary.Comparisons, 170)),
                Form.Options(M(1, 1).Int, i => { M(1, 1).Int = i; Update(); }, (L.T("Constante"), Form.Number(Ref.At(values.Elements, 0), -Huge, Huge, 130, Update)), (L.T("Variable"), Form.Variable(Ref.At(values.Elements, 1), c, 280, Update))));
        }
        UIElement ActorTest()
        {
            var host = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            void Refresh() => host.Content = M(4, 1).Int switch
            {
                1 => Form.TextInput(M(4, 2), 220), 2 => Form.Entry(M(4, 2), c.Names.Skills, L.T("compétence"), null, 240), 3 => Form.Entry(M(4, 2), c.Names.Weapons, L.T("arme"), null, 240),
                4 => Form.Entry(M(4, 2), c.Names.Armors, L.T("armure"), null, 240), 5 => Form.Entry(M(4, 2), c.Names.States, L.T("état"), null, 240), _ => null
            };
            Refresh();
            return Form.Stack(Form.Entry(M(4, 0), c.Names.Actors, L.T("acteur"), null, 280), Form.Line(Form.Combo(M(4, 1), [L.T("est dans l'équipe"), L.T("s'appelle"), L.T("connaît la compétence"), L.T("est équipé de l'arme"), L.T("est équipé de l'armure"), L.T("subit l'état")], 220, () =>
            {
                M(4, 2).Value = M(4, 1).Int == 1 ? T("") : N(M(4, 1).Int == 0 ? 0 : 1);
                Refresh();
            }), host));
        }
        UIElement EnemyTest()
        {
            var state = Form.Entry(M(5, 2), c.Names.States, L.T("état"), null, 240);
            state.IsEnabled = M(5, 1).Int == 1;
            return Form.Stack(Form.Combo(M(5, 0), EnemyIndexes(c, false), 280), Form.Line(Form.Combo(M(5, 1), [L.T("est présent"), L.T("subit l'état")], 160, () => state.IsEnabled = M(5, 1).Int == 1), state));
        }

        TabItem Page(string header, params (int Type, string Label, UIElement Editor)[] rows) => new()
        {
            Header = header, Tag = rows,
            Content = new StackPanel { Margin = new Thickness(12), Children = { Rows(rows) } }
        };
        var group = Form.NewGroup();
        var editors = new List<(int Type, UIElement Editor)>();
        Grid Rows((int Type, string Label, UIElement Editor)[] rows)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 140 });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i < rows.Length; i++)
            {
                var (rowType, label, editor) = rows[i];
                grid.RowDefinitions.Add(new RowDefinition { MinHeight = 40 });
                var radio = Form.Radio(label, group, type == rowType, () => { type = rowType; Store(); Enable(); });
                radio.VerticalAlignment = VerticalAlignment.Top;
                radio.Margin = new Thickness(0, 11, 14, 6);
                Grid.SetRow(radio, i);
                grid.Children.Add(radio);
                ((FrameworkElement)editor).Margin = new Thickness(0, 5, 0, 7);
                Grid.SetRow(editor, i);
                Grid.SetColumn(editor, 1);
                grid.Children.Add(editor);
                editors.Add((rowType, editor));
            }
            return grid;
        }
        void Enable() { foreach (var (t, editor) in editors) editor.IsEnabled = t == type; }

        var script = new CodeField(M(12, 0), lineNumbers: false) { Height = 90 };
        var tabs = new TabControl();
        tabs.Items.Add(Page(L.T("Interrupteurs et variables"),
            (0, L.T("Interrupteur"), Form.Line(Form.Switch(M(0, 0), c, 280), OnOff(0, 1))),
            (1, L.T("Variable"), VariableTest()),
            (2, L.T("Interrupteur local"), Form.Line(Letters(M(2, 0)), OnOff(2, 1))),
            (3, L.T("Chronomètre"), Form.Line(Duration(M(3, 0)), Form.Combo(M(3, 1), [L.T("ou plus"), L.T("ou moins")], 120)))));
        tabs.Items.Add(Page(L.T("Acteurs et ennemis"), (4, L.T("Acteur"), ActorTest()), (5, L.T("Ennemi"), EnemyTest()),
            (6, L.T("Personnage"), Form.Line(Form.Combo(M(6, 0), Characters(c), 240), Form.Text(L.T("regarde vers")), Form.Combo(M(6, 1), DirectionChoices, 120)))));
        tabs.Items.Add(Page(L.T("Inventaire"),
            (7, L.T("Argent"), Form.Line(Form.Number(M(7, 0), 0, 9_999_999, 120), Form.Combo(M(7, 1), [L.T("ou plus"), L.T("ou moins")], 120))),
            (8, L.T("Objet"), Form.Entry(M(8, 0), c.Names.Items, L.T("objet"), null, 300)), (9, L.T("Arme"), Form.Entry(M(9, 0), c.Names.Weapons, L.T("arme"), null, 300)), (10, L.T("Armure"), Form.Entry(M(10, 0), c.Names.Armors, L.T("armure"), null, 300))));
        tabs.Items.Add(Page(L.T("Touche et script"),
            (11, L.T("Touche enfoncée"), Form.Combo(M(11, 0), CommandSummary.Buttons.Select(b => new KeyValuePair<int, string>(b.Code, b.Name)), 160)), (12, L.T("Script"), script)));
        tabs.SelectedIndex = type switch { <= 3 => 0, <= 6 => 1, <= 10 => 2, _ => 3 };
        Enable();
        Store();
        var otherwise = new CheckBox { Content = L.T("Prévoir une branche « Sinon »"), IsChecked = s.HasElse };
        otherwise.Click += (_, _) => s.HasElse = otherwise.IsChecked == true;
        return Form.Stack(tabs, otherwise);
    }

    // ---- Déplacements ----
    private static (int Map, int X, int Y)? PickPosition(EditorContext c, int map, int x, int y, bool allMaps)
    {
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        var picker = new MapTilePickerWindow(c, map, x, y, allMaps) { Owner = owner };
        return picker.ShowDialog() == true ? (picker.SelectedMapId, picker.SelectedX, picker.SelectedY) : null;
    }

    private static FrameworkElement Transfer(List<RubyValue> p, EditorContext c)
    {
        Ref mode = Ref.At(p, 0);
        var constants = mode.Int == 0 ? RpgFactory.Ints(p[1].AsInt(), p[2].AsInt(), p[3].AsInt()) : RpgFactory.Ints(Math.Max(1, c.MapId), 0, 0);
        var variables = mode.Int == 1 ? RpgFactory.Ints(p[1].AsInt(), p[2].AsInt(), p[3].AsInt()) : RpgFactory.Ints(1, 1, 1);
        void Store() { var source = mode.Int == 0 ? constants : variables; for (var i = 0; i < 3; i++) p[i + 1] = new RubyFixnum(source[i].AsInt()); }
        var spot = Form.Picker(() => $"{c.Names.Maps.GetValueOrDefault(constants[0].AsInt(), L.F($"Carte {constants[0].AsInt():D3}"))}  ({constants[1].AsInt()}, {constants[2].AsInt()})", _ =>
        {
            if (PickPosition(c, constants[0].AsInt(), constants[1].AsInt(), constants[2].AsInt(), true) is not { } target) return;
            constants.Elements.Clear();
            constants.Elements.AddRange([new RubyFixnum(target.Map), new RubyFixnum(target.X), new RubyFixnum(target.Y)]);
            Store();
        }, 380);
        Store();
        return Form.Stack(
            Form.Group(L.T("Destination"), Form.Options(mode.Int, i => { mode.Int = i; Store(); }, (L.T("Position fixe"), spot),
                (L.T("Variables"), Form.Stack(Form.Line(Form.Text(L.T("Carte")), Form.Variable(Ref.At(variables.Elements, 0), c, 260, Store)), Form.Line(Form.Text("X"), Form.Variable(Ref.At(variables.Elements, 1), c, 200, Store), Form.Text("Y"), Form.Variable(Ref.At(variables.Elements, 2), c, 200, Store)))))),
            Form.Fields(2, Form.Field(L.T("Direction à l'arrivée"), Form.Combo(Ref.At(p, 4), DirectionChoices.Prepend(new(0, L.T("Inchangée"))))), Form.Field(L.T("Fondu"), Form.Combo(Ref.At(p, 5), [L.T("Oui"), L.T("Non")]))));
    }

    private static FrameworkElement MapSettings(List<RubyValue> p, EditorContext c)
    {
        var type = p[0].AsInt();
        RubyValue N(int v) => new RubyFixnum(v);
        List<RubyValue>[] memory = [[new RubyString(""), N(0)], [new RubyString(""), N(0), N(64), N(0), N(200), N(0), N(0)], [new RubyString("")]];
        for (var i = 0; i + 1 < p.Count && i < memory[type].Count; i++) memory[type][i] = p[i + 1];
        void Store() { p.Clear(); p.Add(N(type)); p.AddRange(memory[type]); }
        Ref M(int t, int i) => new(() => memory[t][i], v => { memory[t][i] = v; Store(); });
        Store();
        var host = new ContentControl { Focusable = false };
        void Refresh() => host.Content = type switch
        {
            0 => Form.Field(L.T("Panorama"), Form.Asset(M(0, 0), c, "Panoramas", M(0, 1), 150, width: 380)),
            1 => Form.Columns([1, 1], Form.Field(L.T("Brouillard"), Form.Asset(M(1, 0), c, "Fogs", M(1, 1), 150)),
                Form.Fields(2, Form.Field(L.T("Opacité"), Form.Number(M(1, 2), 0, 255)), Form.Field(L.T("Fusion"), Form.Combo(M(1, 3), CommandSummary.BlendTypes)), Form.Field("Zoom %", Form.Number(M(1, 4), 100, 800)), null, Form.Field(L.T("Défilement X"), Form.Number(M(1, 5), -256, 256)), Form.Field(L.T("Défilement Y"), Form.Number(M(1, 6), -256, 256)))),
            _ => Form.Field(L.T("Fond de combat"), Form.Asset(M(2, 0), c, "Battlebacks", preview: 150, width: 380))
        };
        Refresh();
        var group = Form.NewGroup();
        return Form.Stack(Form.Group(L.T("Élément à changer"), Form.Line(new[] { L.T("Panorama"), L.T("Brouillard"), L.T("Fond de combat") }.Select((l, i) => (UIElement)Form.Radio(l, group, type == i, () => { type = i; Store(); Refresh(); })).ToArray())), host);
    }

    // ---- Boutique ----
    private static FrameworkElement Shop(CommandState s, EditorContext c)
    {
        var goods = s.Goods;
        if (goods.Count == 0) goods.Add((s.P.ElementAtOrDefault(0).AsInt(), s.P.ElementAtOrDefault(1).AsInt(1)));
        var list = new ListBox { Height = 250 };
        var choice = RpgFactory.Ints(goods[0].Kind, goods[0].Id);
        var host = new ContentControl { Focusable = false };
        IReadOnlyDictionary<int, string> Names(int kind) => kind switch { 0 => c.Names.Items, 1 => c.Names.Weapons, _ => c.Names.Armors };
        void RefreshChoice() => host.Content = Form.Entry(Ref.At(choice.Elements, 1), Names(choice[0].AsInt()), L.T("article"), null, 280);
        void Refresh(int select)
        {
            list.Items.Clear();
            foreach (var (kind, id) in goods) list.Items.Add($"{(kind switch { 0 => L.T("Objet"), 1 => L.T("Arme"), _ => L.T("Armure") })} — {Names(kind).GetValueOrDefault(id, $"#{id}")}");
            list.SelectedIndex = Math.Clamp(select, 0, goods.Count - 1);
            s.P[0] = new RubyFixnum(goods[0].Kind);
            s.P[1] = new RubyFixnum(goods[0].Id);
        }
        void Move(int d) { int a = list.SelectedIndex, b = a + d; if (a < 0 || b < 0 || b >= goods.Count) return; (goods[a], goods[b]) = (goods[b], goods[a]); Refresh(b); }
        RefreshChoice();
        Refresh(0);
        return Form.Columns([1, 1],
            Form.Field(L.T("Articles en vente"), Form.Stack(list, Form.Line(Form.Button("▲", () => Move(-1), L.T("Monter")), Form.Button("▼", () => Move(1), L.T("Descendre")),
                Form.Button(L.T("Retirer"), () => { if (goods.Count > 1 && list.SelectedIndex >= 0) { var i = list.SelectedIndex; goods.RemoveAt(i); Refresh(i); } }, L.T("Une boutique garde au moins un article"))))),
            Form.Group(L.T("Ajouter un article"), Form.Stack(Form.Radios(Ref.At(choice.Elements, 0), () => { choice.Elements[1] = new RubyFixnum(1); RefreshChoice(); }, L.T("Objet"), L.T("Arme"), L.T("Armure")), host,
                Form.Button(L.T("Ajouter à la boutique"), () => { var item = (choice[0].AsInt(), choice[1].AsInt()); if (!goods.Contains(item)) goods.Add(item); Refresh(goods.IndexOf(item)); }))));
    }

    // ---- Commande inconnue (script tiers) : champs bruts ----
    private static FrameworkElement Generic(List<RubyValue> p)
    {
        var panel = new StackPanel();
        panel.Children.Add(Form.Muted(L.T("Commande sans formulaire dédié : ses paramètres natifs sont présentés tels quels."), new Thickness(0, 0, 0, 10)));
        for (var i = 0; i < p.Count; i++)
        {
            var r = Ref.At(p, i);
            FrameworkElement editor = p[i] switch
            {
                RubyFixnum => Form.Number(r, int.MinValue, int.MaxValue, 160), RubyString => Form.TextInput(r, lines: 2), RubyBool => Form.Check(L.T("Oui"), r), var other => Form.Muted(L.F($"{other} (conservé sans modification)"))
            };
            var field = Form.Field(L.F($"Paramètre {i + 1}"), editor);
            field.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(field);
        }
        return panel;
    }
}
