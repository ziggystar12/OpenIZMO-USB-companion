using System.ComponentModel;

namespace Izmo.Bench;

internal static class IzmoPairing
{
    internal static IReadOnlyList<HidInterface> Inspect() => IzmoHid.Inspect();

    internal static (string Control, string Data)? FindCandidate(IReadOnlyList<HidInterface> connected)
    {
        ArgumentNullException.ThrowIfNull(connected);
        if (MatchDescriptors(connected) is not { } candidate ||
            candidate.Control.WriteOpenError != 0 || candidate.Data.WriteOpenError != 0)
        {
            return null;
        }

        return (candidate.Control.DevicePath, candidate.Data.DevicePath);
    }

    internal static (string Control, string Data) Match(
        IReadOnlyList<HidInterface> before, IReadOnlyList<HidInterface> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var previous = before.Select(device => device.DevicePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HidInterface[] added = after.Where(device => !previous.Contains(device.DevicePath)).ToArray();
        if (added.Length == 0)
            throw new InvalidOperationException("Windows did not detect any newly connected IZMO interfaces.");

        if (added.Length != 2)
        {
            throw new InvalidOperationException(
                "Windows did not detect exactly two distinct new interfaces. Reconnect only the IZMO and try again.");
        }

        if (MatchDescriptors(added) is not { } pair)
            throw new InvalidOperationException("The new USB interfaces do not match the IZMO control and data descriptors.");

        CheckWriteAccess(pair.Control);
        CheckWriteAccess(pair.Data);
        return (pair.Control.DevicePath, pair.Data.DevicePath);
    }

    private static (HidInterface Control, HidInterface Data)? MatchDescriptors(IReadOnlyList<HidInterface> devices)
    {
        if (devices.Count != 2 ||
            string.Equals(devices[0].DevicePath, devices[1].DevicePath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var (control, data) = devices[0].InterfaceNumber == 1 ? (devices[0], devices[1]) : (devices[1], devices[0]);
        if (control is not { InterfaceNumber: 1, Metadata: { UsagePage: 1, Usage: 3, OutputReportLength: 9 } } ||
            data is not { InterfaceNumber: 0, Metadata: { UsagePage: 1, Usage: 0, OutputReportLength: 65 } })
        {
            return null;
        }

        return (control, data);
    }

    private static void CheckWriteAccess(HidInterface device)
    {
        int error = device.WriteOpenError;
        if (error != 0)
        {
            throw new Win32Exception(error,
                $"Windows could not open IZMO interface MI_{device.InterfaceNumber:X2} for writing. {new Win32Exception(error).Message}");
        }
    }
}
