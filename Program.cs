using System.ComponentModel;

namespace Izmo;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--help"])
        {
            Console.WriteLine("IzmoDiagnostics [--help]");
            Console.WriteLine("Inspect connected Tenx 1130:0202 HID interfaces without sending commands.");
            return 0;
        }

        if (args.Length != 0)
        {
            Console.Error.WriteLine("Unknown arguments. Run IzmoDiagnostics --help for usage.");
            return 2;
        }

        try
        {
            return Inspect();
        }
        catch (Win32Exception error)
        {
            Console.Error.WriteLine($"HID inspection failed (Windows error {error.NativeErrorCode}): {error.Message}");
            return 1;
        }
    }

    private static int Inspect()
    {
        IReadOnlyList<HidInterface> interfaces = IzmoHid.Inspect();
        if (interfaces.Count == 0)
        {
            Console.WriteLine("No connected Tenx 1130:0202 HID interfaces found.");
            return 3;
        }

        Console.WriteLine("Tenx 1130:0202 HID interfaces (USB ID shared by multiple products)");
        foreach (HidInterface device in interfaces)
        {
            Console.WriteLine($"  MI_{device.InterfaceNumber:X2}");
            if (device.Metadata is HidMetadata metadata)
            {
                Console.WriteLine($"    {metadata.Product}  usage {metadata.UsagePage:X4}:{metadata.Usage:X4}");
                Console.WriteLine($"    Report lengths  input {metadata.InputReportLength}, output {metadata.OutputReportLength}, feature {metadata.FeatureReportLength}");
            }
            else if (device.MetadataError is Win32Exception metadataError)
            {
                Console.WriteLine($"    Metadata unavailable (Windows error {metadataError.NativeErrorCode}): {metadataError.Message}");
            }

            if (device.WriteOpenError == 0)
            {
                Console.WriteLine("    Write handle opened and closed. No reports sent.");
            }
            else
            {
                var error = new Win32Exception(device.WriteOpenError);
                Console.WriteLine($"    Write handle unavailable (Windows error {error.NativeErrorCode}): {error.Message}");
            }
        }

        return interfaces.All(device => device.WriteOpenError != 0) ? 1 : 0;
    }
}
