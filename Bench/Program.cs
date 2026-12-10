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

        if (args.Length != 0 && args is not ["--settings"] and not ["--debug"])
        {
            return 2;
        }

        using var instance = new Mutex(initiallyOwned: true, @"Local\MeanHamster.HelloKittyIzmo", out bool first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("OpenIZMO is already in the notification area.", "OpenIZMO");
            return 0;
        }

        using var context = new ApplicationContext();
        using var window = new TesterForm();
        window.FormClosed += (_, _) => context.ExitThread();
        window.Start(showSettings: args.Length != 0);
        Application.Run(context);
        return 0;
    }

    private static int Check()
    {
        try
        {
            ToyBinding toy = ToyBinding.Load();
            if (toy.IsPaired)
            {
                toy.Check();
                Console.WriteLine("Paired USB interfaces are available.");
                if (IzmoPairing.FindCandidate(IzmoPairing.Inspect()) is { } detected &&
                    string.Equals(detected.Control, toy.LightInterface, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(detected.Data, toy.DataInterface, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Report-free USB discovery found the same paired paths.");
                }
            }
            foreach (IzmoCharacter character in Enum.GetValues<IzmoCharacter>())
            {
                using IzmoProfile profile = IzmoProfile.Load(toy, character);
                IzmoActions actions = profile.Actions;
                Console.WriteLine($"{profile.Name}: program icon {profile.ProgramIcon.Width}x{profile.ProgramIcon.Height}, tray icon {profile.TrayIcon.Width}x{profile.TrayIcon.Height}.");
                foreach (string warning in profile.Warnings) Console.WriteLine(warning);
                IzmoSounds sounds = profile.Sounds;
                foreach (string name in sounds.Names)
                    Console.WriteLine($"  {name}: {sounds.Duration(name).TotalMilliseconds:0} ms");

                foreach (IzmoAction action in actions.Effects.Concat(actions.IdlePreviewEffects).Concat(actions.HardwareTests))
                {
                    Console.WriteLine($"  {action.Name}: {action.Steps.Count} states, {action.Steps[^1].AtMilliseconds} ms, {profile.SoundFor(action) ?? "silent"}");
                }
            }

            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
