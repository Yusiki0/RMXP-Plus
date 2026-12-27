using RPGMakerXP.Modern.Core.RubyMarshal;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public class RubyMarshalTests
{
    [Fact]
    public void Rejects_Invalid_Header()
    {
        var invalidData = new byte[] { 0x00, 0x00 };
        Assert.Throws<RubyMarshalException>(() => RubyMarshalReader.Read(invalidData));
    }

    [Fact]
    public void Decodes_Nil_True_False()
    {
        // 04 08 30 -> nil
        var nilVal = RubyMarshalReader.Read([0x04, 0x08, 0x30]);
        Assert.IsType<RubyNil>(nilVal);

        // 04 08 54 -> true
        var trueVal = RubyMarshalReader.Read([0x04, 0x08, (byte)'T']);
        Assert.IsType<RubyBool>(trueVal);
        Assert.True(((RubyBool)trueVal).Value);

        // 04 08 46 -> false
        var falseVal = RubyMarshalReader.Read([0x04, 0x08, (byte)'F']);
        Assert.IsType<RubyBool>(falseVal);
        Assert.False(((RubyBool)falseVal).Value);
    }

    [Fact]
    public void Decodes_Fixnum_Values()
    {
        // Fixnum 0: 'i' 0x00
        var fn0 = RubyMarshalReader.Read([0x04, 0x08, (byte)'i', 0x00]);
        Assert.Equal(0, ((RubyFixnum)fn0).Value);

        // Fixnum 1: 'i' 0x06 (6 - 5 = 1)
        var fn1 = RubyMarshalReader.Read([0x04, 0x08, (byte)'i', 0x06]);
        Assert.Equal(1, ((RubyFixnum)fn1).Value);

        // Fixnum -1: 'i' 0xFA (-6 + 5 = -1) -> 256 - 6 = 250 = 0xFA
        var fnNeg1 = RubyMarshalReader.Read([0x04, 0x08, (byte)'i', 0xFA]);
        Assert.Equal(-1, ((RubyFixnum)fnNeg1).Value);

        // Fixnum immédiat max : 122 (127 - 5 = 122) -> 0x7F
        var fn122 = RubyMarshalReader.Read([0x04, 0x08, (byte)'i', 0x7F]);
        Assert.Equal(122, ((RubyFixnum)fn122).Value);

        // Fixnum 123 (nécessite 1 octet additionnel, car > 122) : 0x01, 123 (0x7B)
        var fn123 = RubyMarshalReader.Read([0x04, 0x08, (byte)'i', 0x01, 0x7B]);
        Assert.Equal(123, ((RubyFixnum)fn123).Value);

        // Fixnum 320: 'i' 0x02, 0x40, 0x01 (2 octets: 0x0140 = 320)
        var fn320 = RubyMarshalReader.Read([0x04, 0x08, (byte)'i', 0x02, 0x40, 0x01]);
        Assert.Equal(320, ((RubyFixnum)fn320).Value);
    }

    [Fact]
    public void Decodes_String_And_Symbol()
    {
        // 04 08 '"' 0x08 "test" (longueur 8 - 5 = 3)
        byte[] strBytes = [0x04, 0x08, (byte)'"', 0x08, (byte)'x', (byte)'y', (byte)'z'];
        var str = RubyMarshalReader.Read(strBytes);
        Assert.IsType<RubyString>(str);
        Assert.Equal("xyz", ((RubyString)str).Text);

        // 04 08 ':' 0x08 "abc"
        byte[] symBytes = [0x04, 0x08, (byte)':', 0x08, (byte)'a', (byte)'b', (byte)'c'];
        var sym = RubyMarshalReader.Read(symBytes);
        Assert.IsType<RubySymbol>(sym);
        Assert.Equal("abc", ((RubySymbol)sym).Name);
    }

    [Fact]
    public void Decodes_Array_And_Symbol_References()
    {
        // Array de 2 éléments : [:hello, :hello] où le deuxième est une référence ';' index 0
        // 04 08 '[' 0x07 (len 2)
        // ':' 0x0A (len 5) 'h' 'e' 'l' 'l' 'o'
        // ';' 0x00 (ref 0)
        byte[] data =
        [
            0x04, 0x08,
            (byte)'[', 0x07,
            (byte)':', 0x0A, (byte)'h', (byte)'e', (byte)'l', (byte)'l', (byte)'o',
            (byte)';', 0x00
        ];

        var result = RubyMarshalReader.Read(data);
        var arr = Assert.IsType<RubyArray>(result);
        Assert.Equal(2, arr.Count);

        var first = Assert.IsType<RubySymbol>(arr[0]);
        Assert.Equal("hello", first.Name);

        var second = Assert.IsType<RubySymbol>(arr[1]);
        Assert.Equal("hello", second.Name);
    }

    [Fact]
    public void Decodes_Object_With_Instance_Variables()
    {
        // Object 'RPG::Test' avec 1 ivar : @val = 42
        // 04 08 'o' ':' 0x0E (9 bytes) "RPG::Test"
        // 0x06 (1 ivar)
        // ':' 0x09 (4 bytes) "@val"
        // 'i' 0x2F (42: 42 + 5 = 47 = 0x2F)
        byte[] className = "RPG::Test"u8.ToArray();
        byte[] varName = "@val"u8.ToArray();

        var list = new List<byte> { 0x04, 0x08, (byte)'o', (byte)':', (byte)(className.Length + 5) };
        list.AddRange(className);
        list.Add(0x06); // 1 ivar
        list.Add((byte)':');
        list.Add((byte)(varName.Length + 5));
        list.AddRange(varName);
        list.Add((byte)'i');
        list.Add((byte)(42 + 5));

        var val = RubyMarshalReader.Read(list.ToArray());
        var obj = Assert.IsType<RubyObject>(val);
        Assert.Equal("RPG::Test", obj.ClassName);
        Assert.True(obj.InstanceVariables.ContainsKey("@val"));

        var ivarVal = Assert.IsType<RubyFixnum>(obj.InstanceVariables["@val"]);
        Assert.Equal(42, ivarVal.Value);
    }
}
