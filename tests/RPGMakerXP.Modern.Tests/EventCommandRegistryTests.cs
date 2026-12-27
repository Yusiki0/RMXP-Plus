using RPGMakerXP.Modern.Core.RubyMarshal;
using RPGMakerXP.Modern.Core.Models;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public sealed class EventCommandRegistryTests
{
    [Fact]
    public void RegistryContainsNativeCommandsAndValidDefaults()
    {
        var definitions = EventCommandRegistry.Supported.ToDictionary(definition => definition.Code);

        Assert.Contains(102, definitions.Keys);
        Assert.Contains(209, definitions.Keys);
        Assert.Contains(355, definitions.Keys);
        Assert.DoesNotContain(402, definitions.Keys);
        Assert.DoesNotContain(655, definitions.Keys);

        foreach (var definition in definitions.Values)
            Assert.Null(EventCommandRegistry.Validate(definition.CreateDefault()));
    }

    [Theory]
    [InlineData(132)]
    [InlineData(133)]
    [InlineData(241)]
    [InlineData(245)]
    [InlineData(249)]
    [InlineData(250)]
    public void AudioCommandsUseRmxpAudioFileParameters(int code)
    {
        var command = EventCommandRegistry.CreateDefault(code);

        var audio = Assert.IsType<RubyObject>(Assert.Single(command.Parameters));
        Assert.Equal("RPG::AudioFile", audio.ClassName);
        Assert.Equal(string.Empty, Assert.IsType<RubyString>(audio.InstanceVariables["@name"]).Text);
        Assert.Equal(100, Assert.IsType<RubyFixnum>(audio.InstanceVariables["@volume"]).Value);
        Assert.Equal(100, Assert.IsType<RubyFixnum>(audio.InstanceVariables["@pitch"]).Value);
        Assert.Null(EventCommandRegistry.Validate(command));

        var roundTripped = Assert.IsType<RubyObject>(Assert.Single(
            Assert.IsType<RubyArray>(RubyMarshalReader.Read(RubyMarshalWriter.Write(new RubyArray
            {
                Elements = { audio }
            }))).Elements));
        Assert.Equal("RPG::AudioFile", roundTripped.ClassName);
        Assert.Equal(100, Assert.IsType<RubyFixnum>(roundTripped.InstanceVariables["@volume"]).Value);
        Assert.Equal(100, Assert.IsType<RubyFixnum>(roundTripped.InstanceVariables["@pitch"]).Value);
    }

    [Fact]
    public void ParameterJsonPreservesNestedRubyTypesAndRawStringBytes()
    {
        var original = new RubyObject("RPG::MoveRoute");
        original.InstanceVariables["@repeat"] = RubyBool.False;
        original.InstanceVariables["@list"] = new RubyArray
        {
            Elements = { new RubyFixnum(0), new RubyString(new byte[] { 0xE9 }) }
        };
        var parameters = new RubyValue[] { new RubyFixnum(2), original };

        var result = EventCommandParameterJson.Deserialize(EventCommandParameterJson.Serialize(parameters));

        Assert.Equal(2, Assert.IsType<RubyFixnum>(result[0]).Value);
        var route = Assert.IsType<RubyObject>(result[1]);
        Assert.Equal("RPG::MoveRoute", route.ClassName);
        Assert.False(Assert.IsType<RubyBool>(route.InstanceVariables["@repeat"]).Value);
        var list = Assert.IsType<RubyArray>(route.InstanceVariables["@list"]);
        Assert.Equal(new byte[] { 0xE9 }, Assert.IsType<RubyString>(list[1]).RawBytes);
    }

    [Fact]
    public void ChoiceCommandAcceptsExistingChoiceCancellationModes()
    {
        var command = EventCommandRegistry.CreateDefault(102);
        var options = Assert.IsType<RubyArray>(command.Parameters[0]);
        options.Elements.Add(new RubyString("Choix 3"));
        command = command with
        {
            Parameters =
            [
                options,
                new RubyFixnum(3)
            ]
        };

        Assert.Null(EventCommandRegistry.Validate(command));
    }

    [Fact]
    public void ChoiceCommandRejectsEmptyOptionsAndUnavailableCancelTarget()
    {
        var emptyOption = EventCommandRegistry.CreateDefault(102) with
        {
            Parameters =
            [
                new RubyArray { Elements = { new RubyString("Oui"), new RubyString(" ") } },
                new RubyFixnum(0)
            ]
        };
        var missingCancelTarget = EventCommandRegistry.CreateDefault(102) with
        {
            Parameters =
            [
                new RubyArray { Elements = { new RubyString("Oui") } },
                new RubyFixnum(2)
            ]
        };

        Assert.NotNull(EventCommandRegistry.Validate(emptyOption));
        Assert.NotNull(EventCommandRegistry.Validate(missingCancelTarget));
    }

    [Fact]
    public void WaitCommandEnforcesNativeFrameLimit()
    {
        var command = EventCommandRegistry.CreateDefault(106);

        Assert.Null(EventCommandRegistry.Validate(command with { Parameters = [new RubyFixnum(999)] }));
        Assert.NotNull(EventCommandRegistry.Validate(command with { Parameters = [new RubyFixnum(1000)] }));
        Assert.NotNull(EventCommandRegistry.Validate(command with { Parameters = [new RubyFixnum(0)] }));
    }

    [Fact]
    public void VariableCommandValidatesNativeFlatOperandParameters()
    {
        var definition = EventCommandRegistry.CreateDefault(122);
        Assert.Null(EventCommandRegistry.Validate(definition));
        Assert.Null(EventCommandRegistry.Validate(definition with
        {
            Parameters = [new RubyFixnum(1), new RubyFixnum(3), new RubyFixnum(1), new RubyFixnum(2), new RubyFixnum(-5), new RubyFixnum(12)]
        }));
        Assert.Null(EventCommandRegistry.Validate(definition with
        {
            Parameters = [new RubyFixnum(2), new RubyFixnum(2), new RubyFixnum(0), new RubyFixnum(4), new RubyFixnum(1), new RubyFixnum(9)]
        }));
        Assert.Null(EventCommandRegistry.Validate(definition with
        {
            Parameters = [new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0), new RubyFixnum(6), new RubyFixnum(-1), new RubyFixnum(5)]
        }));
    }

    [Fact]
    public void VariableCommandRejectsInvalidRangesAndNestedOperandArrays()
    {
        var definition = EventCommandRegistry.CreateDefault(122);
        Assert.NotNull(EventCommandRegistry.Validate(definition with
        {
            Parameters = [new RubyFixnum(2), new RubyFixnum(1), new RubyFixnum(0), new RubyFixnum(0), new RubyFixnum(0)]
        }));
        Assert.NotNull(EventCommandRegistry.Validate(definition with
        {
            Parameters =
            [
                new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0), new RubyFixnum(2),
                new RubyFixnum(-4), new RubyFixnum(-8)
            ]
        }));
        Assert.NotNull(EventCommandRegistry.Validate(definition with
        {
            Parameters = [new RubyFixnum(1), new RubyFixnum(1), new RubyFixnum(0), new RubyFixnum(4), new RubyArray()]
        }));
    }
}
