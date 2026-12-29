using System.Windows;
using System.Windows.Controls;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui.Database;

using Names = IReadOnlyDictionary<int, string>;

/// <summary>Acteurs, classes et ennemis.</summary>
public static class ActorForms
{
    private static readonly string[] CurveBrushes = ["#E0635C", "#5B8DEF", "#D99A3D", "#5FB37C", "#3FA9B5", "#A07BD8"];

    public static UIElement Actor(DatabaseWindow w, RubyObject o)
    {
        var c = w.Context;
        Ref R(string n) => Ref.Of(o, n);

        var equipment = new StackPanel();
        var experience = Form.Picker(() => L.F($"Base {R("exp_basis").Int}, inflation {R("exp_inflation").Int}"), owner => new ExperienceWindow(R("exp_basis"), R("exp_inflation"), R("final_level").Int).ShowFor(owner));
        var identity = Form.Group(L.T("Identité"), Form.Stack(
            Form.Field(L.T("Nom"), EntryTab.NameField(w, o)),
            Form.Field(L.T("Classe"), Form.Entry(R("class_id"), c.Names.Classes, L.T("classe"), changed: () => RefreshEquipment())),
            Form.Fields(2, Form.Field(L.T("Niveau initial"), Form.Number(R("initial_level"), 1, 99)), Form.Field(L.T("Niveau maximum"), Form.Number(R("final_level"), 1, 99))),
            Form.Field(L.T("Courbe d'expérience"), experience)));

        // ---- Équipement de départ, limité à ce que la classe peut porter ----
        void RefreshEquipment()
        {
            equipment.Children.Clear();
            var classes = w.Data.List("Classes");
            var job = classes.Elements.ElementAtOrDefault(R("class_id").Int) as RubyObject;
            HashSet<int> weapons = Ids(job, "weapon_set"), armors = Ids(job, "armor_set");
            var allArmors = w.Data.List("Armors");
            Names Allowed(Names names, HashSet<int> set, int current, Func<int, bool> filter) => names.Where(n => n.Key == current || (set.Contains(n.Key) && filter(n.Key))).ToDictionary(n => n.Key, n => n.Value);
            void Slot(string label, string field, Names names) => equipment.Children.Add(Spaced(Form.Columns([1, 0],
                Form.Field(label, Form.Entry(R(field + "_id"), names, L.T("équipement"), L.T("(aucun)"))), Bottom(Form.Check(L.T("Fixe"), R(field + "_fix"))))));
            Slot(L.T("Arme"), "weapon", Allowed(c.Names.Weapons, weapons, R("weapon_id").Int, _ => true));
            foreach (var (label, kind) in new[] { (L.T("Bouclier"), 0), (L.T("Casque"), 1), (L.T("Armure"), 2), (L.T("Accessoire"), 3) })
                Slot(label, $"armor{kind + 1}", Allowed(c.Names.Armors, armors, R($"armor{kind + 1}_id").Int, id => allArmors[id].Int("kind") == kind));
        }
        RefreshEquipment();

        // ---- Courbes ----
        var curves = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        for (var i = 0; i < 6; i++)
        {
            var index = i;
            var view = new CurveView(Table(o), index, CurveBrushes[index]) { Height = 104 };
            var card = new Button { Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = L.T("Modifier la courbe"), Content = Form.Stack(Form.Text(CommandSummary.BaseParameters[index]), view) };
            card.Click += (_, _) =>
            {
                var window = new CurveWindow(Table(o), index, CurveBrushes[index]);
                if (!window.ShowFor(w)) return;
                o.Set("parameters", RpgFactory.Table(window.Table));
                view.Show(window.Table);
            };
            curves.Children.Add(card);
        }
        return Form.Stack(
            Form.Columns([1, 1.1], identity, Form.Group(L.T("Graphismes"), Form.Columns([1, 1],
                Form.Field(L.T("Personnage"), Form.Asset(R("character_name"), c, "Characters", R("character_hue"), 150)), Form.Field(L.T("Combattant"), Form.Asset(R("battler_name"), c, "Battlers", R("battler_hue"), 150))))),
            Form.Columns([1.7, 1], Form.Group(L.T("Caractéristiques par niveau"), curves), Form.Group(L.T("Équipement de départ"), equipment)));
    }

    private static RgssTable Table(RubyObject actor) => actor.GetInstanceVariable("parameters") is RubyUserDefined d ? RgssTable.FromBytes(d.Data) : new RgssTable(6, 100);
    private static HashSet<int> Ids(RubyObject? owner, string name) => owner?.Arr(name).Elements.Select(e => e.AsInt()).ToHashSet() ?? [];
    private static FrameworkElement Spaced(FrameworkElement e) { e.Margin = new Thickness(0, 0, 0, 8); return e; }
    private static FrameworkElement Bottom(FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Bottom; e.Margin = new Thickness(0, 0, 0, 6); return e; }

    public static UIElement Class(DatabaseWindow w, RubyObject o)
    {
        var c = w.Context;
        var learnings = o.Arr("learnings");
        void Sort() => learnings.Elements.Sort((a, b) => (a.Int("level"), a.Int("skill_id")).CompareTo((b.Int("level"), b.Int("skill_id"))));
        var list = new ObjectList(learnings, l => L.F($"Niv. {l.Int("level"),2} — {c.Names.Skills.GetValueOrDefault(l.Int("skill_id"), "?")}"), 190, RpgFactory.Learning,
            (l, owner) => new ContentWindow(L.T("Compétence apprise"), Form.Stack(Form.Field(L.T("Niveau"), Form.Number(Ref.Of(l, "level"), 1, 99)), Form.Field(L.T("Compétence"), Form.Entry(Ref.Of(l, "skill_id"), c.Names.Skills, L.T("compétence")))), 440, 290).ShowFor(owner), Sort);
        return Form.Stack(
            Form.Columns([1, 1], Form.Group(L.T("Identité"), Form.Stack(Form.Field(L.T("Nom"), EntryTab.NameField(w, o)), Form.Field(L.T("Position en combat"), Form.Radios(Ref.Of(o, "position"), L.T("Avant"), L.T("Milieu"), L.T("Arrière"))))),
                Form.Group(L.T("Compétences apprises"), list)),
            Form.Columns([1, 1], Form.Group(L.T("Armes utilisables"), Form.IdSet(o.Arr("weapon_set"), c.Names.Weapons, 210)), Form.Group(L.T("Armures utilisables"), Form.IdSet(o.Arr("armor_set"), c.Names.Armors, 210))),
            Form.Columns([1, 1], Form.Group(L.T("Efficacité des éléments"), Form.Ranks(o, "element_ranks", c.Names.Elements, 210)), Form.Group(L.T("Efficacité des états"), Form.Ranks(o, "state_ranks", c.Names.States, 210))),
            Form.Muted(L.T("Éléments : A 200 %, B 150 %, C 100 %, D 50 %, E 0 %, F absorbe. États : A 100 %, B 80 %, C 60 %, D 40 %, E 20 %, F 0 %. Cliquez pour changer.")));
    }

    public static UIElement Enemy(DatabaseWindow w, RubyObject o)
    {
        var c = w.Context;
        Ref R(string n) => Ref.Of(o, n);
        UIElement N(string label, string field, int max) => Form.Field(label, Form.Number(R(field), 0, max, 96));
        var treasure = Form.Picker(() => Treasure(o, c), owner => EditTreasure(o, c, owner));
        var actions = new ObjectList(o.Arr("actions"), a => ActionText(a, c), 170, RpgFactory.EnemyAction, (a, owner) => EditAction(a, c, owner));
        return Form.Stack(
            Form.Columns([1, 1], Form.Group(L.T("Identité"), Form.Stack(Form.Field(L.T("Nom"), EntryTab.NameField(w, o)), Form.Field(L.T("Graphisme"), Form.Asset(R("battler_name"), c, "Battlers", R("battler_hue"), 190)))),
                Form.Stack(
                    Form.Group(L.T("Caractéristiques"), Form.Fields(4, N(L.T("PV max"), "maxhp", 99999), N(L.T("PM max"), "maxsp", 9999), N(L.T("Force"), "str", 999), N(L.T("Dextérité"), "dex", 999), N(L.T("Agilité"), "agi", 999), N(L.T("Intelligence"), "int", 999), N(L.T("Attaque"), "atk", 999), N(L.T("Déf. physique"), "pdef", 999), N(L.T("Déf. magique"), "mdef", 999), N(L.T("Esquive"), "eva", 100))),
                    Form.Group(L.T("Animations"), Form.Fields(2, Form.Field(L.T("Attaquant"), Form.Entry(R("animation1_id"), c.Names.Animations, L.T("animation"), L.T("(aucune)"))), Form.Field(L.T("Cible"), Form.Entry(R("animation2_id"), c.Names.Animations, L.T("animation"), L.T("(aucune)"))))),
                    Form.Group(L.T("Récompenses"), Form.Fields(3, N(L.T("Expérience"), "exp", 99999), N(L.T("Argent"), "gold", 99999), Form.Field(L.T("Trésor"), treasure))))),
            Form.Group(L.T("Actions en combat"), actions),
            Form.Columns([1, 1], Form.Group(L.T("Efficacité des éléments"), Form.Ranks(o, "element_ranks", c.Names.Elements, 200)), Form.Group(L.T("Efficacité des états"), Form.Ranks(o, "state_ranks", c.Names.States, 200))));
    }

    private static string Treasure(RubyObject o, EditorContext c)
    {
        var name = o.Int("item_id") > 0 ? c.Names.Items.GetValueOrDefault(o.Int("item_id")) : o.Int("weapon_id") > 0 ? c.Names.Weapons.GetValueOrDefault(o.Int("weapon_id")) : o.Int("armor_id") > 0 ? c.Names.Armors.GetValueOrDefault(o.Int("armor_id")) : null;
        return name == null ? L.T("Aucun") : $"{name} ({o.Int("treasure_prob")} %)";
    }

    private static void EditTreasure(RubyObject o, EditorContext c, Window? owner)
    {
        string[] fields = ["item_id", "weapon_id", "armor_id"];
        var kind = Array.FindIndex(fields, f => o.Int(f) > 0) + 1;
        var ids = RpgFactory.Ints(fields.Select(f => Math.Max(1, o.Int(f))).ToArray());
        var probability = RpgFactory.Ints(o.Int("treasure_prob", 100));
        var body = Form.Stack(Form.Options(kind, i => kind = i, (L.T("Aucun"), null), (L.T("Objet"), Form.Entry(Ref.At(ids.Elements, 0), c.Names.Items, L.T("objet"))), (L.T("Arme"), Form.Entry(Ref.At(ids.Elements, 1), c.Names.Weapons, L.T("arme"))), (L.T("Armure"), Form.Entry(Ref.At(ids.Elements, 2), c.Names.Armors, L.T("armure")))),
            Form.Field(L.T("Probabilité (%)"), Form.Number(Ref.At(probability.Elements, 0), 0, 100)));
        if (!new ContentWindow(L.T("Trésor"), body, 460, 380).ShowFor(owner)) return;
        for (var i = 0; i < 3; i++) o.Set(fields[i], kind == i + 1 ? ids[i].AsInt() : 0);
        o.Set("treasure_prob", probability[0].AsInt());
    }

    private static string ActionText(RubyValue a, EditorContext c)
    {
        var conditions = new List<string>();
        if (a.Int("condition_turn_a") != 0 || a.Int("condition_turn_b") != 1) conditions.Add(L.F($"tour {a.Int("condition_turn_a")} + {a.Int("condition_turn_b")}×"));
        if (a.Int("condition_hp") < 100) conditions.Add(L.F($"PV ≤ {a.Int("condition_hp")} %"));
        if (a.Int("condition_level") > 1) conditions.Add(L.F($"niveau ≥ {a.Int("condition_level")}"));
        if (a.Int("condition_switch_id") > 0) conditions.Add(c.Names.FormatSwitch(a.Int("condition_switch_id")));
        var action = a.Int("kind") == 0 ? CommandSummary.BasicActions.ElementAtOrDefault(a.Int("basic")) : c.Names.Skills.GetValueOrDefault(a.Int("skill_id"), "?");
        return L.F($"{action}  ·  priorité {a.Int("rating")}{(conditions.Count > 0 ? "  ·  " + string.Join(", ", conditions) : "")}");
    }

    private static bool EditAction(RubyObject a, EditorContext c, Window? owner)
    {
        Ref R(string n) => Ref.Of(a, n);
        var useSwitch = R("condition_switch_id").Int > 0;
        var switchId = RpgFactory.Ints(Math.Max(1, R("condition_switch_id").Int));
        void StoreSwitch() => R("condition_switch_id").Int = useSwitch ? switchId[0].AsInt() : 0;
        var picker = Form.Switch(Ref.At(switchId.Elements, 0), c, 260, StoreSwitch);
        picker.IsEnabled = useSwitch;
        var toggle = new CheckBox { Content = L.T("Interrupteur activé"), IsChecked = useSwitch };
        toggle.Click += (_, _) => { useSwitch = picker.IsEnabled = toggle.IsChecked == true; StoreSwitch(); };
        var body = Form.Stack(
            Form.Group(L.T("Action"), Form.Options(R("kind").Int, i => R("kind").Int = i, (L.T("De base"), Form.Combo(R("basic"), CommandSummary.BasicActions, 280)), (L.T("Compétence"), Form.Entry(R("skill_id"), c.Names.Skills, L.T("compétence"), null, 280)))),
            Form.Group(L.T("Conditions"), Form.Stack(
                Form.Line(Form.Text(L.T("Tour")), Form.Number(R("condition_turn_a"), 0, 99, 70), Form.Text("+"), Form.Number(R("condition_turn_b"), 0, 99, 70), Form.Text("× X")),
                Form.Line(Form.Text(L.T("PV inférieurs ou égaux à")), Form.Number(R("condition_hp"), 0, 100, 70), Form.Text("%")),
                Form.Line(Form.Text(L.T("Niveau du groupe au moins")), Form.Number(R("condition_level"), 1, 99, 70)),
                Form.Line(toggle, picker))),
            Form.Field(L.T("Priorité (1 à 10)"), Form.Number(R("rating"), 1, 10, 80)));
        return new ContentWindow(L.T("Action de l'ennemi"), body, 560, 560).ShowFor(owner);
    }
}

/// <summary>Liste d'objets natifs avec ajout, modification et suppression.</summary>
public sealed class ObjectList : DockPanel
{
    private readonly RubyArray _items;
    private readonly Func<RubyValue, string> _label;
    private readonly Action? _sort;
    private readonly ListBox _list = new();
    public event Action? Changed;

    public ObjectList(RubyArray items, Func<RubyValue, string> label, double height, Func<RubyObject> create, Func<RubyObject, Window?, bool> edit, Action? sort = null)
    {
        (_items, _label, _sort) = (items, label, sort);
        void Add()
        {
            var item = create();
            if (!edit(item, Window.GetWindow(this))) return;
            _items.Elements.Add(item);
            _sort?.Invoke();
            Refresh(_items.Elements.IndexOf(item));
        }
        void Edit()
        {
            var index = _list.SelectedIndex;
            if (index < 0 || _items[index] is not RubyObject original) return;
            var copy = original.DeepClone();
            if (!edit(copy, Window.GetWindow(this))) return;
            _items.Elements[index] = copy;
            _sort?.Invoke();
            Refresh(_items.Elements.IndexOf(copy));
        }
        void Remove()
        {
            var index = _list.SelectedIndex;
            if (index < 0) return;
            _items.Elements.RemoveAt(index);
            Refresh(index);
        }
        var tools = Form.Line(Form.Button(L.T("Ajouter…"), Add), Form.Button(L.T("Modifier…"), Edit), Form.Button(L.T("Supprimer"), Remove));
        tools.Margin = new Thickness(0, 8, 0, 0);
        SetDock(tools, Dock.Bottom);
        Children.Add(tools);
        _list.Height = height;
        Children.Add(_list);
        _list.MouseDoubleClick += (_, _) => { if (_list.SelectedIndex >= 0) Edit(); else Add(); };
        _list.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Delete) Remove(); };
        Show(0);
    }

    private void Refresh(int select) { Show(select); Changed?.Invoke(); }
    private void Show(int select)
    {
        _list.Items.Clear();
        foreach (var item in _items.Elements) _list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = _label(item), TextTrimming = TextTrimming.CharacterEllipsis }, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0) });
        if (_list.Items.Count > 0) _list.SelectedIndex = Math.Clamp(select, 0, _list.Items.Count - 1);
    }
}
