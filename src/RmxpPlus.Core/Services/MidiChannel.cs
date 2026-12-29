namespace RmxpPlus.Core.Services;

public enum ChannelChange { None, Bend, Level, Pan, Reset }

/// <summary>
/// Settings of a MIDI channel during playback. The preview transposition uses the pitch wheel, the only continuous
/// control that also affects drums: the song's own wheel is therefore added to it.
/// </summary>
public sealed class MidiChannel(byte index)
{
    // Wheel range, in semitones: one octave of transposition, plus the song's own.
    private const int Range = 24;
    private int _volume, _send, _wheel, _songRange, _parameterHigh, _parameterLow;

    /// <summary>Transposition in semitones, fractions included.</summary>
    public double Transpose { get; set; }

    public void Reset() => (_volume, _send, _wheel, _songRange, _parameterHigh, _parameterLow) = (100, 40, 8192, 2, 127, 127);

    /// <summary>Takes a song message into account and tells what it changes.</summary>
    public ChannelChange Read(byte[] data)
    {
        var kind = data[0] & 0xF0;
        if (kind == 0xE0) { _wheel = data[1] | data[2] << 7; return ChannelChange.Bend; }
        if (kind != 0xB0) return ChannelChange.None;
        switch (data[1])
        {
            case 7: _volume = data[2]; return ChannelChange.Level;
            case 91: _send = data[2]; return ChannelChange.Level;
            case 10: return ChannelChange.Pan;
            case 98 or 99: _parameterHigh = _parameterLow = 127; break;
            case 100: _parameterLow = data[2]; break;
            case 101: _parameterHigh = data[2]; break;
            case 6 when _parameterHigh == 0 && _parameterLow == 0: _songRange = data[2]; return ChannelChange.Bend;
            case 38 when _parameterHigh == 0 && _parameterLow == 0: return ChannelChange.Bend;
            case 121: (_wheel, _parameterHigh, _parameterLow) = (8192, 127, 127); return ChannelChange.Reset;
        }
        return ChannelChange.None;
    }

    private byte[] Control(int number, int value) => [(byte)(0xB0 | index), (byte)number, (byte)value];

    public IEnumerable<byte[]> BendRangeSetup => [Control(101, 0), Control(100, 0), Control(6, Range), Control(38, 0), Control(101, 127), Control(100, 127)];

    /// <summary>Wheel position combining the song's own and the transposition.</summary>
    public byte[] Bend
    {
        get
        {
            var semitones = Transpose + (_wheel - 8192) / 8192.0 * _songRange;
            var value = (int)Math.Clamp(Math.Round(8192 + semitones / Range * 8192), 0, 16383);
            return [(byte)(0xE0 | index), (byte)(value & 127), (byte)(value >> 7)];
        }
    }

    /// <summary>Volume for the reverb. MIDI volume is squared while the send is proportional, so it is applied by its square root.</summary>
    public byte[] SendLevel => Control(7, (int)Math.Round(_volume * Math.Sqrt(_send / 127.0)));
}
