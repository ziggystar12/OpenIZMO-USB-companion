using System.Drawing;

namespace Izmo.Bench;

internal static class IzmoIcons
{
    internal static (Icon Program, Icon Tray) Load(
        IzmoCharacter character, string? programIconPath, string? trayIconPath)
    {
        Icon fallback = character switch
        {
            IzmoCharacter.HelloKitty => SystemIcons.Application,
            IzmoCharacter.Stewie => SystemIcons.Information,
            _ => throw new ArgumentOutOfRangeException(nameof(character))
        };

        Icon program = LoadIcon(programIconPath, fallback);
        try
        {
            return (program, LoadIcon(trayIconPath, fallback));
        }
        catch
        {
            program.Dispose();
            throw;
        }
    }

    private static Icon LoadIcon(string? path, Icon fallback) =>
        path is null ? (Icon)fallback.Clone() : new Icon(path);
}
