using System.Text.Json;

namespace Izmo.Bench;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--check"])
        {
            return Check();
        }

        if (args.Length != 0 && args is not ["--debug"])
        {
            return 2;
        }

        using var instance = new Mutex(initiallyOwned: true, @"Local\MeanHamster.HelloKittyIzmo", out bool first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("Hello Kitty IZMO is already in the notification area.", "Hello Kitty IZMO");
            return 0;
        }

        using var context = new ApplicationContext();
        using var window = new TesterForm();
        window.FormClosed += (_, _) => context.ExitThread();
        window.Start(showDebug: args.Length != 0);
        Application.Run(context);
        return 0;
    }

    private static int Check()
    {
        try
        {
            ToyBinding toy = ToyBinding.Load();
            toy.Check();
            bool loadedProfile = false;
            foreach (IzmoCharacter character in Enum.GetValues<IzmoCharacter>())
            {
                if (!File.Exists(toy.ArchivePath(character)))
                    continue;

                using IzmoProfile profile = IzmoProfile.Load(toy, character);
                loadedProfile = true;
                IzmoActions actions = profile.Actions;
                Console.WriteLine($"{profile.Name}: program icon {profile.ProgramIcon.Width}x{profile.ProgramIcon.Height}, tray icon {profile.TrayIcon.Width}x{profile.TrayIcon.Height}.");

                foreach (IzmoAction action in actions.Effects.Concat(actions.IdlePreviewEffects).Concat(actions.HardwareTests))
                {
                    string audio = action.Sound.Length == 0 ? "silent" :
                        $"{action.Sound}, {profile.Sounds.Duration(action.Sound).TotalMilliseconds:0} ms";
                    Console.WriteLine($"  {action.Name}: {action.Steps.Count} states, {action.Steps[^1].AtMilliseconds} ms, {audio}");
                }

                Console.WriteLine($"  Space key: {actions.ForKey(0x20).Sound}, Enter key: {actions.ForKey(0x0D).Sound}, 2 key: {actions.ForKey(0x32).Sound}.");
            }

            if (!loadedProfile)
                throw new FileNotFoundException("Configure at least one original IZMO ZIP in IzmoToy.json.");

            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}

internal sealed record ToyBinding(
    string LightInterface, string DataInterface, string? OriginalArchive = null, string? StewieArchive = null)
{
    internal string ArchivePath(IzmoCharacter character)
    {
        string path = character switch
        {
            IzmoCharacter.HelloKitty => OriginalArchive ?? Path.Combine("..", "..", "PrivateInputs", "Rivera-Hello-Kitty.zip"),
            IzmoCharacter.Stewie => StewieArchive ?? Path.Combine("..", "..", "PrivateInputs", "Stewie-Izmo.zip"),
            _ => throw new ArgumentOutOfRangeException(nameof(character)),
        };
        return Path.GetFullPath(path, AppContext.BaseDirectory);
    }

    internal static ToyBinding Load()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "IzmoToy.json");
        if (!File.Exists(file))
        {
            throw new FileNotFoundException("This tester needs its IzmoToy.json file beside the executable.");
        }

        ToyBinding? binding = JsonSerializer.Deserialize<ToyBinding>(File.ReadAllText(file));
        if (binding is null || string.IsNullOrWhiteSpace(binding.LightInterface) ||
            string.IsNullOrWhiteSpace(binding.DataInterface))
        {
            throw new FormatException("IzmoToy.json is missing one or both paired interfaces.");
        }

        return binding;
    }

    internal void Check()
    {
        IzmoTransport.Check(LightInterface, 9);
        IzmoTransport.Check(DataInterface, 65);
    }
}
