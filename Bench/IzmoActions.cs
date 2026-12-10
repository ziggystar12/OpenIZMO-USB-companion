using System.Text.Json;

namespace Izmo.Bench;

internal readonly record struct IzmoStep(int AtMilliseconds, byte State);

internal sealed record IzmoAction(string Name, string Sound, IReadOnlyList<IzmoStep> Steps);

internal sealed class IzmoActions
{
    private IzmoActions(IzmoCharacter character, IzmoAction[] effects, IzmoAction[] hardwareTests,
        int[] idlePreviewMotionIndices)
    {
        Character = character;
        Effects = Array.AsReadOnly(effects);
        HardwareTests = Array.AsReadOnly(hardwareTests);

        // The original selected motion independently of sound. Give each clip
        // a different valid motion for a repeatable manual preview.
        var previews = new IzmoAction[idlePreviewMotionIndices.Length];
        for (int index = 0; index < previews.Length; index++)
        {
            int number = index + 1;
            previews[index] = effects[idlePreviewMotionIndices[index]] with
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

    internal static IzmoActions Load(IzmoCharacter character = IzmoCharacter.HelloKitty)
    {
        string id = character switch
        {
            IzmoCharacter.HelloKitty => "helloKitty",
            IzmoCharacter.Stewie => "stewie",
            _ => throw new ArgumentOutOfRangeException(nameof(character)),
        };

        using Stream definitions = typeof(IzmoActions).Assembly.GetManifestResourceStream("OpenIZMO.Profiles.json")
            ?? throw new InvalidDataException("The OpenIZMO motion profiles are missing.");
        using JsonDocument catalog = JsonDocument.Parse(definitions);
        JsonElement profile = catalog.RootElement.GetProperty("profiles").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == id);

        IzmoAction[] effects = profile.GetProperty("effects").EnumerateArray().Select(ReadAction).ToArray();
        IzmoAction[] hardwareTests = profile.GetProperty("hardwareTests").EnumerateArray().Select(ReadAction).ToArray();
        int[] idleIndices = profile.GetProperty("idlePreviewMotionIndices").EnumerateArray()
            .Select(index => index.GetInt32()).ToArray();
        if (effects.Length != 12 || idleIndices.Length == 0 || idleIndices.Any(index => index < 0 || index >= effects.Length))
            throw new InvalidDataException($"The OpenIZMO motion profile for '{id}' has invalid effect indices.");

        return new IzmoActions(character, effects, hardwareTests, idleIndices);
    }

    private static IzmoAction ReadAction(JsonElement action)
    {
        string name = action.GetProperty("name").GetString()
            ?? throw new InvalidDataException("An OpenIZMO effect is missing a name.");
        string sound = action.GetProperty("sound").GetString()
            ?? throw new InvalidDataException($"The OpenIZMO effect '{name}' is missing its sound identifier.");
        IzmoStep[] steps = action.GetProperty("steps").EnumerateArray()
            .Select(step => new IzmoStep(step.GetProperty("milliseconds").GetInt32(), step.GetProperty("state").GetByte()))
            .ToArray();
        if (steps.Length == 0 || steps[0].AtMilliseconds != 0 || steps[^1].State != 0xFF)
            throw new InvalidDataException($"The OpenIZMO effect '{name}' is missing its initial or idle step.");

        return new IzmoAction(name, sound, Array.AsReadOnly(steps));
    }
}
