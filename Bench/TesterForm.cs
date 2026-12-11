using System.Diagnostics;

namespace Izmo.Bench;

internal sealed class TesterForm : Form
{
    private readonly Color ink = Color.FromArgb(51, 34, 43);
    private readonly Color accent = Color.FromArgb(140, 35, 77);
    private readonly Color background = Color.FromArgb(255, 250, 252);

    private readonly Label connection = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Button turnOnButton = new() { AutoSize = true, Text = "On" };
    private readonly Button pauseButton = new() { AutoSize = true, Text = "Pause" };
    private readonly Button aboutButton = new() { AutoSize = true, Text = "About OpenIZMO" };
    private readonly Button refresh = new() { AutoSize = true, Text = "Refresh USB" };
    private readonly Button pair = new() { AutoSize = true, Text = "Pair USB figure" };
    private readonly Button browseSound = new() { AutoSize = true, Text = "Browse Sound Pack…" };
    private readonly Button resetSound = new() { AutoSize = true, Text = "Use Built-in Sounds" };
    private readonly Label soundPack = new() { AutoSize = true, MaximumSize = new Size(550, 0), Margin = new Padding(3, 6, 8, 3) };
    private readonly Label reportHint = new() { AutoSize = true, Margin = new Padding(3, 5, 3, 5) };
    private readonly ComboBox usbInterface = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly CheckBox clearAfterPulse = new() { AutoSize = true, Text = "Clear after 300 ms" };
    private readonly TextBox hex = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly TextBox activity = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        TabStop = false,
        MinimumSize = new Size(0, 85),
        BackColor = SystemColors.Window,
    };
    private readonly Button send = new() { AutoSize = true, Text = "Send report" };
    private readonly Button clear = new() { AutoSize = true, Text = "Send clear report" };
    private readonly Button stop = new() { AutoSize = true, Text = "Stop" };
    private readonly CheckBox withSound = new() { AutoSize = true, Checked = true, Text = "Play sounds" };
    private readonly ComboBox character = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, AccessibleName = "Character" };
    private readonly Label heading = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 23, FontStyle.Bold),
        Text = "OpenIZMO Settings",
        Margin = new Padding(0, 0, 0, 7),
    };
    private readonly ComboBox effects = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 190,
        AccessibleName = "Effects",
        DisplayMember = nameof(IzmoAction.Name),
    };
    private readonly Button playEffect = new() { AutoSize = true, Text = "Play effect" };
    private readonly List<Button> actions = [];
    private readonly FlowLayoutPanel hardwareButtons = new()
    {
        AutoSize = true,
        Dock = DockStyle.Top,
        WrapContents = true,
    };
    private readonly FlowLayoutPanel wandButtons = new()
    {
        AutoSize = true,
        Dock = DockStyle.Top,
        WrapContents = true,
        Visible = false,
    };
    private readonly Button wandOn = new() { AutoSize = true, Text = "Wand On" };
    private readonly Button flashWand = new() { AutoSize = true, Text = "Flash Wand" };
    private readonly Button wandOff = new() { AutoSize = true, Text = "Wand Off" };
    private readonly KeyboardActivity keyboard = new();
    private readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "OpenIZMO" };
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem on = new("On");
    private readonly ToolStripMenuItem pause = new("Pause");
    private readonly ToolStripMenuItem quit = new("Quit");
    private readonly ToolStripMenuItem settings = new("Settings");
    private readonly ToolStripMenuItem about = new("About OpenIZMO");
    private readonly System.Windows.Forms.Timer idle = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer usbRefresh = new() { Interval = 750 };
    private static readonly int[] IdleDelays = [60_000, 300_000, 420_000, 600_000];
    private const int TypingPulseSpacingMilliseconds = 160;

    private ToyBinding? configuration;
    private ToyBinding? toy;
    private (string Control, string Data)? candidate;
    private IzmoProfile? profile;
    private CancellationTokenSource? activeAction;
    private CancellationTokenSource? typingPulseCancellation;
    private Task typingPulse = Task.CompletedTask;
    private bool busy;
    private bool wandActive;
    private bool running;
    private bool typingRegistered;
    private bool quitting;
    private long nextTypingPulseAt;
    private long nextIdleAt;
    private int idleDelay;

    internal TesterForm()
    {
        Text = "OpenIZMO Settings";
        Font = new Font("Segoe UI", 10);
        ForeColor = ink;
        BackColor = background;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(740, 760);
        MinimumSize = new Size(620, 680);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 7,
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(22, 16, 22, 18),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 6; row++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        heading.ForeColor = accent;
        layout.Controls.Add(HeaderRow(), 0, 0);
        layout.Controls.Add(ConnectionRow(), 0, 1);
        layout.Controls.Add(PreferencesGroup(), 0, 2);
        layout.Controls.Add(OriginalGroup(), 0, 3);
        layout.Controls.Add(HardwareGroup(), 0, 4);
        layout.Controls.Add(ManualGroup(), 0, 5);
        layout.Controls.Add(ActivityGroup(), 0, 6);
        Controls.Add(layout);

        refresh.Click += async (_, _) => await RefreshAsync();
        pair.Click += async (_, _) => await PairAsync();
        turnOnButton.Click += async (_, _) => await TurnOnAsync();
        pauseButton.Click += (_, _) => Pause();
        aboutButton.Click += (_, _) => ShowAbout();
        browseSound.Click += async (_, _) => await BrowseSoundAsync();
        resetSound.Click += async (_, _) => await ChangeSoundAsync(null);
        send.Click += async (_, _) => await SendManualAsync();
        clear.Click += async (_, _) => await SendClearAsync();
        stop.Click += (_, _) => StopOriginal();
        wandOn.Click += async (_, _) => await PlayWandAsync(flash: false);
        flashWand.Click += async (_, _) => await PlayWandAsync(flash: true);
        wandOff.Click += (_, _) => StopOriginal();
        playEffect.Click += async (_, _) =>
        {
            if (effects.SelectedItem is IzmoAction action) await PlayOriginalAsync(_ => action);
        };
        character.SelectedIndexChanged += async (_, _) => await SwitchCharacterAsync();
        effects.SelectedIndexChanged += (_, _) => SetPlayEffectEnabled();
        withSound.CheckedChanged += (_, _) =>
        {
            if (!withSound.Checked) profile?.TypingSounds.Stop();
            SetPlayEffectEnabled();
        };
        trayMenu.Items.AddRange([on, pause, settings, about, new ToolStripSeparator(), quit]);
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += (_, _) => OpenSettings();
        on.Click += async (_, _) => await TurnOnAsync();
        pause.Click += (_, _) => Pause();
        quit.Click += async (_, _) => await QuitAsync();
        settings.Click += (_, _) => OpenSettings();
        about.Click += (_, _) => ShowAbout();
        idle.Tick += async (_, _) => await PlayIdleAsync();
        usbRefresh.Tick += async (_, _) =>
        {
            if (busy) return;
            usbRefresh.Stop();
            await RefreshAsync();
        };
        FormClosing += (_, args) =>
        {
            if (quitting || args.CloseReason != CloseReason.UserClosing) return;
            args.Cancel = true;
            Hide();
        };
        SetControls();
    }

    internal void Start(bool showSettings)
    {
        _ = Handle;
        tray.Visible = true;
        if (showSettings) OpenSettings();
        BeginInvoke((Action)(async () =>
        {
            await RefreshAsync();
            if (!quitting && configuration?.IsPaired != true) OpenSettings();
        }));
    }

    private void OpenSettings()
    {
        if (quitting) return;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ShowAbout()
    {
        if (quitting) return;

        using var dialog = new Form
        {
            Text = "About OpenIZMO",
            Font = Font,
            AutoScaleMode = AutoScaleMode.Font,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowIcon = false,
            ShowInTaskbar = false,
            StartPosition = Visible ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
        };
        var credits = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(18),
        };
        credits.Controls.Add(new Label
        {
            AutoSize = true,
            Text = "By John Swiderski - Mean Hamster Software",
            Margin = new Padding(3, 3, 3, 16),
        }, 0, 0);
        credits.Controls.Add(new Label { AutoSize = true, Text = "Special Thanks To" }, 0, 1);

        const string article = "https://withinrafael.com/2011/08/13/the-case-of-the-broken-hello-kitty-izmo-toy-part-2-of-2/";
        var link = new LinkLabel { AutoSize = true, TabStop = true, Text = "Rafael Rivera" };
        link.LinkClicked += (_, _) =>
        {
            try
            {
                using Process? browser = Process.Start(new ProcessStartInfo(article) { UseShellExecute = true });
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                MessageBox.Show(dialog, "Windows could not open the article in your browser.", dialog.Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        };
        credits.Controls.Add(link, 0, 2);

        var close = new Button
        {
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Text = "Close",
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(3, 16, 3, 3),
        };
        credits.Controls.Add(close, 0, 3);
        dialog.Controls.Add(credits);
        dialog.AcceptButton = close;
        dialog.CancelButton = close;
        if (Visible) dialog.ShowDialog(this);
        else dialog.ShowDialog();
    }

    private async Task TurnOnAsync()
    {
        if (running || busy || quitting) return;
        if (toy is null || profile is null) await RefreshAsync();
        if (quitting) return;
        if (toy is null || profile is null || !SetTyping(true))
        {
            OpenSettings();
            return;
        }

        running = true;
        ScheduleIdle(Environment.TickCount64);
        idle.Start();
        await PlayOriginalAsync(profile => profile.Introduction);
    }

    private void Pause()
    {
        running = false;
        SetTyping(false);
        idle.Stop();
        StopOriginal();
        SetControls();
    }

    private async Task QuitAsync()
    {
        if (quitting) return;
        quitting = true;
        usbRefresh.Stop();
        bool wasOn = running;
        Pause();
        SetControls();
        while (busy) await Task.Delay(30);
        await typingPulse;
        if (wasOn) await PlayOriginalAsync(profile => profile.Exit);
        Close();
    }

    private Control HeaderRow()
    {
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            WrapContents = false,
            Margin = Padding.Empty,
        };
        buttons.Controls.Add(turnOnButton);
        buttons.Controls.Add(pauseButton);
        buttons.Controls.Add(aboutButton);
        row.Controls.Add(heading, 0, 0);
        row.Controls.Add(buttons, 1, 0);
        return row;
    }

    private Control ConnectionRow()
    {
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(connection, 0, 0);
        row.Controls.Add(pair, 1, 0);
        row.Controls.Add(refresh, 2, 0);
        return row;
    }

    private Control PreferencesGroup()
    {
        GroupBox group = Group("Character and sound");
        var rows = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var selection = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        selection.Controls.Add(new Label { AutoSize = true, Text = "Character", Margin = new Padding(3, 6, 8, 3) });
        character.Items.AddRange(Enum.GetValues<IzmoCharacter>().Select(item => (object)IzmoProfile.NameOf(item)).ToArray());
        character.SelectedIndex = 0;
        selection.Controls.Add(character);
        var sounds = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        sounds.Controls.Add(browseSound);
        sounds.Controls.Add(resetSound);
        rows.Controls.Add(selection);
        rows.Controls.Add(sounds);
        rows.Controls.Add(soundPack);
        group.Controls.Add(rows);
        return group;
    }

    private Control HardwareGroup()
    {
        GroupBox group = Group("Hardware tests");
        var rows = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, RowCount = 2 };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rows.Controls.Add(hardwareButtons, 0, 0);
        wandButtons.Controls.AddRange([wandOn, flashWand, wandOff]);
        rows.Controls.Add(wandButtons, 0, 1);
        group.Controls.Add(rows);
        return group;
    }

    private void ShowHardwareTests(IReadOnlyList<IzmoAction> tests)
    {
        hardwareButtons.SuspendLayout();
        try
        {
            while (hardwareButtons.Controls.Count > 0)
                hardwareButtons.Controls[0].Dispose();

            foreach (IzmoAction test in tests)
            {
                var button = new Button { AutoSize = true, Text = test.Name, Padding = new Padding(5, 0, 5, 0) };
                button.Click += async (_, _) => await PlayOriginalAsync(_ => test);
                hardwareButtons.Controls.Add(button);
            }

            if (tests.Count == 0)
            {
                hardwareButtons.Controls.Add(new Label
                {
                    AutoSize = true,
                    Text = "No hardware tests are available for this character.",
                });
            }
        }
        finally
        {
            hardwareButtons.ResumeLayout();
        }
    }

    private Control OriginalGroup()
    {
        GroupBox group = Group("Effects");
        var rows = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
        };
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        AddOriginalButton(buttons, "Play introduction", profile => profile.Introduction);
        AddOriginalButton(buttons, "Space reaction", profile => profile.Space);
        AddOriginalButton(buttons, "Enter reaction", profile => profile.Enter);
        buttons.Controls.Add(stop);
        rows.Controls.Add(buttons);

        var toggles = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        toggles.Controls.Add(effects);
        toggles.Controls.Add(playEffect);
        toggles.Controls.Add(withSound);
        rows.Controls.Add(toggles);
        group.Controls.Add(rows);
        return group;
    }

    private Control ManualGroup()
    {
        GroupBox group = Group("Custom hex report");
        var fields = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, RowCount = 4 };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        usbInterface.Items.AddRange(["MI_01 · Control output", "MI_00 · Data output"]);
        usbInterface.AccessibleName = "USB output interface";
        usbInterface.SelectedIndexChanged += (_, _) => SelectReportFormat();
        usbInterface.SelectedIndex = 0;
        hex.AccessibleName = "Custom hex bytes";
        hex.Font = new Font("Consolas", 11);
        hex.MaxLength = 2048;

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        buttons.Controls.Add(send);
        buttons.Controls.Add(clear);
        clearAfterPulse.Margin = new Padding(9, 8, 3, 3);
        buttons.Controls.Add(clearAfterPulse);

        fields.Controls.Add(usbInterface, 0, 0);
        fields.Controls.Add(reportHint, 0, 1);
        fields.Controls.Add(hex, 0, 2);
        fields.Controls.Add(buttons, 0, 3);
        group.Controls.Add(fields);
        return group;
    }

    private Control ActivityGroup()
    {
        activity.AccessibleName = "Test activity";
        var group = new GroupBox { Dock = DockStyle.Fill, Text = "Test activity", Padding = new Padding(10, 6, 10, 10) };
        group.Controls.Add(activity);
        return group;
    }

    private static GroupBox Group(string title) => new()
    {
        Text = title,
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(10, 6, 10, 9),
        Margin = new Padding(3, 7, 3, 3),
    };

    private void AddOriginalButton(FlowLayoutPanel panel, string title, Func<IzmoActions, IzmoAction> select)
    {
        var button = new Button { AutoSize = true, Text = title, Padding = new Padding(5, 0, 5, 0) };
        button.Click += async (_, _) => await PlayOriginalAsync(select);
        actions.Add(button);
        panel.Controls.Add(button);
    }

    private void SelectReportFormat()
    {
        int length = usbInterface.SelectedIndex == 0 ? 9 : 65;
        reportHint.Text = $"Enter {length - 1} hex bytes or {length} bytes starting with 00. Spaces, commas, and hyphens work.";
        clearAfterPulse.Checked = length == 9;
    }

    private (string Path, int ReportLength, string Name) SelectedInterface(ToyBinding binding) =>
        usbInterface.SelectedIndex == 0 ? (binding.LightInterface, 9, "MI_01") : (binding.DataInterface, 65, "MI_00");

    private async Task RefreshAsync()
    {
        if (busy || quitting) return;
        SetBusy(true, "Checking USB…");
        try
        {
            ToyBinding connected = configuration ??= ToyBinding.Load();
            if (profile is null)
            {
                character.SelectedIndex = (int)connected.Character;
                await LoadProfileAsync(connected);
            }

            bool wasConnected = toy is not null;
            if (connected.IsPaired)
            {
                try
                {
                    await Task.Run(connected.Check);
                    toy = connected;
                    candidate = null;
                    if (!wasConnected) Log("Paired USB figure is ready.");
                    return;
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or ArgumentException or InvalidOperationException)
                {
                    if (wasConnected) Log("Paired USB figure disconnected.");
                }
            }

            toy = null;
            if (running) Pause();
            candidate = await Task.Run(() => IzmoPairing.FindCandidate(IzmoPairing.Inspect()));
        }
        catch (Exception error)
        {
            toy = null;
            candidate = null;
            Pause();
            Log($"Could not check USB settings. {error.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task PairAsync()
    {
        if (busy || quitting || configuration is null) return;
        SetBusy(true, "Pairing USB figure…");
        try
        {
            IReadOnlyList<HidInterface> devices = await Task.Run(IzmoPairing.Inspect);
            (string Control, string Data) paths;
            if (IzmoPairing.FindCandidate(devices) is { } detected)
            {
                if (!ConfirmPairing("Is the connected USB device your Hello Kitty or Stewie IZMO figure?")) return;
                if (await Task.Run(() => IzmoPairing.FindCandidate(IzmoPairing.Inspect())) != detected)
                    throw new InvalidOperationException("The detected USB device changed. Try pairing again.");
                paths = detected;
            }
            else
            {
                if (!ConfirmPairing("Unplug only the IZMO figure, then click OK.")) return;
                IReadOnlyList<HidInterface> before = await Task.Run(IzmoPairing.Inspect);
                if (!ConfirmPairing("Plug the IZMO figure into any USB port, then click OK.")) return;
                paths = await Task.Run(() => IzmoPairing.Match(before, IzmoPairing.Inspect()));
            }

            ToyBinding updated = configuration with { LightInterface = paths.Control, DataInterface = paths.Data };
            await Task.Run(() =>
            {
                updated.Check();
                updated.Save();
            });
            if (running) Pause();
            configuration = toy = updated;
            candidate = null;
            Log("USB figure paired.");
        }
        catch (Exception error) { Log($"Could not pair the USB figure. {error.Message}"); }
        finally { SetBusy(false); }
    }

    private bool ConfirmPairing(string message) => MessageBox.Show(this, message, "Pair USB figure",
        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

    private IzmoCharacter SelectedCharacter => (IzmoCharacter)Math.Max(character.SelectedIndex, 0);

    private async Task SwitchCharacterAsync()
    {
        IzmoCharacter selected = SelectedCharacter;
        if (busy || quitting || configuration is null || selected == profile?.Character) return;

        SetBusy(true, $"Loading {IzmoProfile.NameOf(selected)}…");
        try
        {
            await LoadProfileAsync(configuration with { Character = selected }, save: true);
            ScheduleIdle(Environment.TickCount64);
            Log($"Character set to {IzmoProfile.NameOf(selected)}.");
        }
        catch (Exception error)
        {
            character.SelectedIndex = (int)(profile?.Character ?? IzmoCharacter.HelloKitty);
            Log($"Could not switch to {IzmoProfile.NameOf(selected)}. {error.Message}");
        }
        finally { SetBusy(false); }
    }

    private async Task BrowseSoundAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose an IZMO sound pack",
            Filter = "IZMO sound packs (*.knzf;*.zip)|*.knzf;*.zip",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) await ChangeSoundAsync(dialog.FileName);
    }

    private async Task ChangeSoundAsync(string? path)
    {
        if (busy || quitting || configuration is null) return;
        SetBusy(true, "Loading sound pack…");
        try
        {
            await LoadProfileAsync(configuration.WithSound(SelectedCharacter, path), save: true, requireSoundPack: path is not null);
            Log(path is null ? "Built-in sounds selected." : $"Sound pack selected. {Path.GetFileName(path)}");
        }
        catch (Exception error) { Log($"Could not select the sound pack. {error.Message}"); }
        finally { SetBusy(false); }
    }

    private async Task LoadProfileAsync(ToyBinding binding, bool save = false, bool requireSoundPack = false)
    {
        IzmoProfile next = await Task.Run(() => IzmoProfile.Load(binding, binding.Character));
        try
        {
            if (requireSoundPack && !next.UsesCustomSounds)
                throw new InvalidDataException(next.Warnings.FirstOrDefault() ?? "The selected sound pack could not be loaded.");
            if (save) binding.Save();
        }
        catch
        {
            next.Dispose();
            throw;
        }

        configuration = binding;
        IzmoProfile? previous = profile;
        profile = next;
        ShowHardwareTests(next.Actions.HardwareTests);
        wandButtons.Visible = next.Character == IzmoCharacter.HelloKitty;

        Text = $"OpenIZMO Settings · {next.Name}";
        Icon = next.ProgramIcon;
        tray.Icon = next.TrayIcon;
        string? sound = binding.AssetsFor(binding.Character).Sound;
        soundPack.Text = next.UsesCustomSounds ? $"Sound pack · {Path.GetFileName(sound)}" : "Sound pack · Built-in sounds";
        foreach (string warning in next.Warnings) Log(warning);

        IzmoAction[] paired = next.Actions.Effects.Concat(next.Actions.IdlePreviewEffects).ToArray();
        var pairedFiles = paired.Select(action => action.Sound).ToHashSet(StringComparer.OrdinalIgnoreCase);
        IEnumerable<IzmoAction> audioOnly = next.Sounds.Names.Where(name => !pairedFiles.Contains(name))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => new IzmoAction($"Sound only · {Path.GetFileNameWithoutExtension(name)}", name, []));
        effects.Items.Clear();
        effects.Items.AddRange(paired.Concat(audioOnly).Cast<object>().ToArray());
        effects.SelectedItem = next.Actions.Introduction;
        previous?.Dispose();
    }

    private Task PlayOriginalAsync(Func<IzmoActions, IzmoAction> select)
    {
        if (busy || profile is not IzmoProfile current) return Task.CompletedTask;
        IzmoAction action = select(current.Actions);
        ToyBinding? binding = toy;
        return action.Steps.Count > 0 && binding is null ? Task.CompletedTask : RunAsync(() => PlayActionAsync(current, action, binding));
    }

    private async Task PlayActionAsync(IzmoProfile current, IzmoAction action, ToyBinding? binding)
    {
        using var cancellation = new CancellationTokenSource();
        activeAction = cancellation;
        stop.Enabled = true;
        try
        {
            Log($"Playing {action.Name.ToLowerInvariant()}.");
            TimeSpan soundDuration = TimeSpan.Zero;
            long soundStart = 0;
            if (withSound.Checked && current.SoundFor(action) is { } sound)
            {
                try
                {
                    soundDuration = current.Sounds.Duration(sound);
                    current.Sounds.Play(sound);
                    soundStart = Stopwatch.GetTimestamp();
                }
                catch (Exception error) { Log($"Audio unavailable. {error.Message}"); }
            }

            if (action.Steps.Count > 0 && binding is not null)
                await IzmoTransport.PlayAsync(binding.LightInterface, binding.DataInterface, action.Steps, cancellation.Token);
            if (soundStart != 0)
            {
                TimeSpan remaining = soundDuration - Stopwatch.GetElapsedTime(soundStart);
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining, cancellation.Token);
            }
            Log(action.Steps.Count > 0 ? $"{action.Name} finished. Windows accepted the idle command." : $"{action.Name} finished.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Log("Action stopped.");
        }
        finally
        {
            activeAction = null;
        }
    }

    private void StopOriginal()
    {
        activeAction?.Cancel();
        StopTypingFeedback();
        profile?.Sounds.Stop();
        if (wandActive) SetControls();
    }

    private Task PlayWandAsync(bool flash)
    {
        if (quitting || profile?.Character != IzmoCharacter.HelloKitty || toy is not { } binding)
            return Task.CompletedTask;

        return RunAsync(async () =>
        {
            using var cancellation = new CancellationTokenSource();
            activeAction = cancellation;
            wandActive = true;
            SetBusy(true, flash ? "Wand · Flashing" : "Wand · On");
            try
            {
                Log(flash ? "Flashing the wand." : "Holding the wand on.");
                await IzmoTransport.HoldWandAsync(binding.LightInterface, binding.DataInterface, flash, cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            finally
            {
                wandActive = false;
                activeAction = null;
            }
            Log("Wand off.");
        });
    }

    private bool SetTyping(bool enabled)
    {
        if (enabled == typingRegistered) return true;
        try
        {
            KeyboardActivity.SetRegistration(Handle, enabled);
            typingRegistered = enabled;
            Log(enabled ? "Typing reactions on." : "Typing reactions paused.");
            SetControls();
            return true;
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            Log($"Windows could not change typing reactions. {error.Message}");
            return false;
        }
    }

    protected override void WndProc(ref Message message)
    {
        const int deviceChange = 0x0219;
        const int deviceNodesChanged = 0x0007;
        long now = Environment.TickCount64;
        int virtualKey = 0;
        bool keyDown = message.Msg == KeyboardActivity.InputMessage && running && !quitting &&
            keyboard.TryGetKeyDown(message.LParam, out virtualKey);
        base.WndProc(ref message);
        if (message.Msg == deviceChange && message.WParam == deviceNodesChanged && !quitting)
        {
            usbRefresh.Stop();
            usbRefresh.Start();
        }
        if (keyDown)
        {
            ScheduleIdle(now);
            ReactToTyping(virtualKey, now);
        }
    }

    private void ReactToTyping(int virtualKey, long now)
    {
        if (busy || ContainsFocus || toy is not { } binding || profile is not { } current) return;

        IzmoTypingKey key = IzmoActions.TypingKeyFor(virtualKey);
        if (withSound.Checked) current.TypingSounds.Play(key);
        if (!typingPulse.IsCompleted || now < nextTypingPulseAt) return;

        nextTypingPulseAt = now + TypingPulseSpacingMilliseconds;
        typingPulse = PlayTypingPulseAsync(binding, current.Actions.TypingPulse(key));
    }

    private async Task PlayTypingPulseAsync(ToyBinding binding, IReadOnlyList<IzmoStep> steps)
    {
        using var cancellation = new CancellationTokenSource();
        typingPulseCancellation = cancellation;
        try
        {
            await IzmoTransport.PlayAsync(binding.LightInterface, binding.DataInterface, steps, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            Log($"Typing motion stopped. {error.Message}");
            if (ReferenceEquals(toy, binding))
            {
                toy = null;
                Pause();
                if (!quitting) usbRefresh.Start();
            }
        }
        finally
        {
            typingPulseCancellation = null;
        }
    }

    private void StopTypingFeedback()
    {
        typingPulseCancellation?.Cancel();
        profile?.TypingSounds.Stop();
    }

    private void ScheduleIdle(long now)
    {
        nextIdleAt = now + 180_000;
        idleDelay = 0;
    }

    private async Task PlayIdleAsync()
    {
        if (!running || busy || quitting || toy is null || profile is null || Environment.TickCount64 < nextIdleAt)
            return;

        long due = nextIdleAt;
        await PlayOriginalAsync(profile => profile.CreateIdleEffect(Random.Shared));
        if (nextIdleAt == due)
        {
            nextIdleAt = Environment.TickCount64 + IdleDelays[idleDelay];
            idleDelay = (idleDelay + 1) % IdleDelays.Length;
        }
    }

    private Task SendManualAsync() => toy is { } binding ? RunAsync(async () =>
    {
        var (path, length, name) = SelectedInterface(binding);
        byte[] report = HexReport.Parse(hex.Text, length);
        await WriteAsync("Custom report", name, path, report, clearAfterPulse.Checked);
    }) : Task.CompletedTask;

    private Task SendClearAsync() => toy is { } binding ? RunAsync(async () =>
    {
        var (path, length, name) = SelectedInterface(binding);
        await WriteAsync("Clear report", name, path, new byte[length], false);
    }) : Task.CompletedTask;

    private async Task WriteAsync(string label, string interfaceName, string path, byte[] report, bool pulse)
    {
        Log($"{label} · {interfaceName} · {BitConverter.ToString(report).Replace('-', ' ')}");
        await IzmoTransport.SendAsync(path, report, pulse);
        Log(pulse ? "Windows accepted the report and the follow-up clear." : "Windows accepted the report.");
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (busy) return;
        SetBusy(true, "Running test…");
        try
        {
            if (!typingPulse.IsCompleted)
            {
                using var pending = new CancellationTokenSource();
                activeAction = pending;
                stop.Enabled = true;
                try { await typingPulse; }
                finally { activeAction = null; }
                if (pending.IsCancellationRequested) return;
            }
            await action();
        }
        catch (Exception error)
        {
            Log(error.Message);
            if (error is System.ComponentModel.Win32Exception or IOException)
            {
                toy = null;
                Pause();
                usbRefresh.Start();
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool value, string? status = null)
    {
        busy = value;
        if (busy) StopTypingFeedback();
        SetControls();
        if (status is not null) connection.Text = status;
    }

    private void SetControls()
    {
        bool ready = !busy && !quitting && toy is not null;
        bool preferencesReady = !busy && !quitting && configuration is not null;
        refresh.Enabled = !busy && !quitting;
        pair.Enabled = preferencesReady;
        browseSound.Enabled = preferencesReady;
        resetSound.Enabled = preferencesReady && configuration!.HasCustomSound(SelectedCharacter);
        send.Enabled = ready;
        clear.Enabled = ready;
        usbInterface.Enabled = !busy;
        hex.Enabled = !busy;
        clearAfterPulse.Enabled = !busy;
        foreach (Button button in actions) button.Enabled = ready && profile is not null;
        hardwareButtons.Enabled = ready;
        wandOn.Enabled = flashWand.Enabled = ready && profile?.Character == IzmoCharacter.HelloKitty;
        wandOff.Enabled = !quitting && wandActive && activeAction is { IsCancellationRequested: false };
        character.Enabled = preferencesReady;
        effects.Enabled = preferencesReady && profile is not null;
        SetPlayEffectEnabled();
        withSound.Enabled = !busy && profile is not null;
        stop.Enabled = activeAction is not null || (!busy && profile is not null);
        turnOnButton.Enabled = on.Enabled = !quitting && !busy && !running;
        on.Checked = running;
        pauseButton.Enabled = pause.Enabled = !quitting && (running || wandActive);
        pause.Checked = !running;
        quit.Enabled = !quitting;
        settings.Enabled = !quitting;
        aboutButton.Enabled = about.Enabled = !quitting;
        string characterName = profile?.Name ?? "OpenIZMO";
        tray.Text = $"{characterName} · {(running ? "On" : "Paused")}";
        connection.ForeColor = ready ? Color.FromArgb(32, 102, 68) : ink;
        connection.Text = wandActive && toy is not null
            ? (activeAction?.IsCancellationRequested == true ? "Turning the wand off…" : "Wand active")
            : ready ? (running ? "Connected · On" : "Connected · Paused") :
            candidate is not null ? "USB figure detected · Confirm pairing" : "Connect and pair a USB figure";
    }

    private void SetPlayEffectEnabled() => playEffect.Enabled = !busy && !quitting &&
        effects.SelectedItem is IzmoAction action && (toy is not null || (action.Steps.Count == 0 && withSound.Checked));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            idle.Dispose();
            usbRefresh.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
            profile?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Log(string message)
    {
        if (activity.TextLength > 9000) activity.Clear();
        activity.AppendText($"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}");
    }
}
