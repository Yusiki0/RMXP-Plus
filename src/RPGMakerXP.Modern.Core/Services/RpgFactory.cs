using RPGMakerXP.Modern.Core.Rgss;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Construit les objets RPG::* avec les valeurs par défaut de RPG Maker XP.</summary>
public static class RpgFactory
{
    public static RubyFixnum N(long value) => new(value);
    public static RubyString S(string value) => new(value);
    public static RubyBool B(bool value) => value ? RubyBool.True : RubyBool.False;
    public static RubyArray A(params RubyValue[] values) { var a = new RubyArray(); a.Elements.AddRange(values); return a; }
    public static RubyArray Ints(params int[] values) => A(values.Select(v => (RubyValue)N(v)).ToArray());

    private static RubyObject New(string className, params (string Name, object Value)[] members)
    {
        var result = new RubyObject(className);
        foreach (var (name, value) in members)
            result.InstanceVariables["@" + name] = value switch
            {
                int i => N(i), bool b => B(b), string s => S(s), RubyValue r => r,
                _ => throw new NotSupportedException(value.GetType().Name)
            };
        return result;
    }

    private static RubyUserDefined Doubles(string name, params double[] values)
    {
        var bytes = new byte[values.Length * 8];
        for (var i = 0; i < values.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 8), values[i]);
        return new RubyUserDefined(name, bytes);
    }
    public static RubyUserDefined Tone(double r, double g, double b, double gray) => Doubles("Tone", r, g, b, gray);
    public static RubyUserDefined Color(double r, double g, double b, double a) => Doubles("Color", r, g, b, a);
    public static RubyUserDefined Table(RgssTable table) => new("Table", table.ToBytes());
    public static RubyUserDefined Table1(int size, short fill = 0)
    {
        var table = new RgssTable(size);
        Array.Fill(table.RawData, fill);
        return Table(table);
    }

    public static RubyObject Audio(string name = "", int volume = 100, int pitch = 100) =>
        New("RPG::AudioFile", ("name", name), ("volume", volume), ("pitch", pitch));

    public static RubyObject Command(int code, int indent = 0, params RubyValue[] parameters) =>
        New("RPG::EventCommand", ("code", code), ("indent", indent), ("parameters", A(parameters)));

    public static RubyObject MoveCommand(int code, params RubyValue[] parameters) =>
        New("RPG::MoveCommand", ("code", code), ("parameters", A(parameters)));

    public static RubyObject MoveRoute(bool repeat = true, bool skippable = false) =>
        New("RPG::MoveRoute", ("repeat", repeat), ("skippable", skippable), ("list", A(MoveCommand(0))));

    public static RubyObject EventPage() => New("RPG::Event::Page",
        ("condition", New("RPG::Event::Page::Condition",
            ("switch1_valid", false), ("switch2_valid", false), ("variable_valid", false), ("self_switch_valid", false),
            ("switch1_id", 1), ("switch2_id", 1), ("variable_id", 1), ("variable_value", 0), ("self_switch_ch", "A"))),
        ("graphic", New("RPG::Event::Page::Graphic",
            ("tile_id", 0), ("character_name", ""), ("character_hue", 0), ("direction", 2), ("pattern", 0),
            ("opacity", 255), ("blend_type", 0))),
        ("move_type", 0), ("move_speed", 3), ("move_frequency", 3), ("move_route", MoveRoute()),
        ("walk_anime", true), ("step_anime", false), ("direction_fix", false), ("through", false),
        ("always_on_top", false), ("trigger", 0), ("list", A(Command(0))));

    public static RubyObject Event(int id, string name, int x, int y) => New("RPG::Event",
        ("id", id), ("name", name), ("x", x), ("y", y), ("pages", A(EventPage())));

    public static RubyObject Map(int width, int height, int tilesetId) => New("RPG::Map",
        ("tileset_id", tilesetId), ("width", width), ("height", height),
        ("autoplay_bgm", false), ("bgm", Audio()), ("autoplay_bgs", false), ("bgs", Audio("", 80)),
        ("encounter_list", A()), ("encounter_step", 30),
        ("data", Table(new RgssTable(width, height, 3))), ("events", new RubyHash()));

    public static RubyObject MapInfo(string name, int parentId, int order) => New("RPG::MapInfo",
        ("name", name), ("parent_id", parentId), ("order", order), ("expanded", false), ("scroll_x", 0), ("scroll_y", 0));

    // ---- Base de données ----
    public static RubyObject Actor(int id)
    {
        var parameters = new RgssTable(6, 100);
        for (var level = 1; level <= 99; level++)
        {
            parameters[0, level] = (short)(500 + level * 50);
            parameters[1, level] = (short)(500 + level * 50);
            for (var k = 2; k < 6; k++) parameters[k, level] = (short)(50 + level * 5);
        }
        return New("RPG::Actor", ("id", id), ("name", ""), ("class_id", 1), ("initial_level", 1), ("final_level", 99),
            ("exp_basis", 30), ("exp_inflation", 30), ("character_name", ""), ("character_hue", 0), ("battler_name", ""),
            ("battler_hue", 0), ("parameters", Table(parameters)), ("weapon_id", 0), ("armor1_id", 0), ("armor2_id", 0),
            ("armor3_id", 0), ("armor4_id", 0), ("weapon_fix", false), ("armor1_fix", false), ("armor2_fix", false),
            ("armor3_fix", false), ("armor4_fix", false));
    }
    public static RubyObject Class(int id, int elements, int states) => New("RPG::Class", ("id", id), ("name", ""), ("position", 0),
        ("weapon_set", A()), ("armor_set", A()), ("element_ranks", Table1(elements, 3)), ("state_ranks", Table1(states, 3)), ("learnings", A()));
    public static RubyObject Learning() => New("RPG::Class::Learning", ("level", 1), ("skill_id", 1));
    public static RubyObject Skill(int id) => New("RPG::Skill", ("id", id), ("name", ""), ("icon_name", ""), ("description", ""),
        ("scope", 0), ("occasion", 1), ("animation1_id", 0), ("animation2_id", 0), ("menu_se", Audio("", 80)), ("common_event_id", 0),
        ("sp_cost", 0), ("power", 0), ("atk_f", 0), ("eva_f", 0), ("str_f", 0), ("dex_f", 0), ("agi_f", 0), ("int_f", 100),
        ("hit", 100), ("pdef_f", 0), ("mdef_f", 100), ("variance", 15), ("element_set", A()), ("plus_state_set", A()), ("minus_state_set", A()));
    public static RubyObject Item(int id) => New("RPG::Item", ("id", id), ("name", ""), ("icon_name", ""), ("description", ""),
        ("scope", 0), ("occasion", 0), ("animation1_id", 0), ("animation2_id", 0), ("menu_se", Audio("", 80)), ("common_event_id", 0),
        ("price", 0), ("consumable", true), ("parameter_type", 0), ("parameter_points", 0), ("recover_hp_rate", 0), ("recover_hp", 0),
        ("recover_sp_rate", 0), ("recover_sp", 0), ("hit", 100), ("pdef_f", 0), ("mdef_f", 0), ("variance", 0),
        ("element_set", A()), ("plus_state_set", A()), ("minus_state_set", A()));
    public static RubyObject Weapon(int id) => New("RPG::Weapon", ("id", id), ("name", ""), ("icon_name", ""), ("description", ""),
        ("animation1_id", 0), ("animation2_id", 0), ("price", 0), ("atk", 0), ("pdef", 0), ("mdef", 0), ("str_plus", 0), ("dex_plus", 0),
        ("agi_plus", 0), ("int_plus", 0), ("element_set", A()), ("plus_state_set", A()), ("minus_state_set", A()));
    public static RubyObject Armor(int id) => New("RPG::Armor", ("id", id), ("name", ""), ("icon_name", ""), ("description", ""),
        ("kind", 0), ("auto_state_id", 0), ("price", 0), ("pdef", 0), ("mdef", 0), ("eva", 0), ("str_plus", 0), ("dex_plus", 0),
        ("agi_plus", 0), ("int_plus", 0), ("guard_element_set", A()), ("guard_state_set", A()));
    public static RubyObject Enemy(int id, int elements, int states) => New("RPG::Enemy", ("id", id), ("name", ""), ("battler_name", ""),
        ("battler_hue", 0), ("maxhp", 500), ("maxsp", 500), ("str", 50), ("dex", 50), ("agi", 50), ("int", 50), ("atk", 100), ("pdef", 100),
        ("mdef", 100), ("eva", 0), ("animation1_id", 0), ("animation2_id", 0), ("element_ranks", Table1(elements, 3)),
        ("state_ranks", Table1(states, 3)), ("actions", A(EnemyAction())), ("exp", 0), ("gold", 0), ("item_id", 0), ("weapon_id", 0),
        ("armor_id", 0), ("treasure_prob", 100));
    public static RubyObject EnemyAction() => New("RPG::Enemy::Action", ("kind", 0), ("basic", 0), ("skill_id", 1), ("condition_turn_a", 0),
        ("condition_turn_b", 1), ("condition_hp", 100), ("condition_level", 1), ("condition_switch_id", 0), ("rating", 5));
    public static RubyObject Troop(int id) => New("RPG::Troop", ("id", id), ("name", ""), ("members", A()), ("pages", A(TroopPage())));
    public static RubyObject TroopMember(int enemyId, int x, int y) => New("RPG::Troop::Member", ("enemy_id", enemyId), ("x", x), ("y", y),
        ("hidden", false), ("immortal", false));
    public static RubyObject TroopPage() => New("RPG::Troop::Page",
        ("condition", New("RPG::Troop::Page::Condition", ("turn_valid", false), ("enemy_valid", false), ("actor_valid", false),
            ("switch_valid", false), ("turn_a", 0), ("turn_b", 0), ("enemy_index", 0), ("enemy_hp", 50), ("actor_id", 1), ("actor_hp", 50), ("switch_id", 1))),
        ("span", 0), ("list", A(Command(0))));
    public static RubyObject State(int id) => New("RPG::State", ("id", id), ("name", ""), ("animation_id", 0), ("restriction", 0),
        ("nonresistance", false), ("zero_hp", false), ("cant_get_exp", false), ("cant_evade", false), ("slip_damage", false), ("rating", 5),
        ("hit_rate", 100), ("maxhp_rate", 100), ("maxsp_rate", 100), ("str_rate", 100), ("dex_rate", 100), ("agi_rate", 100), ("int_rate", 100),
        ("atk_rate", 100), ("pdef_rate", 100), ("mdef_rate", 100), ("eva", 0), ("battle_only", true), ("hold_turn", 0), ("auto_release_prob", 0),
        ("shock_release_prob", 0), ("guard_element_set", A()), ("plus_state_set", A()), ("minus_state_set", A()));
    public static RubyObject Animation(int id) => New("RPG::Animation", ("id", id), ("name", ""), ("animation_name", ""), ("animation_hue", 0),
        ("position", 1), ("frame_max", 1), ("frames", A(AnimationFrame())), ("timings", A()));
    public static RubyObject AnimationFrame() => New("RPG::Animation::Frame", ("cell_max", 0), ("cell_data", EmptyCells()));
    /// <summary>RMXP enregistre une table 0×0 lorsqu'une image ne contient aucune cellule.</summary>
    public static RubyUserDefined EmptyCells()
    {
        var bytes = new byte[20];
        BitConverter.TryWriteBytes(bytes, 2);
        return new RubyUserDefined("Table", bytes);
    }
    public static RubyObject AnimationTiming() => New("RPG::Animation::Timing", ("frame", 0), ("se", Audio("", 80)), ("flash_scope", 0),
        ("flash_color", Color(255, 255, 255, 255)), ("flash_duration", 5), ("condition", 0));
    public static RubyObject Tileset(int id)
    {
        var priorities = new RgssTable(384);
        priorities[0] = 5;
        return New("RPG::Tileset", ("id", id), ("name", ""), ("tileset_name", ""),
            ("autotile_names", A(Enumerable.Range(0, 7).Select(_ => (RubyValue)S("")).ToArray())), ("panorama_name", ""), ("panorama_hue", 0),
            ("fog_name", ""), ("fog_hue", 0), ("fog_opacity", 64), ("fog_blend_type", 0), ("fog_zoom", 200), ("fog_sx", 0), ("fog_sy", 0),
            ("battleback_name", ""), ("passages", Table1(384)), ("priorities", Table(priorities)), ("terrain_tags", Table1(384)));
    }
    public static RubyObject CommonEvent(int id) => New("RPG::CommonEvent", ("id", id), ("name", ""), ("trigger", 0), ("switch_id", 1), ("list", A(Command(0))));
    public static RubyObject TestBattler(int actorId) => New("RPG::System::TestBattler", ("actor_id", actorId), ("level", 1), ("weapon_id", 0),
        ("armor1_id", 0), ("armor2_id", 0), ("armor3_id", 0), ("armor4_id", 0));
}
