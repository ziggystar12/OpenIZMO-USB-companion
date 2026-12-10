using System.Globalization;
using System.Text.RegularExpressions;

namespace Izmo.Bench;

internal static class HexReport
{
    internal static byte[] Parse(string text, int reportLength)
    {
        if (reportLength is not (9 or 65))
        {
            throw new FormatException("The report length must be 9 or 65 bytes.");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException("Enter hexadecimal report bytes.");
        }

        string[] tokens = Regex.Split(text.Trim(), @"\s*[,-]\s*|\s+");
        bool contiguous = tokens.Length == 1;
        int byteCount = tokens.Length;
        if (contiguous)
        {
            if (tokens[0].Length % 2 != 0)
            {
                throw new FormatException("Each byte needs two hexadecimal digits.");
            }

            byteCount = tokens[0].Length / 2;
        }

        int reportIdOffset = reportLength - byteCount;
        if (reportIdOffset is not (0 or 1))
        {
            throw new FormatException($"Enter {reportLength - 1} payload bytes or {reportLength} bytes including the report ID.");
        }

        var report = new byte[reportLength];
        if (contiguous)
        {
            Convert.FromHexString(tokens[0]).CopyTo(report, reportIdOffset);
        }
        else
        {
            for (int index = 0; index < tokens.Length; index++)
            {
                ReadOnlySpan<char> digits = tokens[index].AsSpan();
                if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    digits = digits[2..];
                }

                if (digits.Length != 2 || !char.IsAsciiHexDigit(digits[0]) || !char.IsAsciiHexDigit(digits[1]))
                {
                    throw new FormatException($"Byte {index + 1} needs two hexadecimal digits.");
                }

                report[index + reportIdOffset] = byte.Parse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            }
        }

        if (report[0] != 0)
        {
            throw new FormatException("A complete report must start with report ID 00.");
        }

        return report;
    }
}
