using System.IO;
using System.Text;

namespace RPGMakerXP.Modern.Audio;

/// <summary>
/// Banque d'instruments DLS de Windows (gm.dls), celle que RPG Maker XP emploie pour les MIDI.
/// Convertit instruments et échantillons en blocs prêts à charger dans le synthétiseur DirectMusic.
/// </summary>
internal sealed class InstrumentBank
{
    internal const uint DrumKit = 0x80000000;
    private const int InstrumentBlock = 3, WaveBlock = 2, EndMargin = 64;

    private sealed record Region(byte[] Header, byte[]? Sample, uint Wave, byte[] Link, List<byte[]> Articulations);
    private sealed record Instrument(List<Region> Regions, List<byte[]> Articulations);
    private sealed record Wave(byte[] Format, byte[] Data, byte[]? Sample);

    private static readonly Lazy<InstrumentBank> Shared = new(() => new InstrumentBank(File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "drivers", "gm.dls"))));
    internal static InstrumentBank Windows => Shared.Value;

    private readonly byte[] _file;
    private readonly Dictionary<uint, Instrument> _instruments = [];
    private readonly List<Wave> _waves = [];

    private InstrumentBank(byte[] file)
    {
        _file = file;
        if (file.Length < 12 || Name(0) != "RIFF" || Name(8) != "DLS ") throw new InvalidDataException(L.T("La banque d'instruments de Windows est illisible."));
        var pool = new Dictionary<uint, Wave>();
        uint[] offsets = [];
        foreach (var (name, start, length) in Chunks(12, file.Length))
        {
            if (name == "ptbl")
            {
                var header = (int)U32(start);
                offsets = Enumerable.Range(0, (int)U32(start + 4)).Select(i => U32(start + header + i * 4)).ToArray();
            }
            else if (name == "lins") foreach (var item in Chunks(start, start + length)) ReadInstrument(item.Start, item.Start + item.Length);
            else if (name == "wvpl")
                foreach (var item in Chunks(start, start + length))
                {
                    byte[] format = [], data = [];
                    byte[]? sample = null;
                    foreach (var part in Chunks(item.Start, item.Start + item.Length))
                    {
                        var bytes = file.AsSpan(part.Start, part.Length);
                        if (part.Name == "fmt ") format = bytes.ToArray();
                        else if (part.Name == "data") data = bytes.ToArray();
                        else if (part.Name == "wsmp") sample = bytes.ToArray();
                    }
                    pool[(uint)(item.Start - 12 - start)] = new Wave(format, data, sample);
                }
        }
        _waves.AddRange(offsets.Select(offset => pool[offset]));
    }

    private string Name(int at) => Encoding.ASCII.GetString(_file, at, 4);
    private uint U32(int at) => BitConverter.ToUInt32(_file, at);

    /// <summary>Blocs RIFF d'une plage. Une liste porte le nom de son type et ne montre que son contenu.</summary>
    private IEnumerable<(string Name, int Start, int Length)> Chunks(int start, int end)
    {
        while (start + 8 <= end)
        {
            var length = (int)U32(start + 4);
            if (length < 0 || start + 8 + length > end) yield break;
            yield return Name(start) == "LIST" ? (Name(start + 8), start + 12, length - 4) : (Name(start), start + 8, length);
            start += 8 + length + (length & 1);
        }
    }

    private void ReadInstrument(int start, int end)
    {
        uint patch = 0;
        var regions = new List<Region>();
        var articulations = new List<byte[]>();
        foreach (var (name, at, length) in Chunks(start, end))
        {
            if (name == "insh")
            {
                var bank = U32(at + 4);
                patch = bank & DrumKit | (bank >> 8 & 127) << 16 | (bank & 127) << 8 | U32(at + 8) & 127;
            }
            else if (name is "lart" or "lar2") articulations.AddRange(Articulations(at, length));
            else if (name == "lrgn")
                foreach (var item in Chunks(at, at + length))
                {
                    byte[] header = [], link = [];
                    byte[]? sample = null;
                    var own = new List<byte[]>();
                    foreach (var part in Chunks(item.Start, item.Start + item.Length))
                    {
                        if (part.Name == "rgnh") header = _file.AsSpan(part.Start, 12).ToArray();
                        else if (part.Name == "wsmp") sample = _file.AsSpan(part.Start, part.Length).ToArray();
                        else if (part.Name == "wlnk") link = _file.AsSpan(part.Start, 12).ToArray();
                        else if (part.Name is "lart" or "lar2") own.AddRange(Articulations(part.Start, part.Length));
                    }
                    if (header.Length > 0 && link.Length > 0) regions.Add(new Region(header, sample, BitConverter.ToUInt32(link, 8), link, own));
                }
        }
        _instruments[patch] = new Instrument(regions, articulations);
    }

    private IEnumerable<byte[]> Articulations(int at, int length) =>
        Chunks(at, at + length).Where(c => c.Name is "art1" or "art2").Select(c => _file.AsSpan(c.Start, c.Length).ToArray());

    /// <summary>Instrument de la banque pour un programme demandé. Une variante absente est remplacée par l'instrument de base.</summary>
    private Instrument? Find(uint patch) =>
        _instruments.GetValueOrDefault(patch) ?? _instruments.GetValueOrDefault(patch & (DrumKit | 127)) ?? ((patch & DrumKit) != 0 ? _instruments.GetValueOrDefault(DrumKit) : null);

    /// <summary>Blocs à charger, échantillons d'abord. Chaque bloc porte un identifiant unique.</summary>
    internal IEnumerable<byte[]> Blocks(IEnumerable<uint> patches)
    {
        var found = patches.Select(p => (Patch: p, Instrument: Find(p))).Where(p => p.Instrument != null).ToList();
        foreach (var wave in found.SelectMany(f => f.Instrument!.Regions).Select(r => r.Wave).Distinct()) yield return Block(_waves[(int)wave], wave);
        var id = (uint)_waves.Count;
        foreach (var (patch, instrument) in found) yield return Block(instrument!, patch, id++);
    }

    // Disposition d'un bloc : en-tête (type, identifiant, nombre d'éléments, taille), table des positions, éléments alignés.
    private static byte[] Assemble(uint type, uint id, List<byte[]> parts)
    {
        static int Align(int value) => value + 7 & ~7;
        var size = Align(16 + parts.Count * 4);
        var positions = new int[parts.Count];
        for (var i = 0; i < parts.Count; i++) { positions[i] = size; size = Align(size + parts[i].Length); }
        var block = new byte[size];
        void Put(int at, uint value) => BitConverter.TryWriteBytes(block.AsSpan(at), value);
        Put(0, type);
        Put(4, id);
        Put(8, (uint)parts.Count);
        Put(12, (uint)size);
        for (var i = 0; i < parts.Count; i++) { Put(16 + i * 4, (uint)positions[i]); parts[i].CopyTo(block, positions[i]); }
        return block;
    }

    private static byte[] Block(Wave wave, uint id)
    {
        var format = new byte[18];
        wave.Format.AsSpan(0, Math.Min(18, wave.Format.Length)).CopyTo(format);
        format[16] = format[17] = 0;
        // Le synthétiseur interpole un peu au-delà du dernier échantillon : une marge silencieuse évite une lecture hors du bloc.
        return Assemble(WaveBlock, id, [[.. Words(0, 0, 1), .. format, 0, 0], [.. Words((uint)wave.Data.Length), .. wave.Data, .. new byte[EndMargin]]]);
    }

    private byte[] Block(Instrument instrument, uint patch, uint id)
    {
        // L'élément 0 est l'instrument ; un indice nul signifie « aucun ».
        var parts = new List<byte[]> { Array.Empty<byte>() };
        uint AddArticulations(List<byte[]> list)
        {
            uint next = 0;
            foreach (var connections in Enumerable.Reverse(list))
            {
                parts.Add(connections);
                parts.Add(Words((uint)parts.Count - 1, 0, next));
                next = (uint)parts.Count - 1;
            }
            return next;
        }
        var global = AddArticulations(instrument.Articulations);
        uint nextRegion = 0;
        foreach (var region in Enumerable.Reverse(instrument.Regions))
        {
            var own = AddArticulations(region.Articulations);
            var sample = region.Sample ?? _waves[(int)region.Wave].Sample ?? [.. Words(20, 60, 0, 0, 0)];
            // Réglages de l'échantillon (20 octets) suivis d'une boucle éventuelle (16 octets).
            var settings = new byte[36];
            sample.AsSpan(0, Math.Min(20, sample.Length)).CopyTo(settings);
            var header = (int)BitConverter.ToUInt32(sample, 0);
            if (sample.Length >= header + 16) sample.AsSpan(header, 16).CopyTo(settings.AsSpan(20));
            parts.Add([.. region.Header, .. Words(own, nextRegion, 0), .. region.Link, .. settings]);
            nextRegion = (uint)parts.Count - 1;
        }
        parts[0] = Words(patch, nextRegion, global, 0, 0, 0);
        return Assemble(InstrumentBlock, id, parts);
    }

    private static byte[] Words(params uint[] values) { var bytes = new byte[values.Length * 4]; Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length); return bytes; }
}
