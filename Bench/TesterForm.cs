using System.Diagnostics;

namespace Izmo.Bench;

internal sealed class TesterForm : Form
{
    private readonly Color ink = Color.FromArgb(51, 34, 43);
    private readonly Color accent = Color.FromArgb(140, 35, 77);
    private readonly Color background = Color.FromArgb(255, 250, 252);

    private readonly Label connection = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Button refresh = new() { AutoSize = true, Text = "Refresh USB" };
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
    private readonly CheckBox withSound = new() { AutoSize = true, Checked = true, Text = "Play original sounds" };
    private readonly ComboBox character = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, AccessibleName = "Character" };
    private readonly Label heading = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 23, FontStyle.Bold),
        Text = "IZMO Companion",
        Margin = new Padding(0, 0, 0, 7),
    };
    private readonly ComboBox effects = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 190,
        AccessibleName = "Original effects",
        DisplayMember = nameof(IzmoAction.Name),
    };
    private readonly Button playEffect = new() { AutoSize = true, Text = "Play effect" };
    private readonly List<Button> actions = [];
    private readonly List<Button> outputs = [];
    private readonly KeyboardActivity keyboard = new();
    private readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "Hello Kitty IZMO" };
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem on = new("On");
    private readonly ToolStripMenuItem pause = new("Pause");
    private readonly ToolStripMenuItem quit = new("Quit");
    private readonly ToolStripMenuItem debug = new("Debug");
    private readonly System.Windows.Forms.Timer idle = new() { Interval = 1000 };
    private static readonly int[] IdleDelays = [60_000, 300_000, 420_000, 600_000];

    private ToyBinding? configuration;
    private ToyBinding? toy;
    private IzmoProfile? profile;
    private IReadOnlyList<IzmoAction> hardwareTests = [];
    private CancellationTokenSource? activeAction;
    private bool busy;
    private bool running;
    private bool typingRegistered;
    private bool quitting;
    private long nextTypingAt;
    private long nextIdleAt;
    private int idleDelay;

    internal TesterForm()
    {
        Text = "Hello Kitty IZMO Debug";
        Font = new Font("Segoe UI", 10);
        ForeColor = ink;
        BackColor = background;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(720, 680);
        MinimumSize = new Size(610, 645);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 6,
            Dock = DockStyle.Fill,
            Padding = new Padding(22, 16, 22, 18),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 5; row++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        heading.ForeColor = accent;
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(ConnectionRow(), 0, 1);
        layout.Controls.Add(OriginalGroup(), 0, 2);
        layout.Controls.Add(HardwareGroup(), 0, 3);
        layout.Controls.Add(ManualGroup(), 0, 4);
        layout.Controls.Add(ActivityGroup(), 0, 5);
        Controls.Add(layout);

        refresh.Click += async (_, _) => await RefreshAsync();
        send.Click += async (_, _) => await SendManualAsync();
        clear.Click += async (_, _) => await SendClearAsync();
        stop.Click += (_, _) => StopOriginal();
        playEffect.Click += async (_, _) =>
        {
            if (effects.SelectedItem is IzmoAction action) await PlayOriginalAsync(_ => action);
        };
        character.SelectedIndexChanged += async (_, _) => await SwitchCharacterAsync();
        trayMenu.Items.AddRange([on, pause, quit, new ToolStripSeparator(), debug]);
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += (_, _) => OpenDebug();
        on.Click += async (_, _) => await TurnOnAsync();
        pause.Click += (_, _) => Pause();
        quit.Click += async (_, _) => await QuitAsync();
        debug.Click += (_, _) => OpenDebug();
        idle.Tick += async (_, _) => await PlayIdleAsync();
        FormClosing += (_, args) =>
        {
            if (quitting || args.CloseReason != CloseReason.UserClosing) return;
            args.Cancel = true;
            Hide();
        };
        SetControls();
    }

    internal void Start(bool showDebug)
    {
        _ = Handle;
        tray.Visible = true;
        if (showDebug) OpenDebug();
        BeginInvoke((Action)(async () => await RefreshAsync()));
    }

    private void OpenDebug()
    {
        if (quitting) return;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private async Task TurnOnAsync()
    {
        if (running || busy || quitting) return;
        if (toy is null || profile is null) await RefreshAsync();
        if (quitting) return;
        if (toy is null || profile is null || !SetTyping(true))
        {
            OpenDebug();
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
        bool wasOn = running;
        Pause();
        SetControls();
        while (busy) await Task.Delay(30);
        if (wasOn) await PlayOriginalAsync(profile => profile.Exit);
        Close();
    }

    private Control ConnectionRow()
    {
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(connection, 0, 0);
        row.Controls.Add(refresh, 1, 0);
        return row;
    }

    private Control HardwareGroup()
    {
        GroupBox group = Group("Hardware tests");
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        AddOriginalButton(buttons, "Output 1", _ => hardwareTests[0], hardwareTest: true);
        AddOriginalButton(buttons, "Output 2", _ => hardwareTests[1], hardwareTest: true);
        AddOriginalButton(buttons, "Output 3", _ => hardwareTests[2], hardwareTest: true);
        group.Controls.Add(buttons);
        return group;
    }

    private Control OriginalGroup()
    {
        GroupBox group = Group("Original actions");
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
        var selection = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        selection.Controls.Add(new Label { AutoSize = true, Text = "Character", Margin = new Padding(3, 6, 8, 3) });
        character.Items.AddRange(Enum.GetValues<IzmoCharacter>().Select(item => (object)IzmoProfile.NameOf(item)).ToArray());
        character.SelectedIndex = 0;
        selection.Controls.Add(character);
        rows.Controls.Add(selection);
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

    private void AddOriginalButton(FlowLayoutPanel panel, string title, Func<IzmoActions, IzmoAction> select, bool hardwareTest = false)
    {
        var button = new Button { AutoSize = true, Text = title, Padding = new Padding(5, 0, 5, 0) };
        button.Click += async (_, _) => await PlayOriginalAsync(select);
        (hardwareTest ? outputs : actions).Add(button);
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
        if (busy) return;
        toy = null;
        SetBusy(true, "Checking USB…");
        try
        {
            ToyBinding connected = ToyBinding.Load();
            configuration = connected;
            if (profile is null)
            {
                try { await LoadProfileAsync(connected, SelectedCharacter); }
                catch (Exception error) { Log($"Original profile unavailable. {error.Message}"); }
            }
            await Task.Run(connected.Check);
            toy = connected;
            Log("Paired toy is ready.");
        }
        catch (Exception error)
        {
            Pause();
            Log($"Toy unavailable. Use the same USB port as before. {error.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private IzmoCharacter SelectedCharacter => (IzmoCharacter)Math.Max(character.SelectedIndex, 0);

    private async Task SwitchCharacterAsync()
    {
        IzmoCharacter selected = SelectedCharacter;
        if (busy || quitting || configuration is null || selected == profile?.Character) return;

        SetBusy(true, $"Loading {IzmoProfile.NameOf(selected)}…");
        try
        {
            await LoadProfileAsync(configuration, selected);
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

    private async Task LoadProfileAsync(ToyBinding binding, IzmoCharacter selected)
    {
        IzmoProfile next = await Task.Run(() => IzmoProfile.Load(binding, selected));
        IzmoProfile? previous = profile;
        profile = next;
        if (next.Actions.HardwareTests.Count != 0) hardwareTests = next.Actions.HardwareTests;

        Text = $"{next.Name} IZMO Debug";
        heading.Text = $"{next.Name} IZMO";
        Icon = next.ProgramIcon;
        tray.Icon = next.TrayIcon;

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

    private Task PlayOriginalAsync(Func<IzmoActions, IzmoAction> select) => RunAsync(async binding =>
    {
        if (profile is not IzmoProfile current) return;

        IzmoAction action = select(current.Actions);
        using var cancellation = new CancellationTokenSource();
        activeAction = cancellation;
        stop.Enabled = true;
        try
        {
            Log($"Playing {action.Name.ToLowerInvariant()}.");
            TimeSpan soundDuration = TimeSpan.Zero;
            long soundStart = 0;
            if (withSound.Checked && action.Sound.Length != 0)
            {
                try
                {
                    soundDuration = current.Sounds.Duration(action.Sound);
                    current.Sounds.Play(action.Sound);
                    soundStart = Stopwatch.GetTimestamp();
                }
                catch (Exception error) { Log($"Audio unavailable. {error.Message}"); }
            }

            if (action.Steps.Count > 0)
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
    });

    private void StopOriginal()
    {
        activeAction?.Cancel();
        profile?.Sounds.Stop();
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
        long now = Environment.TickCount64;
        int virtualKey = 0;
        bool keyDown = message.Msg == KeyboardActivity.InputMessage && running && !quitting &&
            keyboard.TryGetKeyDown(message.LParam, out virtualKey);
        base.WndProc(ref message);
        if (keyDown)
        {
            ScheduleIdle(now);
            if (!busy && !ContainsFocus && toy is not null && now >= nextTypingAt)
            {
                nextTypingAt = now + 1000;
                _ = PlayOriginalAsync(profile => profile.ForKey(virtualKey));
            }
        }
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

    private Task SendManualAsync() => RunAsync(async binding =>
    {
        var (path, length, name) = SelectedInterface(binding);
        byte[] report = HexReport.Parse(hex.Text, length);
        await WriteAsync("Custom report", name, path, report, clearAfterPulse.Checked);
    });

    private Task SendClearAsync() => RunAsync(async binding =>
    {
        var (path, length, name) = SelectedInterface(binding);
        await WriteAsync("Clear report", name, path, new byte[length], false);
    });

    private async Task WriteAsync(string label, string interfaceName, string path, byte[] report, bool pulse)
    {
        Log($"{label} · {interfaceName} · {BitConverter.ToString(report).Replace('-', ' ')}");
        await IzmoTransport.SendAsync(path, report, pulse);
        Log(pulse ? "Windows accepted the report and the follow-up clear." : "Windows accepted the report.");
    }

    private async Task RunAsync(Func<ToyBinding, Task> action)
    {
        if (busy || toy is not ToyBinding connected) return;
        SetBusy(true, "Running test…");
        try
        {
            await action(connected);
        }
        catch (Exception error)
        {
            Log(error.Message);
            if (error is System.ComponentModel.Win32Exception or IOException)
            {
                toy = null;
                Pause();
                Log("Use Refresh USB to check the connection before the next test.");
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
        SetControls();
        if (status is not null) connection.Text = status;
    }

    private void SetControls()
    {
        bool ready = !busy && !quitting && toy is not null;
        refresh.Enabled = !busy && !quitting;
        send.Enabled = ready;
        clear.Enabled = ready;
        usbInterface.Enabled = !busy;
        hex.Enabled = !busy;
        clearAfterPulse.Enabled = !busy;
        foreach (Button button in actions) button.Enabled = ready && profile is not null;
        foreach (Button button in outputs) button.Enabled = ready && hardwareTests.Count == 3;
        character.Enabled = !busy && !quitting && configuration is not null;
        effects.Enabled = ready && profile is not null;
        playEffect.Enabled = effects.Enabled;
        withSound.Enabled = !busy && profile is not null;
        stop.Enabled = activeAction is not null || (!busy && profile is not null);
        on.Enabled = !quitting && !busy && !running;
        on.Checked = running;
        pause.Enabled = !quitting && running;
        pause.Checked = !running;
        quit.Enabled = !quitting;
        debug.Enabled = !quitting;
        string characterName = profile?.Name ?? "IZMO";
        tray.Text = $"{characterName} · {(running ? "On" : "Paused")}";
        connection.ForeColor = ready ? Color.FromArgb(32, 102, 68) : ink;
        connection.Text = ready ? (running ? "Connected · On" : "Connected · Paused") : "Toy unavailable";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            idle.Dispose();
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
