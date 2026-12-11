namespace Izmo.Bench;

internal enum IzmoCharacter
{
    HelloKitty,
    Stewie,
}

internal sealed class IzmoProfile : IDisposable
{
    private IzmoProfile(IzmoCharacter character, IzmoActions actions, IzmoSounds sounds, IzmoTypingSounds typingSounds, bool usesCustomSounds,
        Icon programIcon, Icon trayIcon, IReadOnlyList<string> warnings)
    {
        Character = character;
        Actions = actions;
        Sounds = sounds;
        TypingSounds = typingSounds;
        UsesCustomSounds = usesCustomSounds;
        ProgramIcon = programIcon;
        TrayIcon = trayIcon;
        Warnings = warnings;
    }

    internal IzmoCharacter Character { get; }
    internal IzmoActions Actions { get; }
    internal IzmoSounds Sounds { get; }
    internal IzmoTypingSounds TypingSounds { get; }
    internal bool UsesCustomSounds { get; }
    internal Icon ProgramIcon { get; }
    internal Icon TrayIcon { get; }
    internal IReadOnlyList<string> Warnings { get; }

    internal string Name => NameOf(Character);

    internal static string NameOf(IzmoCharacter character) => character switch
    {
        IzmoCharacter.HelloKitty => "Hello Kitty",
        IzmoCharacter.Stewie => "Stewie",
        _ => throw new ArgumentOutOfRangeException(nameof(character)),
    };

    internal static IzmoProfile Load(ToyBinding toy, IzmoCharacter character)
    {
        IzmoActions actions = IzmoActions.Load(character);
        var warnings = new List<string>();
        IzmoSounds? sounds = null;
        var assets = toy.AssetsFor(character);
        if (assets.Sound is not null)
        {
            try { sounds = IzmoSounds.Load(assets.Sound); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add($"Optional audio unavailable. {error.Message}");
            }
        }

        bool usesCustomSounds = sounds is not null;
        sounds ??= IzmoSounds.LoadBuiltIn();
        IzmoTypingSounds? typingSounds = null;
        try
        {
            using IzmoSounds? fallback = usesCustomSounds ? IzmoSounds.LoadBuiltIn() : null;
            IzmoSounds builtIn = fallback ?? sounds;
            typingSounds = new IzmoTypingSounds(
                sounds.TypingWave("key.wav", builtIn, "key.wav"),
                sounds.TypingWave(actions.Space.Sound, builtIn, "space.wav"),
                sounds.TypingWave(actions.Enter.Sound, builtIn, "return.wav"));

            (Icon Program, Icon Tray) icons;
            try { icons = IzmoIcons.Load(character, assets.ProgramIcon, assets.TrayIcon); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add($"Optional icons unavailable. {error.Message}");
                icons = IzmoIcons.Load(character, null, null);
            }

            return new IzmoProfile(character, actions, sounds, typingSounds, usesCustomSounds, icons.Program, icons.Tray, warnings);
        }
        catch
        {
            typingSounds?.Dispose();
            sounds.Dispose();
            throw;
        }
    }

    internal string? SoundFor(IzmoAction action)
    {
        if (action.Sound.Length == 0) return null;
        if (Sounds.Contains(action.Sound)) return action.Sound;
        if (action == Actions.Space && Sounds.Contains("space.wav")) return "space.wav";
        string name = action.Sound switch
        {
            "start.wav" => "start.wav",
            "end.wav" => "end.wav",
            _ when action.Sound.StartsWith("random", StringComparison.OrdinalIgnoreCase) => "idle.wav",
            _ => "key.wav",
        };
        return Sounds.Contains(name) ? name : null;
    }

    public void Dispose()
    {
        TypingSounds.Dispose();
        Sounds.Dispose();
        ProgramIcon.Dispose();
        TrayIcon.Dispose();
    }
}
