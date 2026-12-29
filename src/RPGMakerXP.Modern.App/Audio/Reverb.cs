using System.Runtime.InteropServices;
using static RPGMakerXP.Modern.Audio.DirectSound;

namespace RPGMakerXP.Modern.Audio;

/// <summary>Réverbération « Waves » de DirectX, avec les réglages d'origine que RPG Maker XP conserve pour les MIDI.</summary>
internal sealed unsafe class Reverb : IDisposable
{
    private static readonly Guid EffectClass = new("87fc0268-9a55-4360-95aa-004a1d9de26c"), MediaObject = new("d8ad0f58-5494-4102-97c5-ec798e59bcf4"), InPlace = new("651b9ad0-0fc7-4aa9-9538-d89931010741");

    [StructLayout(LayoutKind.Sequential)]
    private struct MediaType
    {
        public Guid Major, Subtype;
        public int FixedSize, Temporal, SampleSize;
        public Guid FormatType;
        public IntPtr Unknown;
        public int FormatBytes;
        public WaveFormat* Format;
    }

    [DllImport("ole32.dll")] private static extern int CoCreateInstance(in Guid type, IntPtr outer, uint context, in Guid id, out IntPtr instance);
    private IntPtr _effect;

    internal Reverb(uint rate)
    {
        Check(CoCreateInstance(EffectClass, IntPtr.Zero, 1, MediaObject, out var media));
        try
        {
            var format = new WaveFormat { Tag = 1, Channels = 2, Rate = rate, BytesPerSecond = rate * 4, BlockAlign = 4, Bits = 16 };
            var type = new MediaType
            {
                Major = new("73647561-0000-0010-8000-00aa00389b71"), Subtype = new("00000001-0000-0010-8000-00aa00389b71"), FormatType = new("05589f81-c356-11ce-bf01-00aa0055595a"),
                FixedSize = 1, SampleSize = 4, FormatBytes = sizeof(WaveFormat), Format = &format
            };
            Check(((delegate* unmanaged<IntPtr, uint, MediaType*, uint, int>)Method(media, 8))(media, 0, &type, 0));
            Check(((delegate* unmanaged<IntPtr, uint, MediaType*, uint, int>)Method(media, 9))(media, 0, &type, 0));
            Check(Marshal.QueryInterface(media, in InPlace, out _effect));
        }
        finally { Marshal.Release(media); }
    }

    internal void Process(Span<short> samples)
    {
        fixed (short* data = samples) Check(((delegate* unmanaged<IntPtr, uint, short*, long, uint, int>)Method(_effect, 3))(_effect, (uint)samples.Length * 2, data, 0, 0));
    }

    public void Dispose() => Release(ref _effect);
}
