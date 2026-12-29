using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

public static class EventCommandRegistry
{
    private static readonly IReadOnlyDictionary<int, EventCommandDefinition> Definitions =
        new Dictionary<int, EventCommandDefinition>
        {
            [101] = Text(101, "Message", "Messages", ""),
            [102] = new(102, "Choix", "Messages",
                () => new EventCommandEdit { Code = 102, Parameters = [new RubyArray { Elements = { new RubyString(L.T("Choix 1")), new RubyString(L.T("Choix 2")) } }, new RubyFixnum(0)] },
                ValidateChoices),
            [103] = Command(103, "Saisie de nombre", "Messages", "[1,1]", c => Range(c, 1, 1, 8, "Le nombre de chiffres")),
            [104] = Command(104, "Options de texte", "Messages", "[2,0]"),
            [105] = Command(105, "Entrée de touche", "Messages", "[1]"),
            [106] = new(106, "Attendre", "Flux", () => new EventCommandEdit { Code = 106, Parameters = [new RubyFixnum(20)] }, ValidateWait),
            [108] = Text(108, "Commentaire", "Messages", ""),
            [111] = Command(111, "Condition", "Flux", "[0,1,0]"),
            [112] = Command(112, "Boucle", "Flux", "[]"),
            [113] = Command(113, "Sortir de la boucle", "Flux", "[]"),
            [115] = Command(115, "Arrêter l'événement", "Flux", "[]"),
            [116] = Command(116, "Effacer l'événement", "Flux", "[]"),
            [117] = Command(117, "Appeler un événement commun", "Flux", "[1]"),
            [118] = Native(118, "Étiquette", "Flux", () => [new RubyString(L.T("Nouvelle étiquette"))]),
            [119] = Native(119, "Aller à l'étiquette", "Flux", () => [new RubyString(L.T("Nouvelle étiquette"))]),
            [121] = new(121, "Interrupteurs", "Données", () => new EventCommandEdit { Code = 121, Parameters = [new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0)] }, ValidateSwitch),
            [122] = new(122, "Variables", "Données", () => new EventCommandEdit { Code = 122, Parameters = [new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0), new RubyFixnum(0), new RubyFixnum(0)] }, ValidateVariable),
            [123] = new(123, "Interrupteur local", "Données", () => new EventCommandEdit { Code = 123, Parameters = [new RubyString("A"), new RubyFixnum(0)] }, ValidateSelfSwitch),
            [124] = Command(124, "Chronomètre", "Données", "[0,60]"),
            [125] = Command(125, "Argent", "Données", "[0,0,1]", c => Count(c, 3)),
            [126] = Command(126, "Objets", "Données", "[1,0,0,1]", c => Count(c, 4)),
            [127] = Command(127, "Armes", "Données", "[1,0,0,1]", c => Count(c, 4)),
            [128] = Command(128, "Armures", "Données", "[1,0,0,1]", c => Count(c, 4)),
            [129] = Command(129, "Membre d'équipe", "Données", "[1,0,1]"),
            [131] = Command(131, "Changer le skin", "Données", """[""]"""),
            [132] = AudioCommand(132, "BGM de combat", "Données"),
            [133] = AudioCommand(133, "ME de victoire", "Données"),
            [134] = Command(134, "Accès sauvegarde", "Données", "[0]"),
            [135] = Command(135, "Accès menu", "Données", "[0]"),
            [136] = Command(136, "Rencontres", "Données", "[0]"),
            [201] = Command(201, "Téléportation", "Déplacement", "[0,1,0,0,0,0]", c => Count(c, 6)),
            [202] = Command(202, "Position d'événement", "Déplacement", "[0,0,0,0,0]"),
            [203] = Command(203, "Défilement de carte", "Déplacement", "[2,1,4]"),
            [204] = Command(204, "Options de carte", "Déplacement", """[0,"",0]"""),
            [205] = Native(205, "Teinte du brouillard", "Déplacement", () => [RpgFactory.Tone(0, 0, 0, 0), RpgFactory.N(20)]),
            [206] = Command(206, "Opacité du brouillard", "Déplacement", "[64,20]"),
            [207] = Command(207, "Animation", "Déplacement", "[0,1]"),
            [208] = Command(208, "Transparence", "Déplacement", "[0]"),
            [209] = Native(209, "Déplacement", "Déplacement", () => [RpgFactory.N(0), RpgFactory.MoveRoute(repeat: false)]),
            [210] = Command(210, "Attendre la fin des déplacements", "Déplacement", "[]"),
            [221] = Command(221, "Préparer une transition", "Écran", "[]"),
            [222] = Command(222, "Exécuter une transition", "Écran", """[""]"""),
            [223] = Native(223, "Teinte écran", "Écran", () => [RpgFactory.Tone(0, 0, 0, 0), RpgFactory.N(20)]),
            [224] = Native(224, "Flash écran", "Écran", () => [RpgFactory.Color(255, 255, 255, 255), RpgFactory.N(20)]),
            [225] = Command(225, "Secouer écran", "Écran", "[5,5,20]"),
            [231] = Command(231, "Afficher une image", "Écran", """[1,"",0,0,0,0,100,100,255,0]"""),
            [232] = Command(232, "Déplacer une image", "Écran", "[1,20,0,0,0,0,100,100,255,0]", c => Count(c, 10)),
            [233] = Command(233, "Tourner une image", "Écran", "[1,5]"),
            [234] = Native(234, "Teinte d'image", "Écran", () => [RpgFactory.N(1), RpgFactory.Tone(0, 0, 0, 0), RpgFactory.N(20)]),
            [235] = Command(235, "Effacer une image", "Écran", "[1]"),
            [236] = Command(236, "Météo", "Écran", "[0,5,20]"),
            [241] = AudioCommand(241, "Lire BGM", "Audio"),
            [242] = Command(242, "Fondu BGM", "Audio", "[1]"),
            [245] = AudioCommand(245, "Lire BGS", "Audio"),
            [246] = Command(246, "Fondu BGS", "Audio", "[1]"),
            [247] = Command(247, "Mémoriser BGM/BGS", "Audio", "[]"),
            [248] = Command(248, "Restaurer BGM/BGS", "Audio", "[]"),
            [249] = AudioCommand(249, "Lire ME", "Audio"),
            [250] = AudioCommand(250, "Lire SE", "Audio"),
            [251] = Command(251, "Arrêter SE", "Audio", "[]"),
            [301] = Command(301, "Combat", "Combat", "[1,false,false]", c => Count(c, 3)),
            [302] = Command(302, "Boutique", "Données", "[0,1]"),
            [303] = Command(303, "Saisie du nom", "Messages", "[1,8]"),
            [311] = Command(311, "Modifier les PV", "Acteurs", "[0,0,0,1,false]", c => Count(c, 5)),
            [312] = Command(312, "Modifier les PM", "Acteurs", "[0,0,0,1]", c => Count(c, 4)),
            [313] = Command(313, "Modifier les états", "Acteurs", "[0,0,1]"),
            [314] = Command(314, "Récupération totale", "Acteurs", "[0]"),
            [315] = Command(315, "Modifier l'expérience", "Acteurs", "[0,0,0,1]", c => Count(c, 4)),
            [316] = Command(316, "Modifier le niveau", "Acteurs", "[0,0,0,1]", c => Count(c, 4)),
            [317] = Command(317, "Modifier les caractéristiques", "Acteurs", "[1,0,0,0,1]", c => Count(c, 5)),
            [318] = Command(318, "Modifier les compétences", "Acteurs", "[1,0,1]"),
            [319] = Command(319, "Modifier l'équipement", "Acteurs", "[1,0,0]"),
            [320] = Command(320, "Modifier le nom", "Acteurs", """[1,""]"""),
            [321] = Command(321, "Modifier la classe", "Acteurs", "[1,1]"),
            [322] = Command(322, "Modifier l'apparence", "Acteurs", """[1,"",0,"",0]"""),
            [331] = Command(331, "Modifier les PV ennemis", "Combat", "[-1,0,0,1,false]", c => Count(c, 5)),
            [332] = Command(332, "Modifier les PM ennemis", "Combat", "[-1,0,0,1]", c => Count(c, 4)),
            [333] = Command(333, "Modifier les états ennemis", "Combat", "[-1,0,1]"),
            [334] = Command(334, "Récupérer les ennemis", "Combat", "[-1]"),
            [335] = Command(335, "Faire apparaître un ennemi", "Combat", "[0]"),
            [336] = Command(336, "Transformer un ennemi", "Combat", "[0,1]"),
            [337] = Command(337, "Animation de combat", "Combat", "[0,0,1]"),
            [338] = Command(338, "Infliger des dégâts", "Combat", "[0,0,0,1]", c => Count(c, 4)),
            [339] = Command(339, "Forcer une action", "Combat", "[0,0,0,0,-1,0]", c => Count(c, 6)),
            [340] = Command(340, "Fin du combat", "Combat", "[]"),
            [351] = Command(351, "Menu principal", "Flux", "[]"),
            [352] = Command(352, "Menu sauvegarde", "Flux", "[]"),
            [353] = Command(353, "Game Over", "Flux", "[]"),
            [354] = Command(354, "Écran titre", "Flux", "[]"),
            [355] = Text(355, "Script Ruby", "Script", "")
        };

    public static IEnumerable<EventCommandDefinition> Supported => Definitions.Values.OrderBy(d => d.Category).ThenBy(d => d.Name);
    public static bool TryGet(int code, out EventCommandDefinition definition) => Definitions.TryGetValue(code, out definition!);
    public static EventCommandEdit CreateDefault(int code) => TryGet(code, out var definition)
        ? definition.CreateDefault() : new EventCommandEdit { Code = code };
    public static string? Validate(EventCommandEdit command)
    {
        if (command.Code < 0 || command.Code > 999 || command.Indent < 0) return L.T("Code ou indentation de commande invalide.");
        return TryGet(command.Code, out var definition) ? definition.Validate(command) : null;
    }

    private static EventCommandDefinition Native(int code, string name, string category, Func<RubyValue[]> parameters) =>
        new(code, name, category, () => new EventCommandEdit { Code = code, Parameters = parameters() }, _ => null);
    private static string? Count(EventCommandEdit command, int expected) =>
        command.Parameters.Count == expected ? null : L.F($"Cette commande attend {expected} paramètres natifs ({command.Parameters.Count} reçus).");
    private static string? Range(EventCommandEdit command, int index, int minimum, int maximum, string label) =>
        command.Parameters.ElementAtOrDefault(index) is RubyFixnum n && n.Value >= minimum && n.Value <= maximum
            ? null : L.F($"{L.T(label)} doit être compris entre {minimum} et {maximum}.");

    private static EventCommandDefinition Command(int code, string name, string category, string parameters, Func<EventCommandEdit, string?>? validate = null) =>
        new(code, name, category,
            () => new EventCommandEdit { Code = code, Parameters = EventCommandParameterJson.Deserialize(parameters) },
            validate ?? (_ => null));

    private static EventCommandDefinition AudioCommand(int code, string name, string category) =>
        new(code, name, category,
            () =>
            {
                var audio = new RubyObject("RPG::AudioFile");
                audio.InstanceVariables["@name"] = new RubyString(string.Empty);
                audio.InstanceVariables["@volume"] = new RubyFixnum(100);
                audio.InstanceVariables["@pitch"] = new RubyFixnum(100);
                return new EventCommandEdit { Code = code, Parameters = [audio] };
            },
            command => command.Parameters.Count == 1 &&
                       command.Parameters[0] is RubyObject { ClassName: "RPG::AudioFile" } audio &&
                       audio.GetInstanceVariable<RubyString>("name") is not null &&
                       audio.GetInstanceVariable<RubyFixnum>("volume") is { Value: >= 0 and <= 100 } &&
                       audio.GetInstanceVariable<RubyFixnum>("pitch") is { Value: >= 50 and <= 150 }
                ? null
                : L.T("La commande audio attend un RPG::AudioFile avec un nom, un volume entre 0 et 100 et un tempo entre 50 et 150."));

    private static EventCommandDefinition Text(int code, string name, string category, string text) =>
        new(code, name, category, () => new EventCommandEdit { Code = code, Parameters = [new RubyString(text)] }, c =>
            c.Parameters.Count == 1 && c.Parameters[0] is RubyString ? null : L.T("Cette commande attend un texte."));
    private static string? ValidateWait(EventCommandEdit command) =>
        command.Parameters.Count > 0 && command.Parameters[0] is RubyFixnum { Value: >= 1 and <= 999 }
            ? null
            : L.T("La durée d’attente doit être comprise entre 1 et 999 frames.");
    private static string? ValidateSwitch(EventCommandEdit command) =>
        command.Parameters.Count == 3 && command.Parameters[0] is RubyFixnum { Value: > 0 } first && command.Parameters[1] is RubyFixnum { Value: > 0 } last && first.Value <= last.Value && command.Parameters[2] is RubyFixnum { Value: 0 or 1 }
            ? null : L.T("Les interrupteurs attendent début, fin (>= 1) et état (0 ou 1).");
    private static string? ValidateVariable(EventCommandEdit command)
    {
        if (command.Parameters.Count < 5 ||
            command.Parameters[0] is not RubyFixnum { Value: >= 1 and <= 9999 } first ||
            command.Parameters[1] is not RubyFixnum { Value: >= 1 and <= 9999 } last ||
            first.Value > last.Value ||
            command.Parameters[2] is not RubyFixnum { Value: >= 0 and <= 5 } ||
            command.Parameters[3] is not RubyFixnum { Value: >= 0 and <= 7 } operandType)
            return L.T("La commande Variables attend une plage RMXP valide, une opération et un type d’opérande connus.");

        var operand = command.Parameters[4];
        var secondOperand = command.Parameters.ElementAtOrDefault(5);
        var validOperand = (int)operandType.Value switch
        {
            0 => operand is RubyFixnum,
            1 => operand is RubyFixnum { Value: >= 1 and <= 9999 },
            2 => IsOrderedIntegerPair(operand, secondOperand),
            3 => operand is RubyFixnum { Value: > 0 },
            4 => IsIntegerPair(operand, secondOperand, 1, 13),
            5 => IsIntegerPair(operand, secondOperand, 0, 11),
            6 => IsCharacterOperand(operand, secondOperand),
            7 => operand is RubyFixnum { Value: >= 0 and <= 6 },
            _ => false
        };
        return validOperand ? null : L.T("L’opérande ne correspond pas au type sélectionné ou contient une valeur hors limites.");
    }

    private static bool IsOrderedIntegerPair(RubyValue firstValue, RubyValue? secondValue) =>
        firstValue is RubyFixnum lower &&
        secondValue is RubyFixnum upper &&
        lower.Value <= upper.Value;

    private static bool IsIntegerPair(RubyValue firstValue, RubyValue? secondValue, long minimumFirst, long maximumSecond) =>
        firstValue is RubyFixnum first &&
        first.Value >= minimumFirst &&
        secondValue is RubyFixnum second &&
        second.Value >= 0 &&
        second.Value <= maximumSecond;

    private static bool IsCharacterOperand(RubyValue firstValue, RubyValue? secondValue) =>
        firstValue is RubyFixnum { Value: >= -1 } &&
        secondValue is RubyFixnum { Value: >= 0 and <= 5 };
    private static string? ValidateSelfSwitch(EventCommandEdit command) =>
        command.Parameters.Count == 2 && command.Parameters[0] is RubyString { Text: "A" or "B" or "C" or "D" } && command.Parameters[1] is RubyFixnum { Value: 0 or 1 }
            ? null : L.T("L'interrupteur local doit être A, B, C ou D avec un état 0 ou 1.");
    private static string? ValidateChoices(EventCommandEdit command)
    {
        if (command.Parameters.Count < 2 ||
            command.Parameters[0] is not RubyArray { Count: >= 1 and <= 4 } choices ||
            choices.Elements.Any(choice => choice is not RubyString text || string.IsNullOrWhiteSpace(text.Text)))
            return L.T("La commande Choix attend entre une et quatre options non vides.");

        if (command.Parameters[1] is not RubyFixnum { Value: >= 0 and <= 5 } cancelType ||
            cancelType.Value is >= 1 and <= 4 && cancelType.Value > choices.Count)
            return L.T("Le comportement d’annulation doit être Interdire, Autre ou pointer vers un choix existant.");

        return null;
    }
}
