namespace RPGMakerXP.Modern.Core.Rgss;

public readonly record struct RgssColor(double Red, double Green, double Blue, double Alpha)
{
    public static RgssColor FromBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 32) return default;
        using var ms = new MemoryStream(bytes, false);
        using var r = new BinaryReader(ms);
        return new RgssColor(r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
    }
}

public readonly record struct RgssTone(double Red, double Green, double Blue, double Gray)
{
    public static RgssTone FromBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 32) return default;
        using var ms = new MemoryStream(bytes, false);
        using var r = new BinaryReader(ms);
        return new RgssTone(r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
    }
}

public readonly record struct RgssRect(int X, int Y, int Width, int Height)
{
    public static RgssRect FromBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 16) return default;
        using var ms = new MemoryStream(bytes, false);
        using var r = new BinaryReader(ms);
        return new RgssRect(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
    }
}
