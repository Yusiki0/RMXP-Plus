using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public class RpgMakerDecoderTests
{
    [Fact]
    public void DecodeDatabaseNames_PreservesDatabaseIds()
    {
        var system = new RubyObject("RPG::System");
        var switches = new RubyArray();
        switches.Elements.Add(RubyNil.Instance);
        switches.Elements.Add(new RubyString("Door"));
        system.InstanceVariables["@switches"] = switches;
        var variables = new RubyArray();
        variables.Elements.Add(RubyNil.Instance);
        variables.Elements.Add(new RubyString("Gold"));
        system.InstanceVariables["@variables"] = variables;

        var items = new RubyArray();
        items.Elements.Add(RubyNil.Instance);
        var item = new RubyObject("RPG::Item");
        item.InstanceVariables["@name"] = new RubyString("Potion");
        items.Elements.Add(item);

        var names = RpgMakerDecoder.DecodeDatabaseNames(
            RubyMarshalWriter.Write(system),
            RubyMarshalWriter.Write(items),
            null,
            null,
            null,
            null);

        Assert.Equal("Door", names.Switches[1]);
        Assert.Equal("Gold", names.Variables[1]);
        Assert.Equal("Potion", names.Items[1]);
        Assert.Empty(names.Weapons);
        Assert.Empty(names.Armors);
        Assert.Empty(names.Skills);
        Assert.Empty(names.States);
    }
}
