using System.Windows;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Ui.Database;

/// <summary>Compétences, objets, armes, armures et états.</summary>
public static class ItemForms
{
    private static string[] Scopes => [L.T("Aucune"), L.T("Un ennemi"), L.T("Tous les ennemis"), L.T("Un allié"), L.T("Tous les alliés"), L.T("Un allié K.O."), L.T("Tous les alliés K.O."), L.T("L'utilisateur")];
    private static string[] Occasions => [L.T("Toujours"), L.T("En combat"), L.T("Depuis le menu"), L.T("Jamais")];
    private static string[] Parameters => [L.T("Aucune"), L.T("PV max"), L.T("PM max"), L.T("Force"), L.T("Dextérité"), L.T("Agilité"), L.T("Intelligence")];
    private static string[] ArmorKinds => [L.T("Bouclier"), L.T("Casque"), L.T("Armure"), L.T("Accessoire")];
    private static string[] Restrictions => [L.T("Aucune"), L.T("Magie impossible"), L.T("Attaque toujours les ennemis"), L.T("Attaque toujours les alliés"), L.T("Action impossible")];

    private sealed class Fields(DatabaseWindow w, RubyObject o)
    {
        public EditorContext C => w.Context;
        public Ref R(string n) => Ref.Of(o, n);
        public UIElement N(string label, string field, int min, int max) => Form.Field(label, Form.Number(R(field), min, max, 96));
        public UIElement Combo(string label, string field, string[] values) => Form.Field(label, Form.Combo(R(field), values));
        public UIElement Animation(string label, string field) => Form.Field(label, Form.Entry(R(field), C.Names.Animations, L.T("animation"), L.T("(aucune)")));
        public UIElement Identity(params UIElement?[] extra) => Form.Group(L.T("Identité"), Form.Stack(
            [Form.Columns([1, 1], Form.Field(L.T("Nom"), EntryTab.NameField(w, o)), Form.Field(L.T("Icône"), Form.Asset(R("icon_name"), C, "Icons", preview: 40))), Form.Field(L.T("Description"), Form.TextInput(R("description"))), .. extra]));
        public UIElement Elements(string title, string field, double height) => Form.Group(title, Form.IdSet(o.Arr(field), C.Names.Elements, height));
        public UIElement States(double height) => Form.Group(L.T("Changement d'états  (+ inflige, − soigne)"), Form.StateChanges(o.Arr("plus_state_set"), o.Arr("minus_state_set"), C.Names.States, height));
        public UIElement Usage() => Form.Group(L.T("Utilisation"), Form.Stack(
            Form.Fields(2, Combo(L.T("Cible"), "scope", Scopes), Combo(L.T("Disponible"), "occasion", Occasions), Animation(L.T("Animation de l'utilisateur"), "animation1_id"), Animation(L.T("Animation de la cible"), "animation2_id")),
            Form.Fields(2, Form.Field(L.T("Son dans le menu (SE)"), Form.Audio(R("menu_se"), C, "SE")), Form.Field(L.T("Événement commun"), Form.Entry(R("common_event_id"), C.Names.CommonEvents, L.T("événement commun"), L.T("(aucun)"))))));
    }

    public static UIElement Skill(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(Form.Columns([1, 1.2], f.Identity(), f.Usage()),
            Form.Group(L.T("Effet"), Form.Stack(Form.Fields(6, f.N(L.T("Coût en PM"), "sp_cost", 0, 9999), f.N(L.T("Puissance"), "power", -9999, 9999), f.N(L.T("Précision %"), "hit", 0, 100), f.N(L.T("Variance %"), "variance", 0, 100), f.N(L.T("F. attaque"), "atk_f", 0, 200), f.N(L.T("F. esquive"), "eva_f", 0, 200),
                    f.N(L.T("F. force"), "str_f", 0, 200), f.N(L.T("F. dextérité"), "dex_f", 0, 200), f.N(L.T("F. agilité"), "agi_f", 0, 200), f.N(L.T("F. intelligence"), "int_f", 0, 200), f.N(L.T("F. déf. phys."), "pdef_f", 0, 200), f.N(L.T("F. déf. mag."), "mdef_f", 0, 200)),
                Form.Muted(L.T("Une puissance négative soigne. Les facteurs (F.) pondèrent chaque caractéristique dans le calcul des dégâts.")))),
            Form.Columns([1, 1], f.Elements(L.T("Éléments"), "element_set", 230), f.States(230)));
    }

    public static UIElement Item(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(Form.Columns([1, 1.2], f.Identity(Form.Fields(2, f.N(L.T("Prix"), "price", 0, 99999), Form.Field(L.T("Consommable"), Form.Combo(new Ref(() => new RubyFixnum(o.Bool("consumable") ? 0 : 1), v => o.Set("consumable", v.AsInt() == 0)), [L.T("Oui"), L.T("Non")])))), f.Usage()),
            Form.Group(L.T("Effet"), Form.Fields(5, f.N(L.T("PV rendus %"), "recover_hp_rate", -100, 100), f.N(L.T("PV rendus"), "recover_hp", -9999, 9999), f.N(L.T("PM rendus %"), "recover_sp_rate", -100, 100), f.N(L.T("PM rendus"), "recover_sp", -9999, 9999), f.N(L.T("Précision %"), "hit", 0, 100),
                f.Combo(L.T("Caractéristique"), "parameter_type", Parameters), f.N(L.T("Augmentation"), "parameter_points", -999, 999), f.N(L.T("F. déf. phys."), "pdef_f", 0, 200), f.N(L.T("F. déf. mag."), "mdef_f", 0, 200), f.N(L.T("Variance %"), "variance", 0, 100))),
            Form.Columns([1, 1], f.Elements(L.T("Éléments"), "element_set", 230), f.States(230)));
    }

    private static UIElement Bonuses(Fields f) => Form.Fields(4, f.N(L.T("Force +"), "str_plus", -999, 999), f.N(L.T("Dextérité +"), "dex_plus", -999, 999), f.N(L.T("Agilité +"), "agi_plus", -999, 999), f.N(L.T("Intelligence +"), "int_plus", -999, 999));

    public static UIElement Weapon(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(Form.Columns([1, 1], f.Identity(f.N(L.T("Prix"), "price", 0, 99999)), Form.Group(L.T("Animations"), Form.Stack(f.Animation(L.T("Attaquant"), "animation1_id"), f.Animation(L.T("Cible"), "animation2_id")))),
            Form.Group(L.T("Caractéristiques"), Form.Stack(Form.Fields(4, f.N(L.T("Attaque"), "atk", 0, 999), f.N(L.T("Déf. physique"), "pdef", 0, 999), f.N(L.T("Déf. magique"), "mdef", 0, 999)), Bonuses(f))),
            Form.Columns([1, 1], f.Elements(L.T("Éléments"), "element_set", 260), f.States(260)));
    }

    public static UIElement Armor(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        return Form.Stack(
            f.Identity(Form.Fields(3, f.N(L.T("Prix"), "price", 0, 99999), f.Combo(L.T("Emplacement"), "kind", ArmorKinds), Form.Field(L.T("État automatique"), Form.Entry(f.R("auto_state_id"), f.C.Names.States, L.T("état"), L.T("(aucun)"))))),
            Form.Group(L.T("Caractéristiques"), Form.Stack(Form.Fields(4, f.N(L.T("Déf. physique"), "pdef", 0, 999), f.N(L.T("Déf. magique"), "mdef", 0, 999), f.N(L.T("Esquive"), "eva", 0, 100)), Bonuses(f))),
            Form.Columns([1, 1], f.Elements(L.T("Éléments réduits de moitié"), "guard_element_set", 260), Form.Group(L.T("États bloqués"), Form.IdSet(o.Arr("guard_state_set"), f.C.Names.States, 260))));
    }

    public static UIElement State(DatabaseWindow w, RubyObject o)
    {
        var f = new Fields(w, o);
        UIElement Rate(string label, string field) => f.N(label + " %", field, 0, 200);
        return Form.Stack(
            Form.Columns([1, 1],
                Form.Group(L.T("Identité"), Form.Stack(Form.Field(L.T("Nom"), EntryTab.NameField(w, o)), Form.Fields(2, f.Animation(L.T("Animation permanente"), "animation_id"), f.Combo(L.T("Restriction"), "restriction", Restrictions), f.N(L.T("Priorité d'affichage"), "rating", 0, 10)))),
                Form.Group(L.T("Options"), Form.Stack(Form.Check(L.T("Aucune résistance possible"), f.R("nonresistance")), Form.Check(L.T("Considéré comme 0 PV (K.O.)"), f.R("zero_hp")), Form.Check(L.T("Ne reçoit pas d'expérience"), f.R("cant_get_exp")), Form.Check(L.T("Ne peut pas esquiver"), f.R("cant_evade")), Form.Check(L.T("Dégâts continus (poison)"), f.R("slip_damage"))))),
            Form.Columns([1.05, 1],
                Form.Group(L.T("Taux appliqués"), Form.Fields(4, Rate(L.T("Précision"), "hit_rate"), Rate(L.T("PV max"), "maxhp_rate"), Rate(L.T("PM max"), "maxsp_rate"), Rate(L.T("Force"), "str_rate"), Rate(L.T("Dextérité"), "dex_rate"), Rate(L.T("Agilité"), "agi_rate"), Rate(L.T("Intelligence"), "int_rate"), Rate(L.T("Attaque"), "atk_rate"), Rate(L.T("Déf. phys."), "pdef_rate"), Rate(L.T("Déf. mag."), "mdef_rate"), f.N(L.T("Esquive +"), "eva", -100, 100))),
                Form.Group(L.T("Guérison"), Form.Stack(Form.Check(L.T("Disparaît à la fin du combat"), f.R("battle_only")),
                    Form.Line(Form.Text(L.T("Après")), Form.Number(f.R("hold_turn"), 0, 99, 70), Form.Text(L.T("tours :")), Form.Number(f.R("auto_release_prob"), 0, 100, 70), Form.Text(L.T("% de chances par tour"))),
                    Form.Line(Form.Text(L.T("Sur un coup physique :")), Form.Number(f.R("shock_release_prob"), 0, 100, 70), Form.Text(L.T("% de chances")))))),
            Form.Columns([1, 1], f.Elements(L.T("Éléments résistés"), "guard_element_set", 230), f.States(230)));
    }
}
