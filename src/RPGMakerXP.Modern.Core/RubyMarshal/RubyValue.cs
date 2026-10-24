using System.Collections.Concurrent;
using System.Text;

namespace RPGMakerXP.Modern.Core.RubyMarshal;

/// <summary>
/// Représentation de base d'une valeur désérialisée depuis un flux Ruby Marshal 4.8.
/// </summary>
public abstract class RubyValue
{
    public Dictionary<string, RubyValue> InstanceVariables { get; } = new(StringComparer.Ordinal);

    public RubyValue? GetInstanceVariable(string name)
    {
        var key = name.StartsWith('@') ? name : "@" + name;
        return InstanceVariables.TryGetValue(key, out var val) ? val : null;
    }

    public T? GetInstanceVariable<T>(string name) where T : RubyValue
    {
        return GetInstanceVariable(name) as T;
    }

    public override string ToString() => GetType().Name;
}

public sealed class RubyNil : RubyValue
{
    public static readonly RubyNil Instance = new();
    private RubyNil() { }
    public override string ToString() => "nil";
}

public sealed class RubyBool(bool value) : RubyValue
{
    public bool Value { get; } = value;
    public static readonly RubyBool True = new(true);
    public static readonly RubyBool False = new(false);
    public override string ToString() => Value ? "true" : "false";
}

public sealed class RubyFixnum(long value) : RubyValue
{
    public long Value { get; } = value;
    public int AsInt32 => (int)Value;
    public override string ToString() => Value.ToString();
}

public sealed class RubyFloat(double value, string rawString) : RubyValue
{
    public double Value { get; } = value;
    public string RawString { get; } = rawString;
    public override string ToString() => RawString;
}

public sealed class RubyBignum(string valueText) : RubyValue
{
    public string ValueText { get; } = valueText;
    public char Sign { get; init; } = '+';
    public byte[] RawBytes { get; init; } = [];
    public override string ToString() => ValueText;
}

public sealed class RubySymbol(string name) : RubyValue
{
    public string Name { get; } = name;
    public override string ToString() => $":{Name}";
}

public sealed class RubyString : RubyValue
{
    public byte[] RawBytes { get; }
    public string Text { get; }

    public RubyString(byte[] rawBytes)
    {
        RawBytes = rawBytes;
        // Décoder intelligemment : d'abord tester UTF-8 strict, sinon ISO-8859-1 (Latin1) pour préserver tous les octets
        try
        {
            var utf8Strict = new UTF8Encoding(false, true);
            Text = utf8Strict.GetString(rawBytes);
        }
        catch
        {
            Text = Encoding.Latin1.GetString(rawBytes);
        }
    }

    public RubyString(string text)
    {
        Text = text;
        RawBytes = Encoding.UTF8.GetBytes(text);
    }

    public override string ToString() => $"\"{Text}\"";
}

public sealed class RubyArray : RubyValue
{
    public List<RubyValue> Elements { get; } = [];
    public int Count => Elements.Count;
    public RubyValue this[int index] => Elements[index];
    public override string ToString() => $"Array[{Count}]";
}

public sealed class RubyHash : RubyValue
{
    public List<KeyValuePair<RubyValue, RubyValue>> Entries { get; } = [];
    public RubyValue? DefaultValue { get; set; }

    public RubyValue? this[string key]
    {
        get
        {
            foreach (var entry in Entries)
            {
                if (entry.Key is RubySymbol sym && sym.Name == key) return entry.Value;
                if (entry.Key is RubyString str && str.Text == key) return entry.Value;
            }
            return DefaultValue;
        }
    }

    public RubyValue? this[long fixnumKey]
    {
        get
        {
            foreach (var entry in Entries)
            {
                if (entry.Key is RubyFixnum fn && fn.Value == fixnumKey) return entry.Value;
            }
            return DefaultValue;
        }
    }

    public override string ToString() => $"Hash[{Entries.Count}]";
}

public sealed class RubyObject(string className) : RubyValue
{
    public string ClassName { get; } = className;
    public override string ToString() => $"Object({ClassName})";
}

public sealed class RubyStruct(string structName) : RubyValue
{
    public string StructName { get; } = structName;
    public Dictionary<string, RubyValue> Members { get; } = new(StringComparer.Ordinal);
    public override string ToString() => $"Struct({StructName})";
}

public sealed class RubyUserDefined(string className, byte[] data) : RubyValue
{
    public string ClassName { get; } = className;
    public byte[] Data { get; } = data;
    public override string ToString() => $"UserDefined({ClassName}, {Data.Length} bytes)";
}

public sealed class RubyUserMarshal(string className, RubyValue data) : RubyValue
{
    public string ClassName { get; } = className;
    public RubyValue Data { get; } = data;
    public override string ToString() => $"UserMarshal({ClassName})";
}

public sealed class RubyClassOrModule(char tag, string name) : RubyValue
{
    public char Tag { get; } = tag;
    public string Name { get; } = name;
}
