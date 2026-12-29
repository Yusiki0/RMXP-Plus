namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Événement MIDI daté en secondes depuis le début du morceau.</summary>
public readonly record struct MidiEvent(double Time, byte[] Data)
{
    public int Channel => Data[0] & 15;
    public int Kind => Data[0] & 0xF0;
}

/// <summary>Lecture d'un fichier MIDI standard (formats 0 et 1) : pistes fusionnées et temps convertis en secondes.</summary>
public sealed class MidiFile
{
    public IReadOnlyList<MidiEvent> Events { get; }
    public double Duration { get; }

    private MidiFile(IReadOnlyList<MidiEvent> events, double duration) => (Events, Duration) = (events, duration);

    public static MidiFile Read(byte[] data)
    {
        try { return Parse(data); }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException) { throw new InvalidDataException(L.T("Le fichier MIDI est tronqué."), ex); }
    }

    private static MidiFile Parse(byte[] data)
    {
        // Certains fichiers « .mid » sont enveloppés dans un conteneur RIFF.
        var start = data.AsSpan().IndexOf("MThd"u8);
        if (start < 0) throw new InvalidDataException(L.T("Ce n'est pas un fichier MIDI."));
        int U16(int at) => data[at] << 8 | data[at + 1];
        int U32(int at) => checked((int)((uint)U16(at) << 16 | (uint)U16(at + 2)));
        var division = U16(start + 12);
        var position = start + 8 + U32(start + 4);
        var raw = new List<(long Tick, int Order, byte[] Data, int Tempo)>();
        long lastTick = 0;
        while (position + 8 <= data.Length)
        {
            var isTrack = data.AsSpan(position, 4).SequenceEqual("MTrk"u8);
            var end = Math.Min(data.Length, position + 8 + U32(position + 4));
            var at = position + 8;
            position = end;
            if (!isTrack) continue;
            long tick = 0;
            var status = 0;
            int Variable() { var value = 0; byte b; do { b = data[at++]; value = value << 7 | b & 127; } while ((b & 128) != 0); return value; }
            while (at < end)
            {
                tick += Variable();
                if (at >= end) break;
                var first = data[at];
                if (first >= 0x80) at++;
                if (first == 0xFF)
                {
                    var type = data[at++];
                    var length = Variable();
                    if (type == 0x51 && length == 3) raw.Add((tick, raw.Count, [], data[at] << 16 | data[at + 1] << 8 | data[at + 2]));
                    at += length;
                    if (type == 0x2F) break;
                }
                else if (first is 0xF0 or 0xF7)
                {
                    var length = Variable();
                    var body = data.AsSpan(at, Math.Min(length, end - at));
                    raw.Add((tick, raw.Count, first == 0xF0 ? [0xF0, .. body] : body.ToArray(), 0));
                    at += length;
                }
                else
                {
                    if (first >= 0x80) status = first;
                    if (status == 0) throw new InvalidDataException(L.T("Le fichier MIDI est endommagé."));
                    var one = data[at++];
                    raw.Add((tick, raw.Count, (status & 0xF0) is 0xC0 or 0xD0 ? [(byte)status, one] : [(byte)status, one, data[at++]], 0));
                }
            }
            lastTick = Math.Max(lastTick, tick);
        }

        // Division SMPTE : le tempo n'intervient pas.
        var smpte = (division & 0x8000) != 0;
        double secondsPerTick = smpte ? 1.0 / (-(sbyte)(division >> 8) * (double)(division & 255)) : 0.5 / Math.Max(1, division);
        double time = 0;
        long previous = 0;
        var events = new List<MidiEvent>(raw.Count);
        foreach (var item in raw.OrderBy(e => e.Tick).ThenBy(e => e.Order))
        {
            time += (item.Tick - previous) * secondsPerTick;
            previous = item.Tick;
            if (item.Tempo > 0) { if (!smpte) secondsPerTick = item.Tempo / 1e6 / Math.Max(1, division); }
            else if (item.Data.Length > 0) events.Add(new MidiEvent(time, item.Data));
        }
        return new MidiFile(events, time + (lastTick - previous) * secondsPerTick);
    }
}
