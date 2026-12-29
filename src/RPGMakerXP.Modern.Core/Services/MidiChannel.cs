namespace RPGMakerXP.Modern.Core.Services;

public enum ChannelChange { None, Bend, Level, Pan, Reset }

/// <summary>
/// Réglages d'un canal MIDI pendant la lecture. La transposition de l'aperçu passe par la molette de hauteur, seule commande
/// continue qui agisse aussi sur la batterie : celle du morceau y est donc ajoutée.
/// </summary>
public sealed class MidiChannel(byte index)
{
    // Amplitude donnée à la molette, en demi-tons : une octave de transposition, plus celle du morceau.
    private const int Range = 24;
    private int _volume, _send, _wheel, _songRange, _parameterHigh, _parameterLow;

    /// <summary>Transposition en demi-tons, fractions comprises.</summary>
    public double Transpose { get; set; }

    public void Reset() => (_volume, _send, _wheel, _songRange, _parameterHigh, _parameterLow) = (100, 40, 8192, 2, 127, 127);

    /// <summary>Prend en compte un message du morceau et indique ce qu'il modifie.</summary>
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

    /// <summary>Position de molette qui réunit celle du morceau et la transposition.</summary>
    public byte[] Bend
    {
        get
        {
            var semitones = Transpose + (_wheel - 8192) / 8192.0 * _songRange;
            var value = (int)Math.Clamp(Math.Round(8192 + semitones / Range * 8192), 0, 16383);
            return [(byte)(0xE0 | index), (byte)(value & 127), (byte)(value >> 7)];
        }
    }

    /// <summary>Volume pour la réverbération. Le volume MIDI agit au carré et l'envoi est proportionnel : il s'y ajoute par sa racine.</summary>
    public byte[] SendLevel => Control(7, (int)Math.Round(_volume * Math.Sqrt(_send / 127.0)));
}
