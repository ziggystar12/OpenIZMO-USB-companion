using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Izmo.Bench;

internal static class IzmoTransport
{
    private const string PathPrefix = @"\\?\HID#VID_1130&PID_0202&MI_";
    private const string HidClassSuffix = "#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const int MainReportLength = 65;
    private const int IndicatorReportLength = 9;
    private const byte ReportId = 0;
    private const byte BlueWandState = 0xDF;
    private const int OutputReport = 1;
    private const int HidParserSuccess = 0x00110000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint Overlapped = 0x40000000;
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PulseDuration = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan WandFlashInterval = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan WandConnectionCheckInterval = TimeSpan.FromSeconds(2);
    private static int writeActive;

    internal static void Check(string path, int reportLength)
    {
        using PreparsedData descriptor = OpenDescriptor(path, reportLength);
        InitializeReport(descriptor, reportLength);
    }

    // DeviceIni in the original IZMO library sends this reset via MI_01.
    internal static byte[] CreateResetReport() => [0, 0x55, 0x53, 0x42, 0x43, 0, 0, 4, 0];

    internal static byte[] CreateWriteHeader() => [0, 0x55, 0x53, 0x42, 0x43, 0, 0x40, 2, 0];

    internal static byte[] CreateStateReport(byte state)
    {
        byte[] report = new byte[MainReportLength];
        ReadOnlySpan<byte> command = [0x18, 0x91, 0x68, 0x9A, 0xA5, 0, state, 0x60, 0xC0, 7];
        command.CopyTo(report.AsSpan(1));
        return report;
    }

    internal static Task PlayAsync(
        string controlPath, string dataPath, IReadOnlyList<IzmoStep> steps, CancellationToken cancellation)
    {
        if (steps.Count == 0 || steps[^1].State != byte.MaxValue)
            throw new ArgumentException("An IZMO action must end at the idle state.", nameof(steps));

        return WithStateWriterAsync(controlPath, dataPath, async send =>
        {
            var clock = Stopwatch.StartNew();
            foreach (IzmoStep step in steps)
            {
                TimeSpan remaining = TimeSpan.FromMilliseconds(step.AtMilliseconds) - clock.Elapsed;
                if (remaining > TimeSpan.Zero)
                    await Task.Delay(remaining, cancellation).ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                await send(step.State).ConfigureAwait(false);
            }
        });
    }

    internal static Task HoldWandAsync(string controlPath, string dataPath, bool flash, CancellationToken cancellation) =>
        WithStateWriterAsync(controlPath, dataPath, async send =>
        {
            cancellation.ThrowIfCancellationRequested();
            await send(BlueWandState).ConfigureAwait(false);
            if (flash)
            {
                byte state = BlueWandState;
                while (true)
                {
                    await Task.Delay(WandFlashInterval, cancellation).ConfigureAwait(false);
                    cancellation.ThrowIfCancellationRequested();
                    state = state == BlueWandState ? byte.MaxValue : BlueWandState;
                    await send(state).ConfigureAwait(false);
                }
            }

            // A latched light needs no refresh writes. Check that both routes are still present.
            while (true)
            {
                await Task.Delay(WandConnectionCheckInterval, cancellation).ConfigureAwait(false);
                Check(controlPath, IndicatorReportLength);
                Check(dataPath, MainReportLength);
            }
        });

    private static Task WithStateWriterAsync(string controlPath, string dataPath, Func<Func<byte, Task>, Task> run) =>
        WithWriterAsync(async () =>
        {
            Check(controlPath, IndicatorReportLength);
            Check(dataPath, MainReportLength);
            using SafeFileHandle controlHandle = Open(controlPath, GenericWrite, Overlapped);
            using SafeFileHandle dataHandle = Open(dataPath, GenericWrite, Overlapped);
            using var control = new FileStream(controlHandle, FileAccess.Write, bufferSize: 1, isAsync: true);
            using var data = new FileStream(dataHandle, FileAccess.Write, bufferSize: 1, isAsync: true);
            byte[] reset = CreateResetReport();
            byte[] header = CreateWriteHeader();
            bool needsIdle = false;

            async Task SendStateAsync(byte state)
            {
                // The original application calls DeviceIni before each WriteBuffer.
                await WriteAsync(control, reset, "IZMO reset report").ConfigureAwait(false);
                await WriteAsync(control, header, "IZMO write header").ConfigureAwait(false);
                await WriteAsync(data, CreateStateReport(state), "IZMO motion report").ConfigureAwait(false);
            }

            try
            {
                await run(async state =>
                {
                    needsIdle = true;
                    await SendStateAsync(state).ConfigureAwait(false);
                    needsIdle = state != byte.MaxValue;
                }).ConfigureAwait(false);
            }
            finally
            {
                if (needsIdle)
                    await SendStateAsync(byte.MaxValue).ConfigureAwait(false);
            }
        });

    internal static Task SendAsync(string path, byte[] report, bool clearAfterPulse)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Length != ExpectedLength(path))
            throw new ArgumentException("Use the interface's full output report length.", nameof(report));

        // Preserve the validated bytes even if the caller edits its buffer.
        byte[] output = (byte[])report.Clone();
        if (output[0] != ReportId)
            throw new ArgumentException("The output report ID must be zero.", nameof(report));

        return WithWriterAsync(async () =>
        {
            using PreparsedData descriptor = OpenDescriptor(path, output.Length);
            using SafeFileHandle handle = Open(path, GenericWrite, Overlapped);
            using var stream = new FileStream(handle, FileAccess.Write, bufferSize: 1, isAsync: true);
            if (clearAfterPulse)
            {
                byte[] clearReport = InitializeReport(descriptor, output.Length);
                await PulseAsync(stream, output, clearReport).ConfigureAwait(false);
            }
            else
            {
                await WriteAsync(stream, output, "IZMO output report").ConfigureAwait(false);
            }
        });
    }

    private static Task WithWriterAsync(Func<Task> send) => Task.Run(async () =>
    {
        if (Interlocked.CompareExchange(ref writeActive, 1, 0) != 0)
            throw new InvalidOperationException("An IZMO output transfer is already in progress.");

        try
        {
            await send().ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref writeActive, 0);
        }
    });

    private static async Task PulseAsync(FileStream stream, byte[] report, byte[] clear)
    {
        try
        {
            await WriteAsync(stream, report, "IZMO output report").ConfigureAwait(false);
            await Task.Delay(PulseDuration).ConfigureAwait(false);
        }
        catch (Exception sendError) when (sendError is IOException or TimeoutException)
        {
            // A timed-out host write may already have reached the device.
            try
            {
                await WriteAsync(stream, clear, "IZMO pulse clear report").ConfigureAwait(false);
            }
            catch (Exception clearError) when (clearError is IOException or TimeoutException)
            {
                throw new IOException($"{sendError.Message} {clearError.Message}",
                    new AggregateException(sendError, clearError));
            }

            throw;
        }

        await WriteAsync(stream, clear, "IZMO pulse clear report").ConfigureAwait(false);
    }

    private static async Task WriteAsync(FileStream stream, byte[] report, string label)
    {
        using var timeout = new CancellationTokenSource(WriteTimeout);
        try
        {
            await stream.WriteAsync(report.AsMemory(), timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"Windows timed out sending the {label}.");
        }
        catch (IOException ex)
        {
            throw new IOException($"Windows could not send the {label}. {ex.Message}", ex);
        }
    }

    private static int ExpectedLength(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(HidClassSuffix, StringComparison.OrdinalIgnoreCase))
        {
            ReadOnlySpan<char> interfacePath = path.AsSpan(PathPrefix.Length);
            if (interfacePath.StartsWith("00#", StringComparison.Ordinal))
                return MainReportLength;
            if (interfacePath.StartsWith("01#", StringComparison.Ordinal))
                return IndicatorReportLength;
        }

        throw new ArgumentException("Select an exact Tenx 1130:0202 HID interface path for MI_00 or MI_01.", nameof(path));
    }

    private static PreparsedData OpenDescriptor(string path, int reportLength)
    {
        int expectedLength = ExpectedLength(path);
        if (reportLength != expectedLength)
            throw new ArgumentException($"This interface requires a {expectedLength}-byte output report.", nameof(reportLength));

        using SafeFileHandle metadata = Open(path, access: 0, flags: 0);
        var attributes = new HidAttributes { Size = (uint)Marshal.SizeOf<HidAttributes>() };
        if (!HidD_GetAttributes(metadata, ref attributes))
            throw NativeError("Reading the HID device identity");
        if (attributes.VendorId != 0x1130 || attributes.ProductId != 0x0202)
            throw new IOException("The Windows HID device no longer matches Tenx 1130:0202.");

        if (!HidD_GetPreparsedData(metadata, out PreparsedData descriptor))
        {
            Win32Exception error = NativeError("Reading the HID report descriptor");
            descriptor?.Dispose();
            throw error;
        }

        try
        {
            ParserCheck(HidP_GetCaps(descriptor, out HidCapabilities capabilities), "Reading HID report sizes");
            if (capabilities.OutputReportByteLength != expectedLength)
                throw new IOException($"The device descriptor reports {capabilities.OutputReportByteLength} output bytes. Expected {expectedLength}.");

            return descriptor;
        }
        catch
        {
            descriptor.Dispose();
            throw;
        }
    }

    private static byte[] InitializeReport(PreparsedData descriptor, int length)
    {
        var output = new byte[length];
        ParserCheck(HidP_InitializeReportForID(OutputReport, ReportId, descriptor, output, (uint)output.Length),
            "Initializing output report ID zero");
        return output;
    }

    private static SafeFileHandle Open(string path, uint access, uint flags)
    {
        SafeFileHandle handle = CreateFileW(path, access, FileShareReadWrite, IntPtr.Zero,
            OpenExisting, flags, IntPtr.Zero);
        if (!handle.IsInvalid)
            return handle;

        Win32Exception error = NativeError(access == 0 ? "Opening HID metadata" : "Opening the IZMO for output");
        handle.Dispose();
        throw error;
    }

    private static Win32Exception NativeError(string operation)
    {
        int code = Marshal.GetLastPInvokeError();
        return new Win32Exception(code, $"{operation} failed. {new Win32Exception(code).Message}");
    }

    private static void ParserCheck(int status, string operation)
    {
        if (status != HidParserSuccess)
            throw new IOException($"{operation} failed with HID status 0x{status:X8}.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidAttributes
    {
        internal uint Size;
        internal ushort VendorId;
        internal ushort ProductId;
        internal ushort VersionNumber;
    }

    // HIDP_CAPS is 64 bytes. We only need the output length from its prefix.
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct HidCapabilities
    {
        internal ushort Usage;
        internal ushort UsagePage;
        internal ushort InputReportByteLength;
        internal ushort OutputReportByteLength;
    }

    private sealed class PreparsedData : SafeHandleZeroOrMinusOneIsInvalid
    {
        public PreparsedData() : base(true) { }

        protected override bool ReleaseHandle() => HidD_FreePreparsedData(handle);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flags, IntPtr templateFile);

    [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref HidAttributes attributes);

    [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out PreparsedData descriptor);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr descriptor);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetCaps(PreparsedData descriptor, out HidCapabilities capabilities);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_InitializeReportForID(int reportType, byte reportId, PreparsedData descriptor,
        [Out] byte[] report, uint reportLength);

}
