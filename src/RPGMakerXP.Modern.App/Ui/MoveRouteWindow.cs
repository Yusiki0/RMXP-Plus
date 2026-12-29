using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Itinéraire (RPG::MoveRoute) : déplacement personnalisé d'une page ou commande « Déplacement ».</summary>
public sealed class MoveRouteWindow : EditorWindow
{
    private static string[] Speeds => [L.T("1 : Très lente"), L.T("2 : Lente"), L.T("3 : Modérée"), L.T("4 : Normale"), L.T("5 : Rapide"), L.T("6 : Très rapide")];
    private static string[] Frequencies => [L.T("1 : Très basse"), L.T("2 : Basse"), L.T("3 : Modérée"), L.T("4 : Normale"), L.T("5 : Haute"), L.T("6 : Très haute")];
    private static readonly HashSet<int> WithParameters = [14, 15, 27, 28, 29, 30, 41, 42, 43, 44, 45];

    private readonly EditorContext _context;
    private readonly RubyArray _commands;
    private readonly ListBox _list = new() { SelectionMode = SelectionMode.Extended };
    private readonly RubyArray _target = new();

    public RubyObject Route { get; }
    public int Target => _target[0].AsInt();

    public MoveRouteWindow(EditorContext context, RubyObject? route, int? target = null)
        : base(L.T("Itinéraire"), L.T("Les actions s'ajoutent avant la ligne choisie. Double-cliquez sur une étape pour la modifier."), 980, 720)
    {
        _context = context;
        Route = route?.DeepClone() ?? RpgFactory.MoveRoute(repeat: target == null);
        _commands = Route.Arr("list");
        if (_commands.Count == 0 || EventCommandList.Code(_commands[^1]) != 0) _commands.Elements.Add(RpgFactory.MoveCommand(0));
        _target.Elements.Add(new RubyFixnum(target ?? 0));

        var left = new DockPanel();
        if (target != null)
        {
            var field = Form.Field(L.T("Cible"), Form.Combo(Ref.At(_target.Elements, 0), CommandForms.Characters(context)));
            field.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(field, Dock.Top);
            left.Children.Add(field);
        }
        var options = Form.Stack(Form.Check(L.T("Répéter les actions"), Ref.Of(Route, "repeat")), Form.Check(L.T("Ignorer les déplacements impossibles"), Ref.Of(Route, "skippable")));
        options.Margin = new Thickness(0, 10, 0, 0);
        DockPanel.SetDock(options, Dock.Bottom);
        left.Children.Add(options);
        var tools = Form.Line(Form.Button("▲", () => Move(-1), L.T("Monter")), Form.Button("▼", () => Move(1), L.T("Descendre")), Form.Button(L.T("Supprimer"), Delete));
        tools.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(tools, Dock.Bottom);
        left.Children.Add(tools);
        left.Children.Add(_list);

        _list.MouseDoubleClick += (_, _) => EditSelected();
        _list.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete) { Delete(); e.Handled = true; }
            else if (e.Key == Key.Space) { EditSelected(); e.Handled = true; }
        };

        Body = Form.Columns([1.15, 1, 1, 1], left,
            Actions(L.T("DÉPLACEMENT"), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15]),
            Actions(L.T("DIRECTION ET VALEURS"), [16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30]),
            Actions(L.T("OPTIONS"), [31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45]));
        Refresh(_commands.Count - 1);
    }

    private ScrollViewer Actions(string title, int[] codes)
    {
        var panel = new StackPanel();
        panel.Children.Add(Form.Muted(title, new Thickness(2, 0, 0, 6)));
        foreach (var code in codes)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = L.T(CommandSummary.MoveCommandNames[code]) + (WithParameters.Contains(code) ? "…" : ""), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 },
                Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 3), HorizontalContentAlignment = HorizontalAlignment.Left
            };
            button.Click += (_, _) =>
            {
                if (Configure(RpgFactory.MoveCommand(code, Defaults(code))) is not { } command) return;
                var index = _list.SelectedIndex < 0 ? _commands.Count - 1 : Math.Min(_list.SelectedIndex, _commands.Count - 1);
                _commands.Elements.Insert(index, command);
                Refresh(index + 1);
            };
            panel.Children.Add(button);
        }
        return Form.Scroll(panel);
    }

    private static RubyValue[] Defaults(int code) => code switch
    {
        14 => [new RubyFixnum(0), new RubyFixnum(0)],
        15 => [new RubyFixnum(4)],
        27 or 28 => [new RubyFixnum(1)],
        29 or 30 => [new RubyFixnum(4)],
        41 => [new RubyString(""), new RubyFixnum(0), new RubyFixnum(2), new RubyFixnum(0)],
        42 => [new RubyFixnum(255)],
        43 => [new RubyFixnum(0)],
        44 => [RpgFactory.Audio("", 80)],
        45 => [new RubyString("")],
        _ => []
    };

    /// <summary>Demande les paramètres d'une action ; null si l'utilisateur annule.</summary>
    private RubyObject? Configure(RubyObject command)
    {
        var code = command.Int("code");
        if (!WithParameters.Contains(code)) return command;
        var p = command.Arr("parameters").Elements;
        switch (code)
        {
            case 27 or 28:
                var picker = new SwitchVariableWindow(_context, false, p[0].AsInt(1));
                if (!picker.ShowFor(this)) return null;
                p[0] = new RubyFixnum(picker.SelectedId);
                return command;
            case 41:
                var graphic = new GraphicPickerWindow(_context, p[0].AsText(), p.ElementAtOrDefault(1).AsInt(), p.ElementAtOrDefault(2).AsInt(2), p.ElementAtOrDefault(3).AsInt(), allowTile: false, allowOpacity: false);
                if (!graphic.ShowFor(this)) return null;
                command.Set("parameters", RpgFactory.A(new RubyString(graphic.CharacterName), new RubyFixnum(graphic.Hue), new RubyFixnum(graphic.Direction), new RubyFixnum(graphic.Pattern)));
                return command;
            case 44:
                return Form.PickAudio(Ref.At(p, 0), _context, "SE", this) ? command : null;
        }
        UIElement body = code switch
        {
            14 => Form.Fields(2, Form.Field(L.T("Cases vers la droite (X)"), Form.Number(Ref.At(p, 0), -100, 100)), Form.Field(L.T("Cases vers le bas (Y)"), Form.Number(Ref.At(p, 1), -100, 100))),
            15 => Form.Field(L.T("Durée en frames (20 = 1 seconde)"), Form.Number(Ref.At(p, 0), 1, 999)),
            29 => Form.Field(L.T("Vitesse"), Form.Combo(Ref.At(p, 0), Speeds, first: 1)),
            30 => Form.Field(L.T("Fréquence"), Form.Combo(Ref.At(p, 0), Frequencies, first: 1)),
            42 => Form.Field(L.T("Opacité"), Form.Number(Ref.At(p, 0), 0, 255)),
            43 => Form.Field(L.T("Mode de fusion"), Form.Combo(Ref.At(p, 0), CommandSummary.BlendTypes)),
            _ => Form.Field(L.T("Script Ruby"), new CodeField(Ref.At(p, 0)) { Height = 180 })
        };
        return new ContentWindow(L.T(CommandSummary.MoveCommandNames[code]), body, code == 45 ? 620 : 420, code == 45 ? 380 : 220).ShowFor(this) ? command : null;
    }

    private void EditSelected()
    {
        var index = _list.SelectedIndex;
        if (index < 0 || index >= _commands.Count - 1 || !WithParameters.Contains(EventCommandList.Code(_commands[index]))) return;
        if (Configure(((RubyObject)_commands[index]).DeepClone()) is not { } edited) return;
        _commands.Elements[index] = edited;
        Refresh(index);
    }

    private void Delete()
    {
        var indices = _list.SelectedItems.OfType<ListBoxItem>().Select(i => _list.Items.IndexOf(i)).Where(i => i < _commands.Count - 1).OrderDescending().ToArray();
        if (indices.Length == 0) return;
        foreach (var index in indices) _commands.Elements.RemoveAt(index);
        Refresh(indices[^1]);
    }

    private void Move(int delta)
    {
        int from = _list.SelectedIndex, to = from + delta;
        if (from < 0 || from >= _commands.Count - 1 || to < 0 || to >= _commands.Count - 1) return;
        (_commands.Elements[from], _commands.Elements[to]) = (_commands[to], _commands[from]);
        Refresh(to);
    }

    private void Refresh(int select)
    {
        _list.Items.Clear();
        foreach (var command in _commands.Elements)
        {
            var end = EventCommandList.Code(command) == 0;
            _list.Items.Add(new ListBoxItem
            {
                Content = end ? Form.Muted(L.T("Fin de l'itinéraire")) : new TextBlock { Text = CommandSummary.DescribeMove(command, _context.Names), TextTrimming = TextTrimming.CharacterEllipsis },
                Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0)
            });
        }
        _list.SelectedIndex = Math.Clamp(select, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    protected override bool Accept() => true;
}

/// <summary>Petite fenêtre autour d'un contenu déjà relié à ses données.</summary>
public sealed class ContentWindow : EditorWindow
{
    private readonly Func<bool>? _accept;
    public ContentWindow(string title, UIElement body, double width, double height, string? hint = null, Func<bool>? accept = null, bool showCancel = true) : base(title, hint, width, height, accept: showCancel ? L.T("Valider") : L.T("Fermer"), showCancel: showCancel)
    {
        _accept = accept;
        Body = body;
    }
    protected override bool Accept() => _accept?.Invoke() ?? true;
}
