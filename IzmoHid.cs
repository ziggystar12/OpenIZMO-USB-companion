using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Izmo;

internal sealed record HidInterface(
    int InterfaceNumber,
    string DevicePath,
    HidMetadata? Metadata,
    Win32Exception? MetadataError,
    int WriteOpenError);

internal sealed record HidMetadata(
    string Product,
    ushort UsagePage,
    ushort Usage,
    ushort InputReportLength,
    ushort OutputReportLength,
    ushort FeatureReportLength);

internal static class IzmoHid
{
    private const string InterfacePrefix = @"\\?\hid#vid_1130&pid_0202&mi_";
    private const uint PresentDeviceInterfaces = 0x12;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorNoMoreItems = 259;
    private const int HidParserSuccess = 0x00110000;

    internal static IReadOnlyList<HidInterface> Inspect()
    {
        HidD_GetHidGuid(out Guid hidGuid);
        using DeviceInfoSet devices = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, PresentDeviceInterfaces);
        if (devices.IsInvalid)
            throw NativeError("Listing HID interfaces");

        var matches = new List<HidInterface>();
        for (uint index = 0; ; index++)
        {
            var data = new DeviceInterfaceData { Size = Marshal.SizeOf<DeviceInterfaceData>() };
            if (!SetupDiEnumDeviceInterfaces(devices, IntPtr.Zero, ref hidGuid, index, ref data))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == ErrorNoMoreItems)
                    break;
                throw NativeError("Enumerating HID interfaces", error);
            }

            string path = ReadInterfacePath(devices, ref data);
            int suffix = InterfacePrefix.Length + 2;
            if (path.Length > suffix &&
                path.StartsWith(InterfacePrefix, StringComparison.OrdinalIgnoreCase) &&
                path[suffix] is '&' or '#' &&
                byte.TryParse(path.AsSpan(InterfacePrefix.Length, 2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out byte number))
            {
                matches.Add(InspectInterface(path, number));
            }
        }

        matches.Sort((first, second) => first.InterfaceNumber.CompareTo(second.InterfaceNumber));
        return matches.AsReadOnly();
    }

    private static string ReadInterfacePath(DeviceInfoSet devices, ref DeviceInterfaceData data)
    {
        if (!SetupDiGetDeviceInterfaceDetail(devices, ref data, IntPtr.Zero, 0, out int size, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != ErrorInsufficientBuffer)
                throw NativeError("Sizing a HID interface path", error);
        }

        IntPtr detail = Marshal.AllocHGlobal(size);
        try
        {
            // SetupAPI expects 8 on 64-bit and 6 on 32-bit for the Unicode struct.
            // DevicePath starts at byte 4 on both architectures.
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetail(devices, ref data, detail, size, out _, IntPtr.Zero))
                throw NativeError("Reading a HID interface path");

            return Marshal.PtrToStringUni(IntPtr.Add(detail, sizeof(int)))!;
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    private static HidInterface InspectInterface(string path, byte number)
    {
        HidMetadata? metadata = null;
        Win32Exception? metadataError = null;
        try
        {
            metadata = ReadMetadata(path);
        }
        catch (Win32Exception error)
        {
            metadataError = error;
        }

        // Opening the handle checks permissions without transferring a report.
        using SafeFileHandle write = OpenInterface(path, GenericWrite);
        int writeOpenError = write.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        return new HidInterface(number, path, metadata, metadataError, writeOpenError);
    }

    private static HidMetadata ReadMetadata(string path)
    {
        using SafeFileHandle metadata = OpenInterface(path, 0);
        if (metadata.IsInvalid)
            throw NativeError("Opening the HID metadata handle");

        var product = new StringBuilder(128);
        if (!HidD_GetProductString(metadata, product, product.Capacity * sizeof(char)))
            throw NativeError("Reading the HID product string");

        if (!HidD_GetPreparsedData(metadata, out PreparsedData preparsed))
        {
            Win32Exception error = NativeError("Opening HID capability data");
            preparsed?.Dispose();
            throw error;
        }

        using (preparsed)
        {
            int status = HidP_GetCaps(preparsed, out HidCaps caps);
            if (status != HidParserSuccess)
            {
                throw NativeError($"Reading HID capabilities (NTSTATUS 0x{status:X8})",
                    unchecked((int)RtlNtStatusToDosError(status)));
            }

            return new HidMetadata(product.ToString(), caps.UsagePage, caps.Usage,
                caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength);
        }
    }

    private static SafeFileHandle OpenInterface(string path, uint access) =>
        CreateFile(path, access, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

    private static Win32Exception NativeError(string operation, int? nativeCode = null)
    {
        int code = nativeCode ?? Marshal.GetLastWin32Error();
        return new Win32Exception(code, $"{operation}: {new Win32Exception(code).Message}");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterfaceData
    {
        internal int Size;
        internal Guid InterfaceClassGuid;
        internal uint Flags;
        internal UIntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidCaps
    {
        internal ushort Usage;
        internal ushort UsagePage;
        internal ushort InputReportByteLength;
        internal ushort OutputReportByteLength;
        internal ushort FeatureReportByteLength;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        internal ushort[] Reserved;

        internal ushort NumberLinkCollectionNodes;
        internal ushort NumberInputButtonCaps;
        internal ushort NumberInputValueCaps;
        internal ushort NumberInputDataIndices;
        internal ushort NumberOutputButtonCaps;
        internal ushort NumberOutputValueCaps;
        internal ushort NumberOutputDataIndices;
        internal ushort NumberFeatureButtonCaps;
        internal ushort NumberFeatureValueCaps;
        internal ushort NumberFeatureDataIndices;
    }

    private sealed class DeviceInfoSet : SafeHandleMinusOneIsInvalid
    {
        public DeviceInfoSet() : base(true) { }

        protected override bool ReleaseHandle() => SetupDiDestroyDeviceInfoList(handle);
    }

    private sealed class PreparsedData : SafeHandleZeroOrMinusOneIsInvalid
    {
        public PreparsedData() : base(true) { }

        protected override bool ReleaseHandle() => HidD_FreePreparsedData(handle);
    }

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", ExactSpelling = true, SetLastError = true)]
    private static extern DeviceInfoSet SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator,
        IntPtr parentWindow, uint flags);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInterfaces(DeviceInfoSet deviceInfoSet, IntPtr deviceInfoData,
        ref Guid interfaceClassGuid, uint memberIndex, ref DeviceInterfaceData deviceInterfaceData);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(DeviceInfoSet deviceInfoSet,
        ref DeviceInterfaceData deviceInterfaceData, IntPtr detailData, int detailDataSize, out int requiredSize,
        IntPtr deviceInfoData);

    [DllImport("setupapi.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flags, IntPtr templateFile);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetProductString(SafeFileHandle device, [Out] StringBuilder buffer, int bufferLength);

    [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out PreparsedData preparsedData);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetCaps(PreparsedData preparsedData, out HidCaps capabilities);

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern uint RtlNtStatusToDosError(int status);
}
