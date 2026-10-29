using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

public static class EventCommandRegistry
{
    private static readonly IReadOnlyDictionary<int, EventCommandDefinition> Definitions =
        new Dictionary<int, EventCommandDefinition>
        {
            [101] = new(101, "Message", "Messages",
                () => new EventCommandEdit { Code = 101, Parameters = [new RubyString(""), new RubyFixnum(0), new RubyFixnum(0), new RubyFixnum(2)] },
                c => c.MessageText is not null || c.Parameters.Count == 4 ? null : "La commande Message attend ses quatre paramètres d’en-tête RMXP."),
            [102] = new(102, "Choix", "Messages",
                () => new EventCommandEdit { Code = 102, Parameters = EventCommandParameterJson.Deserialize("""[["Choix 1","Choix 2"],0]""") },
                ValidateChoices),
            [103] = Command(103, "Saisie de nombre", "Messages", "[1,1]"),
            [104] = Command(104, "Options de texte", "Messages", "[0,0]"),
            [105] = Command(105, "Entrée de touche", "Messages", "[1,0]"),
            [106] = new(106, "Attendre", "Flux", () => new EventCommandEdit { Code = 106, Parameters = [new RubyFixnum(20)] }, ValidateWait),
            [108] = Text(108, "Commentaire", "Messages", ""),
            [111] = Command(111, "Condition", "Flux", "[0,1,0]"),
            [112] = Command(112, "Boucle", "Flux", "[]"),
            [113] = Command(113, "Sortir de la boucle", "Flux", "[]"),
            [115] = Command(115, "Arrêter l'événement", "Flux", "[]"),
            [116] = Command(116, "Effacer l'événement", "Flux", "[]"),
            [117] = Command(117, "Appeler un événement commun", "Flux", "[1]"),
            [118] = Command(118, "Étiquette", "Flux", """["Nouvelle étiquette"]"""),
            [119] = Command(119, "Aller à l'étiquette", "Flux", """["Nouvelle étiquette"]"""),
            [121] = new(121, "Interrupteurs", "Données", () => new EventCommandEdit { Code = 121, Parameters = [new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0)] }, ValidateSwitch),
            [122] = new(122, "Variables", "Données", () => new EventCommandEdit { Code = 122, Parameters = [new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0), new RubyFixnum(0), new RubyFixnum(0)] }, ValidateVariable),
            [123] = new(123, "Interrupteur local", "Données", () => new EventCommandEdit { Code = 123, Parameters = [new RubyString("A"), new RubyFixnum(0)] }, ValidateSelfSwitch),
            [124] = Command(124, "Chronomètre", "Données", "[0,0,0]"),
            [125] = Command(125, "Argent", "Données", "[0,0,0,0]"),
            [126] = Command(126, "Objets", "Données", "[1,0,1,0]"),
            [127] = Command(127, "Armes", "Données", "[1,0,1,0]"),
            [128] = Command(128, "Armures", "Données", "[1,0,1,0]"),
            [129] = Command(129, "Membre d'équipe", "Données", "[0,1,0]"),
            [131] = Command(131, "Changer le skin", "Données", """[""]"""),
            [132] = AudioCommand(132, "BGM de combat", "Données"),
            [133] = AudioCommand(133, "ME de victoire", "Données"),
            [134] = Command(134, "Accès sauvegarde", "Données", "[0]"),
            [135] = Command(135, "Accès menu", "Données", "[0]"),
            [136] = Command(136, "Rencontres", "Données", "[0]"),
            [201] = Command(201, "Téléportation", "Déplacement", "[0,0,0,0,0,0,0]"),
            [202] = Command(202, "Position d'événement", "Déplacement", "[0,0,0,0,0]"),
            [203] = Command(203, "Défilement de carte", "Déplacement", "[2,0,0,0,0]"),
            [204] = Command(204, "Options de carte", "Déplacement", "[0,0]"),
            [205] = Command(205, "Brouillard", "Déplacement", "[0,0,0,0,0,0]"),
            [206] = Command(206, "Teinte du brouillard", "Déplacement", "[0,0]"),
            [207] = Command(207, "Animation", "Déplacement", "[0,1,0]"),
            [208] = Command(208, "Transparence", "Déplacement", "[0]"),
            [209] = Command(209, "Déplacement", "Déplacement", """[0,{"$object":"RPG::MoveRoute","members":{"@repeat":false,"@skippable":false,"@list":[{"$object":"RPG::MoveCommand","members":{"@code":0,"@parameters":[]}}]}}]"""),
            [210] = Command(210, "Attendre la fin des déplacements", "Déplacement", "[]"),
            [221] = Command(221, "Fondu écran", "Écran", "[]"),
            [222] = Command(222, "Fin du fondu", "Écran", "[]"),
            [223] = Command(223, "Teinte écran", "Écran", "[0,[0,0,0,0],0]"),
            [224] = Command(224, "Flash écran", "Écran", "[[255,255,255,255],0,0]"),
            [225] = Command(225, "Secouer écran", "Écran", "[5,5,20,0]"),
            [231] = Command(231, "Afficher une image", "Écran", """[1,"",0,0,0,0,100,100,255,0]"""),
            [232] = Command(232, "Déplacer une image", "Écran", """[1,0,0,0,0,0,100,100,255,0,0]"""),
            [233] = Command(233, "Tourner une image", "Écran", "[1,0]"),
            [234] = Command(234, "Teinte d'image", "Écran", "[1,[0,0,0,0],0,0]"),
            [235] = Command(235, "Effacer une image", "Écran", "[1]"),
            [236] = Command(236, "Météo", "Écran", "[0,0,0]"),
            [241] = AudioCommand(241, "Lire BGM", "Audio"),
            [242] = Command(242, "Fondu BGM", "Audio", "[1]"),
            [245] = AudioCommand(245, "Lire BGS", "Audio"),
            [246] = Command(246, "Fondu BGS", "Audio", "[1]"),
            [247] = Command(247, "Mémoriser BGM/BGS", "Audio", "[]"),
            [248] = Command(248, "Restaurer BGM/BGS", "Audio", "[]"),
            [249] = AudioCommand(249, "Lire ME", "Audio"),
            [250] = AudioCommand(250, "Lire SE", "Audio"),
            [251] = Command(251, "Arrêter SE", "Audio", "[]"),
            [301] = Command(301, "Combat", "Combat", "[0,1,false,false]"),
            [302] = Command(302, "Boutique", "Données", "[1,0,1,0]"),
            [303] = Command(303, "Saisie du nom", "Messages", "[1,0,0]"),
            [311] = Command(311, "Modifier les PV", "Acteurs", "[0,1,0,0,0]"),
            [312] = Command(312, "Modifier les PM", "Acteurs", "[0,1,0,0,0]"),
            [313] = Command(313, "Modifier les états", "Acteurs", "[0,1,0,1,0]"),
            [314] = Command(314, "Récupération totale", "Acteurs", "[0]"),
            [315] = Command(315, "Modifier l'expérience", "Acteurs", "[0,1,0,0,0]"),
            [316] = Command(316, "Modifier le niveau", "Acteurs", "[0,1,0,0,0]"),
            [317] = Command(317, "Modifier les caractéristiques", "Acteurs", "[0,1,0,1,0]"),
            [318] = Command(318, "Modifier les compétences", "Acteurs", "[0,1,0,1]"),
            [319] = Command(319, "Modifier l'équipement", "Acteurs", "[0,0,1]"),
            [320] = Command(320, "Modifier le nom", "Acteurs", """[0,"Nom"]"""),
            [321] = Command(321, "Modifier la classe", "Acteurs", "[0,1,0]"),
            [322] = Command(322, "Modifier l'apparence", "Acteurs", """[0,"",0,"",0]"""),
            [331] = Command(331, "Modifier les PV ennemis", "Combat", "[0,0,0,0]"),
            [332] = Command(332, "Modifier les PM ennemis", "Combat", "[0,0,0,0]"),
            [333] = Command(333, "Modifier les états ennemis", "Combat", "[0,0,1,0]"),
            [334] = Command(334, "Récupérer les ennemis", "Combat", "[0]"),
            [335] = Command(335, "Faire apparaître un ennemi", "Combat", "[0]"),
            [336] = Command(336, "Transformer un ennemi", "Combat", "[0,1]"),
            [337] = Command(337, "Animation de combat", "Combat", "[0,1,0]"),
            [338] = Command(338, "Dégâts ennemis", "Combat", "[0,0,0]"),
            [339] = Command(339, "Forcer une action", "Combat", "[0,0,0,0]"),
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
        if (command.Code < 0 || command.Code > 999 || command.Indent < 0) return "Code ou indentation de commande invalide.";
        return TryGet(command.Code, out var definition) ? definition.Validate(command) : null;
    }

    private static EventCommandDefinition Command(int code, string name, string category, string parameters) =>
        new(code, name, category,
            () => new EventCommandEdit { Code = code, Parameters = EventCommandParameterJson.Deserialize(parameters) },
            _ => null);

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
                : "La commande audio attend un RPG::AudioFile avec un nom, un volume entre 0 et 100 et un tempo entre 50 et 150.");

    private static EventCommandDefinition Text(int code, string name, string category, string text) =>
        new(code, name, category, () => new EventCommandEdit { Code = code, Parameters = [new RubyString(text)] }, c =>
            c.Parameters.Count == 1 && c.Parameters[0] is RubyString ? null : "Cette commande attend un texte.");
    private static string? ValidateWait(EventCommandEdit command) =>
        command.Parameters.Count > 0 && command.Parameters[0] is RubyFixnum { Value: >= 1 and <= 999 }
            ? null
            : "La durée d’attente doit être comprise entre 1 et 999 frames.";
    private static string? ValidateSwitch(EventCommandEdit command) =>
        command.Parameters.Count == 3 && command.Parameters[0] is RubyFixnum { Value: > 0 } first && command.Parameters[1] is RubyFixnum { Value: > 0 } last && first.Value <= last.Value && command.Parameters[2] is RubyFixnum { Value: 0 or 1 }
            ? null : "Les interrupteurs attendent début, fin (>= 1) et état (0 ou 1).";
    private static string? ValidateVariable(EventCommandEdit command)
    {
        if (command.Parameters.Count < 5 ||
            command.Parameters[0] is not RubyFixnum { Value: >= 1 and <= 5000 } first ||
            command.Parameters[1] is not RubyFixnum { Value: >= 1 and <= 5000 } last ||
            first.Value > last.Value ||
            command.Parameters[2] is not RubyFixnum { Value: >= 0 and <= 5 } ||
            command.Parameters[3] is not RubyFixnum { Value: >= 0 and <= 7 } operandType)
            return "La commande Variables attend une plage RMXP valide, une opération et un type d’opérande connus.";

        var operand = command.Parameters[4];
        var secondOperand = command.Parameters.ElementAtOrDefault(5);
        var validOperand = (int)operandType.Value switch
        {
            0 => operand is RubyFixnum,
            1 => operand is RubyFixnum { Value: >= 1 and <= 5000 },
            2 => IsOrderedIntegerPair(operand, secondOperand),
            3 => operand is RubyFixnum { Value: > 0 },
            4 => IsIntegerPair(operand, secondOperand, 1, 9),
            5 => IsIntegerPair(operand, secondOperand, 0, 7),
            6 => IsCharacterOperand(operand, secondOperand),
            7 => operand is RubyFixnum { Value: >= 0 and <= 6 },
            _ => false
        };
        return validOperand ? null : "L’opérande ne correspond pas au type sélectionné ou contient une valeur hors limites.";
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
            ? null : "L'interrupteur local doit être A, B, C ou D avec un état 0 ou 1.";
    private static string? ValidateChoices(EventCommandEdit command)
    {
        if (command.Parameters.Count < 2 ||
            command.Parameters[0] is not RubyArray { Count: >= 1 and <= 4 } choices ||
            choices.Elements.Any(choice => choice is not RubyString text || string.IsNullOrWhiteSpace(text.Text)))
            return "La commande Choix attend entre une et quatre options non vides.";

        if (command.Parameters[1] is not RubyFixnum { Value: >= 0 and <= 5 } cancelType ||
            cancelType.Value is >= 1 and <= 4 && cancelType.Value > choices.Count)
            return "Le comportement d’annulation doit être Interdire, Autre ou pointer vers un choix existant.";

        return null;
    }
}
