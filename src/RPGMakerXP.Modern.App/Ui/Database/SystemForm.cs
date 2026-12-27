using System.Windows;
using System.Windows.Controls;
using RPGMakerXP.Modern.Controls;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui.Database;

public static class CommonEventForm
{
    public static UIElement Build(DatabaseWindow window, RubyObject o)
    {
        var c = window.Context;
        var condition = Form.Switch(Ref.Of(o, "switch_id"), c);
        condition.IsEnabled = o.Int("trigger") != 0;
        var top = Form.Columns([1.4, 1, 1.2], Form.Field("Nom", EntryTab.NameField(window, o)),
            Form.Field("Déclenchement", Form.Combo(Ref.Of(o, "trigger"), ["Aucun (appelé)", "Automatique", "Processus parallèle"], changed: () => condition.IsEnabled = o.Int("trigger") != 0)),
            Form.Field("Interrupteur de condition", condition));
        top.Margin = new Thickness(0, 0, 0, 12);
        var panel = new DockPanel { Tag = "fill" };
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        var commands = new CommandListView();
        commands.Bind(o.Arr("list"), c);
        panel.Children.Add(commands);
        return panel;
    }
}

public static class SystemForm
{
    private static readonly (string Field, string Label, string Section)[] Sounds =
    [
        ("title_bgm", "Écran titre", "BGM"), ("battle_bgm", "Combat", "BGM"), ("battle_end_me", "Fin de combat", "ME"), ("gameover_me", "Game Over", "ME"),
        ("cursor_se", "Curseur", "SE"), ("decision_se", "Validation", "SE"), ("cancel_se", "Annulation", "SE"), ("buzzer_se", "Refus", "SE"), ("equip_se", "Équipement", "SE"), ("shop_se", "Achat", "SE"),
        ("save_se", "Sauvegarde", "SE"), ("load_se", "Chargement", "SE"), ("battle_start_se", "Début de combat", "SE"), ("escape_se", "Fuite", "SE"), ("actor_collapse_se", "Acteur vaincu", "SE"), ("enemy_collapse_se", "Ennemi vaincu", "SE")
    ];
    private static readonly (string Field, string Label)[] Words =
    [
        ("gold", "Monnaie"), ("hp", "PV"), ("sp", "PM"), ("str", "Force"), ("dex", "Dextérité"), ("agi", "Agilité"), ("int", "Intelligence"), ("atk", "Attaque"), ("pdef", "Déf. physique"), ("mdef", "Déf. magique"),
        ("weapon", "Arme"), ("armor1", "Bouclier"), ("armor2", "Casque"), ("armor3", "Armure"), ("armor4", "Accessoire"), ("attack", "Attaquer"), ("skill", "Compétence"), ("guard", "Défendre"), ("item", "Objet"), ("equip", "Équiper")
    ];

    public static UIElement Build(DatabaseWindow w)
    {
        var system = w.Data.System;
        var c = w.Context;
        Ref R(string n) => Ref.Of(system, n);

        // ---- Équipe de départ ----
        var party = system.Arr("party_members");
        var members = new StackPanel();
        void ShowParty()
        {
            members.Children.Clear();
            for (var i = 0; i < party.Count; i++)
            {
                var index = i;
                var row = Form.Columns([1, 0], Form.Entry(Ref.At(party.Elements, i), c.Names.Actors, "acteur"), Form.Button("✕", () => { party.Elements.RemoveAt(index); ShowParty(); }, "Retirer"));
                row.Margin = new Thickness(0, 0, 0, 6);
                members.Children.Add(row);
            }
            if (party.Count < 4) members.Children.Add(Form.Button("Ajouter un acteur", () => { party.Elements.Add(new RubyFixnum(c.Names.Actors.Keys.Except(party.Elements.Select(p => p.AsInt())).DefaultIfEmpty(1).Min())); ShowParty(); }));
        }
        ShowParty();

        // ---- Éléments ----
        var elements = w.Data.Elements;
        var elementList = new ListBox { Height = 208 };
        var elementName = new TextBox { MinHeight = 28 };
        void ShowElements(int select)
        {
            elementList.Items.Clear();
            for (var i = 1; i < elements.Count; i++) elementList.Items.Add(new ListBoxItem { Content = $"{i:D3} : {elements[i].AsText()}", Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0) });
            if (elementList.Items.Count > 0) elementList.SelectedIndex = Math.Clamp(select, 0, elementList.Items.Count - 1);
        }
        elementList.SelectionChanged += (_, _) => { if (elementList.SelectedIndex >= 0) elementName.Text = elements[elementList.SelectedIndex + 1].AsText(); };
        elementName.TextChanged += (_, _) =>
        {
            var i = elementList.SelectedIndex + 1;
            if (i < 1 || elements[i].AsText() == elementName.Text) return;
            elements.Elements[i] = RubyValueExtensions.EditString(elements[i] as RubyString, elementName.Text);
            ((ListBoxItem)elementList.SelectedItem).Content = $"{i:D3} : {elementName.Text}";
        };
        ShowElements(0);
        var elementMaximum = Form.Button("Nombre maximum…", () =>
        {
            var prompt = new MaximumWindow(elements.Count - 1);
            if (!prompt.ShowFor(w)) return;
            ProjectDatabase.ResizeStrings(elements, prompt.Value);
            w.Data.ResizeRanks("element_ranks", elements.Count);
            ShowElements(elementList.SelectedIndex);
        });

        var sounds = Form.Fields(4, Sounds.Select(s => (UIElement)Form.Field($"{s.Label} ({s.Section})", Form.Audio(R(s.Field), c, s.Section))).ToArray());
        var words = system.Obj("words");
        var start = Form.Picker(() => $"{c.Names.Maps.GetValueOrDefault(system.Int("start_map_id"), "?")}  ({system.Int("start_x")}, {system.Int("start_y")})", owner =>
        {
            var picker = new MapTilePickerWindow(c, system.Int("start_map_id"), system.Int("start_x"), system.Int("start_y"), title: "Position de départ du héros");
            if (!picker.ShowFor(owner)) return;
            system.Set("start_map_id", picker.SelectedMapId);
            system.Set("start_x", picker.SelectedX);
            system.Set("start_y", picker.SelectedY);
        });
        return Form.Stack(
            Form.Columns([1, 1, 1.5],
                Form.Stack(Form.Group("Équipe de départ", members), Form.Group("Position de départ", start)),
                Form.Group("Éléments", Form.Stack(elementList, elementName, elementMaximum)),
                Form.Group("Graphismes du système", Form.Fields(2,
                    Form.Field("Écran titre", Form.Asset(R("title_name"), c, "Titles", preview: 90)), Form.Field("Game Over", Form.Asset(R("gameover_name"), c, "Gameovers", preview: 90)),
                    Form.Field("Habillage de fenêtre", Form.Asset(R("windowskin_name"), c, "Windowskins", preview: 90)), Form.Field("Transition de combat", Form.Asset(R("battle_transition"), c, "Transitions", preview: 90))))),
            Form.Group("Musiques et sons du système", sounds),
            words == null ? Form.Muted("Vocabulaire absent de System.rxdata.") : Form.Group("Vocabulaire", Form.Fields(5, Words.Select(word => (UIElement)Form.Field(word.Label, Form.TextInput(Ref.Of(words, word.Field)))).ToArray())));
    }
}
