using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Izmo.Bench;

internal sealed class KeyboardActivity
{
    internal const int InputMessage = 0x00FF;

    private const uint ReadInput = 0x10000003;
    private const uint Keyboard = 1;
    private const uint InputSink = 0x00000100;
    private const uint Remove = 0x00000001;
    private const ushort KeyUp = 0x0001;

    private static readonly int HeaderLength = Marshal.SizeOf<InputHeader>();
    private readonly byte[] packet = new byte[64];

    internal static void SetRegistration(IntPtr window, bool enabled)
    {
        var request = new InputDevice
        {
            UsagePage = 1,
            Usage = 6,
            Flags = enabled ? InputSink : Remove,
            Window = enabled ? window : IntPtr.Zero,
        };

        if (!RegisterRawInputDevices(ref request, 1, (uint)Marshal.SizeOf<InputDevice>()))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    internal bool TryGetKeyDown(IntPtr input, out int virtualKey)
    {
        virtualKey = 0;
        uint length = (uint)packet.Length;
        uint copied = GetRawInputData(input, ReadInput, packet, ref length, (uint)HeaderLength);
        if (copied == uint.MaxValue || copied < HeaderLength + 8 ||
            BinaryPrimitives.ReadUInt32LittleEndian(packet) != Keyboard)
        {
            packet.AsSpan().Clear();
            return false;
        }

        // Use the flags and virtual key for dispatch. Discard the input packet.
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(HeaderLength + 2));
        ushort key = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(HeaderLength + 6));
        packet.AsSpan().Clear();
        if ((flags & KeyUp) != 0 || key is 0 or 0xFF) return false;

        virtualKey = key;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputDevice
    {
        internal ushort UsagePage;
        internal ushort Usage;
        internal uint Flags;
        internal IntPtr Window;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputHeader
    {
        internal uint Type;
        internal uint Size;
        internal IntPtr Device;
        internal IntPtr Parameter;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(ref InputDevice devices, uint count, uint size);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetRawInputData(IntPtr input, uint command, [Out] byte[] data, ref uint size, uint headerSize);
}
