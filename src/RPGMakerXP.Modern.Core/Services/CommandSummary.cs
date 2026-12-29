using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Résumé lisible d'une commande, fondé sur la disposition native des paramètres (Interpreter 1 à 7 de RGSS).</summary>
public static class CommandSummary
{
    private static readonly ProjectDatabaseNames NoNames = new();

    public static string[] Directions => [L.T("Bas"), L.T("Gauche"), L.T("Droite"), L.T("Haut")];
    public static string[] Comparisons => [L.T("est égal à"), "≥", "≤", ">", "<", L.T("est différent de")];
    public static string[] ActorParameters => [L.T("Niveau"), L.T("Expérience"), L.T("PV"), L.T("PM"), L.T("PV max"), L.T("PM max"), L.T("Force"), L.T("Dextérité"), L.T("Agilité"), L.T("Intelligence"), L.T("Attaque"), L.T("Défense physique"), L.T("Défense magique"), L.T("Esquive")];
    public static string[] EnemyParameters => [L.T("PV"), L.T("PM"), L.T("PV max"), L.T("PM max"), L.T("Force"), L.T("Dextérité"), L.T("Agilité"), L.T("Intelligence"), L.T("Attaque"), L.T("Défense physique"), L.T("Défense magique"), L.T("Esquive")];
    public static string[] CharacterParameters => [L.T("Coordonnée X"), L.T("Coordonnée Y"), L.T("Direction"), L.T("Coordonnée écran X"), L.T("Coordonnée écran Y"), L.T("Tag de terrain")];
    public static string[] OtherValues => [L.T("ID de la carte"), L.T("Nombre d'alliés"), L.T("Argent"), L.T("Pas"), L.T("Temps de jeu"), L.T("Chronomètre"), L.T("Nombre de sauvegardes")];
    public static string[] BaseParameters => [L.T("PV max"), L.T("PM max"), L.T("Force"), L.T("Dextérité"), L.T("Agilité"), L.T("Intelligence")];
    public static string[] EquipSlots => [L.T("Arme"), L.T("Bouclier"), L.T("Casque"), L.T("Armure"), L.T("Accessoire")];
    public static string[] BasicActions => [L.T("Attaquer"), L.T("Se défendre"), L.T("Fuir"), L.T("Ne rien faire")];
    public static string[] BlendTypes => [L.T("Normal"), L.T("Addition"), L.T("Soustraction")];
    public static string[] Weathers => [L.T("Aucune"), L.T("Pluie"), L.T("Tempête"), L.T("Neige")];
    public static (int Code, string Name)[] Buttons =>
        [(2, L.T("Bas")), (4, L.T("Gauche")), (6, L.T("Droite")), (8, L.T("Haut")), (11, "A"), (12, "B"), (13, "C"), (14, "X"), (15, "Y"), (16, "Z"), (17, "L"), (18, "R")];

    public static string Direction(int d) => d switch { 2 => L.T("Bas"), 4 => L.T("Gauche"), 6 => L.T("Droite"), 8 => L.T("Haut"), _ => L.T("Inchangée") };
    public static string Character(int id) => id switch { -1 => L.T("Héros"), 0 => L.T("Cet événement"), _ => L.F($"Événement #{id}") };
    private static string At(string[] values, int index) => index >= 0 && index < values.Length ? values[index] : $"#{index}";
    private static string OnOff(int value) => value == 0 ? L.T("Activé") : L.T("Désactivé");

    public static string Audio(RubyValue? value) => value is RubyObject audio
        ? string.IsNullOrEmpty(audio.Str("name")) ? L.T("(aucun)") : L.F($"« {audio.Str("name")} » · volume {audio.Int("volume", 100)} · tonalité {audio.Int("pitch", 100)}")
        : string.Empty;

    public static string? Describe(int code, RubyArray p, ProjectDatabaseNames? databaseNames)
    {
        var n = databaseNames ?? NoNames;
        if (p.Count == 0) return string.Empty;
        int I(int i) => p.Elements.ElementAtOrDefault(i).AsInt();
        string T(int i) => p.Elements.ElementAtOrDefault(i).AsText();
        RubyValue? V(int i) => p.Elements.ElementAtOrDefault(i);
        string Var(int id) => n.FormatVariable(id);
        string Name(IReadOnlyDictionary<int, string> source, int id, string kind) => ProjectDatabaseNames.Format(source, id, kind);
        string Actor(int id) => id == 0 ? L.T("Toute l'équipe") : Name(n.Actors, id, L.T("Acteur"));
        string Enemy(int id) => id == -1 ? L.T("Tout le groupe ennemi") : L.F($"Ennemi n°{id + 1}");
        // [opération, type d'opérande, opérande]
        string Amount(int i) => (I(i) == 0 ? "+ " : "− ") + (I(i + 1) == 0 ? I(i + 2).ToString() : Var(I(i + 2)));
        string Coordinates(int mode, int x, int y) => I(mode) == 0 ? $"({I(x)}, {I(y)})" : $"({Var(I(x))}, {Var(I(y))})";
        string Frames(int i) => L.F($"{I(i)} frame(s)");
        string Tone(int i) => V(i) is RubyUserDefined d && RgssTone.FromBytes(d.Data) is var t ? $"({t.Red:0}, {t.Green:0}, {t.Blue:0}, {t.Gray:0})" : "";
        string Color(int i) => V(i) is RubyUserDefined d && RgssColor.FromBytes(d.Data) is var c ? $"({c.Red:0}, {c.Green:0}, {c.Blue:0}, {c.Alpha:0})" : "";
        string Good(int kind, int id) => kind switch { 0 => Name(n.Items, id, L.T("Objet")), 1 => Name(n.Weapons, id, L.T("Arme")), _ => Name(n.Armors, id, L.T("Armure")) };
        string Battler() => I(0) == 0 ? Enemy(I(1)) : I(1) == -1 ? L.T("Toute l'équipe") : L.F($"Allié n°{I(1) + 1}");

        return code switch
        {
            102 => $"{string.Join(", ", (V(0) as RubyArray)?.Elements.Select(e => e.AsText()) ?? [])}{I(1) switch { 0 => L.T(" · annulation interdite"), 5 => L.T(" · annulation : branche dédiée"), var c => L.F($" · annulation : choix {c}") }}",
            402 => T(1),
            103 => L.F($"{Var(I(0))}, {I(1)} chiffre(s)"),
            104 => L.F($"{At([L.T("Haut", "position"), L.T("Milieu"), L.T("Bas", "position")], I(0))}, fenêtre {(I(1) == 0 ? L.T("affichée") : L.T("masquée"))}"),
            105 => Var(I(0)),
            106 => Frames(0),
            111 => Condition(),
            117 => Name(n.CommonEvents, I(0), L.T("Événement commun")),
            123 => $"{T(0)} : {OnOff(I(1))}",
            124 => I(0) == 0 ? L.F($"Démarrer ({I(1) / 60} min {I(1) % 60} s)") : L.T("Arrêter"),
            125 => Amount(0),
            126 => $"{Name(n.Items, I(0), L.T("Objet"))} {Amount(1)}",
            127 => $"{Name(n.Weapons, I(0), L.T("Arme"))} {Amount(1)}",
            128 => $"{Name(n.Armors, I(0), L.T("Armure"))} {Amount(1)}",
            129 => $"{(I(1) == 0 ? L.T("Ajouter") : L.T("Retirer"))} {Actor(I(0))}{(I(1) == 0 && I(2) == 1 ? L.T(" (réinitialisé)") : "")}",
            134 or 135 or 136 => I(0) == 0 ? L.T("Interdit") : L.T("Autorisé"),
            201 => (I(0) == 0 ? $"{Name(n.Maps, I(1), L.T("Carte"))} ({I(2)}, {I(3)})" : L.F($"Variables {Var(I(1))}, {Var(I(2))}, {Var(I(3))}")) +
                   (I(4) == 0 ? "" : $", {Direction(I(4))}") + (I(5) == 0 ? "" : L.T(", sans fondu")),
            202 => $"{Character(I(0))} → {(I(1) == 2 ? L.F($"échange avec {Character(I(2))}") : Coordinates(1, 2, 3))}{(I(4) == 0 ? "" : $", {Direction(I(4))}")}",
            203 => L.F($"{Direction(I(0))}, {I(1)} case(s), vitesse {I(2)}"),
            204 => I(0) switch
            {
                0 => L.F($"Panorama « {T(1)} », teinte {I(2)}"),
                1 => L.F($"Brouillard « {T(1)} », teinte {I(2)}, opacité {I(3)}, {At(BlendTypes, I(4))}, zoom {I(5)}, défilement ({I(6)}, {I(7)})"),
                _ => L.F($"Fond de combat « {T(1)} »")
            },
            205 or 223 => $"{Tone(0)}, {Frames(1)}",
            206 => $"{I(0)}, {Frames(1)}",
            207 => $"{Character(I(0))}, {Name(n.Animations, I(1), L.T("Animation"))}",
            208 => I(0) == 0 ? L.T("Héros transparent") : L.T("Héros visible"),
            222 => T(0).Length == 0 ? L.T("(fondu standard)") : $"« {T(0)} »",
            224 => $"{Color(0)}, {Frames(1)}",
            225 when p.Count >= 3 => L.F($"puissance {I(0)}, vitesse {I(1)}, {Frames(2)}"),
            231 => L.F($"n°{I(0)}, « {T(1)} », {(I(2) == 0 ? L.T("haut-gauche") : L.T("centre"))} {Coordinates(3, 4, 5)}, zoom {I(6)}×{I(7)} %, opacité {I(8)}, {At(BlendTypes, I(9))}"),
            232 => L.F($"n°{I(0)}, {Frames(1)}, {(I(2) == 0 ? L.T("haut-gauche") : L.T("centre"))} {Coordinates(3, 4, 5)}, zoom {I(6)}×{I(7)} %, opacité {I(8)}, {At(BlendTypes, I(9))}"),
            233 => L.F($"n°{I(0)}, vitesse {(I(1) >= 0 ? "+" : "")}{I(1)}"),
            234 => L.F($"n°{I(0)}, {Tone(1)}, {Frames(2)}"),
            235 => L.F($"n°{I(0)}"),
            236 => $"{At(Weathers, I(0))}{(I(0) == 0 ? "" : L.F($", puissance {I(1)}"))}, {Frames(2)}",
            242 or 246 => L.F($"{I(0)} seconde(s)"),
            132 or 133 or 241 or 245 or 249 or 250 => Audio(V(0)),
            301 => $"{Name(n.Troops, I(0), L.T("Groupe"))}{(V(1).AsBool() ? L.T(", fuite possible") : "")}{(V(2).AsBool() ? L.T(", défaite possible") : "")}",
            302 or 605 => Good(I(0), I(1)),
            303 => L.F($"{Actor(I(0))}, {I(1)} caractères"),
            311 => $"{Actor(I(0))} {Amount(1)}{(V(4).AsBool() ? L.T(" (peut mettre K.O.)") : "")}",
            312 or 315 or 316 => $"{Actor(I(0))} {Amount(1)}",
            313 => $"{Actor(I(0))} {(I(1) == 0 ? "+" : "−")} {Name(n.States, I(2), L.T("État"))}",
            314 => Actor(I(0)),
            317 => $"{Actor(I(0))}, {At(BaseParameters, I(1))} {Amount(2)}",
            318 => $"{Actor(I(0))} {(I(1) == 0 ? L.T("apprend") : L.T("oublie"))} {Name(n.Skills, I(2), L.T("Compétence"))}",
            319 => $"{Actor(I(0))}, {At(EquipSlots, I(1))} = {(I(2) == 0 ? L.T("(aucun)") : I(1) == 0 ? Name(n.Weapons, I(2), L.T("Arme")) : Name(n.Armors, I(2), L.T("Armure")))}",
            320 => $"{Actor(I(0))}, « {T(1)} »",
            321 => $"{Actor(I(0))}, {Name(n.Classes, I(1), L.T("Classe"))}",
            322 => $"{Actor(I(0))}, « {T(1)} » {I(2)}, « {T(3)} » {I(4)}",
            331 => $"{Enemy(I(0))} {Amount(1)}{(V(4).AsBool() ? L.T(" (peut tuer)") : "")}",
            332 => $"{Enemy(I(0))} {Amount(1)}",
            333 => $"{Enemy(I(0))} {(I(1) == 0 ? "+" : "−")} {Name(n.States, I(2), L.T("État"))}",
            334 => Enemy(I(0)),
            335 => Enemy(I(0)),
            336 => $"{Enemy(I(0))} → {Name(n.Enemies, I(1), L.T("Ennemi"))}",
            337 => $"{Battler()}, {Name(n.Animations, I(2), L.T("Animation"))}",
            338 => $"{Battler()}, {(I(2) == 0 ? I(3).ToString() : Var(I(3)))}",
            339 => L.F($"{Battler()}, {(I(2) == 0 ? At(BasicActions, I(3)) : Name(n.Skills, I(3), L.T("Compétence")))}, cible {I(4) switch { -2 => L.T("précédente"), -1 => L.T("au hasard"), var t => L.F($"n°{t + 1}") }}{(I(5) == 1 ? L.T(", immédiatement") : "")}"),
            _ => null
        };

        string Condition() => I(0) switch
        {
            0 => L.F($"{n.FormatSwitch(I(1))} est {OnOff(I(2)).ToLowerInvariant()}"),
            1 => $"{Var(I(1))} {At(Comparisons, I(4))} {(I(2) == 0 ? I(3).ToString() : Var(I(3)))}",
            2 => L.F($"Interrupteur local {T(1)} est {OnOff(I(2)).ToLowerInvariant()}"),
            3 => L.F($"Chronomètre {(I(2) == 0 ? "≥" : "≤")} {I(1) / 60} min {I(1) % 60} s"),
            4 => $"{Actor(I(1))} " + I(2) switch
            {
                0 => L.T("est dans l'équipe"),
                1 => L.F($"s'appelle « {T(3)} »"),
                2 => L.F($"connaît {Name(n.Skills, I(3), L.T("Compétence"))}"),
                3 => L.F($"est équipé de {Name(n.Weapons, I(3), L.T("Arme"))}"),
                4 => L.F($"est équipé de {Name(n.Armors, I(3), L.T("Armure"))}"),
                _ => L.F($"subit {Name(n.States, I(3), L.T("État"))}")
            },
            5 => $"{Enemy(I(1))} {(I(2) == 0 ? L.T("est présent") : L.F($"subit {Name(n.States, I(3), L.T("État"))}"))}",
            6 => L.F($"{Character(I(1))} regarde vers : {Direction(I(2))}"),
            7 => L.F($"Argent {(I(2) == 0 ? "≥" : "≤")} {I(1)}"),
            8 => L.F($"{Name(n.Items, I(1), L.T("Objet"))} dans l'inventaire"),
            9 => L.F($"{Name(n.Weapons, I(1), L.T("Arme"))} dans l'inventaire"),
            10 => L.F($"{Name(n.Armors, I(1), L.T("Armure"))} dans l'inventaire"),
            11 => L.F($"Touche {Buttons.FirstOrDefault(b => b.Code == I(1)).Name ?? $"#{I(1)}"} enfoncée"),
            12 => L.F($"Script : {T(1)}"),
            _ => L.F($"type {I(0)}")
        };
    }

    public static readonly IReadOnlyDictionary<int, string> MoveCommandNames = new Dictionary<int, string>
    {
        [1] = "Un pas vers le bas", [2] = "Un pas vers la gauche", [3] = "Un pas vers la droite", [4] = "Un pas vers le haut",
        [5] = "Un pas bas/gauche", [6] = "Un pas bas/droite", [7] = "Un pas haut/gauche", [8] = "Un pas haut/droite",
        [9] = "Un pas direction aléatoire", [10] = "Un pas vers le héros", [11] = "Fuit le héros", [12] = "Un pas en avant",
        [13] = "Un pas en arrière", [14] = "Sauter", [15] = "Attendre", [16] = "Regarde vers le bas", [17] = "Regarde vers la gauche",
        [18] = "Regarde vers la droite", [19] = "Regarde vers le haut", [20] = "Pivot de 90° à droite", [21] = "Pivot de 90° à gauche",
        [22] = "Pivot de 180°", [23] = "Pivot de 90° au hasard", [24] = "Regarde direction aléatoire", [25] = "Regarde le héros",
        [26] = "Tourne le dos au héros", [27] = "Activer un interrupteur", [28] = "Désactiver un interrupteur", [29] = "Modifier la vitesse",
        [30] = "Modifier la fréquence", [31] = "Marche animée ON", [32] = "Marche animée OFF", [33] = "Animé à l’arrêt ON",
        [34] = "Animé à l’arrêt OFF", [35] = "Direction fixe ON", [36] = "Direction fixe OFF", [37] = "Traverse tout ON",
        [38] = "Traverse tout OFF", [39] = "Au-dessus de tout ON", [40] = "Au-dessus de tout OFF", [41] = "Modifier l’apparence",
        [42] = "Modifier l’opacité", [43] = "Modifier le mode de fusion", [44] = "Jouer un effet sonore (SE)", [45] = "Insérer un script"
    };

    public static string DescribeMove(RubyValue command, ProjectDatabaseNames? names = null)
    {
        var code = EventCommandList.Code(command);
        var p = EventCommandList.Parameters(command);
        int I(int i) => p.Elements.ElementAtOrDefault(i).AsInt();
        var name = MoveCommandNames.TryGetValue(code, out var known) ? L.T(known) : L.F($"Commande de déplacement {code}");
        if (p.Count == 0) return name;
        return name + " · " + code switch
        {
            14 => $"X {I(0):+0;-0;0}, Y {I(1):+0;-0;0}",
            15 => L.F($"{I(0)} frame(s)"),
            27 or 28 => (names ?? NoNames).FormatSwitch(I(0)),
            41 => $"« {p[0].AsText()} » {I(1)}",
            43 => At(BlendTypes, I(0)),
            44 => (p[0] as RubyObject).Str("name", "son"),
            45 => p[0].AsText(),
            _ => string.Join(", ", p.Elements.Select(v => v is RubyString s ? s.Text : v.ToString()))
        };
    }
}
