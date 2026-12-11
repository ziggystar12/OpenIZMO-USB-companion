import AppKit
import UniformTypeIdentifiers

@main
struct OpenIZMO {
    @MainActor static func main() {
        if CommandLine.arguments.dropFirst().elementsEqual(["--check"]) {
            do { try checkResources() }
            catch {
                fputs("OpenIZMO check failed. \(error.localizedDescription)\n", stderr)
                exit(1)
            }
            return
        }

        let application = NSApplication.shared
        let delegate = AppDelegate()
        application.delegate = delegate
        application.setActivationPolicy(.accessory)
        withExtendedLifetime(delegate) { application.run() }
    }

    static func checkResources() throws {
        let pack = try IzmoSoundPack.loadBuiltIn()
        for name in ["start.wav", "key.wav", "space.wav", "return.wav", "idle.wav", "end.wav"] {
            print("\(name) \(try pack.duration(of: name)) seconds")
        }
        for profile in try IzmoProfile.load() {
            let actions = profile.effects + profile.hardwareTests
            guard profile.soundName(for: profile.idleAction(), pack: pack) == "idle.wav",
                profile.soundName(for: profile.introduction, pack: pack) == "start.wav",
                profile.soundName(for: profile.exit, pack: pack) == "end.wav",
                profile.soundName(for: profile.effects[0], pack: pack) == "space.wav",
                profile.soundName(for: profile.effects[3], pack: pack) == "return.wav" else {
                throw CocoaError(.fileReadCorruptFile)
            }
            for key in IzmoTypingKey.allCases {
                let pulse = profile.typingPulse(key)
                guard profile.customTypingCue(key, pack: pack) == key.cue,
                    pulse.steps.count == 2, pulse.steps[0].state != .max,
                    pulse.steps[1].state == .max, pulse.steps[1].milliseconds == 100 else {
                    throw CocoaError(.fileReadCorruptFile)
                }
            }
            print("\(profile.name) \(actions.count) actions, \(actions.reduce(0) { $0 + $1.steps.count }) steps")
        }
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let defaults = UserDefaults.standard
    private let keyboard = KeyboardMonitor()
    private let player = IzmoSoundPlayer()
    private var profiles: [IzmoProfile] = []
    private var selectedProfile = 0
    private var profile: IzmoProfile { profiles[selectedProfile] }
    private var builtInSounds: IzmoSoundPack?
    private var soundPack: IzmoSoundPack?
    private var figures: [USBFigure] = []
    private var pairedFigure: USBFigure? { figures.first { $0.id == defaults.string(forKey: "PairedFigure") } }
    private var timer: Timer?
    private var actionTask: Task<Void, Never>?
    private var typingMotionActive = false
    private var wandActive = false
    private var supportsWandModes: Bool { !profiles.isEmpty && profile.id == "helloKitty" }
    private static let wandOnState: UInt8 = 0xDF
    private var running = false
    private var terminating = false
    private var nextTypingMotion = 0.0
    private var nextIdle = 0.0
    private var idleIndex = 0
    private let idleIntervals: [TimeInterval] = [60, 300, 420, 600]
    private var statusItem: NSStatusItem?
    private var window: NSWindow?
    private var previews: [IzmoAction] = []

    private let character = NSPopUpButton()
    private let connected = NSTextField(wrappingLabelWithString: "")
    private let activity = NSTextField(wrappingLabelWithString: "")
    private let soundLabel = NSTextField(wrappingLabelWithString: "")
    private let effects = NSPopUpButton()
    private let hardwareTests = NSPopUpButton()
    private let playSounds = NSButton(checkboxWithTitle: "Play sounds", target: nil, action: nil)
    private lazy var pairButton = button("Pair USB Figure…", #selector(pairFigure))
    private lazy var onButton = button("On", #selector(turnOn))
    private lazy var pauseButton = button("Pause", #selector(turnOff))
    private lazy var previewButton = button("Play Effect", #selector(preview))
    private lazy var testButton = button("Run Test", #selector(runHardwareTest))
    private lazy var hardwareTestRow = row([NSTextField(labelWithString: "Hardware Tests"), hardwareTests, testButton])
    private lazy var wandOnButton = button("Wand On", #selector(turnWandOn))
    private lazy var flashWandButton = button("Flash Wand", #selector(flashWand))
    private lazy var wandOffButton = button("Wand Off", #selector(turnWandOff))
    private lazy var wandRow = row([NSTextField(labelWithString: "Wand"), wandOnButton, flashWandButton, wandOffButton])
    private lazy var stopButton = button("Stop", #selector(stop))
    private lazy var soundButton = button("Browse Sound Pack…", #selector(browseSound))
    private lazy var resetSoundButton = button("Use Built-in Sounds", #selector(resetSound))
    private lazy var on = menuItem("On", #selector(turnOn))
    private lazy var pause = menuItem("Pause", #selector(turnOff))

    func applicationDidFinishLaunching(_ notification: Notification) {
        do {
            profiles = try IzmoProfile.load()
            builtInSounds = try IzmoSoundPack.loadBuiltIn()
        } catch {
            showAlert("OpenIZMO could not start", error.localizedDescription)
            NSApp.terminate(nil)
            return
        }

        selectedProfile = profiles.firstIndex { $0.id == defaults.string(forKey: "Character") } ?? 0
        playSounds.state = .on
        playSounds.target = self
        playSounds.action = #selector(updateControls)
        character.addItems(withTitles: profiles.map(\.name))
        character.selectItem(at: selectedProfile)
        character.target = self
        character.action = #selector(changeCharacter)
        effects.target = self
        effects.action = #selector(updateControls)
        hardwareTests.target = self
        hardwareTests.action = #selector(updateControls)
        hardwareTests.setAccessibilityLabel("Hardware Tests")
        installMenu()
        loadSoundPreference()
        refreshUSB()
        if pairedFigure == nil { openSettings() }
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.tick() }
        }
    }

    private func installMenu() {
        let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let icon = NSImage(systemSymbolName: "sparkles", accessibilityDescription: "OpenIZMO") {
            icon.isTemplate = true
            statusItem.button?.image = icon
        } else {
            statusItem.button?.title = "OpenIZMO"
        }
        let menu = NSMenu()
        menu.autoenablesItems = false
        menu.addItem(on)
        menu.addItem(pause)
        menu.addItem(menuItem("Settings…", #selector(openSettings)))
        menu.addItem(menuItem("About OpenIZMO", #selector(showAbout)))
        menu.addItem(.separator())
        menu.addItem(menuItem("Quit OpenIZMO", #selector(quit), key: "q"))
        statusItem.menu = menu
        self.statusItem = statusItem
    }

    @objc private func openSettings() {
        if window == nil {
            let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 520, height: 485),
                styleMask: [.titled, .closable], backing: .buffered, defer: false)
            window.title = "OpenIZMO Settings"
            window.isReleasedWhenClosed = false
            window.center()

            let controls = NSStackView(views: [
                connected,
                row([pairButton, button("Refresh USB", #selector(refreshUSB))]),
                row([NSTextField(labelWithString: "Typing reactions"), onButton, pauseButton]),
                row([NSTextField(labelWithString: "Character"), character]),
                soundLabel, row([soundButton, resetSoundButton]),
                row([effects, previewButton]),
                hardwareTestRow,
                wandRow,
                row([playSounds, button("About OpenIZMO", #selector(showAbout))]),
                row([stopButton, activity]),
            ])
            controls.orientation = .vertical
            controls.alignment = .leading
            controls.spacing = 12
            let content = NSView()
            controls.translatesAutoresizingMaskIntoConstraints = false
            content.addSubview(controls)
            NSLayoutConstraint.activate([
                controls.topAnchor.constraint(equalTo: content.topAnchor, constant: 20),
                controls.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 20),
                controls.trailingAnchor.constraint(lessThanOrEqualTo: content.trailingAnchor, constant: -20),
                controls.bottomAnchor.constraint(lessThanOrEqualTo: content.bottomAnchor, constant: -18),
                activity.widthAnchor.constraint(lessThanOrEqualToConstant: 400),
                soundLabel.widthAnchor.constraint(lessThanOrEqualToConstant: 478),
            ])
            window.contentView = content
            self.window = window
        }
        updateControls()
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    @objc private func refreshUSB() {
        guard actionTask == nil else { return }
        let previousFigure = pairedFigure
        figures = IzmoUSB.findFigures()
        if let previousFigure, pairedFigure != previousFigure, running {
            turnOff()
            activity.stringValue = "USB figure disconnected. Turn reactions on again after reconnecting."
        }
        updateControls()
    }

    @objc private func pairFigure() {
        refreshUSB()
        guard !figures.isEmpty else {
            showAlert("Connect your IZMO figure", "Plug it into a USB port and try again.")
            return
        }
        let available = figures
        let alert = NSAlert()
        alert.messageText = "Confirm your connected IZMO figure"
        alert.informativeText = available.count == 1 ? "Is this your Hello Kitty or Stewie IZMO?" :
            "Choose your IZMO. If you’re unsure which USB device is the figure, disconnect the other devices and refresh."
        let devices = NSPopUpButton(frame: NSRect(x: 0, y: 0, width: 300, height: 28), pullsDown: false)
        devices.addItems(withTitles: available.map(\.displayName))
        alert.accessoryView = devices
        alert.addButton(withTitle: "Pair")
        alert.addButton(withTitle: "Cancel")
        guard alert.runModal() == .alertFirstButtonReturn, devices.indexOfSelectedItem >= 0 else { return }
        let selected = available[devices.indexOfSelectedItem]
        figures = IzmoUSB.findFigures()
        guard figures.contains(selected) else {
            activity.stringValue = "The selected USB figure disconnected. Refresh and pair again."
            updateControls()
            return
        }
        if running { turnOff() }
        defaults.set(selected.id, forKey: "PairedFigure")
        activity.stringValue = "USB figure paired. Choose On to enable reactions."
        updateControls()
    }

    @objc private func changeCharacter() {
        guard profiles.indices.contains(character.indexOfSelectedItem) else { return }
        selectedProfile = character.indexOfSelectedItem
        defaults.set(profile.id, forKey: "Character")
        loadSoundPreference()
        scheduleIdle()
    }

    private var soundKey: String { "SoundPack.\(profile.id)" }

    private func loadSoundPreference() {
        if let path = defaults.string(forKey: soundKey) {
            do {
                try useSoundPack(URL(fileURLWithPath: path))
                return
            } catch {
                activity.stringValue = "Couldn’t open the selected pack. \(error.localizedDescription)"
            }
        }
        soundPack = builtInSounds
        soundLabel.stringValue = "Sound pack · Built-in sounds"
        rebuildPreviews()
    }

    @objc private func browseSound() {
        let panel = NSOpenPanel()
        panel.title = "Choose an IZMO Sound Pack"
        panel.canChooseDirectories = false
        panel.allowedContentTypes = [.zip, UTType(filenameExtension: "knzf") ?? .data]
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do {
            try useSoundPack(url)
            defaults.set(url.path, forKey: soundKey)
            activity.stringValue = "Sound pack selected."
            updateControls()
        } catch {
            showAlert("Couldn’t open the sound pack", error.localizedDescription)
        }
    }

    private func useSoundPack(_ url: URL) throws {
        soundPack = try IzmoSoundPack.load(from: url)
        soundLabel.stringValue = "Sound pack · \(url.lastPathComponent)"
        rebuildPreviews()
    }

    @objc private func resetSound() {
        defaults.removeObject(forKey: soundKey)
        loadSoundPreference()
        activity.stringValue = "Built-in sounds selected."
    }

    private func rebuildPreviews() {
        if let soundPack, let builtInSounds { player.prepareTyping(profile: profile, pack: soundPack, builtIn: builtInSounds) }
        let tests = profile.hardwareTests
        hardwareTests.removeAllItems()
        hardwareTests.addItems(withTitles: tests.map(\.name))
        if !tests.isEmpty { hardwareTests.selectItem(at: 0) }
        hardwareTestRow.isHidden = tests.isEmpty

        previews = profile.effects + profile.idlePreviews
        let motionNames = Set((previews + tests).map { $0.sound.lowercased() })
        previews += (soundPack?.names ?? []).filter { !motionNames.contains($0.lowercased()) }.map {
            IzmoAction(name: "Sound only · \($0)", sound: $0, steps: [])
        }
        effects.removeAllItems()
        effects.addItems(withTitles: previews.map(\.name))
        effects.selectItem(at: 1)
        updateControls()
    }

    @objc private func updateControls() {
        let busy = actionTask != nil
        let available = !busy && !terminating
        let validEffect = previews.indices.contains(effects.indexOfSelectedItem)
        let soundOnly = validEffect && previews[effects.indexOfSelectedItem].steps.isEmpty
        let paired = pairedFigure != nil
        connected.stringValue = paired ? "USB figure connected · \(running ? "On" : "Paused")" :
            figures.isEmpty ? "Connect your USB figure" : "USB figure detected · Confirm pairing"
        on.state = running ? .on : .off
        on.isEnabled = available && !running && !profiles.isEmpty
        onButton.isEnabled = on.isEnabled
        pause.state = running ? .off : .on
        pause.isEnabled = (running || wandActive) && !terminating
        pauseButton.isEnabled = pause.isEnabled
        statusItem?.button?.toolTip = "OpenIZMO · \(running ? "On" : "Paused")"
        pairButton.isEnabled = available && !figures.isEmpty
        character.isEnabled = available
        soundButton.isEnabled = available
        resetSoundButton.isEnabled = available && !profiles.isEmpty && defaults.string(forKey: soundKey) != nil
        effects.isEnabled = available
        playSounds.isEnabled = available
        previewButton.isEnabled = available && validEffect && (soundOnly ? playSounds.state == .on : paired)
        hardwareTests.isEnabled = available && !hardwareTestRow.isHidden
        testButton.isEnabled = hardwareTests.isEnabled && paired && hardwareTests.indexOfSelectedItem >= 0
        let showWand = supportsWandModes
        wandRow.isHidden = !showWand
        wandOnButton.isEnabled = showWand && available && paired
        flashWandButton.isEnabled = wandOnButton.isEnabled
        wandOffButton.isEnabled = showWand && !terminating && (wandActive || (available && paired))
        stopButton.isEnabled = busy && !terminating
    }

    @objc private func turnOn() {
        refreshUSB()
        guard pairedFigure != nil else {
            activity.stringValue = "Pair your USB figure to enable reactions."
            openSettings()
            return
        }
        guard keyboard.start(onKey: { [weak self] key in self?.handleKey(key) }) else {
            openSettings()
            showAlert("Allow typing reactions", "Enable OpenIZMO in System Settings › Privacy & Security › Input Monitoring, then reopen the app and choose On.")
            return
        }
        running = true
        scheduleIdle()
        perform(profile.introduction)
    }

    @objc private func turnOff() {
        running = false
        keyboard.stop()
        stop()
        updateControls()
    }

    @objc private func preview() {
        if previews.indices.contains(effects.indexOfSelectedItem) { perform(previews[effects.indexOfSelectedItem]) }
    }

    @objc private func runHardwareTest() {
        guard pairedFigure != nil else { return }
        let index = hardwareTests.indexOfSelectedItem
        if profile.hardwareTests.indices.contains(index) { perform(profile.hardwareTests[index]) }
    }

    @objc private func turnWandOn() { startWand(flashing: false) }
    @objc private func flashWand() { startWand(flashing: true) }

    @objc private func turnWandOff() {
        if wandActive {
            stop()
        } else if supportsWandModes && !terminating {
            perform(IzmoAction(name: "Wand Off", sound: "", steps: [IzmoStep(milliseconds: 0, state: .max)]))
        }
    }

    private func startWand(flashing: Bool) {
        guard supportsWandModes, !terminating, actionTask == nil, let figure = pairedFigure else { return }
        player.stopTyping()
        wandActive = true
        actionTask = Task { [self] in
            await playWand(on: figure, flashing: flashing)
            wandActive = false
            actionTask = nil
            scheduleIdle()
            refreshUSB()
        }
        updateControls()
    }

    private func playWand(on figure: USBFigure, flashing: Bool) async {
        var state = Self.wandOnState
        var attemptedWrite = false
        do {
            try Task.checkCancellation()
            attemptedWrite = true
            try await Self.write(state, to: figure)
            activity.stringValue = flashing ? "Wand flashing." : "Wand on."
            while true {
                try await Task.sleep(nanoseconds: flashing ? 400_000_000 : 2_000_000_000)
                try Task.checkCancellation()
                if flashing {
                    state = state == .max ? Self.wandOnState : .max
                    try await Self.write(state, to: figure)
                } else {
                    let attached = await Task.detached { IzmoUSB.findFigures().contains(figure) }.value
                    guard attached else { throw WandError.disconnected }
                }
            }
        } catch {
            var failure: Error? = error is CancellationError ? nil : error
            if attemptedWrite {
                // The transport checks the original registry entries again before writing.
                do { try await Self.write(.max, to: figure) }
                catch { failure = failure ?? error }
            }
            if let failure {
                running = false
                keyboard.stop()
                activity.stringValue = "Wand action stopped. \(failure.localizedDescription)"
            } else {
                activity.stringValue = "Wand off."
            }
        }
    }

    private enum WandError: LocalizedError {
        case disconnected

        var errorDescription: String? { "The selected IZMO is no longer connected." }
    }

    @objc private func stop() {
        actionTask?.cancel()
        player.stop()
        player.stopTyping()
    }

    private func handleKey(_ key: Int) {
        guard running && !terminating else { return }
        scheduleIdle()
        guard window?.isKeyWindow != true, pairedFigure != nil, actionTask == nil || typingMotionActive else { return }
        let type = IzmoTypingKey(keyCode: key)
        if playSounds.state == .on { player.playTyping(type) }
        let now = ProcessInfo.processInfo.systemUptime
        guard actionTask == nil, now >= nextTypingMotion else { return }
        nextTypingMotion = now + 0.16
        perform(profile.typingPulse(type), typingPulse: true)
    }

    private func scheduleIdle() {
        nextIdle = ProcessInfo.processInfo.systemUptime + 180
        idleIndex = 0
    }

    private func tick() {
        guard !terminating && actionTask == nil else { return }
        refreshUSB()
        let now = ProcessInfo.processInfo.systemUptime
        if running && now >= nextIdle {
            nextIdle = now + idleIntervals[idleIndex]
            idleIndex = (idleIndex + 1) % idleIntervals.count
            perform(profile.idleAction())
        }
    }

    private func perform(_ action: IzmoAction, typingPulse: Bool = false) {
        guard actionTask == nil else { return }
        let figure = pairedFigure
        guard figure != nil || action.steps.isEmpty else { return }
        if !typingPulse { player.stopTyping() }
        typingMotionActive = typingPulse
        actionTask = Task { [self] in
            await play(action, figure: figure, typingPulse: typingPulse)
            typingMotionActive = false
            actionTask = nil
            updateControls()
        }
        updateControls()
    }

    private func play(_ action: IzmoAction, figure: USBFigure?, typingPulse: Bool = false) async {
        let start = ProcessInfo.processInfo.systemUptime
        var soundEnd: TimeInterval = 0
        var lastState: UInt8?
        if !typingPulse { activity.stringValue = "Playing \(action.name)." }
        do {
            try Task.checkCancellation()
            if playSounds.state == .on, let pack = soundPack, let name = profile.soundName(for: action, pack: pack) {
                do {
                    let duration = try pack.duration(of: name)
                    try player.play(name, from: pack)
                    soundEnd = ProcessInfo.processInfo.systemUptime + duration
                } catch {
                    activity.stringValue = "Audio unavailable. \(error.localizedDescription)"
                }
            }
            if let figure {
                for step in action.steps {
                    try await wait(until: start + Double(step.milliseconds) / 1000)
                    try Task.checkCancellation()
                    lastState = step.state
                    try await Self.write(step.state, to: figure)
                }
            }
            try await wait(until: soundEnd)
            if !typingPulse { activity.stringValue = "\(action.name) finished." }
        } catch {
            player.stop()
            if let figure, let lastState, lastState != .max { try? await Self.write(.max, to: figure) }
            if error is CancellationError {
                if !typingPulse { activity.stringValue = "Action stopped." }
            } else {
                player.stopTyping()
                activity.stringValue = "USB action stopped. \(error.localizedDescription)"
                running = false
                keyboard.stop()
            }
        }
    }

    private func wait(until deadline: TimeInterval) async throws {
        let delay = deadline - ProcessInfo.processInfo.systemUptime
        if delay > 0 { try await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000)) }
    }

    private static func write(_ state: UInt8, to figure: USBFigure) async throws {
        try await Task.detached { try IzmoUSB.write(state: state, to: figure) }.value
    }

    @objc private func quit() { NSApp.terminate(nil) }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard !terminating else { return .terminateLater }
        let wasRunning = running
        let figure = pairedFigure
        let active = actionTask
        terminating = true
        timer?.invalidate()
        turnOff()
        guard active != nil || wasRunning else { return .terminateNow }
        Task { [self] in
            await active?.value
            if wasRunning, let figure { await play(profile.exit, figure: figure) }
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }

    private func button(_ title: String, _ action: Selector) -> NSButton {
        NSButton(title: title, target: self, action: action)
    }

    private func menuItem(_ title: String, _ action: Selector, key: String = "") -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: key)
        item.target = self
        return item
    }

    private func row(_ views: [NSView]) -> NSStackView {
        let row = NSStackView(views: views)
        row.orientation = .horizontal
        row.spacing = 8
        return row
    }

    @objc private func showAbout() {
        let name = "Rafael Rivera"
        let article = "https://withinrafael.com/2011/08/13/the-case-of-the-broken-hello-kitty-izmo-toy-part-2-of-2/"
        let text = "By John Swiderski - Mean Hamster Software\n\nSpecial Thanks To\n\(name)"
        let paragraph = NSMutableParagraphStyle()
        paragraph.alignment = .center
        let credits = NSMutableAttributedString(string: text, attributes: [
            .font: NSFont.systemFont(ofSize: NSFont.systemFontSize),
            .paragraphStyle: paragraph,
        ])
        credits.addAttribute(.link, value: article, range: (text as NSString).range(of: name))
        NSApp.activate(ignoringOtherApps: true)
        NSApp.orderFrontStandardAboutPanel(options: [.credits: credits])
    }

    private func showAlert(_ title: String, _ message: String) {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        alert.addButton(withTitle: "OK")
        alert.runModal()
    }
}
