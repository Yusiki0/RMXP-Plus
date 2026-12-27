using System.Windows;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Compétences, objets, armes, armures et états.</summary>
public static class ItemForms
{
    private static readonly string[] Scopes = ["Aucune", "Un ennemi", "Tous les ennemis", "Un allié", "Tous les alliés", "Un allié K.O.", "Tous les alliés K.O.", "L'utilisateur"];
    private static readonly string[] Occasions = ["Toujours", "En combat", "Depuis le menu", "Jamais"];
    private static readonly string[] Parameters = ["Aucune", "PV max", "PM max", "Force", "Dextérité", "Agilité", "Intelligence"];
    private static readonly string[] ArmorKinds = ["Bouclier", "Casque", "Armure", "Accessoire"];
    private static readonly string[] Restrictions = ["Aucune", "Magie impossible", "Attaque toujours les ennemis", "Attaque toujours les alliés", "Action impossible"];

    private sealed class Fields(DatabaseWindow w, RubyObject o)
    {
        public EditorContext C => w.Context;
        public Ref R(string n) => Ref.Of(o, n);
        public UIElement N(string label, string field, int min, int max) => Form.Field(label, Form.Number(R(field), min, max, 96));
        public UIElement Combo(string label, string field, string[] values) => Form.Field(label, Form.Combo(R(field), values));
        public UIElement Animation(string label, string field) => Form.Field(label, Form.Entry(R(field), C.Names.Animations, "animation", "(aucune)"));
        public UIElement Identity(params UIElement?[] extra) => Form.Group("Identité", Form.Stack(
            [Form.Columns([1, 1], Form.Field("Nom", EntryTab.NameField(w, o)), Form.Field("Icône", Form.Asset(R("icon_name"), C, "Icons", preview: 40))), Form.Field("Description", Form.TextInput(R("description"))), .. extra]));
        public UIElement Elements(string title, string field, double height) => Form.Group(title, Form.IdSet(o.Arr(field), C.Names.Elements, height));
        public UIElement States(double height) => Form.Group("Changement d'états  (+ inflige, − soigne)", Form.StateChanges(o.Arr("plus_state_set"), o.Arr("minus_state_set"), C.Names.States, height));
        public UIElement Usage() => Form.Group("Utilisation", Form.Stack(
            Form.Fields(2, Combo("Cible", "scope", Scopes), Combo("Disponible", "occasion", Occasions), Animation("Animation de l'utilisateur", "animation1_id"), Animation("Animation de la cible", "animation2_id")),
            Form.Fields(2, Form.Field("Son dans le menu (SE)", Form.Audio(R("menu_se"), C, "SE")), Form.Field("Événement commun", Form.Entry(R("common_event_id"), C.Names.CommonEvents, "événement commun", "(aucun)")))));
    }

    public static UIElement Skill(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(Form.Columns([1, 1.2], f.Identity(), f.Usage()),
            Form.Group("Effet", Form.Stack(Form.Fields(6, f.N("Coût en PM", "sp_cost", 0, 9999), f.N("Puissance", "power", -9999, 9999), f.N("Précision %", "hit", 0, 100), f.N("Variance %", "variance", 0, 100), f.N("F. attaque", "atk_f", 0, 200), f.N("F. esquive", "eva_f", 0, 200),
                    f.N("F. force", "str_f", 0, 200), f.N("F. dextérité", "dex_f", 0, 200), f.N("F. agilité", "agi_f", 0, 200), f.N("F. intelligence", "int_f", 0, 200), f.N("F. déf. phys.", "pdef_f", 0, 200), f.N("F. déf. mag.", "mdef_f", 0, 200)),
                Form.Muted("Une puissance négative soigne. Les facteurs (F.) pondèrent chaque caractéristique dans le calcul des dégâts."))),
            Form.Columns([1, 1], f.Elements("Éléments", "element_set", 230), f.States(230)));
    }

    public static UIElement Item(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(Form.Columns([1, 1.2], f.Identity(Form.Fields(2, f.N("Prix", "price", 0, 99999), Form.Field("Consommable", Form.Combo(new Ref(() => new RubyFixnum(o.Bool("consumable") ? 0 : 1), v => o.Set("consumable", v.AsInt() == 0)), ["Oui", "Non"])))), f.Usage()),
            Form.Group("Effet", Form.Fields(5, f.N("PV rendus %", "recover_hp_rate", -100, 100), f.N("PV rendus", "recover_hp", -9999, 9999), f.N("PM rendus %", "recover_sp_rate", -100, 100), f.N("PM rendus", "recover_sp", -9999, 9999), f.N("Précision %", "hit", 0, 100),
                f.Combo("Caractéristique", "parameter_type", Parameters), f.N("Augmentation", "parameter_points", -999, 999), f.N("F. déf. phys.", "pdef_f", 0, 200), f.N("F. déf. mag.", "mdef_f", 0, 200), f.N("Variance %", "variance", 0, 100))),
            Form.Columns([1, 1], f.Elements("Éléments", "element_set", 230), f.States(230)));
    }

    private static UIElement Bonuses(Fields f) => Form.Fields(4, f.N("Force +", "str_plus", -999, 999), f.N("Dextérité +", "dex_plus", -999, 999), f.N("Agilité +", "agi_plus", -999, 999), f.N("Intelligence +", "int_plus", -999, 999));

    public static UIElement Weapon(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(Form.Columns([1, 1], f.Identity(f.N("Prix", "price", 0, 99999)), Form.Group("Animations", Form.Stack(f.Animation("Attaquant", "animation1_id"), f.Animation("Cible", "animation2_id")))),
            Form.Group("Caractéristiques", Form.Stack(Form.Fields(4, f.N("Attaque", "atk", 0, 999), f.N("Déf. physique", "pdef", 0, 999), f.N("Déf. magique", "mdef", 0, 999)), Bonuses(f))),
            Form.Columns([1, 1], f.Elements("Éléments", "element_set", 260), f.States(260)));
    }

    public static UIElement Armor(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(
            f.Identity(Form.Fields(3, f.N("Prix", "price", 0, 99999), f.Combo("Emplacement", "kind", ArmorKinds), Form.Field("État automatique", Form.Entry(f.R("auto_state_id"), f.C.Names.States, "état", "(aucun)")))),
            Form.Group("Caractéristiques", Form.Stack(Form.Fields(4, f.N("Déf. physique", "pdef", 0, 999), f.N("Déf. magique", "mdef", 0, 999), f.N("Esquive", "eva", 0, 100)), Bonuses(f))),
            Form.Columns([1, 1], f.Elements("Éléments réduits de moitié", "guard_element_set", 260), Form.Group("États bloqués", Form.IdSet(o.Arr("guard_state_set"), f.C.Names.States, 260))));
    }

    public static UIElement State(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        UIElement Rate(string label, string field) => f.N(label + " %", field, 0, 200);
        return Form.Stack(
            Form.Columns([1, 1],
                Form.Group("Identité", Form.Stack(Form.Field("Nom", EntryTab.NameField(w, o)), Form.Fields(2, f.Animation("Animation permanente", "animation_id"), f.Combo("Restriction", "restriction", Restrictions), f.N("Priorité d'affichage", "rating", 0, 10)))),
                Form.Group("Options", Form.Stack(Form.Check("Aucune résistance possible", f.R("nonresistance")), Form.Check("Considéré comme 0 PV (K.O.)", f.R("zero_hp")), Form.Check("Ne reçoit pas d'expérience", f.R("cant_get_exp")), Form.Check("Ne peut pas esquiver", f.R("cant_evade")), Form.Check("Dégâts continus (poison)", f.R("slip_damage"))))),
            Form.Columns([1.05, 1],
                Form.Group("Taux appliqués", Form.Fields(4, Rate("Précision", "hit_rate"), Rate("PV max", "maxhp_rate"), Rate("PM max", "maxsp_rate"), Rate("Force", "str_rate"), Rate("Dextérité", "dex_rate"), Rate("Agilité", "agi_rate"), Rate("Intelligence", "int_rate"), Rate("Attaque", "atk_rate"), Rate("Déf. phys.", "pdef_rate"), Rate("Déf. mag.", "mdef_rate"), f.N("Esquive +", "eva", -100, 100))),
                Form.Group("Guérison", Form.Stack(Form.Check("Disparaît à la fin du combat", f.R("battle_only")),
                    Form.Line(Form.Text("Après"), Form.Number(f.R("hold_turn"), 0, 99, 70), Form.Text("tours :"), Form.Number(f.R("auto_release_prob"), 0, 100, 70), Form.Text("% de chances par tour")),
                    Form.Line(Form.Text("Sur un coup physique :"), Form.Number(f.R("shock_release_prob"), 0, 100, 70), Form.Text("% de chances"))))),
            Form.Columns([1, 1], f.Elements("Éléments résistés", "guard_element_set", 230), f.States(230)));
    }
}
