using System.Text;

namespace RPGMakerXP.Modern.Core.RubyMarshal;

public static class RubyMarshalWriter
{
    public static byte[] Write(RubyValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        using var stream = new MemoryStream();
        var writer = new Writer(stream);
        stream.WriteByte(4);
        stream.WriteByte(8);
        writer.WriteValue(value, 0);
        return stream.ToArray();
    }

    private sealed class Writer(Stream stream)
    {
        private const int MaximumDepth = 512;
        private readonly Dictionary<string, int> _symbols = new(StringComparer.Ordinal);
        private readonly Dictionary<RubyValue, int> _objects = new(ReferenceEqualityComparer.Instance);

        public void WriteValue(RubyValue value, int depth)
        {
            if (depth > MaximumDepth)
                throw new RubyMarshalException(L.F($"Profondeur maximale d'imbrication dépassée ({MaximumDepth})."));

            if (value is RubyNil)
            {
                stream.WriteByte((byte)'0');
                return;
            }

            if (value is RubyBool boolean)
            {
                stream.WriteByte(boolean.Value ? (byte)'T' : (byte)'F');
                return;
            }

            if (value is RubyFixnum fixnum)
            {
                stream.WriteByte((byte)'i');
                WriteFixnum(fixnum.Value);
                return;
            }

            if (value is RubySymbol symbol)
            {
                WriteSymbol(symbol.Name);
                return;
            }

            if (_objects.TryGetValue(value, out var objectIndex))
            {
                stream.WriteByte((byte)'@');
                WriteFixnum(objectIndex);
                return;
            }

            var needsInstanceVariableWrapper = value is not RubyObject &&
                value.InstanceVariables.Count > 0;
            if (needsInstanceVariableWrapper)
                stream.WriteByte((byte)'I');

            WriteValueCore(value, depth);

            if (needsInstanceVariableWrapper)
            {
                WriteFixnum(value.InstanceVariables.Count);
                foreach (var (name, instanceValue) in value.InstanceVariables)
                {
                    WriteSymbol(name);
                    WriteValue(instanceValue, depth + 1);
                }
            }
        }

        private void WriteValueCore(RubyValue value, int depth)
        {
            switch (value)
            {
                case RubyString text:
                    stream.WriteByte((byte)'"');
                    WriteFixnum(text.RawBytes.Length);
                    stream.Write(text.RawBytes);
                    RegisterObject(value);
                    break;

                case RubyArray array:
                    stream.WriteByte((byte)'[');
                    RegisterObject(value);
                    WriteFixnum(array.Elements.Count);
                    foreach (var element in array.Elements)
                        WriteValue(element, depth + 1);
                    break;

                case RubyHash hash:
                    stream.WriteByte(hash.DefaultValue == null ? (byte)'{' : (byte)'}');
                    RegisterObject(value);
                    WriteFixnum(hash.Entries.Count);
                    foreach (var (key, entryValue) in hash.Entries)
                    {
                        WriteValue(key, depth + 1);
                        WriteValue(entryValue, depth + 1);
                    }
                    if (hash.DefaultValue != null)
                        WriteValue(hash.DefaultValue, depth + 1);
                    break;

                case RubyObject rubyObject:
                    stream.WriteByte((byte)'o');
                    WriteSymbol(rubyObject.ClassName);
                    RegisterObject(value);
                    WriteFixnum(rubyObject.InstanceVariables.Count);
                    foreach (var (name, instanceValue) in rubyObject.InstanceVariables)
                    {
                        WriteSymbol(name);
                        WriteValue(instanceValue, depth + 1);
                    }
                    break;

                case RubyUserDefined userDefined:
                    stream.WriteByte((byte)'u');
                    WriteSymbol(userDefined.ClassName);
                    WriteFixnum(userDefined.Data.Length);
                    stream.Write(userDefined.Data);
                    RegisterObject(value);
                    break;

                case RubyUserMarshal userMarshal:
                    stream.WriteByte((byte)'U');
                    WriteSymbol(userMarshal.ClassName);
                    WriteValue(userMarshal.Data, depth + 1);
                    RegisterObject(value);
                    break;

                case RubyFloat number:
                    stream.WriteByte((byte)'f');
                    var floatBytes = Encoding.Latin1.GetBytes(number.RawString);
                    WriteFixnum(floatBytes.Length);
                    stream.Write(floatBytes);
                    RegisterObject(value);
                    break;

                case RubyBignum bignum:
                    if (bignum.RawBytes.Length % 2 != 0)
                        throw new RubyMarshalException(L.T("Les données brutes du Bignum doivent contenir un nombre pair d'octets."));
                    stream.WriteByte((byte)'l');
                    stream.WriteByte((byte)bignum.Sign);
                    WriteFixnum(bignum.RawBytes.Length / 2);
                    stream.Write(bignum.RawBytes);
                    RegisterObject(value);
                    break;

                case RubyStruct structure:
                    stream.WriteByte((byte)'S');
                    WriteSymbol(structure.StructName);
                    RegisterObject(value);
                    WriteFixnum(structure.Members.Count);
                    foreach (var (name, member) in structure.Members)
                    {
                        WriteSymbol(name);
                        WriteValue(member, depth + 1);
                    }
                    break;

                case RubyClassOrModule classOrModule:
                    stream.WriteByte((byte)classOrModule.Tag);
                    WriteSymbol(classOrModule.Name);
                    RegisterObject(value);
                    break;

                default:
                    throw new RubyMarshalException(L.F($"Type Ruby Marshal non sérialisable : {value.GetType().Name}."));
            }
        }

        private void WriteSymbol(string symbol)
        {
            if (_symbols.TryGetValue(symbol, out var symbolIndex))
            {
                stream.WriteByte((byte)';');
                WriteFixnum(symbolIndex);
                return;
            }

            stream.WriteByte((byte)':');
            var bytes = Encoding.Latin1.GetBytes(symbol);
            WriteFixnum(bytes.Length);
            stream.Write(bytes);
            _symbols.Add(symbol, _symbols.Count);
        }

        private void RegisterObject(RubyValue value) =>
            _objects.Add(value, _objects.Count);

        private void WriteFixnum(long value)
        {
            if (value == 0)
            {
                stream.WriteByte(0);
                return;
            }

            if (value is >= -123 and <= 122)
            {
                stream.WriteByte(unchecked((byte)(sbyte)(value < 0 ? value - 5 : value + 5)));
                return;
            }

            if (value is < int.MinValue or > int.MaxValue)
                throw new RubyMarshalException(L.F($"Fixnum hors limites Ruby Marshal 4.8 : {value}."));

            // Même forme canonique que Ruby : le nombre d'octets s'arrête dès que le reste vaut 0 (ou -1).
            var byteCount = 0;
            for (var rest = value; byteCount < 4; rest >>= 8)
            {
                byteCount++;
                if (rest >> 8 == (value < 0 ? -1 : 0)) break;
            }

            stream.WriteByte(unchecked((byte)(value < 0 ? -byteCount : byteCount)));
            var raw = unchecked((uint)(int)value);
            for (var i = 0; i < byteCount; i++)
                stream.WriteByte((byte)(raw >> (8 * i)));
        }
    }
}
