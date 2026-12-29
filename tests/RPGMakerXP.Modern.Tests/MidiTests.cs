using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public class MidiTests
{
    private static byte[] File(params byte[] track) => [.. "MThd"u8, 0, 0, 0, 6, 0, 0, 0, 1, 0, 96, .. "MTrk"u8, 0, 0, 0, (byte)track.Length, .. track];

    [Fact]
    public void Tempo_Changes_And_Running_Status_Give_Times_In_Seconds()
    {
        // 120 à la noire par défaut, puis 60 après une noire ; la troisième note reprend l'état courant.
        var midi = MidiFile.Read(File(0, 0x90, 60, 100, 96, 0xFF, 0x51, 3, 0x0F, 0x42, 0x40, 0, 0x90, 62, 100, 96, 64, 100, 0, 0xFF, 0x2F, 0));
        Assert.Equal([0, 0.5, 1.5], midi.Events.Select(e => Math.Round(e.Time, 6)));
        Assert.Equal([60, 62, 64], midi.Events.Select(e => (int)e.Data[1]));
        Assert.Equal(1.5, midi.Duration, 6);
    }

    [Fact]
    public void Damaged_Files_Are_Reported_As_Invalid()
    {
        Assert.Throws<InvalidDataException>(() => MidiFile.Read([1, 2, 3]));
        Assert.Throws<InvalidDataException>(() => MidiFile.Read(File(0, 0x90, 60)));
    }

    private static double Semitones(MidiChannel channel) { var b = channel.Bend; return ((b[1] | b[2] << 7) - 8192) / 8192.0 * 24; }

    [Fact]
    public void Transposition_Is_Added_To_The_Song_Own_Bend()
    {
        var channel = new MidiChannel(9);
        channel.Reset();
        Assert.Equal(0, Semitones(channel), 2);
        channel.Transpose = 12 * Math.Log2(1.5);
        Assert.Equal(7.02, Semitones(channel), 2);

        Assert.Equal(ChannelChange.Bend, channel.Read([0xE9, 0, 96])); // demi-course vers le haut, amplitude de 2 demi-tons
        Assert.Equal(8.02, Semitones(channel), 2);
        channel.Read([0xB9, 101, 0]);
        channel.Read([0xB9, 100, 0]);
        Assert.Equal(ChannelChange.Bend, channel.Read([0xB9, 6, 12]));
        Assert.Equal(13.02, Semitones(channel), 2);
        channel.Read([0xB9, 121, 0]);
        Assert.Equal(7.02, Semitones(channel), 2);
    }

    [Fact]
    public void Reverb_Level_Follows_Volume_And_Send()
    {
        var channel = new MidiChannel(0);
        channel.Reset();
        channel.Read([0xB0, 91, 127]);
        Assert.Equal([0xB0, 7, 100], channel.SendLevel);
        Assert.Equal(ChannelChange.Level, channel.Read([0xB0, 91, 0]));
        Assert.Equal(0, channel.SendLevel[2]);
    }
}
