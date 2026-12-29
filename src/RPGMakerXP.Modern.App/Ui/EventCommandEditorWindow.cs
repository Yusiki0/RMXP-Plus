using System.Windows;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;

namespace RPGMakerXP.Modern.Ui;

/// <summary>Paramètres d'une commande d'événement.</summary>
public sealed class EventCommandEditorWindow : EditorWindow
{
    private readonly CommandState _state;
    private readonly int _indent;
    public EventCommandEdit? EditedCommand { get; private set; }

    /// <param name="command">Commande dont le texte multiligne éventuel est déjà réuni dans son premier paramètre.</param>
    public EventCommandEditorWindow(EditorContext context, EventCommandEdit command)
        : base(EventCommandRegistry.TryGet(command.Code, out var definition) ? definition.Name : L.F($"Commande {command.Code}"),
            CommandForms.Hint(command.Code) is { Length: > 0 } hint ? hint : null, WidthOf(command.Code), 480)
    {
        _indent = command.Indent;
        _state = new CommandState { Code = command.Code, P = command.Parameters.Select(p => p.DeepClone()).ToList(), HasElse = command.HasElse, Goods = command.Goods?.ToList() ?? [] };
        Body = Form.Scroll(CommandForms.Build(_state, context));
        SizeToContent = SizeToContent.Height;
        MinHeight = 220;
    }

    private static double WidthOf(int code) => code switch
    {
        101 or 355 => 760, 102 or 302 or 231 or 232 or 122 or 111 or 121 or 204 => 780, 201 or 202 => 740, 223 or 224 or 205 or 234 => 600, _ => 560
    };

    protected override bool Accept()
    {
        var command = new EventCommandEdit { Code = _state.Code, Indent = _indent, Parameters = _state.P, HasElse = _state.HasElse, Goods = _state.Goods.Count > 0 ? _state.Goods : null };
        if (EventCommandRegistry.Validate(command) is { } issue) throw new ArgumentException(issue);
        EditedCommand = command;
        return true;
    }

    /// <summary>
    /// Ouvre l'éditeur adapté à la commande (sélecteur audio, itinéraire ou formulaire). Renvoie null si l'utilisateur annule.
    /// Une commande sans paramètre est renvoyée telle quelle.
    /// </summary>
    public static EventCommandEdit? Edit(Window? owner, EditorContext context, EventCommandEdit command)
    {
        if (!CommandForms.HasForm(command.Code)) return command;
        switch (command.Code)
        {
            case 132 or 133 or 241 or 245 or 249 or 250:
                var audio = command.Parameters.Select(p => p.DeepClone()).ToList();
                var section = command.Code switch { 132 or 241 => "BGM", 245 => "BGS", 133 or 249 => "ME", _ => "SE" };
                return Form.PickAudio(Ref.At(audio, 0), context, section, owner) ? command with { Parameters = audio } : null;
            case 209:
                var route = new MoveRouteWindow(context, command.Parameters.ElementAtOrDefault(1) as RubyObject, command.Parameters.ElementAtOrDefault(0).AsInt());
                return route.ShowFor(owner) ? command with { Parameters = [new RubyFixnum(route.Target), route.Route] } : null;
            default:
                var window = new EventCommandEditorWindow(context, command);
                return window.ShowFor(owner) ? window.EditedCommand : null;
        }
    }
}
