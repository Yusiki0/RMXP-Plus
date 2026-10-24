namespace RPGMakerXP.Modern.Core.Rgss;

/// <summary>
/// Décodeur et représentation en mémoire du type multidimensionnel RGSS 'Table'.
/// Sérialisé dans les fichiers .rxdata avec le tag 'u' (User-defined data).
/// </summary>
public sealed class RgssTable
{
    public int Dimensions { get; }
    public int XSize { get; }
    public int YSize { get; }
    public int ZSize { get; }
    public int TotalElements { get; }

    private readonly short[] _data;

    public short[] RawData => _data;

    public RgssTable(int xsize, int ysize = 1, int zsize = 1)
    {
        if (xsize <= 0 || ysize <= 0 || zsize <= 0)
            throw new ArgumentException("Les dimensions doivent être strictement positives.");

        XSize = xsize;
        YSize = ysize;
        ZSize = zsize;
        Dimensions = zsize > 1 ? 3 : (ysize > 1 ? 2 : 1);
        TotalElements = xsize * ysize * zsize;
        _data = new short[TotalElements];
    }

    private RgssTable(int dim, int xsize, int ysize, int zsize, short[] data)
    {
        Dimensions = dim;
        XSize = xsize;
        YSize = ysize;
        ZSize = zsize;
        TotalElements = xsize * ysize * zsize;
        _data = data;
    }

    /// <summary>
    /// Décode un flux d'octets bruts d'une Table RGSS (charge utile d'un tag 'u' "Table").
    /// </summary>
    public static RgssTable FromBytes(byte[] payload)
    {
        if (payload == null) throw new ArgumentNullException(nameof(payload));
        if (payload.Length < 20)
            throw new ArgumentException($"Charge utile de Table RGSS trop courte ({payload.Length} octets, minimum 20 octets attendus).");

        using var ms = new MemoryStream(payload, false);
        using var reader = new BinaryReader(ms);

        var dim = reader.ReadInt32();
        var xsize = reader.ReadInt32();
        var ysize = reader.ReadInt32();
        var zsize = reader.ReadInt32();
        var totalElements = reader.ReadInt32();

        if (xsize < 0 || ysize < 0 || zsize < 0 || totalElements < 0)
            throw new ArgumentException($"Dimensions Table invalides : dim={dim}, x={xsize}, y={ysize}, z={zsize}, total={totalElements}");

        var expectedElements = (long)xsize * ysize * zsize;
        if (totalElements != expectedElements)
        {
            // Ajustement si nécessaire
            if (expectedElements <= 10_000_000)
                totalElements = (int)expectedElements;
        }

        var expectedByteLength = 20 + totalElements * 2;
        if (payload.Length < expectedByteLength)
            throw new ArgumentException($"Flux Table tronqué : {payload.Length} octets reçus, {expectedByteLength} attendus pour {totalElements} éléments.");

        var data = new short[totalElements];
        for (var i = 0; i < totalElements; i++)
        {
            data[i] = reader.ReadInt16();
        }

        return new RgssTable(dim, Math.Max(1, xsize), Math.Max(1, ysize), Math.Max(1, zsize), data);
    }

    public short this[int x, int y = 0, int z = 0]
    {
        get
        {
            if (x < 0 || x >= XSize || y < 0 || y >= YSize || z < 0 || z >= ZSize)
                return 0;

            var index = x + y * XSize + z * XSize * YSize;
            return (index >= 0 && index < _data.Length) ? _data[index] : (short)0;
        }
        set
        {
            if (x < 0 || x >= XSize || y < 0 || y >= YSize || z < 0 || z >= ZSize)
                return;

            var index = x + y * XSize + z * XSize * YSize;
            if (index >= 0 && index < _data.Length)
                _data[index] = value;
        }
    }

    public short Get(int x, int y = 0, int z = 0) => this[x, y, z];

    public override string ToString() => $"RgssTable({XSize}x{YSize}x{ZSize}, Dim={Dimensions})";
}
