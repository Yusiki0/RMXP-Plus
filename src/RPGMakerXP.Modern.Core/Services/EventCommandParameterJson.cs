using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

public static class EventCommandParameterJson
{
    public static IReadOnlyList<RubyValue> Deserialize(string json)
    {
        var node = JsonNode.Parse(json) as JsonArray
            ?? throw new FormatException(L.T("Les paramètres d'une commande doivent être un tableau JSON."));
        return node.Select(FromJson).ToArray();
    }

    public static IReadOnlyList<RubyValue> DeserializeFromEditor(string json)
    {
        try { return Deserialize(json); }
        catch (JsonException exception) { throw new FormatException(L.F($"JSON invalide : {exception.Message}"), exception); }
    }

    public static string Serialize(IEnumerable<RubyValue> values) =>
        new JsonArray(values.Select(ToJson).ToArray()).ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static JsonNode? ToJson(RubyValue value) => value switch
    {
        RubyNil => null,
        RubyBool boolean => JsonValue.Create(boolean.Value),
        RubyFixnum number => JsonValue.Create(number.Value),
        RubyFloat number => Tagged("$float", JsonValue.Create(number.RawString)),
        RubyBignum number => new JsonObject
        {
            ["$bignum"] = new JsonObject
            {
                ["value"] = number.ValueText,
                ["sign"] = number.Sign.ToString(),
                ["rawBytes"] = Convert.ToHexString(number.RawBytes)
            }
        },
        RubyString text => SerializeString(text),
        RubySymbol symbol => Tagged("$symbol", JsonValue.Create(symbol.Name)),
        RubyArray array => new JsonArray(array.Elements.Select(ToJson).ToArray()),
        RubyHash hash => SerializeHash(hash),
        RubyObject obj => TaggedObject("$object", obj.ClassName, obj.InstanceVariables),
        RubyStruct structure => TaggedObject("$struct", structure.StructName, structure.Members),
        RubyClassOrModule type => new JsonObject { ["$classOrModule"] = type.Tag.ToString(), ["name"] = type.Name },
        RubyUserDefined user => new JsonObject { ["$userDefined"] = user.ClassName, ["data"] = Convert.ToHexString(user.Data) },
        RubyUserMarshal user => new JsonObject { ["$userMarshal"] = user.ClassName, ["data"] = ToJson(user.Data) },
        _ => throw new NotSupportedException(L.F($"Le type de paramètre Ruby « {value.GetType().Name} » ne peut pas être édité en JSON."))
    };

    private static RubyValue FromJson(JsonNode? node)
    {
        if (node is null) return RubyNil.Instance;
        if (node is JsonArray array)
        {
            var result = new RubyArray();
            result.Elements.AddRange(array.Select(FromJson));
            return result;
        }

        if (node is JsonObject obj)
        {
            if (obj.TryGetPropertyValue("$symbol", out var symbol))
                return new RubySymbol(symbol?.GetValue<string>() ?? string.Empty);
            if (obj.TryGetPropertyValue("$bignum", out var big))
            {
                if (big is JsonObject fields)
                    return new RubyBignum(fields["value"]?.GetValue<string>() ?? "0")
                    {
                        Sign = fields["sign"]?.GetValue<string>()?.FirstOrDefault() ?? '+',
                        RawBytes = Convert.FromHexString(fields["rawBytes"]?.GetValue<string>() ?? string.Empty)
                    };
                if (big is JsonValue textValue && textValue.TryGetValue<string>(out var bigText))
                    return new RubyBignum(bigText);
            }
            if (obj.TryGetPropertyValue("$float", out var floatNode))
            {
                var raw = floatNode?.GetValue<string>() ?? "0";
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    throw new FormatException(L.T("La valeur $float doit contenir un nombre valide."));
                return new RubyFloat(number, raw);
            }
            if (obj.TryGetPropertyValue("$string", out _) && obj["rawBytes"] is JsonValue rawBytes)
                return new RubyString(Convert.FromHexString(rawBytes.GetValue<string>()));
            if (obj.TryGetPropertyValue("$hash", out var hashNode) && hashNode is JsonArray entries)
            {
                var hash = new RubyHash();
                foreach (var item in entries)
                {
                    if (item is not JsonArray { Count: 2 } pair)
                        throw new FormatException(L.T("Chaque entrée $hash doit contenir une paire clé/valeur."));
                    hash.Entries.Add(new(FromJson(pair[0]), FromJson(pair[1])));
                }
                if (obj.TryGetPropertyValue("$default", out var defaultNode))
                    hash.DefaultValue = FromJson(defaultNode);
                return hash;
            }
            if (obj.TryGetPropertyValue("$object", out var classNode))
                return ReadObject(obj, classNode?.GetValue<string>() ?? "Object");
            if (obj.TryGetPropertyValue("$struct", out var structNode))
            {
                var result = new RubyStruct(structNode?.GetValue<string>() ?? "Struct");
                foreach (var (key, value) in ReadMembers(obj))
                    result.Members[key] = FromJson(value);
                return result;
            }
            if (obj.TryGetPropertyValue("$classOrModule", out var tagNode))
                return new RubyClassOrModule(tagNode?.GetValue<string>()?.FirstOrDefault() ?? 'C', obj["name"]?.GetValue<string>() ?? string.Empty);
            if (obj.TryGetPropertyValue("$userDefined", out var userDefined))
                return new RubyUserDefined(userDefined?.GetValue<string>() ?? string.Empty,
                    Convert.FromHexString(obj["data"]?.GetValue<string>() ?? string.Empty));
            if (obj.TryGetPropertyValue("$userMarshal", out var userMarshal))
                return new RubyUserMarshal(userMarshal?.GetValue<string>() ?? string.Empty, FromJson(obj["data"]));

            var plainHash = new RubyHash();
            foreach (var (key, value) in obj)
                plainHash.Entries.Add(new(new RubyString(key), FromJson(value)));
            return plainHash;
        }

        var jsonValue = (JsonValue)node;
        if (jsonValue.TryGetValue<bool>(out var boolean)) return boolean ? RubyBool.True : RubyBool.False;
        if (jsonValue.TryGetValue<long>(out var integer)) return new RubyFixnum(integer);
        if (jsonValue.TryGetValue<string>(out var text)) return new RubyString(text);
        if (jsonValue.TryGetValue<double>(out var floating)) return new RubyFloat(floating, floating.ToString("R", CultureInfo.InvariantCulture));
        throw new FormatException(L.T("Type JSON de paramètre non pris en charge."));
    }

    private static JsonObject Tagged(string key, JsonNode? value) => new() { [key] = value };

    private static JsonNode SerializeString(RubyString value)
    {
        if (Encoding.UTF8.GetBytes(value.Text).AsSpan().SequenceEqual(value.RawBytes))
            return JsonValue.Create(value.Text)!;
        return new JsonObject { ["$string"] = value.Text, ["rawBytes"] = Convert.ToHexString(value.RawBytes) };
    }

    private static JsonObject SerializeHash(RubyHash hash)
    {
        var result = new JsonObject
        {
            ["$hash"] = new JsonArray(hash.Entries.Select(entry =>
                (JsonNode?)new JsonArray(ToJson(entry.Key), ToJson(entry.Value))).ToArray())
        };
        if (hash.DefaultValue is not null)
            result["$default"] = ToJson(hash.DefaultValue);
        return result;
    }

    private static JsonObject TaggedObject(string tag, string className, IEnumerable<KeyValuePair<string, RubyValue>> members)
    {
        var fields = new JsonObject();
        foreach (var (key, value) in members)
            fields[key] = ToJson(value);
        return new JsonObject { [tag] = className, ["members"] = fields };
    }

    private static RubyObject ReadObject(JsonObject node, string className)
    {
        var result = new RubyObject(className);
        foreach (var (key, value) in ReadMembers(node))
            result.InstanceVariables[key] = FromJson(value);
        return result;
    }

    private static IEnumerable<KeyValuePair<string, JsonNode?>> ReadMembers(JsonObject node)
    {
        if (node["members"] is not JsonObject members)
            throw new FormatException(L.T("Les valeurs $object/$struct nécessitent un objet members."));
        return members.ToList();
    }
}
