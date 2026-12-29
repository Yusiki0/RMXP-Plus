using System.Runtime.InteropServices;

namespace RPGMakerXP.Modern.Audio;

/// <summary>Accès minimal à DirectSound, la sortie audio de RPG Maker XP.</summary>
internal static unsafe class DirectSound
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort BlockAlign, Bits, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferDescription
    {
        public int Size;
        public uint Flags, Bytes, Reserved;
        public WaveFormat* Format;
        public Guid Algorithm;
    }

    private const uint ControlFrequency = 0x20, ControlVolume = 0x80, GlobalFocus = 0x8000, AccuratePosition = 0x10000;

    [DllImport("dsound.dll")] private static extern int DirectSoundCreate8(IntPtr device, out IntPtr sound, IntPtr outer);
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();

    private static IntPtr _device;
    internal static IntPtr Device
    {
        get
        {
            if (_device != IntPtr.Zero) return _device;
            Check(DirectSoundCreate8(IntPtr.Zero, out var device, IntPtr.Zero));
            Check(((delegate* unmanaged<IntPtr, IntPtr, uint, int>)Method(device, 6))(device, GetDesktopWindow(), 2));
            return _device = device;
        }
    }

    internal static void* Method(IntPtr instance, int slot) => (*(void***)instance)[slot];
    internal static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    internal static void Release(ref IntPtr instance) { if (instance != IntPtr.Zero) Marshal.Release(instance); instance = IntPtr.Zero; }

    internal static IntPtr CreateBuffer(WaveFormat format, uint bytes)
    {
        var description = new BufferDescription { Size = sizeof(BufferDescription), Flags = ControlFrequency | ControlVolume | GlobalFocus | AccuratePosition, Bytes = bytes, Format = &format };
        IntPtr buffer;
        Check(((delegate* unmanaged<IntPtr, BufferDescription*, IntPtr*, IntPtr, int>)Method(Device, 3))(Device, &description, &buffer, IntPtr.Zero));
        return buffer;
    }

    /// <summary>Copie des données ; elles reviennent au début si elles dépassent la fin du tampon.</summary>
    internal static void Write(IntPtr buffer, int offset, ReadOnlySpan<byte> data)
    {
        void* first, second;
        uint firstBytes, secondBytes;
        Check(((delegate* unmanaged<IntPtr, uint, uint, void**, uint*, void**, uint*, uint, int>)Method(buffer, 11))(buffer, (uint)offset, (uint)data.Length, &first, &firstBytes, &second, &secondBytes, 0));
        data[..(int)firstBytes].CopyTo(new Span<byte>(first, (int)firstBytes));
        if (secondBytes > 0) data[(int)firstBytes..].CopyTo(new Span<byte>(second, (int)secondBytes));
        Check(((delegate* unmanaged<IntPtr, void*, uint, void*, uint, int>)Method(buffer, 19))(buffer, first, firstBytes, second, secondBytes));
    }

    internal static bool IsPlaying(IntPtr buffer)
    {
        uint status;
        return ((delegate* unmanaged<IntPtr, uint*, int>)Method(buffer, 9))(buffer, &status) >= 0 && (status & 1) != 0;
    }
    internal static int Position(IntPtr buffer)
    {
        uint play;
        Check(((delegate* unmanaged<IntPtr, uint*, uint*, int>)Method(buffer, 4))(buffer, &play, null));
        return (int)play;
    }
    internal static void Play(IntPtr buffer, bool loop = false) => Check(((delegate* unmanaged<IntPtr, uint, uint, uint, int>)Method(buffer, 12))(buffer, 0, 0, loop ? 1u : 0));
    internal static void Stop(IntPtr buffer) => Check(((delegate* unmanaged<IntPtr, int>)Method(buffer, 18))(buffer));
    internal static void TryStop(IntPtr buffer) { if (buffer != IntPtr.Zero) _ = ((delegate* unmanaged<IntPtr, int>)Method(buffer, 18))(buffer); }

    /// <summary>Chaque point de volume RMXP vaut 0,35 dB ; 0 est muet.</summary>
    internal static void SetVolume(IntPtr buffer, int volume)
    {
        var hundredths = volume <= 0 ? -10000 : (Math.Min(volume, 100) - 100) * 35;
        Check(((delegate* unmanaged<IntPtr, int, int>)Method(buffer, 15))(buffer, hundredths));
    }

    /// <summary>RMXP relit le tampon à une autre fréquence, sans compenser la hauteur.</summary>
    internal static void SetPitch(IntPtr buffer, uint rate, int pitch) =>
        Check(((delegate* unmanaged<IntPtr, uint, int>)Method(buffer, 17))(buffer, (uint)(rate * (long)Math.Clamp(pitch, 50, 150) / 100)));
}
