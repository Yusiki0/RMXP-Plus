using System.Windows;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Propriétés d'une carte, nouvelle ou existante : nom, tileset, dimensions, musiques automatiques et rencontres.</summary>
public sealed class MapPropertiesWindow : EditorWindow
{
    private readonly RubyArray _name = new();
    private readonly int _originalWidth, _originalHeight;

    /// <summary>Copie de RPG::Map portant les nouvelles propriétés.</summary>
    public RubyObject Map { get; }
    public string MapName => _name[0].AsText().Trim();

    public MapPropertiesWindow(EditorContext context, RubyObject map, string name, bool isNew)
        : base(isNew ? L.T("Nouvelle carte") : L.T("Propriétés de la carte"), null, 760, 540)
    {
        Map = map;
        _name.Elements.Add(new RubyString(name));
        (_originalWidth, _originalHeight) = (map.Int("width"), map.Int("height"));
        Ref R(string n) => Ref.Of(map, n);

        FrameworkElement Music(string flag, string field, string label, string section)
        {
            var picker = Form.Audio(R(field), context, section);
            picker.IsEnabled = R(flag).Bool;
            return Form.Stack(Form.Check(label, R(flag), () => picker.IsEnabled = R(flag).Bool), picker);
        }
        var encounters = new Database.ObjectList(Wrap(map.Arr("encounter_list")), t => $"{t.Int("id"):D3} : {context.Names.Troops.GetValueOrDefault(t.Int("id"), "?")}", 190, () => Troop(1),
            (t, owner) => new ContentWindow(L.T("Rencontre"), Form.Field(L.T("Groupe d'ennemis"), Form.Entry(Ref.Of(t, "id"), context.Names.Troops, L.T("groupe"))), 420, 220).ShowFor(owner));
        encounters.Changed += () =>
        {
            var list = map.Arr("encounter_list");
            list.Elements.Clear();
            list.Elements.AddRange(_encounters.Elements.Select(t => (RubyValue)new RubyFixnum(t.Int("id"))));
        };
        Body = Form.Columns([1, 1],
            Form.Stack(Form.Field(L.T("Nom"), Form.TextInput(Ref.At(_name.Elements, 0))), Form.Field(L.T("Tileset"), Form.Entry(R("tileset_id"), context.Names.Tilesets, L.T("tileset"))),
                Form.Fields(2, Form.Field(L.T("Largeur (20 à 500)"), Form.Number(R("width"), 20, 500, 110)), Form.Field(L.T("Hauteur (15 à 500)"), Form.Number(R("height"), 15, 500, 110))),
                Form.Group(L.T("Sons automatiques"), Form.Stack(Music("autoplay_bgm", "bgm", L.T("Musique de fond (BGM)"), "BGM"), Music("autoplay_bgs", "bgs", L.T("Ambiance sonore (BGS)"), "BGS")))),
            Form.Group(L.T("Rencontres aléatoires"), Form.Stack(encounters, Form.Field(L.T("Nombre moyen de pas entre deux combats"), Form.Number(R("encounter_step"), 1, 999, 110)))));
    }

    // La liste native ne contient que des identifiants : ils sont enveloppés pour l'éditeur de liste.
    private readonly RubyArray _encounters = new();
    private RubyArray Wrap(RubyArray ids) { _encounters.Elements.AddRange(ids.Elements.Select(id => (RubyValue)Troop(id.AsInt()))); return _encounters; }
    private static RubyObject Troop(int id) { var o = new RubyObject("Encounter"); o.Set("id", id); return o; }

    protected override bool Accept()
    {
        if (MapName.Length == 0) throw new ArgumentException(L.T("Donnez un nom à la carte."));
        return (Map.Int("width") >= _originalWidth && Map.Int("height") >= _originalHeight) || ModernDialog.Show(this,
            L.T("La carte devient plus petite : les tuiles et les événements situés au-delà seront supprimés. Continuer ?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }
}
