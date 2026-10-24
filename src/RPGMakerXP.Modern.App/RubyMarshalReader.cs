using System.Text;

namespace RPGMakerXP.Modern;

internal sealed class RubyMarshalNode(string type)
{
    public string Type { get; } = type;
    public string? Value { get; set; }
    public RubyMarshalNode? Reference { get; set; }
    public List<RubyMarshalNode> Children { get; } = [];
}

internal sealed record RubyMarshalAnalysis(
    bool IsValid,
    string? RootType,
    IReadOnlyDictionary<string, int> TypeCounts,
    int ObjectReferenceCount,
    int SymbolReferenceCount,
    int UnsupportedStructureCount,
    IReadOnlyList<string> UnsupportedStructures,
    bool HasUnsupportedTag,
    string? Error);

internal static class RubyMarshalReader
{
    internal const int MaximumFileBytes = 128 * 1024 * 1024;
    private const int MaximumCollectionEntries = 250_000;
    private const int MaximumDepth = 512;
    private const int MaximumSymbolBytes = 1024 * 1024;
    private const int MaximumUnsupportedDetails = 20;

    public static RubyMarshalAnalysis Analyze(byte[] data)
    {
        if (data.Length > MaximumFileBytes)
            return new(false, null, new Dictionary<string, int>(), 0, 0, 0, [], false,
                $"Fichier supérieur à la limite de {MaximumFileBytes} octets.");

        var parser = new Parser(data);
        try
        {
            var root = parser.Parse();
            return new(true, root.Type, parser.TypeCounts, parser.ObjectReferenceCount,
                parser.SymbolReferenceCount, parser.UnsupportedStructureCount, parser.UnsupportedStructures, false, null);
        }
        catch (MarshalParseException ex)
        {
            return new(false, null, parser.TypeCounts, parser.ObjectReferenceCount,
                parser.SymbolReferenceCount, parser.UnsupportedStructureCount, parser.UnsupportedStructures, ex.Unsupported, ex.Message);
        }
    }

    private sealed class Parser(byte[] data)
    {
        private readonly List<RubyMarshalNode> _objects = [];
        private readonly List<RubyMarshalNode> _symbols = [];
        private int _position;
        private int _parsedEntries;

        public Dictionary<string, int> TypeCounts { get; } = new(StringComparer.Ordinal);
        public int ObjectReferenceCount { get; private set; }
        public int SymbolReferenceCount { get; private set; }
        public int UnsupportedStructureCount { get; private set; }
        public List<string> UnsupportedStructures { get; } = [];

        public RubyMarshalNode Parse()
        {
            if (ReadByte() != 4 || ReadByte() != 8)
                throw Invalid("En-tête Ruby Marshal attendu : 04 08.");

            var root = ReadValue(0);
            if (_position != data.Length)
                throw Invalid($"Données restantes après l'objet racine ({data.Length - _position} octet(s)).");
            return root;
        }

        private RubyMarshalNode ReadValue(int depth)
        {
            if (depth > MaximumDepth)
                throw Invalid($"Profondeur d'imbrication supérieure à {MaximumDepth}.");
            if (++_parsedEntries > MaximumCollectionEntries)
                throw Invalid($"Nombre d'éléments supérieur à {MaximumCollectionEntries}.");

            var offset = _position;
            var tag = (char)ReadByte();
            switch (tag)
            {
                case '0': return Count("Nil");
                case 'T': return Count("True");
                case 'F': return Count("False");
                case 'i': ReadLong(); return Count("Fixnum");
                case ':': return ReadSymbol();
                case ';': return ReadSymbolReference();
                case '@': return ReadObjectReference();
                case '"': return ReadStringObject("String");
                case '[': return ReadArray(depth);
                case '{': return ReadHash(depth, hasDefault: false);
                case '}': return ReadHash(depth, hasDefault: true);
                case 'o': return ReadObject(depth);
                case 'S': return ReadStruct(depth);
                case 'I': return ReadInstanceVariables(depth);
                case 'f': return ReadOpaqueStringObject("Float");
                case 'l': return ReadBignum();
                case '/': return ReadRegexp();
                case 'c': return ReadNamedObject("Class");
                case 'm': return ReadNamedObject("Module");
                case 'M': return ReadNamedObject("Class or module");
                case 'u': return ReadUserDefined();
                case 'U': return ReadUserMarshal(depth);
                case 'd': return ReadData(depth);
                case 'e': return ReadWrapper("Extended module", depth);
                case 'C': return ReadWrapper("User class", depth);
                default:
                    throw Unsupported($"Tag Ruby Marshal 0x{(byte)tag:X2} non pris en charge.", offset);
            }
        }

        private RubyMarshalNode ReadSymbol()
        {
            var length = ReadLength(MaximumSymbolBytes, "symbole");
            var value = Encoding.Latin1.GetString(ReadBytes(length));
            var node = Count("Symbol");
            node.Value = value;
            _symbols.Add(node);
            return node;
        }

        private RubyMarshalNode ReadSymbolReference()
        {
            var index = ReadLength(_symbols.Count, "référence de symbole");
            if (index >= _symbols.Count)
                throw Invalid($"Référence de symbole invalide : {index}.");
            SymbolReferenceCount++;
            var node = Count("Symbol reference");
            node.Reference = _symbols[index];
            return node;
        }

        private RubyMarshalNode ReadObjectReference()
        {
            var index = ReadLength(_objects.Count, "référence d'objet");
            if (index >= _objects.Count)
                throw Invalid($"Référence d'objet invalide : {index}.");
            ObjectReferenceCount++;
            var node = Count("Object reference");
            node.Reference = _objects[index];
            return node;
        }

        private RubyMarshalNode ReadStringObject(string type)
        {
            var node = Register(Count(type));
            SkipBytes(ReadLength(MaximumFileBytes, "chaîne"));
            return node;
        }

        private RubyMarshalNode ReadOpaqueStringObject(string type)
        {
            var node = Register(Count(type));
            SkipBytes(ReadLength(MaximumFileBytes, type));
            return node;
        }

        private RubyMarshalNode ReadArray(int depth)
        {
            var node = Register(Count("Array"));
            var count = ReadLength(MaximumCollectionEntries, "tableau");
            for (var i = 0; i < count; i++) node.Children.Add(ReadValue(depth + 1));
            return node;
        }

        private RubyMarshalNode ReadHash(int depth, bool hasDefault)
        {
            var node = Register(Count(hasDefault ? "Hash with default" : "Hash"));
            var count = ReadLength(MaximumCollectionEntries, "hachage");
            for (var i = 0; i < count; i++)
            {
                node.Children.Add(ReadValue(depth + 1));
                node.Children.Add(ReadValue(depth + 1));
            }
            if (hasDefault) node.Children.Add(ReadValue(depth + 1));
            return node;
        }

        private RubyMarshalNode ReadObject(int depth)
        {
            var node = Register(Count("Object"));
            node.Children.Add(ReadSymbolValue(depth + 1));
            ReadInstanceVariablesInto(node, depth + 1);
            return node;
        }

        private RubyMarshalNode ReadStruct(int depth)
        {
            var node = Register(Count("Struct"));
            node.Children.Add(ReadSymbolValue(depth + 1));
            var count = ReadLength(MaximumCollectionEntries, "membres de structure");
            for (var i = 0; i < count; i++)
            {
                node.Children.Add(ReadSymbolValue(depth + 1));
                node.Children.Add(ReadValue(depth + 1));
            }
            return node;
        }

        private RubyMarshalNode ReadInstanceVariables(int depth)
        {
            var node = Count("Instance variables");
            node.Children.Add(ReadValue(depth + 1));
            ReadInstanceVariablesInto(node, depth + 1);
            return node;
        }

        private void ReadInstanceVariablesInto(RubyMarshalNode node, int depth)
        {
            var count = ReadLength(MaximumCollectionEntries, "variables d'instance");
            for (var i = 0; i < count; i++)
            {
                node.Children.Add(ReadSymbolValue(depth + 1));
                node.Children.Add(ReadValue(depth + 1));
            }
        }

        private RubyMarshalNode ReadSymbolValue(int depth)
        {
            var symbol = ReadValue(depth);
            if (symbol.Type is not ("Symbol" or "Symbol reference"))
                throw Invalid($"Un symbole était attendu, mais {symbol.Type} a été trouvé.");
            return symbol;
        }

        private RubyMarshalNode ReadBignum()
        {
            var node = Register(Count("Bignum"));
            ReadByte();
            var words = ReadLength(MaximumFileBytes / 2, "entier long");
            SkipBytes(checked(words * 2));
            return node;
        }

        private RubyMarshalNode ReadRegexp()
        {
            var node = Register(Count("Regexp"));
            SkipBytes(ReadLength(MaximumFileBytes, "expression régulière"));
            ReadByte();
            return node;
        }

        private RubyMarshalNode ReadNamedObject(string type)
        {
            var node = Register(Count(type));
            var name = ReadSymbolValue(0);
            node.Children.Add(name);
            node.Value = SymbolText(name);
            return node;
        }

        private RubyMarshalNode ReadUserDefined()
        {
            var node = Register(Count("User-defined data"));
            var className = ReadSymbolValue(0);
            node.Children.Add(className);
            node.Value = SymbolText(className);
            SkipBytes(ReadLength(MaximumFileBytes, "données personnalisées"));
            AddUnsupportedStructure($"Données personnalisées Ruby (u){ClassSuffix(node)} : charge utile conservée sans désérialisation spécifique.");
            return node;
        }

        private RubyMarshalNode ReadUserMarshal(int depth)
        {
            var node = Register(Count("User marshal"));
            AddClassName(node, depth);
            node.Children.Add(ReadValue(depth + 1));
            AddUnsupportedStructure($"Sémantique personnalisée Ruby (U){ClassSuffix(node)} : objet décodé structurellement, sans exécuter la classe Ruby.");
            return node;
        }

        private RubyMarshalNode ReadData(int depth)
        {
            var node = Register(Count("Data"));
            AddClassName(node, depth);
            node.Children.Add(ReadValue(depth + 1));
            AddUnsupportedStructure($"Objet Data Ruby (d){ClassSuffix(node)} : décodé structurellement, sans interprétation de sa classe.");
            return node;
        }

        private RubyMarshalNode ReadWrapper(string type, int depth)
        {
            var node = Count(type);
            node.Children.Add(ReadValue(depth + 1));
            node.Children.Add(ReadValue(depth + 1));
            return node;
        }

        private void AddClassName(RubyMarshalNode node, int depth)
        {
            var className = ReadSymbolValue(depth + 1);
            node.Children.Add(className);
            node.Value = SymbolText(className);
        }

        private static string? SymbolText(RubyMarshalNode symbol) =>
            symbol.Type == "Symbol" ? symbol.Value : symbol.Reference?.Value;

        private void AddUnsupportedStructure(string description)
        {
            UnsupportedStructureCount++;
            if (UnsupportedStructures.Count < MaximumUnsupportedDetails)
                UnsupportedStructures.Add(description);
        }

        private static string ClassSuffix(RubyMarshalNode node) =>
            string.IsNullOrEmpty(node.Value) ? string.Empty : $" « {node.Value} »";

        private RubyMarshalNode Register(RubyMarshalNode node)
        {
            _objects.Add(node);
            return node;
        }

        private RubyMarshalNode Count(string type)
        {
            TypeCounts[type] = TypeCounts.GetValueOrDefault(type) + 1;
            return new RubyMarshalNode(type);
        }

        private int ReadLength(int maximum, string description)
        {
            var length = ReadLong();
            if (length < 0 || length > maximum)
                throw Invalid($"Longueur de {description} invalide ou supérieure à la limite : {length}.");
            return (int)length;
        }

        private long ReadLong()
        {
            var first = unchecked((sbyte)ReadByte());
            if (first == 0) return 0;
            if (first is >= 5 and <= 127) return first - 5;
            if (first is >= -128 and <= -6) return first + 5;

            var byteCount = Math.Abs((int)first);
            if (byteCount > 4) throw Invalid($"Entier Marshal trop large : {byteCount} octets.");
            EnsureRemaining(byteCount);
            ulong value = 0;
            for (var i = 0; i < byteCount; i++)
                value |= (ulong)data[_position++] << (8 * i);

            if (first < 0)
                return (long)value - (1L << (byteCount * 8));
            return (long)value;
        }

        private byte[] ReadBytes(int count)
        {
            EnsureRemaining(count);
            var bytes = data.AsSpan(_position, count).ToArray();
            _position += count;
            return bytes;
        }

        private void SkipBytes(int count)
        {
            EnsureRemaining(count);
            _position += count;
        }

        private byte ReadByte()
        {
            EnsureRemaining(1);
            return data[_position++];
        }

        private void EnsureRemaining(int count)
        {
            if (count < 0 || count > data.Length - _position)
                throw Invalid($"Fin de fichier inattendue à l'octet {_position}.");
        }

        private MarshalParseException Invalid(string message) =>
            new(message, _position, unsupported: false);

        private MarshalParseException Unsupported(string message, int offset) =>
            new(message, offset, unsupported: true);
    }

    private sealed class MarshalParseException(string message, int offset, bool unsupported)
        : Exception($"{message} (octet {offset})")
    {
        public bool Unsupported { get; } = unsupported;
    }
}
