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
        var top = Form.Columns([1.4, 1, 1.2], Form.Field(L.T("Nom"), EntryTab.NameField(window, o)),
            Form.Field(L.T("Déclenchement"), Form.Combo(Ref.Of(o, "trigger"), [L.T("Aucun (appelé)"), L.T("Automatique"), L.T("Processus parallèle")], changed: () => condition.IsEnabled = o.Int("trigger") != 0)),
            Form.Field(L.T("Interrupteur de condition"), condition));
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
    private static (string Field, string Label, string Section)[] Sounds =>
    [
        ("title_bgm", L.T("Écran titre"), "BGM"), ("battle_bgm", L.T("Combat"), "BGM"), ("battle_end_me", L.T("Fin de combat"), "ME"), ("gameover_me", L.T("Game Over"), "ME"),
        ("cursor_se", L.T("Curseur"), "SE"), ("decision_se", L.T("Validation"), "SE"), ("cancel_se", L.T("Annulation"), "SE"), ("buzzer_se", L.T("Refus"), "SE"), ("equip_se", L.T("Équipement"), "SE"), ("shop_se", L.T("Achat"), "SE"),
        ("save_se", L.T("Sauvegarde"), "SE"), ("load_se", L.T("Chargement"), "SE"), ("battle_start_se", L.T("Début de combat"), "SE"), ("escape_se", L.T("Fuite"), "SE"), ("actor_collapse_se", L.T("Acteur vaincu"), "SE"), ("enemy_collapse_se", L.T("Ennemi vaincu"), "SE")
    ];
    private static (string Field, string Label)[] Words =>
    [
        ("gold", L.T("Monnaie")), ("hp", L.T("PV")), ("sp", L.T("PM")), ("str", L.T("Force")), ("dex", L.T("Dextérité")), ("agi", L.T("Agilité")), ("int", L.T("Intelligence")), ("atk", L.T("Attaque")), ("pdef", L.T("Déf. physique")), ("mdef", L.T("Déf. magique")),
        ("weapon", L.T("Arme")), ("armor1", L.T("Bouclier")), ("armor2", L.T("Casque")), ("armor3", L.T("Armure")), ("armor4", L.T("Accessoire")), ("attack", L.T("Attaquer")), ("skill", L.T("Compétence")), ("guard", L.T("Défendre")), ("item", L.T("Objet")), ("equip", L.T("Équiper"))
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
                var row = Form.Columns([1, 0], Form.Entry(Ref.At(party.Elements, i), c.Names.Actors, L.T("acteur")), Form.Button("✕", () => { party.Elements.RemoveAt(index); ShowParty(); }, L.T("Retirer")));
                row.Margin = new Thickness(0, 0, 0, 6);
                members.Children.Add(row);
            }
            if (party.Count < 4) members.Children.Add(Form.Button(L.T("Ajouter un acteur"), () => { party.Elements.Add(new RubyFixnum(c.Names.Actors.Keys.Except(party.Elements.Select(p => p.AsInt())).DefaultIfEmpty(1).Min())); ShowParty(); }));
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
        var elementMaximum = Form.Button(L.T("Nombre maximum…"), () =>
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
            var picker = new MapTilePickerWindow(c, system.Int("start_map_id"), system.Int("start_x"), system.Int("start_y"), title: L.T("Position de départ du héros"));
            if (!picker.ShowFor(owner)) return;
            system.Set("start_map_id", picker.SelectedMapId);
            system.Set("start_x", picker.SelectedX);
            system.Set("start_y", picker.SelectedY);
        });
        return Form.Stack(
            Form.Columns([1, 1, 1.5],
                Form.Stack(Form.Group(L.T("Équipe de départ"), members), Form.Group(L.T("Position de départ"), start)),
                Form.Group(L.T("Éléments"), Form.Stack(elementList, elementName, elementMaximum)),
                Form.Group(L.T("Graphismes du système"), Form.Fields(2,
                    Form.Field(L.T("Écran titre"), Form.Asset(R("title_name"), c, "Titles", preview: 90)), Form.Field(L.T("Game Over"), Form.Asset(R("gameover_name"), c, "Gameovers", preview: 90)),
                    Form.Field(L.T("Habillage de fenêtre"), Form.Asset(R("windowskin_name"), c, "Windowskins", preview: 90)), Form.Field(L.T("Transition de combat"), Form.Asset(R("battle_transition"), c, "Transitions", preview: 90))))),
            Form.Group(L.T("Musiques et sons du système"), sounds),
            words == null ? Form.Muted(L.T("Vocabulaire absent de System.rxdata.")) : Form.Group(L.T("Vocabulaire"), Form.Fields(5, Words.Select(word => (UIElement)Form.Field(word.Label, Form.TextInput(Ref.Of(words, word.Field)))).ToArray())));
    }
}
