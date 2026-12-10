namespace Izmo.Bench;

internal enum IzmoCharacter
{
    HelloKitty,
    Stewie,
}

internal sealed class IzmoProfile : IDisposable
{
    private IzmoProfile(IzmoCharacter character, IzmoActions actions, IzmoSounds sounds, Icon programIcon, Icon trayIcon)
    {
        Character = character;
        Actions = actions;
        Sounds = sounds;
        ProgramIcon = programIcon;
        TrayIcon = trayIcon;
    }

    internal IzmoCharacter Character { get; }
    internal IzmoActions Actions { get; }
    internal IzmoSounds Sounds { get; }
    internal Icon ProgramIcon { get; }
    internal Icon TrayIcon { get; }

    internal string Name => NameOf(Character);

    internal static string NameOf(IzmoCharacter character) => character switch
    {
        IzmoCharacter.HelloKitty => "Hello Kitty",
        IzmoCharacter.Stewie => "Stewie",
        _ => throw new ArgumentOutOfRangeException(nameof(character)),
    };

    internal static IzmoProfile Load(ToyBinding toy, IzmoCharacter character)
    {
        string archive = toy.ArchivePath(character);
        IzmoActions actions = IzmoActions.Load(archive, character);
        IzmoSounds sounds = IzmoSounds.Load(archive);
        try
        {
            foreach (IzmoAction action in actions.Effects.Concat(actions.IdlePreviewEffects))
            {
                if (action.Sound.Length != 0 && !sounds.Contains(action.Sound))
                    throw new InvalidDataException($"Missing sound for {action.Name} in the {NameOf(character)} archive.");
            }

            var (program, tray) = IzmoIcons.Load(archive, character);
            return new IzmoProfile(character, actions, sounds, program, tray);
        }
        catch
        {
            sounds.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        Sounds.Dispose();
        ProgramIcon.Dispose();
        TrayIcon.Dispose();
    }
}
