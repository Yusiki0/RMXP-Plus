using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>
/// Opérations sur une liste native de RPG::EventCommand (page d'événement, événement commun ou page de combat).
/// Les blocs (choix, conditions, boucles, combats, textes multilignes) sont toujours traités comme un tout, avec
/// la commande vide (code 0) que RMXP conserve à la fin de chaque branche.
/// </summary>
public static class EventCommandList
{
    public const int MessageLinesPerWindow = 4;

    public static int Code(RubyValue? value) => value is RubyObject c ? c.Int("code", -1) : -1;
    public static int Indent(RubyValue? value) => value is RubyObject c ? c.Int("indent", -1) : -1;
    public static RubyArray Parameters(RubyValue? value) => (value as RubyObject)?.GetInstanceVariable<RubyArray>("parameters") ?? new RubyArray();

    public static EventCommandEdit ToEdit(RubyValue value) => new()
    {
        Code = Math.Max(0, Code(value)),
        Indent = Math.Max(0, Indent(value)),
        Parameters = Parameters(value).Elements.Select(p => p.DeepClone()).ToArray()
    };

    public static RubyObject ToRuby(EventCommandEdit e) =>
        RpgFactory.Command(e.Code, e.Indent, e.Parameters.Select(p => p.DeepClone()).ToArray());

    private static RubyObject Blank(int indent) => RpgFactory.Command(0, indent);

    public static int ContinuationCode(int code) => code switch { 101 => 401, 108 => 408, 209 => 509, 302 => 605, 355 => 655, _ => -1 };
    private static int EndCode(int code) => code switch { 102 => 404, 111 => 412, 112 => 413, 301 => 604, _ => -1 };
    private static bool IsBranch(int owner, int code) => owner switch
    {
        102 => code is 402 or 403, 111 => code == 411, 301 => code is 601 or 602 or 603, _ => false
    };

    /// <summary>Index de la commande qui possède une ligne de continuation, une branche ou une fin de bloc.</summary>
    public static int OwnerIndex(RubyArray list, int index)
    {
        var code = Code(list[index]);
        var owner = code switch
        {
            401 => 101, 408 => 108, 509 => 209, 605 => 302, 655 => 355,
            402 or 403 or 404 => 102, 411 or 412 => 111, 413 => 112, 601 or 602 or 603 or 604 => 301, _ => -1
        };
        if (owner < 0) return index;
        var continuation = ContinuationCode(owner) == code;
        for (var i = index - 1; i >= 0; i--)
        {
            var current = Code(list[i]);
            if (continuation && current != owner && current != code) return index;
            if (current == owner && (continuation || Indent(list[i]) == Indent(list[index]))) return i;
        }
        return index;
    }

    public static int BlockEnd(RubyArray list, int index)
    {
        var code = Code(list[index]);
        if (code == 509) throw new InvalidOperationException(L.T("Les étapes d’une route se modifient depuis la commande Déplacer."));
        var end = index;
        var continuation = ContinuationCode(code);
        if (continuation >= 0)
        {
            while (end + 1 < list.Count && Code(list[end + 1]) == continuation) end++;
            // Un combat sans fuite ni défaite n'a pas de branches.
            return end;
        }
        var endCode = EndCode(code);
        if (endCode < 0) return index;
        var indent = Indent(list[index]);
        if (code == 301 && (index + 1 >= list.Count || Code(list[index + 1]) != 601)) return index;
        for (var i = index + 1; i < list.Count; i++)
            if (Code(list[i]) == endCode && Indent(list[i]) == indent) return i;
        throw new InvalidDataException(L.F($"Le bloc de commande {code} est incomplet."));
    }

    public static string ReadText(RubyArray list, int index)
    {
        var continuation = ContinuationCode(Code(list[index]));
        var lines = new List<string> { Parameters(list[index]).Elements.FirstOrDefault().AsText() };
        for (var i = index + 1; i < list.Count && continuation >= 0 && Code(list[i]) == continuation; i++)
            lines.Add(Parameters(list[i]).Elements.FirstOrDefault().AsText());
        return string.Join("\n", lines);
    }

    public static bool HasElse(RubyArray list, int index)
    {
        if (Code(list[index]) != 111) return false;
        var end = BlockEnd(list, index);
        for (var i = index + 1; i < end; i++)
            if (Code(list[i]) == 411 && Indent(list[i]) == Indent(list[index])) return true;
        return false;
    }

    /// <summary>Articles d'une boutique : [type, id] pour 302 et chacune de ses suites 605.</summary>
    public static List<(int Kind, int Id)> ReadGoods(RubyArray list, int index)
    {
        var goods = new List<(int, int)>();
        for (var i = index; i <= BlockEnd(list, index); i++)
        {
            var p = Parameters(list[i]);
            if (p.Count >= 2) goods.Add((p[0].AsInt(), p[1].AsInt()));
        }
        return goods;
    }

    /// <summary>Construit le bloc natif complet d'une commande : suites de texte, branches vides, étapes de route.</summary>
    public static List<RubyValue> Build(EventCommandEdit command, IReadOnlyList<(int Code, List<RubyValue> Content)>? existing = null)
    {
        var indent = command.Indent;
        var block = new List<RubyValue>();
        List<RubyValue> Content(int code, int occurrence)
        {
            var found = existing?.Where(b => b.Code == code).ElementAtOrDefault(occurrence).Content;
            var content = found ?? [];
            if (content.Count == 0 || Code(content[^1]) != 0 || Indent(content[^1]) != indent + 1) content.Add(Blank(indent + 1));
            return content;
        }

        switch (command.Code)
        {
            case 101 or 108 or 355 when command.Parameters.Count == 1 && command.Parameters[0] is RubyString text:
                var lines = text.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
                for (var i = 0; i < lines.Length; i++)
                {
                    var first = command.Code == 101 ? i % MessageLinesPerWindow == 0 : i == 0;
                    var line = lines.Length == 1 ? text.DeepClone() : new RubyString(lines[i]);
                    block.Add(RpgFactory.Command(first ? command.Code : ContinuationCode(command.Code), indent, line));
                }
                break;
            case 102:
                block.Add(ToRuby(command));
                var choices = (RubyArray)command.Parameters[0];
                for (var i = 0; i < choices.Count; i++)
                {
                    block.Add(RpgFactory.Command(402, indent, new RubyFixnum(i), choices[i].DeepClone()));
                    block.AddRange(Content(402, i));
                }
                if (command.Parameters.Count > 1 && command.Parameters[1].AsInt() == 5)
                {
                    block.Add(RpgFactory.Command(403, indent));
                    block.AddRange(Content(403, 0));
                }
                block.Add(RpgFactory.Command(404, indent));
                break;
            case 111:
                block.Add(ToRuby(command));
                block.AddRange(Content(111, 0));
                if (command.HasElse)
                {
                    block.Add(RpgFactory.Command(411, indent));
                    block.AddRange(Content(411, 0));
                }
                block.Add(RpgFactory.Command(412, indent));
                break;
            case 112:
                block.Add(ToRuby(command));
                block.AddRange(Content(112, 0));
                block.Add(RpgFactory.Command(413, indent));
                break;
            case 209:
                block.Add(ToRuby(command));
                if (command.Parameters.ElementAtOrDefault(1) is RubyObject route)
                    foreach (var step in route.Arr("list").Elements.Where(step => Code(step) != 0))
                        block.Add(RpgFactory.Command(509, indent, step.DeepClone()));
                break;
            case 301:
                block.Add(ToRuby(command));
                var canEscape = command.Parameters.ElementAtOrDefault(1).AsBool();
                var canLose = command.Parameters.ElementAtOrDefault(2).AsBool();
                if (!canEscape && !canLose) break;
                block.Add(RpgFactory.Command(601, indent));
                block.AddRange(Content(601, 0));
                if (canEscape) { block.Add(RpgFactory.Command(602, indent)); block.AddRange(Content(602, 0)); }
                if (canLose) { block.Add(RpgFactory.Command(603, indent)); block.AddRange(Content(603, 0)); }
                block.Add(RpgFactory.Command(604, indent));
                break;
            case 302 when command.Goods is { Count: > 0 } goods:
                for (var i = 0; i < goods.Count; i++)
                    block.Add(RpgFactory.Command(i == 0 ? 302 : 605, indent, new RubyFixnum(goods[i].Kind), new RubyFixnum(goods[i].Id)));
                break;
            default:
                block.Add(ToRuby(command));
                break;
        }
        return block;
    }

    public static int Insert(RubyArray list, int index, EventCommandEdit command)
    {
        Validate(command);
        if (index < 0 || index > list.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var block = Build(command);
        list.Elements.InsertRange(index, block);
        ValidateStructure(list);
        return block.Count;
    }

    /// <summary>Remplace une commande en conservant le contenu de ses branches.</summary>
    public static int Replace(RubyArray list, int index, EventCommandEdit command)
    {
        Validate(command);
        var original = Code(list[index]);
        var end = BlockEnd(list, index);
        List<(int Code, List<RubyValue> Content)>? branches = null;
        if (original == command.Code && EndCode(original) >= 0)
        {
            branches = SplitBranches(list, index, end);
            var kept = new HashSet<List<RubyValue>>(ReferenceEqualityComparer.Instance);
            var probe = Build(command, branches);
            foreach (var branch in branches)
                if (branch.Content.All(probe.Contains)) kept.Add(branch.Content);
            if (branches.Any(b => !kept.Contains(b.Content) && b.Content.Any(c => Code(c) != 0)))
                throw new InvalidOperationException(L.T("Cette modification supprimerait une branche qui contient des commandes. Supprimez ou déplacez d’abord ces commandes."));
            list.Elements.RemoveRange(index, end - index + 1);
            list.Elements.InsertRange(index, probe);
            ValidateStructure(list);
            return probe.Count;
        }
        list.Elements.RemoveRange(index, end - index + 1);
        var block = Build(command);
        list.Elements.InsertRange(index, block);
        ValidateStructure(list);
        return block.Count;
    }

    private static List<(int Code, List<RubyValue> Content)> SplitBranches(RubyArray list, int index, int end)
    {
        var owner = Code(list[index]);
        var indent = Indent(list[index]);
        var branches = new List<(int, List<RubyValue>)>();
        var current = new List<RubyValue>();
        if (owner is 111 or 112) branches.Add((owner, current));
        for (var i = index + 1; i < end; i++)
        {
            if (Indent(list[i]) == indent && IsBranch(owner, Code(list[i])))
            {
                current = [];
                branches.Add((Code(list[i]), current));
            }
            else current.Add(list[i]);
        }
        return branches;
    }

    public static void Delete(RubyArray list, int index)
    {
        var end = BlockEnd(list, index);
        list.Elements.RemoveRange(index, end - index + 1);
        ValidateStructure(list);
    }

    public static IReadOnlyList<EventCommandEdit> Copy(RubyArray list, int index) =>
        list.Elements.GetRange(index, BlockEnd(list, index) - index + 1).Select(ToEdit).ToArray();

    /// <summary>Insère un bloc copié en l'adaptant à l'indentation du point d'insertion.</summary>
    public static void Paste(RubyArray list, int index, IReadOnlyList<EventCommandEdit> block, int? indent = null)
    {
        if (block.Count == 0 || index < 0 || index > list.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var delta = indent is { } target ? target - block.Min(c => c.Indent) : 0;
        list.Elements.InsertRange(index, block.Select(c => ToRuby(c with { Indent = c.Indent + delta })));
        ValidateStructure(list);
    }

    public static void Move(RubyArray list, int from, int to)
    {
        if (Code(list[from]) == 509 || Code(list[to]) == 509)
            throw new InvalidOperationException(L.T("Une étape de déplacement ne peut être réordonnée qu’avec sa commande Déplacer."));
        if (from == to) return;
        var fromEnd = BlockEnd(list, from);
        if (to > from && to <= fromEnd) throw new InvalidOperationException(L.T("Un bloc ne peut pas être déplacé à l’intérieur de lui-même."));
        var toEnd = BlockEnd(list, to);
        var moved = list.Elements.GetRange(from, fromEnd - from + 1);
        list.Elements.RemoveRange(from, moved.Count);
        list.Elements.InsertRange(to > from ? toEnd + 1 - moved.Count : to, moved);
        ValidateStructure(list);
    }

    /// <summary>
    /// Répare les commandes écrites par les premières versions de cet éditeur dans un format étranger à RMXP
    /// (en-tête de message à quatre paramètres, argent, combat et effets d'écran). Renvoie le nombre de corrections.
    /// </summary>
    public static int RepairLegacy(RubyArray list)
    {
        var repaired = 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is not RubyObject command) continue;
            var p = Parameters(command);
            RubyValue[]? native = null;
            switch (Code(command))
            {
                case 101 when p.Count == 4 && p[0] is RubyString header:
                    if (header.Text.Length == 0 && i + 1 < list.Count && Code(list[i + 1]) == 401)
                    {
                        native = [Parameters(list[i + 1]).Elements.FirstOrDefault() ?? header];
                        list.Elements.RemoveAt(i + 1);
                    }
                    else native = [header];
                    break;
                case 125 when p.Count == 4: native = [p[0], p[2], p[3]]; break;
                case 301 when p.Count == 4: native = [p[1], p[2], p[3]]; break;
                case 223 when p.Count == 3 && p[1] is RubyArray { Count: 4 } t:
                    native = [RpgFactory.Tone(t[0].AsInt(), t[1].AsInt(), t[2].AsInt(), t[3].AsInt()), p[0]]; break;
                case 224 when p.Count == 3 && p[0] is RubyArray { Count: 4 } c:
                    native = [RpgFactory.Color(c[0].AsInt(), c[1].AsInt(), c[2].AsInt(), c[3].AsInt()), p[1]]; break;
                case 225 when p.Count == 4: native = [p[0], p[1], p[2]]; break;
                case 601 or 602 or 603:
                    var owner = i;
                    while (owner >= 0 && Code(list[owner]) != 301) owner--;
                    if (owner >= 0 && Indent(command) == Indent(list[owner]) + 1) { command.Set("indent", Indent(list[owner])); repaired++; }
                    break;
            }
            if (native == null) continue;
            command.Set("parameters", RpgFactory.A(native));
            repaired++;
        }
        return repaired;
    }

    private static void Validate(EventCommandEdit command)
    {
        if (EventCommandRegistry.Validate(command) is { } issue) throw new ArgumentException(issue, nameof(command));
    }

    public static void ValidateStructure(RubyArray list)
    {
        var stack = new Stack<(int Code, int Indent)>();
        foreach (var value in list.Elements)
        {
            if (value is not RubyObject) throw new InvalidDataException(L.T("Une commande doit être un RPG::EventCommand."));
            var code = Code(value);
            var indent = Indent(value);
            if (indent < 0) throw new InvalidDataException(L.T("Indentation négative."));
            if (code is 111 or 112) stack.Push((code, indent));
            else if (code == 411 && (stack.Count == 0 || stack.Peek() != (111, indent))) throw new InvalidDataException(L.T("Sinon sans condition correspondante."));
            else if (code == 412 && (stack.Count == 0 || stack.Pop() != (111, indent))) throw new InvalidDataException(L.T("Fin de condition incohérente."));
            else if (code == 413 && (stack.Count == 0 || stack.Pop() != (112, indent))) throw new InvalidDataException(L.T("Fin de boucle incohérente."));
        }
        if (stack.Count > 0) throw new InvalidDataException(L.T("Structure de contrôle incomplète."));
    }
}
