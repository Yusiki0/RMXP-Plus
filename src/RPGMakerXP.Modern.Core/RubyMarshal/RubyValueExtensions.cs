using System.Text;

namespace RPGMakerXP.Modern.Core.RubyMarshal;

/// <summary>Accès concis aux variables d'instance des objets RGSS et copie profonde du graphe natif.</summary>
public static class RubyValueExtensions
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static string Key(string name) => name.StartsWith('@') ? name : "@" + name;

    public static int Int(this RubyValue? value, string name, int fallback = 0) =>
        value?.GetInstanceVariable(name).AsInt(fallback) ?? fallback;

    public static bool Bool(this RubyValue? value, string name, bool fallback = false) =>
        value?.GetInstanceVariable(name) is RubyBool b ? b.Value : fallback;

    public static string Str(this RubyValue? value, string name, string fallback = "") =>
        value?.GetInstanceVariable(name) is RubyString s ? s.Text : fallback;

    public static RubyArray Arr(this RubyValue value, string name)
    {
        if (value.GetInstanceVariable(name) is RubyArray array) return array;
        var created = new RubyArray();
        value.InstanceVariables[Key(name)] = created;
        return created;
    }

    public static RubyObject? Obj(this RubyValue? value, string name) => value?.GetInstanceVariable(name) as RubyObject;

    public static void Set(this RubyValue value, string name, RubyValue content) => value.InstanceVariables[Key(name)] = content;
    public static void Set(this RubyValue value, string name, long content) => value.Set(name, new RubyFixnum(content));
    public static void Set(this RubyValue value, string name, bool content) => value.Set(name, content ? RubyBool.True : RubyBool.False);
    public static void Set(this RubyValue value, string name, string content) =>
        value.Set(name, EditString(value.GetInstanceVariable(name) as RubyString, content));

    public static int AsInt(this RubyValue? value, int fallback = 0) => value switch
    {
        RubyFixnum number => (int)number.Value,
        RubyFloat number => (int)Math.Round(number.Value),
        _ => fallback
    };

    public static string AsText(this RubyValue? value, string fallback = "") => value is RubyString s ? s.Text : fallback;
    public static bool AsBool(this RubyValue? value, bool fallback = false) => value is RubyBool b ? b.Value : fallback;

    /// <summary>
    /// RGSS travaille en UTF-8. Une chaîne inchangée conserve ses octets ; une chaîne modifiée est écrite en
    /// UTF-8, sauf si l'original provenait déjà d'un autre encodage mono-octet capable de la représenter.
    /// </summary>
    public static RubyString EditString(RubyString? original, string text)
    {
        if (original != null && original.Text == text) return original;
        var bytes = Encoding.UTF8.GetBytes(text);
        if (original != null && !IsUtf8(original.RawBytes) && text.All(c => c <= 0xFF))
            bytes = Encoding.Latin1.GetBytes(text);
        var edited = new RubyString(bytes);
        if (original != null)
            foreach (var pair in original.InstanceVariables) edited.InstanceVariables[pair.Key] = pair.Value;
        return edited;
    }

    private static bool IsUtf8(byte[] bytes)
    {
        try { _ = StrictUtf8.GetCharCount(bytes); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    /// <summary>Copie profonde qui conserve les références partagées à l'intérieur du graphe.</summary>
    public static T DeepClone<T>(this T value) where T : RubyValue =>
        (T)Clone(value, new Dictionary<RubyValue, RubyValue>(ReferenceEqualityComparer.Instance));

    private static RubyValue Clone(RubyValue value, Dictionary<RubyValue, RubyValue> seen)
    {
        if (value is RubyNil or RubyBool) return value;
        if (seen.TryGetValue(value, out var known)) return known;
        RubyValue copy = value switch
        {
            RubyFixnum number => new RubyFixnum(number.Value),
            RubyFloat number => new RubyFloat(number.Value, number.RawString),
            RubyBignum big => new RubyBignum(big.ValueText) { Sign = big.Sign, RawBytes = big.RawBytes.ToArray() },
            RubySymbol symbol => new RubySymbol(symbol.Name),
            RubyString text => new RubyString(text.RawBytes.ToArray()),
            RubyArray => new RubyArray(),
            RubyHash => new RubyHash(),
            RubyObject obj => new RubyObject(obj.ClassName),
            RubyStruct structure => new RubyStruct(structure.StructName),
            RubyUserDefined data => new RubyUserDefined(data.ClassName, data.Data.ToArray()),
            RubyUserMarshal data => new RubyUserMarshal(data.ClassName, Clone(data.Data, seen)),
            RubyClassOrModule type => new RubyClassOrModule(type.Tag, type.Name),
            _ => throw new NotSupportedException(value.GetType().Name)
        };
        seen[value] = copy;
        foreach (var pair in value.InstanceVariables) copy.InstanceVariables[pair.Key] = Clone(pair.Value, seen);
        switch (value)
        {
            case RubyArray array:
                foreach (var element in array.Elements) ((RubyArray)copy).Elements.Add(Clone(element, seen));
                break;
            case RubyHash hash:
                foreach (var entry in hash.Entries)
                    ((RubyHash)copy).Entries.Add(new(Clone(entry.Key, seen), Clone(entry.Value, seen)));
                if (hash.DefaultValue != null) ((RubyHash)copy).DefaultValue = Clone(hash.DefaultValue, seen);
                break;
            case RubyStruct structure:
                foreach (var pair in structure.Members) ((RubyStruct)copy).Members[pair.Key] = Clone(pair.Value, seen);
                break;
        }
        return copy;
    }
}
