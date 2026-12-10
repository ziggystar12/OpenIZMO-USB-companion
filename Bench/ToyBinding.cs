using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izmo.Bench;

internal sealed record ToyBinding(
    string LightInterface = "", string DataInterface = "",
    string? OriginalArchive = null, string? StewieArchive = null,
    string? HelloKittySound = null, string? StewieSound = null,
    string? HelloKittyProgramIcon = null, string? HelloKittyTrayIcon = null,
    string? StewieProgramIcon = null, string? StewieTrayIcon = null,
    IzmoCharacter Character = IzmoCharacter.HelloKitty)
{
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "IzmoToy.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    internal bool IsPaired => !string.IsNullOrWhiteSpace(LightInterface) && !string.IsNullOrWhiteSpace(DataInterface);

    internal static ToyBinding Load() => File.Exists(FilePath)
        ? JsonSerializer.Deserialize<ToyBinding>(File.ReadAllText(FilePath), JsonOptions)
            ?? throw new FormatException("IzmoToy.json is empty.")
        : new ToyBinding();

    internal void Save()
    {
        string pending = $"{FilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(pending, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(pending, FilePath, overwrite: true);
        }
        finally { File.Delete(pending); }
    }

    internal void Check()
    {
        IzmoTransport.Check(LightInterface, 9);
        IzmoTransport.Check(DataInterface, 65);
    }

    internal (string? Sound, string? ProgramIcon, string? TrayIcon) AssetsFor(IzmoCharacter character) => character switch
    {
        IzmoCharacter.HelloKitty => (Resolve(HelloKittySound ?? OriginalArchive), Resolve(HelloKittyProgramIcon), Resolve(HelloKittyTrayIcon)),
        IzmoCharacter.Stewie => (Resolve(StewieSound ?? StewieArchive), Resolve(StewieProgramIcon), Resolve(StewieTrayIcon)),
        _ => throw new ArgumentOutOfRangeException(nameof(character)),
    };

    internal ToyBinding WithSound(IzmoCharacter character, string? path) => character switch
    {
        IzmoCharacter.HelloKitty => this with { HelloKittySound = path, OriginalArchive = null },
        IzmoCharacter.Stewie => this with { StewieSound = path, StewieArchive = null },
        _ => throw new ArgumentOutOfRangeException(nameof(character)),
    };

    internal bool HasCustomSound(IzmoCharacter character) => character switch
    {
        IzmoCharacter.HelloKitty => !string.IsNullOrWhiteSpace(HelloKittySound ?? OriginalArchive),
        IzmoCharacter.Stewie => !string.IsNullOrWhiteSpace(StewieSound ?? StewieArchive),
        _ => false,
    };

    private static string? Resolve(string? path) => string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path, AppContext.BaseDirectory);
}
