namespace Izmo.Bench;

internal readonly record struct IzmoStep(int AtMilliseconds, byte State);

internal sealed record IzmoAction(string Name, string Sound, IReadOnlyList<IzmoStep> Steps);

internal sealed class IzmoActions
{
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

    internal static IzmoActions Load(IzmoCharacter character = IzmoCharacter.HelloKitty) => character switch
    {
        IzmoCharacter.HelloKitty => CreateHelloKitty(),
        IzmoCharacter.Stewie => CreateStewie(),
        _ => throw new ArgumentOutOfRangeException(nameof(character)),
    };

    // Each step lists an elapsed time in milliseconds and the output state byte.
    private static IzmoActions CreateHelloKitty() => new(IzmoCharacter.HelloKitty,
        [
            Effect("Space", "space.wav",
                new(0, 0xDA), new(2500, 0xFF)),
            Effect("Introduction", "start.wav",
                new(0, 0xCA), new(50, 0xDA), new(100, 0xCA), new(150, 0xDA),
                new(200, 0xEA), new(250, 0xFA), new(300, 0xEA), new(350, 0xFA),
                new(400, 0xCA), new(500, 0xDA), new(600, 0xEA), new(700, 0xFA),
                new(800, 0xCA), new(1000, 0xFA), new(1200, 0xDA), new(1300, 0xCA),
                new(1400, 0xEA), new(1600, 0xFF)),
            Effect("Exit", "end.wav",
                new(0, 0xCA), new(50, 0xDA), new(100, 0xCA), new(150, 0xDA),
                new(200, 0xCA), new(250, 0xDA), new(300, 0xCA), new(350, 0xDA),
                new(400, 0xCA), new(500, 0xDA), new(600, 0xCA), new(700, 0xDA),
                new(800, 0xCA), new(1000, 0xDA), new(1200, 0xDA), new(1300, 0xCA),
                new(1400, 0xCA), new(1600, 0xFF)),
            Effect("Enter", "return.wav",
                new(0, 0xFA), new(400, 0xDA), new(800, 0xDA), new(1200, 0xDA),
                new(1600, 0xDA), new(2000, 0xDA), new(2400, 0xFF)),
            Effect("Shift", "shift.wav",
                new(0, 0xEF), new(100, 0xFF), new(200, 0xEF), new(300, 0xFF),
                new(400, 0xEF), new(500, 0xFF), new(600, 0xEF), new(700, 0xFF),
                new(800, 0xEF), new(900, 0xFF)),
            Effect("Ctrl", "control.wav",
                new(0, 0xFF), new(200, 0xCA), new(400, 0xDA), new(600, 0xCA),
                new(800, 0xFF), new(1000, 0xEF), new(1200, 0xFF), new(1400, 0xCA),
                new(1600, 0xDA), new(1800, 0xCA), new(2000, 0xFF), new(2200, 0xEF),
                new(2400, 0xFF), new(2600, 0xDA), new(3200, 0xFF), new(3600, 0xFF),
                new(3800, 0xDA), new(4400, 0xFF)),
            Effect("Caps Lock", "cap.wav",
                new(0, 0xFA), new(200, 0xDA), new(300, 0xEA), new(400, 0xDA),
                new(600, 0xEA), new(800, 0xDA), new(1000, 0xCA), new(1200, 0xDA),
                new(1400, 0xCF), new(1600, 0xFF), new(1800, 0xEF), new(2000, 0xFF),
                new(2100, 0xFF), new(2200, 0xCA), new(2400, 0xDA), new(2600, 0xDA),
                new(3100, 0xFF)),
            Effect("1", "1.wav",
                new(0, 0xDA), new(1000, 0xFF)),
            Effect("2", "1.wav",
                new(0, 0xDA), new(1000, 0xFF), new(2000, 0xDA), new(3000, 0xFF)),
            Effect("3", "1.wav",
                new(0, 0xDA), new(500, 0xFF), new(1000, 0xDA), new(1500, 0xFF),
                new(2000, 0xDA), new(2500, 0xFF)),
            Effect("0", "delete.wav",
                new(0, 0xFF), new(400, 0xFF), new(800, 0xFF), new(1200, 0xFF),
                new(1600, 0xFF), new(2000, 0xFF), new(2400, 0xFF)),
            Effect("F9", "f9.wav",
                new(0, 0xCA), new(200, 0xDA), new(400, 0xCA), new(600, 0xDA),
                new(800, 0xCA), new(1100, 0xFF)),
        ],
        [
            Effect("Output 1", string.Empty,
                new(0, 0xDF), new(200, 0xFF), new(400, 0xDF), new(600, 0xFF),
                new(800, 0xDF), new(1000, 0xFF)),
            Effect("Output 2", string.Empty,
                new(0, 0xFA), new(200, 0xFF), new(400, 0xFA), new(600, 0xFF),
                new(800, 0xFA), new(1000, 0xFF)),
            Effect("Output 3", string.Empty,
                new(0, 0xEF), new(200, 0xFF), new(400, 0xEF), new(600, 0xFF),
                new(800, 0xEF), new(1000, 0xFF)),
        ]);

    private static IzmoActions CreateStewie() => new(IzmoCharacter.Stewie,
        [
            Effect("Space", "laserb.wav",
                new(0, 0xDA), new(100, 0xFF)),
            Effect("Introduction", "start.wav",
                new(0, 0xFF), new(1000, 0xEA), new(1100, 0xCA), new(1400, 0xEA),
                new(1500, 0xCA), new(1700, 0xEF), new(2800, 0xFF), new(3000, 0xEF),
                new(3700, 0xFF), new(4300, 0xFA), new(4700, 0xDA), new(4900, 0xFA),
                new(5100, 0xDA), new(5300, 0xFF)),
            Effect("Exit", "end.wav",
                new(0, 0xCA), new(100, 0xEA), new(200, 0xCA), new(300, 0xEA),
                new(400, 0xCA), new(500, 0xEA), new(600, 0xCA), new(700, 0xEA),
                new(800, 0xCF), new(900, 0xEF), new(1700, 0xEA), new(1800, 0xEA),
                new(1900, 0xCA), new(2000, 0xEA), new(2100, 0xCA), new(2200, 0xEA),
                new(2300, 0xCA), new(2400, 0xEA), new(2500, 0xCA), new(2600, 0xFF)),
            Effect("Enter", "return.wav",
                new(0, 0xEF), new(550, 0xFF)),
            Effect("Shift", "shift.wav",
                new(0, 0xCA), new(200, 0xEF), new(400, 0xCA), new(600, 0xEF),
                new(800, 0xCA), new(1000, 0xFF)),
            Effect("Ctrl", "tab.wav",
                new(0, 0xFF), new(150, 0xDA), new(250, 0xFF), new(300, 0xDA),
                new(400, 0xFF), new(450, 0xDA), new(550, 0xFF)),
            Effect("Caps Lock", "caps.wav",
                new(0, 0xEA), new(100, 0xEF), new(200, 0xEA), new(300, 0xEF),
                new(400, 0xEA), new(500, 0xEF), new(600, 0xEA), new(700, 0xEF),
                new(800, 0xEA), new(900, 0xEF), new(1000, 0xFF)),
            Effect("1", "1.wav",
                new(0, 0xDA), new(200, 0xFF)),
            Effect("2", "2.wav",
                new(0, 0xDA), new(100, 0xFF), new(300, 0xDA), new(400, 0xFF)),
            Effect("3", "3.wav",
                new(0, 0xDA), new(100, 0xFF), new(200, 0xDA), new(300, 0xFF),
                new(400, 0xDA), new(500, 0xFF)),
            Effect("0", "delete.wav",
                new(0, 0xDA), new(100, 0xFF), new(200, 0xDA), new(300, 0xFF),
                new(400, 0xDA), new(500, 0xFF)),
            Effect("F9", "f9.wav",
                new(0, 0xCA), new(200, 0xFF)),
        ],
        []);

    private static IzmoAction Effect(string name, string sound, params IzmoStep[] steps) =>
        new(name, sound, Array.AsReadOnly(steps));
}
