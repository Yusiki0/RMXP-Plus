using System.Globalization;
using System.Text;

namespace RPGMakerXP.Modern.Core.RubyMarshal;

public sealed class RubyMarshalException(string message) : Exception(message);

public sealed class RubyMarshalReader
{
    public const int DefaultMaxFileSize = 128 * 1024 * 1024;
    public const int DefaultMaxDepth = 512;
    public const int DefaultMaxEntries = 20_000_000;

    private readonly byte[] _data;
    private int _position;
    private int _totalEntries;

    private readonly List<string> _symbols = [];
    private readonly List<RubyValue> _objects = [];

    public int MaxFileSize { get; init; } = DefaultMaxFileSize;
    public int MaxDepth { get; init; } = DefaultMaxDepth;
    public int MaxEntries { get; init; } = DefaultMaxEntries;

    public RubyMarshalReader(byte[] data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        if (_data.Length > MaxFileSize)
            throw new RubyMarshalException(L.F($"Le fichier dépasse la taille maximale autorisée ({MaxFileSize} octets)."));
    }

    public static RubyValue Read(byte[] data)
    {
        var reader = new RubyMarshalReader(data);
        return reader.Parse();
    }

    public RubyValue Parse()
    {
        _position = 0;
        _totalEntries = 0;
        _symbols.Clear();
        _objects.Clear();

        if (ReadByte() != 4 || ReadByte() != 8)
            throw new RubyMarshalException(L.T("En-tête Ruby Marshal invalide : 04 08 attendu."));

        return ReadValue(0);
    }

    private RubyValue ReadValue(int depth)
    {
        if (depth > MaxDepth)
            throw new RubyMarshalException(L.F($"Profondeur maximale d'imbrication dépassée ({MaxDepth})."));

        if (++_totalEntries > MaxEntries)
            throw new RubyMarshalException(L.F($"Nombre maximal d'éléments dépassé ({MaxEntries})."));

        var tagByte = ReadByte();
        var tag = (char)tagByte;

        switch (tag)
        {
            case '0':
                return RubyNil.Instance;

            case 'T':
                return RubyBool.True;

            case 'F':
                return RubyBool.False;

            case 'i':
                return new RubyFixnum(ReadFixnum());

            case ':':
                return new RubySymbol(ReadSymbolString());

            case ';':
                return new RubySymbol(ReadSymbolReference());

            case '@':
                return ReadObjectReference();

            case '"':
                return ReadString();

            case '[':
                return ReadArray(depth);

            case '{':
                return ReadHash(depth, hasDefault: false);

            case '}':
                return ReadHash(depth, hasDefault: true);

            case 'o':
                return ReadObject(depth);

            case 'u':
                return ReadUserDefined();

            case 'U':
                return ReadUserMarshal(depth);

            case 'I':
                return ReadInstanceVariablesWrapper(depth);

            case 'f':
                return ReadFloat();

            case 'l':
                return ReadBignum();

            case 'S':
                return ReadStruct(depth);

            case 'c':
            case 'm':
            case 'M':
                return ReadClassOrModule(tag);

            default:
                throw new RubyMarshalException(L.F($"Tag Ruby Marshal inconnu ou non supporté : '{(char)tagByte}' (0x{tagByte:X2}) à la position {_position - 1}."));
        }
    }

    private string ReadSymbolString()
    {
        var length = ReadLength(L.T("symbole"));
        var bytes = ReadBytes(length);
        var sym = Encoding.Latin1.GetString(bytes);
        _symbols.Add(sym);
        return sym;
    }

    private string ReadSymbolReference()
    {
        var index = (int)ReadFixnum();
        if (index < 0 || index >= _symbols.Count)
            throw new RubyMarshalException(L.F($"Référence de symbole hors limites : index {index}, taille de la table {_symbols.Count}."));
        return _symbols[index];
    }

    private RubyValue ReadObjectReference()
    {
        var index = (int)ReadFixnum();
        if (index < 0 || index >= _objects.Count)
            throw new RubyMarshalException(L.F($"Référence d'objet hors limites : index {index}, taille de la table {_objects.Count}."));
        return _objects[index];
    }

    private RubyString ReadString()
    {
        var length = ReadLength(L.T("chaîne"));
        var bytes = ReadBytes(length);
        var result = new RubyString(bytes);
        _objects.Add(result);
        return result;
    }

    private RubyArray ReadArray(int depth)
    {
        var array = new RubyArray();
        _objects.Add(array);

        var count = ReadLength(L.T("tableau"));
        for (var i = 0; i < count; i++)
        {
            array.Elements.Add(ReadValue(depth + 1));
        }
        return array;
    }

    private RubyHash ReadHash(int depth, bool hasDefault)
    {
        var hash = new RubyHash();
        _objects.Add(hash);

        var count = ReadLength(L.T("hachage"));
        for (var i = 0; i < count; i++)
        {
            var key = ReadValue(depth + 1);
            var value = ReadValue(depth + 1);
            hash.Entries.Add(new KeyValuePair<RubyValue, RubyValue>(key, value));
        }

        if (hasDefault)
        {
            hash.DefaultValue = ReadValue(depth + 1);
        }

        return hash;
    }

    private RubyObject ReadObject(int depth)
    {
        var className = ReadSymbolName();
        var obj = new RubyObject(className);
        _objects.Add(obj);

        var ivarCount = ReadLength(L.T("variables d'instance"));
        for (var i = 0; i < ivarCount; i++)
        {
            var varName = ReadSymbolName();
            var val = ReadValue(depth + 1);
            obj.InstanceVariables[varName] = val;
        }

        return obj;
    }

    private RubyUserDefined ReadUserDefined()
    {
        var className = ReadSymbolName();
        var dataLength = ReadLength(L.T("données personnalisées"));
        var dataBytes = ReadBytes(dataLength);

        var result = new RubyUserDefined(className, dataBytes);
        _objects.Add(result);
        return result;
    }

    private RubyUserMarshal ReadUserMarshal(int depth)
    {
        var className = ReadSymbolName();
        var data = ReadValue(depth + 1);
        var result = new RubyUserMarshal(className, data);
        _objects.Add(result);
        return result;
    }

    private RubyValue ReadInstanceVariablesWrapper(int depth)
    {
        // En Ruby Marshal, le tag 'I' enveloppe un objet auquel sont rattachées des variables d'instance.
        // L'objet encapsulé s'enregistre lui-même dans _objects s'il s'agit d'un type enregistrable.
        var target = ReadValue(depth + 1);

        var count = ReadLength(L.T("variables d'instance ('I')"));
        for (var i = 0; i < count; i++)
        {
            var varName = ReadSymbolName();
            var val = ReadValue(depth + 1);
            target.InstanceVariables[varName] = val;
        }

        return target;
    }

    private RubyFloat ReadFloat()
    {
        var length = ReadLength("float");
        var str = Encoding.Latin1.GetString(ReadBytes(length));
        double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out var val);
        var result = new RubyFloat(val, str);
        _objects.Add(result);
        return result;
    }

    private RubyBignum ReadBignum()
    {
        var signChar = (char)ReadByte(); // '+' ou '-'
        var wordCount = ReadLength(L.T("mots de bignum")) * 2;
        var bytes = ReadBytes(wordCount);
        var result = new RubyBignum($"{signChar}({bytes.Length} bytes)")
        {
            Sign = signChar,
            RawBytes = bytes
        };
        _objects.Add(result);
        return result;
    }

    private RubyStruct ReadStruct(int depth)
    {
        var structName = ReadSymbolName();
        var strct = new RubyStruct(structName);
        _objects.Add(strct);

        var memberCount = ReadLength(L.T("membres de structure"));
        for (var i = 0; i < memberCount; i++)
        {
            var memberName = ReadSymbolName();
            var val = ReadValue(depth + 1);
            strct.Members[memberName] = val;
        }
        return strct;
    }

    private RubyClassOrModule ReadClassOrModule(char tag)
    {
        var name = ReadSymbolName();
        var obj = new RubyClassOrModule(tag, name);
        _objects.Add(obj);
        return obj;
    }

    private string ReadSymbolName()
    {
        var tag = (char)ReadByte();
        if (tag == ':') return ReadSymbolString();
        if (tag == ';') return ReadSymbolReference();
        throw new RubyMarshalException(L.F($"Symbole attendu (tag ':' ou ';'), mais trouvé '{(char)tag}' (0x{(byte)tag:X2}) à {_position - 1}."));
    }

    private int ReadLength(string context)
    {
        var len = ReadFixnum();
        if (len < 0 || len > MaxFileSize)
            throw new RubyMarshalException(L.F($"Longueur invalide pour {context} : {len}."));
        return (int)len;
    }

    public long ReadFixnum()
    {
        var first = unchecked((sbyte)ReadByte());
        if (first == 0) return 0;
        if (first is >= 5 and <= 127) return first - 5;
        if (first is >= -128 and <= -6) return first + 5;

        var byteCount = Math.Abs((int)first);
        if (byteCount > 4)
            throw new RubyMarshalException(L.F($"Entier Fixnum trop large : {byteCount} octets."));

        EnsureRemaining(byteCount);
        ulong val = 0;
        for (var i = 0; i < byteCount; i++)
        {
            val |= (ulong)_data[_position++] << (8 * i);
        }

        if (first < 0)
        {
            return (long)val - (1L << (byteCount * 8));
        }
        return (long)val;
    }

    private byte[] ReadBytes(int count)
    {
        EnsureRemaining(count);
        var bytes = _data.AsSpan(_position, count).ToArray();
        _position += count;
        return bytes;
    }

    private byte ReadByte()
    {
        EnsureRemaining(1);
        return _data[_position++];
    }

    private void EnsureRemaining(int count)
    {
        if (count < 0 || count > _data.Length - _position)
            throw new RubyMarshalException(L.F($"Fin de flux inattendue à l'octet {_position}. Requis : {count}, restant : {_data.Length - _position}."));
    }
}
