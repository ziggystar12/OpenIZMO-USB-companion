using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Izmo.Bench;

internal readonly record struct IzmoStep(int AtMilliseconds, byte State);

internal sealed record IzmoAction(string Name, string Sound, IReadOnlyList<IzmoStep> Steps);

internal sealed class IzmoActions
{
    private const int MaximumPatternLength = 512;
    private static readonly int[] IdlePreviewMotionIndices = [7, 4, 5, 11, 0, 3, 6, 9];

    private IzmoActions(IzmoCharacter character, IzmoAction[] effects, IzmoAction[] hardwareTests)
    {
        Character = character;
        Effects = Array.AsReadOnly(effects);
        HardwareTests = Array.AsReadOnly(hardwareTests);

        // The original selected motion independently of sound. Give each clip
        // a different valid motion for a repeatable manual preview.
        int clipCount = character == IzmoCharacter.Stewie ? 8 : 4;
        var previews = new IzmoAction[clipCount];
        for (int index = 0; index < previews.Length; index++)
        {
            int number = index + 1;
            previews[index] = effects[IdlePreviewMotionIndices[index]] with
            {
                Name = $"Idle clip {number}",
                Sound = $"random{number}.wav",
            };
        }
        IdlePreviewEffects = Array.AsReadOnly(previews);
        Typing = IdlePreviewEffects[0] with { Name = "Typing" };
    }

    internal IzmoCharacter Character { get; }
    // Both original dispatch tables use the same indices for these effects.
    internal IReadOnlyList<IzmoAction> Effects { get; }
    internal IReadOnlyList<IzmoAction> IdlePreviewEffects { get; }
    internal IReadOnlyList<IzmoAction> HardwareTests { get; }
    internal IzmoAction Introduction => Effects[1];
    internal IzmoAction Exit => Effects[2];
    internal IzmoAction Space => Effects[0];
    internal IzmoAction Enter => Effects[3];
    internal IzmoAction Typing { get; }

    internal IzmoAction ForKey(int virtualKey) => virtualKey switch
    {
        0x20 => Space,
        0x0D => Enter,
        0x10 or 0xA0 or 0xA1 => Effects[4], // Shift, left Shift, right Shift
        0x11 or 0xA2 or 0xA3 => Effects[5], // Ctrl, left Ctrl, right Ctrl
        0x14 => Effects[6], // Caps Lock
        0x31 or 0x61 => Effects[7],
        0x32 or 0x62 => Effects[8],
        0x33 or 0x63 => Effects[9],
        0x30 or 0x60 => Effects[10],
        0x2E or 0x6E when Character == IzmoCharacter.Stewie => Effects[10], // Delete, numpad decimal
        0x78 => Effects[11], // F9
        _ => Typing, // The modern companion also reacts to ordinary typing.
    };

    internal IzmoAction CreateIdleEffect(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        IzmoAction motion = Effects[random.Next(Effects.Count)];
        IzmoAction clip = IdlePreviewEffects[random.Next(IdlePreviewEffects.Count)];
        return motion with { Name = clip.Name, Sound = clip.Sound };
    }

    internal static IzmoActions Load(string archivePath, IzmoCharacter character = IzmoCharacter.HelloKitty)
    {
        (string executableName, int executableLength, string executableHash) = character switch
        {
            IzmoCharacter.HelloKitty => ("Hello Kitty.exe", 1_001_624,
                "AF4308D1BCDE5AB27EB2AB5EA571E34062DA05360D07B78C60A8CFC9D28756BF"),
            IzmoCharacter.Stewie => ("Family Guy IZMO.exe", 909_824,
                "03BA6A35C4AE2771C9B703335AFAA940160CEC2CB68B6481581AD3BBF96CA389"),
            _ => throw new ArgumentOutOfRangeException(nameof(character)),
        };

        using ZipArchive archive = ZipFile.OpenRead(archivePath);
        ZipArchiveEntry[] entries = archive.Entries
            .Where(entry => string.Equals(entry.FullName, executableName, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        if (entries.Length != 1 || entries[0].Length != executableLength)
            throw new InvalidDataException($"The ZIP must contain the original {executableName}.");

        byte[] image = new byte[executableLength];
        using (Stream input = entries[0].Open())
        {
            input.ReadExactly(image);
            if (input.ReadByte() != -1)
                throw new InvalidDataException($"{executableName} exceeds its ZIP entry size.");
        }

        if (!string.Equals(Convert.ToHexString(SHA256.HashData(image)), executableHash, StringComparison.Ordinal))
            throw new InvalidDataException($"{executableName} does not match the original movement data.");

        return character == IzmoCharacter.Stewie ? ReadStewie(image) : ReadHelloKitty(image);
    }

    private static IzmoActions ReadHelloKitty(byte[] image)
    {
        // Original dispatch at 0x404575 pairs embedded pattern indices with WAV
        // names. These raw file offsets apply to the verified executable above.
        IzmoAction[] effects =
        [
            ReadAction(image, 0xCCECD, "Space", "space.wav"),
            ReadAction(image, 0xCCD89, "Introduction", "start.wav"),
            ReadAction(image, 0xCCE2B, "Exit", "end.wav"),
            ReadAction(image, 0xCCEDF, "Enter", "return.wav"),
            ReadAction(image, 0xCCF1E, "Shift", "shift.wav"),
            ReadAction(image, 0xCCF78, "Ctrl", "control.wav"),
            ReadAction(image, 0xCD01A, "Caps Lock", "cap.wav"),
            ReadAction(image, 0xCD0B3, "1", "1.wav"),
            ReadAction(image, 0xCD0C5, "2", "1.wav"),
            ReadAction(image, 0xCD0E9, "3", "1.wav"),
            ReadAction(image, 0xCD11F, "0", "delete.wav"),
            ReadAction(image, 0xCD15E, "F9", "f9.wav"),
        ];
        IzmoAction introduction = effects[1];
        if (introduction.Steps.Count != 18 ||
            introduction.Steps[0] != new IzmoStep(0, 0xCA) ||
            introduction.Steps[1] != new IzmoStep(50, 0xDA) ||
            introduction.Steps[^1] != new IzmoStep(1600, 0xFF))
        {
            throw new InvalidDataException("The original Hello Kitty introduction pattern is invalid.");
        }

        // Embedded single-channel patterns 13 through 15 have no sound pairing.
        return new IzmoActions(IzmoCharacter.HelloKitty, effects,
        [
            ReadAction(image, 0xCD194, "Output 1", string.Empty),
            ReadAction(image, 0xCD1CA, "Output 2", string.Empty),
            ReadAction(image, 0xCD200, "Output 3", string.Empty),
        ]);
    }

    private static IzmoActions ReadStewie(byte[] image)
    {
        // Stewie dispatch at 0x4042DB. In the original timer, Ctrl selects
        // tab.wav, and Delete and numpad Decimal share the 0 key's effect.
        IzmoAction[] effects =
        [
            ReadAction(image, 0xB81CE, "Space", "laserb.wav"),
            ReadAction(image, 0xB809A, "Introduction", "start.wav"),
            ReadAction(image, 0xB8119, "Exit", "end.wav"),
            ReadAction(image, 0xB81E1, "Enter", "return.wav"),
            ReadAction(image, 0xB81F4, "Shift", "shift.wav"),
            ReadAction(image, 0xB822B, "Ctrl", "tab.wav"),
            ReadAction(image, 0xB826B, "Caps Lock", "caps.wav"),
            ReadAction(image, 0xB82CF, "1", "1.wav"),
            ReadAction(image, 0xB82E2, "2", "2.wav"),
            ReadAction(image, 0xB8307, "3", "3.wav"),
            ReadAction(image, 0xB833E, "0", "delete.wav"),
            ReadAction(image, 0xB8375, "F9", "f9.wav"),
        ];
        IzmoAction introduction = effects[1];
        if (introduction.Steps.Count != 14 ||
            introduction.Steps[0] != new IzmoStep(0, 0xFF) ||
            introduction.Steps[1] != new IzmoStep(1000, 0xEA) ||
            introduction.Steps[^1] != new IzmoStep(5300, 0xFF))
        {
            throw new InvalidDataException("The original Stewie introduction pattern is invalid.");
        }

        return new IzmoActions(IzmoCharacter.Stewie, effects, []);
    }

    private static IzmoAction ReadAction(byte[] image, int offset, string name, string sound)
    {
        if (offset < 0 || offset >= image.Length)
            throw new InvalidDataException($"The original {name} pattern is outside the executable.");

        ReadOnlySpan<byte> data = image.AsSpan(offset, Math.Min(MaximumPatternLength, image.Length - offset));
        int end = data.IndexOf((byte)0);
        if (end < 1)
            throw new InvalidDataException($"The original {name} pattern has no complete text record.");

        // Stewie's original records include a final comma after the last step.
        ReadOnlySpan<byte> pattern = data[..end];
        if (pattern[^1] == ',')
            pattern = pattern[..^1];

        var steps = new List<IzmoStep>();
        int previousTime = -1;
        foreach (string entry in Encoding.ASCII.GetString(pattern).Split(','))
        {
            int space = entry.IndexOf(' ');
            if (space < 1 || entry.Length - space != 4 ||
                !decimal.TryParse(entry.AsSpan(0, space), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal seconds) ||
                seconds < 0 || seconds > 10)
            {
                throw new InvalidDataException($"The original {name} pattern contains an invalid step.");
            }

            decimal milliseconds = seconds * 1000;
            ReadOnlySpan<char> channels = entry.AsSpan(space + 1);
            if (milliseconds % 50 != 0 || milliseconds <= previousTime || channels.IndexOfAnyExcept('0', '1') >= 0)
                throw new InvalidDataException($"The original {name} pattern contains an invalid time or channel state.");

            // The original player starts at FF and clears the channel masks for 0.
            byte state = (byte)(0xCA |
                (channels[0] == '1' ? 0x10 : 0) |
                (channels[1] == '1' ? 0x05 : 0) |
                (channels[2] == '1' ? 0x20 : 0));
            previousTime = (int)milliseconds;
            steps.Add(new IzmoStep(previousTime, state));
        }

        if (steps.Count < 2 || steps[0].AtMilliseconds != 0 || steps[^1].State != 0xFF)
            throw new InvalidDataException($"The original {name} pattern lacks a start or a final idle state.");

        return new IzmoAction(name, sound, steps.AsReadOnly());
    }
}
