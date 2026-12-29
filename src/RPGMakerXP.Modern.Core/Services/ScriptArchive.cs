using System.IO.Compression;
using System.Text;
using RPGMakerXP.Modern.Core.RubyMarshal;

namespace RPGMakerXP.Modern.Core.Services;

public sealed class ScriptEntry
{
    public required int MagicNumber { get; init; }
    public required string Name { get; set; }
    public required string Code { get; set; }
}

/// <summary>Scripts.rxdata : tableau de [nombre, nom, code compressé zlib].</summary>
public static class ScriptArchive
{
    private static string PathOf(string root) => ProjectStaging.DataPath(root, "Scripts.rxdata");

    public static List<ScriptEntry> Load(string root)
    {
        var array = RubyMarshalReader.Read(ProjectStaging.Read(PathOf(root))) as RubyArray ?? throw new InvalidDataException(L.T("Scripts.rxdata : tableau attendu."));
        return array.Elements.OfType<RubyArray>().Where(e => e.Count >= 3).Select(e => new ScriptEntry
        {
            MagicNumber = e[0].AsInt(),
            Name = e[1].AsText(),
            Code = Inflate(((RubyString)e[2]).RawBytes)
        }).ToList();
    }

    /// <summary>Met en attente les scripts ; ceux dont le texte n'a pas changé conservent leurs octets compressés d'origine.</summary>
    public static bool Stage(string root, IReadOnlyList<ScriptEntry> scripts)
    {
        var current = (RubyArray)RubyMarshalReader.Read(ProjectStaging.Read(PathOf(root)));
        var originals = current.Elements.OfType<RubyArray>().Where(e => e.Count >= 3).GroupBy(e => e[0].AsInt()).ToDictionary(g => g.Key, g => g.First());
        var result = new RubyArray();
        foreach (var script in scripts)
        {
            var text = script.Code.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
            var code = originals.TryGetValue(script.MagicNumber, out var original) && Inflate(((RubyString)original[2]).RawBytes) == text
                ? (RubyString)original[2]
                : new RubyString(Deflate(text));
            result.Elements.Add(RpgFactory.A(new RubyFixnum(script.MagicNumber), new RubyString(script.Name), code));
        }
        var before = RubyMarshalWriter.Write(current);
        var after = RubyMarshalWriter.Write(result);
        if (before.AsSpan().SequenceEqual(after)) return false;
        ProjectStaging.Stage(PathOf(root), after);
        return true;
    }

    public static int NewMagicNumber(IEnumerable<ScriptEntry> scripts)
    {
        var used = scripts.Select(s => s.MagicNumber).ToHashSet();
        int number;
        do number = Random.Shared.Next(1, 100_000_000); while (used.Contains(number));
        return number;
    }

    private static string Inflate(byte[] bytes)
    {
        using var input = new ZLibStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return new RubyString(output.ToArray()).Text;
    }
    private static byte[] Deflate(string text)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal)) zlib.Write(Encoding.UTF8.GetBytes(text));
        return output.ToArray();
    }
}
