import AppKit
import Darwin
import Foundation
import MyCursorPetCore
import MyCursorPetOverlay
import MyCursorPetSkin
import UniformTypeIdentifiers

/// Thread-safe token bag removing all `NotificationCenter` & `NSWorkspace` observers
/// deterministically on `removeAll()` and `deinit` without violating `@MainActor` isolation.
private final class NotificationTokenBag: @unchecked Sendable {
    private var entries: [(center: NotificationCenter, token: NSObjectProtocol)] = []

    func add(
        to center: NotificationCenter,
        name: Notification.Name,
        queue: OperationQueue = .main,
        handler: @escaping @Sendable (Notification) -> Void
    ) {
        let token = center.addObserver(forName: name, object: nil, queue: queue, using: handler)
        entries.append((center, token))
    }

    func removeAll() {
        for entry in entries {
            entry.center.removeObserver(entry.token)
        }
        entries.removeAll()
    }

    deinit {
        removeAll()
    }
}

/// Main application runtime orchestrating zero-Accessibility mouse tracking, 60Hz animation/physics,
/// sustained left-drag detection, graceful scroll monitoring, Replace Mode cursor safety,
/// Finder `.petpack` open handling, global hotkey, and bilingual menu bar UI.
@MainActor
public final class PetAppController: NSObject, MenuBarControllerDelegate {
    private let settingsStore = SettingsStore()
    private let skinLoader = SkinLoader()
    private let soundEngine = SoundEngine()
    private let stateMachine = CursorStateMachine()
    private let followerPhysics = FollowerPhysics()
    private let actDirector = ActDirector()
    private var act = ActOutput()
    private let menuBarController = MenuBarController()
    private let notificationTokens = NotificationTokenBag()

    private var overlayPanel: OverlayPanel!
    private var hotkeyManager: HotkeyManager?
    private var frameTimer: Timer?
    private var scrollMonitor: Any?
    private var sigIntSource: DispatchSourceSignal?
    private var sigTermSource: DispatchSourceSignal?

    public private(set) var currentSettings: AppSettings
    public private(set) var currentSkin: LoadedSkin
    public private(set) var availableSkins: [SkinSummary] = []

    private var hasStarted: Bool = false
    private var pendingOpenURLs: [URL] = []

    private var lastTickUptime: TimeInterval = 0
    private var lastMouseYDown: (x: Double, y: Double)? = nil
    private var previousPressedButtons: Int = 0
    /// Pointer motion not yet reported to the state machine, and the time it covers. One event per
    /// frame would hide slow motion and make every threshold depend on refresh rate.
    private var sampledPointer: (x: Double, y: Double)?
    private var sampleMs: Double = 0
    /// Pointer position the pet follows; frozen while it lies dizzy.
    private var followPointer: (x: Double, y: Double)?
    private var pendingScrollDeltaY: Double = 0
    private var pendingScrollDeltaX: Double = 0

    // Sustained left-button drag detection (parity with Windows OverlayWindow.cs: >=280ms & >=40px)
    private var leftWasHeld: Bool = false
    private var leftHeldMs: Double = 0
    private var leftHeldDistPx: Double = 0
    private var syntheticDragActive: Bool = false

    private var isSystemCursorHidden: Bool = false
    private var isMenuOrDialogOpen: Bool = false

    public override init() {
        self.currentSettings = settingsStore.load()
        self.skinLoader.ensureUserSkinsDirectory()
        let discovered = skinLoader.discoverSkins()
        self.availableSkins = discovered
        self.currentSkin = skinLoader.loadSkin(id: currentSettings.skinId) ?? LoadedSkin.makeBuiltInFallback()
        super.init()
    }

    public func start() {
        guard !hasStarted else { return }

        // Align settings skinId with loaded skin if fallback was picked
        if !availableSkins.isEmpty && currentSettings.skinId != currentSkin.id {
            currentSettings.skinId = currentSkin.id
            settingsStore.save(currentSettings)
        }

        configureSkinRuntime(currentSkin)
        configureSoundFromSettings()

        overlayPanel = OverlayPanel(
            skin: currentSkin,
            displaySizePx: currentSettings.displaySizePx,
            language: currentSettings.language
        )

        menuBarController.delegate = self
        menuBarController.rebuildMenu()

        // Respect macOS System Reduced Motion setting
        let reduceMotion = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        stateMachine.step(.setReducedMotion(enabled: reduceMotion, dtMs: 0))

        // Snap pet to initial cursor position before showing panel
        let initialCocoa = NSEvent.mouseLocation
        let initialYDown = ScreenCoordinates.cocoaToYDown(initialCocoa)
        lastMouseYDown = initialYDown
        previousPressedButtons = NSEvent.pressedMouseButtons
        let snapped = followerPhysics.snap(toCursorX: initialYDown.x, cursorY: initialYDown.y)
        overlayPanel.updatePosition(petYDownX: snapped.x, petYDownY: snapped.y)
        stateMachine.step(.pointerMove(x: initialYDown.x, y: initialYDown.y, dtMs: 0))

        if currentSettings.enabled {
            overlayPanel.showOverlay()
            updateSystemCursorVisibility()
        }

        registerGlobalHotkey()
        installScrollMonitorGracefully()
        installLifecycleAndSignalGuards()
        startFrameTimer()
        hasStarted = true

        if !pendingOpenURLs.isEmpty {
            let queued = pendingOpenURLs
            pendingOpenURLs.removeAll()
            handleOpenURLs(queued)
        }
    }

    public func stop() {
        shutdown()
    }

    public func shutdown() {
        frameTimer?.invalidate()
        frameTimer = nil

        if let scrollMonitor {
            NSEvent.removeMonitor(scrollMonitor)
            self.scrollMonitor = nil
        }

        notificationTokens.removeAll()

        hotkeyManager?.unregister()
        hotkeyManager = nil
        soundEngine.stopAll()
        resetDragTracking(emitDragEnd: false)
        restoreSystemCursor()
        overlayPanel?.hideOverlay()

        sigIntSource?.cancel()
        sigIntSource = nil
        sigTermSource?.cancel()
        sigTermSource = nil
        hasStarted = false
    }

    /// Handles `.petpack` / `.zip` files opened via Finder double-click or drag onto app icon.
    public func handleOpenURLs(_ urls: [URL]) {
        guard !urls.isEmpty else { return }
        if !hasStarted {
            pendingOpenURLs.append(contentsOf: urls)
            return
        }

        for url in urls where url.isFileURL {
            let ext = url.pathExtension.lowercased()
            guard ext == "petpack" || ext == "zip" else { continue }
            installAndActivatePetPack(from: url)
        }
    }

    // MARK: - 60Hz Loop (Zero Accessibility Polling)

    private func startFrameTimer() {
        frameTimer?.invalidate()
        lastTickUptime = ProcessInfo.processInfo.systemUptime

        let timer = Timer(timeInterval: 1.0 / 60.0, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.stepFrame()
            }
        }
        // `.common` mode ensures 60Hz continues smoothly even while menus or scrollbars track
        RunLoop.main.add(timer, forMode: .common)
        frameTimer = timer
    }

    private func stepFrame() {
        let now = ProcessInfo.processInfo.systemUptime
        let rawDtMs = max(1.0, min(100.0, (now - lastTickUptime) * 1000.0))
        lastTickUptime = now

        guard currentSettings.enabled else { return }

        // 1. Read global cursor position & mouse button bitmask (0 Accessibility dialogs)
        let cocoaMouse = NSEvent.mouseLocation
        let mouseYDown = ScreenCoordinates.cocoaToYDown(cocoaMouse)
        let buttons = NSEvent.pressedMouseButtons

        let moveDx: Double
        let moveDy: Double
        if let prev = lastMouseYDown {
            moveDx = mouseYDown.x - prev.x
            moveDy = mouseYDown.y - prev.y
        } else {
            moveDx = 0
            moveDy = 0
        }
        let moveDist = hypot(moveDx, moveDy)

        var latestSnapshot = stateMachine.snapshot()

        // Extra movements: petting, idle rituals, pounce, startle. They work with the pet's middle, not its feet.
        let size = Double(currentSettings.displaySizePx)
        let feet = size * 0.38
        let wasHeld = act.hold
        let resting = followerPhysics.state
        let heading = followerPhysics.targetPosition(cursorX: followPointer?.x ?? mouseYDown.x, cursorY: followPointer?.y ?? mouseYDown.y)
        act = actDirector.update(
            ActInput(
                dtMs: rawDtMs, state: latestSnapshot.state, stateElapsedMs: latestSnapshot.stateElapsedMs,
                companion: currentSettings.mode == .companion && !latestSnapshot.reducedMotion, size: size,
                pointerX: mouseYDown.x, pointerY: mouseYDown.y,
                petX: resting.x, petY: resting.y - feet, petVx: resting.vx, petVy: resting.vy,
                targetX: heading.x, targetY: heading.y - feet
            ),
            durations: currentSkin.actDurations
        )
        if act.started, let id = act.act, let cue = currentSkin.manifest.acts?.clips[id.rawValue]?.sound {
            soundEngine.play(cue: cue)
        }
        if act.hold {
            // The pointer is reaching over to the pet: it stays, and the machine sees no motion.
            sampledPointer = mouseYDown
            stateMachine.syncPointer(x: mouseYDown.x, y: mouseYDown.y)
        }

        // 2. Advance deterministic StateMachine clock ONCE via pointerMove or tick
        let sampled = sampledPointer ?? (x: Double(mouseYDown.x), y: Double(mouseYDown.y))
        sampledPointer = sampled
        let pending = hypot(mouseYDown.x - sampled.x, mouseYDown.y - sampled.y)
        sampleMs += rawDtMs
        if pending > 0.01 {
            if sampleMs >= 100 || (sampleMs >= 32 && pending >= 4) {
                latestSnapshot = stateMachine.step(.pointerMove(x: mouseYDown.x, y: mouseYDown.y, dtMs: sampleMs))
                sampledPointer = (x: Double(mouseYDown.x), y: Double(mouseYDown.y))
                sampleMs = 0
                playSnapshotSoundIfNeeded(latestSnapshot)
            }
        } else {
            latestSnapshot = stateMachine.step(.tick(dtMs: sampleMs))
            sampleMs = 0
            playSnapshotSoundIfNeeded(latestSnapshot)
        }
        lastMouseYDown = mouseYDown

        // 3. Rising-edge click detection (dtMs: 0 — clock already advanced in step 2)
        let newlyPressed = buttons & ~previousPressedButtons
        previousPressedButtons = buttons

        if (newlyPressed & (1 << 0)) != 0 {
            latestSnapshot = stateMachine.step(.mouseDown(button: .left, dtMs: 0))
            playSnapshotSoundIfNeeded(latestSnapshot)
        } else if (newlyPressed & (1 << 1)) != 0 {
            latestSnapshot = stateMachine.step(.mouseDown(button: .right, dtMs: 0))
            playSnapshotSoundIfNeeded(latestSnapshot)
        } else if (newlyPressed & (1 << 2)) != 0 {
            latestSnapshot = stateMachine.step(.mouseDown(button: .middle, dtMs: 0))
            playSnapshotSoundIfNeeded(latestSnapshot)
        }

        // 4. Sustained left-button drag -> drag_toy (matches Windows OverlayWindow.cs: >=280ms & >=40px)
        let leftHeld = (buttons & (1 << 0)) != 0
        if leftHeld {
            if !leftWasHeld {
                leftWasHeld = true
                leftHeldMs = 0
                leftHeldDistPx = 0
            } else {
                leftHeldMs += rawDtMs
                leftHeldDistPx += moveDist
                if !syntheticDragActive && leftHeldMs >= 280.0 && leftHeldDistPx >= 40.0 {
                    syntheticDragActive = true
                    latestSnapshot = stateMachine.step(.dragStart(propId: currentSkin.manifest.prop.id, dtMs: 0))
                    playSnapshotSoundIfNeeded(latestSnapshot)
                }
            }
        } else {
            leftWasHeld = false
            leftHeldMs = 0
            leftHeldDistPx = 0
            if syntheticDragActive {
                syntheticDragActive = false
                latestSnapshot = stateMachine.step(.dragEnd(dtMs: 0))
                playSnapshotSoundIfNeeded(latestSnapshot)
            }
        }

        // 5. Optional accumulated scroll wheel events (dtMs: 0 — prevents double-counting rawDtMs!)
        if abs(pendingScrollDeltaY) > 0.01 {
            let dy = pendingScrollDeltaY
            let dx = pendingScrollDeltaX
            pendingScrollDeltaY = 0
            pendingScrollDeltaX = 0
            latestSnapshot = stateMachine.step(.wheel(deltaY: dy, deltaX: dx, dtMs: 0))
            playSnapshotSoundIfNeeded(latestSnapshot)
        }

        // 6. Smooth follower physics & overlay update
        // A dizzy pet stays where it fell unless the pointer has gone far away.
        var follow = followPointer ?? (x: Double(mouseYDown.x), y: Double(mouseYDown.y))
        let isFarAway = hypot(mouseYDown.x - follow.x, mouseYDown.y - follow.y) > size * 4
        if !act.hold && (currentSettings.mode == .replace || latestSnapshot.state != .spin_fall || isFarAway) {
            follow = (x: Double(mouseYDown.x), y: Double(mouseYDown.y))
            if wasHeld { latestSnapshot = stepAfterHold(latestSnapshot, pointer: follow, size: size) }
        }
        followPointer = follow
        let physicsState: FollowerState
        if let leap = act.leap {
            physicsState = followerPhysics.place(atX: leap.x, y: leap.y + feet)
        } else {
            physicsState = followerPhysics.update(
                cursorX: follow.x,
                cursorY: follow.y,
                dtMs: rawDtMs,
                reducedMotion: latestSnapshot.reducedMotion
            )
        }
        overlayPanel.updatePosition(
            petYDownX: physicsState.x,
            petYDownY: physicsState.y
        )

        // Waking up and stretching give way as soon as the pointer leaves the pet behind.
        if latestSnapshot.state == .wake_up || latestSnapshot.state == .stretch {
            let target = followerPhysics.targetPosition(cursorX: follow.x, cursorY: follow.y)
            if hypot(target.x - physicsState.x, target.y - physicsState.y) > size {
                latestSnapshot = stateMachine.step(.forceState(state: .idle, dtMs: 0))
            }
        }
        overlayPanel.petView.update(snapshot: latestSnapshot, clockSec: now, speedPxPerSec: physicsState.speedPxPerSec, act: act)
    }

    /// Let go after a hold with the pointer barely moving: the pet walks over instead of sliding.
    private func stepAfterHold(_ snapshot: StateSnapshot, pointer: (x: Double, y: Double), size: Double) -> StateSnapshot {
        let target = followerPhysics.targetPosition(cursorX: pointer.x, cursorY: pointer.y)
        let dx = target.x - followerPhysics.state.x
        let dy = target.y - followerPhysics.state.y
        let gap = hypot(dx, dy) / size
        let isUp = snapshot.state == .idle || snapshot.state == .sit || snapshot.state == .lie_down
        guard gap >= 0.25, act.speed <= 60, isUp else { return snapshot }
        let moved = stateMachine.step(.forceState(state: gap > 3 ? .run : .walk, direction: PetDirection.fromDelta(dx: dx, dy: dy), durationMs: 260, dtMs: 0))
        playSnapshotSoundIfNeeded(moved)
        return moved
    }

    private func resetDragTracking(emitDragEnd: Bool) {
        leftWasHeld = false
        leftHeldMs = 0
        leftHeldDistPx = 0
        if syntheticDragActive {
            syntheticDragActive = false
            if emitDragEnd {
                let snap = stateMachine.step(.dragEnd(dtMs: 0))
                overlayPanel?.petView.update(snapshot: snap, clockSec: ProcessInfo.processInfo.systemUptime)
            }
        }
    }

    private func playSnapshotSoundIfNeeded(_ snapshot: StateSnapshot) {
        if let cue = snapshot.sound {
            soundEngine.play(cue: cue)
        }
    }

    // MARK: - Hotkey, Optional Scroll Monitor & Cursor Safety Guards

    private func registerGlobalHotkey() {
        let manager = HotkeyManager { [weak self] in
            self?.menuBarDidToggleEnabled()
        }
        _ = manager.registerToggleShortcut()
        self.hotkeyManager = manager
    }

    /// Subscribes to global scroll wheel events opportunistically without ever prompting Accessibility dialogs.
    private func installScrollMonitorGracefully() {
        scrollMonitor = NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel) { [weak self] event in
            let rawDeltaY = event.hasPreciseScrollingDeltas
                ? Double(event.scrollingDeltaY)
                : Double(event.scrollingDeltaY) * 12.0
            let rawDeltaX = event.hasPreciseScrollingDeltas
                ? Double(event.scrollingDeltaX)
                : Double(event.scrollingDeltaX) * 12.0
            guard abs(rawDeltaY) > 0.01 else { return }
            Task { @MainActor [weak self] in
                guard let self, self.currentSettings.enabled else { return }
                // AppKit reports scroll-up as positive; the state machine follows the DOM (down is positive).
                self.pendingScrollDeltaY -= rawDeltaY
                self.pendingScrollDeltaX -= rawDeltaX
            }
        }
    }

    private func installLifecycleAndSignalGuards() {
        notificationTokens.removeAll()

        // NOTE: As an `.accessory` (`LSUIElement=true`) overlay app, we intentionally do NOT break
        // Replace Mode on `willResignActive`. Instead, we temporarily reveal the cursor during menus/dialogs
        // and guarantee restoration on Companion Mode, Pause/Hotkey (`Ctrl+Opt+Cmd+P`), Quit, and SIGINT/SIGTERM.
        notificationTokens.add(
            to: NotificationCenter.default,
            name: NSApplication.willTerminateNotification
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.shutdown()
            }
        }

        notificationTokens.add(
            to: NSWorkspace.shared.notificationCenter,
            name: NSWorkspace.accessibilityDisplayOptionsDidChangeNotification
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.handleAccessibilityOptionsChanged()
            }
        }

        // Restore cursor safely on SIGINT / SIGTERM
        signal(SIGINT, SIG_IGN)
        signal(SIGTERM, SIG_IGN)

        let intSource = DispatchSource.makeSignalSource(signal: SIGINT, queue: .main)
        intSource.setEventHandler { [weak self] in
            Task { @MainActor in
                self?.shutdown()
                NSApplication.shared.terminate(nil)
            }
        }
        intSource.resume()
        self.sigIntSource = intSource

        let termSource = DispatchSource.makeSignalSource(signal: SIGTERM, queue: .main)
        termSource.setEventHandler { [weak self] in
            Task { @MainActor in
                self?.shutdown()
                NSApplication.shared.terminate(nil)
            }
        }
        termSource.resume()
        self.sigTermSource = termSource
    }

    private func handleAccessibilityOptionsChanged() {
        let reduced = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        let snap = stateMachine.step(.setReducedMotion(enabled: reduced, dtMs: 0))
        overlayPanel?.petView.update(snapshot: snap, clockSec: ProcessInfo.processInfo.systemUptime)
    }

    private func updateSystemCursorVisibility() {
        let shouldHide = currentSettings.enabled && currentSettings.mode == .replace && !isMenuOrDialogOpen
        if shouldHide && !isSystemCursorHidden {
            NSCursor.hide()
            isSystemCursorHidden = true
        } else if !shouldHide && isSystemCursorHidden {
            NSCursor.unhide()
            isSystemCursorHidden = false
        }
    }

    private func restoreSystemCursor() {
        if isSystemCursorHidden {
            NSCursor.unhide()
            isSystemCursorHidden = false
        }
    }

    // MARK: - Skin & Settings Configuration

    private func configureSkinRuntime(_ skin: LoadedSkin) {
        let offset = skin.manifest.resolvedCompanionOffset
        // The offset addresses the pet's middle and grows with its size, so it stays clear of the arrow.
        let size = Double(currentSettings.displaySizePx)
        followerPhysics.config.companionOffsetX = offset.x * size / 64.0
        followerPhysics.config.companionOffsetY = offset.y * size / 64.0 + size * 0.38
        followerPhysics.mode = currentSettings.mode
        soundEngine.configure(for: skin)
    }

    private func configureSoundFromSettings() {
        soundEngine.isMuted = !currentSettings.soundEnabled
        soundEngine.volume = Float(currentSettings.volume)
    }

    private func installAndActivatePetPack(from archiveURL: URL) {
        isMenuOrDialogOpen = true
        restoreSystemCursor()
        defer {
            isMenuOrDialogOpen = false
            updateSystemCursorVisibility()
        }

        if #available(macOS 14.0, *) {
            NSApp.activate()
        } else {
            NSApp.activate(ignoringOtherApps: true)
        }

        do {
            let installed = try skinLoader.installPetPack(from: archiveURL)
            availableSkins = skinLoader.discoverSkins()
            currentSkin = installed
            currentSettings.skinId = installed.id
            settingsStore.save(currentSettings)

            configureSkinRuntime(installed)
            overlayPanel.petView.skin = installed
            menuBarController.rebuildMenu()

            let alert = NSAlert()
            alert.alertStyle = .informational
            alert.messageText = L10n.importSuccessTitle(currentSettings.language)
            alert.informativeText = L10n.importSuccessBody(
                name: installed.manifest.name.text(for: currentSettings.language),
                lang: currentSettings.language
            )
            alert.addButton(withTitle: L10n.okButton(currentSettings.language))
            alert.runModal()
        } catch {
            let alert = NSAlert()
            alert.alertStyle = .warning
            alert.messageText = L10n.importErrorTitle(currentSettings.language)
            alert.informativeText = error.localizedDescription
            alert.addButton(withTitle: L10n.okButton(currentSettings.language))
            alert.runModal()
        }
    }

    // MARK: - MenuBarControllerDelegate

    public func menuBarDidToggleEnabled() {
        currentSettings.enabled.toggle()
        settingsStore.save(currentSettings)

        if currentSettings.enabled {
            let mouseYDown = ScreenCoordinates.cocoaToYDown(NSEvent.mouseLocation)
            lastMouseYDown = mouseYDown
            previousPressedButtons = NSEvent.pressedMouseButtons
            let snapped = followerPhysics.snap(toCursorX: mouseYDown.x, cursorY: mouseYDown.y)
            overlayPanel.updatePosition(petYDownX: snapped.x, petYDownY: snapped.y)
            overlayPanel.showOverlay()
        } else {
            resetDragTracking(emitDragEnd: true)
            restoreSystemCursor()
            overlayPanel.hideOverlay()
        }

        updateSystemCursorVisibility()
        menuBarController.rebuildMenu()
    }

    public func menuBarDidSelectSkin(id: String) {
        guard let loaded = skinLoader.loadSkin(id: id) else { return }
        resetDragTracking(emitDragEnd: true)
        currentSkin = loaded
        currentSettings.skinId = loaded.id
        settingsStore.save(currentSettings)

        configureSkinRuntime(loaded)
        overlayPanel.petView.skin = loaded
        menuBarController.rebuildMenu()
    }

    public func menuBarDidSelectMode(_ mode: CursorMode) {
        currentSettings.mode = mode
        settingsStore.save(currentSettings)
        followerPhysics.mode = mode
        if mode == .companion {
            restoreSystemCursor()
        }
        updateSystemCursorVisibility()
        menuBarController.rebuildMenu()
    }

    public func menuBarDidSelectDisplaySize(_ sizePx: Int) {
        currentSettings.displaySizePx = max(24, min(256, sizePx))
        settingsStore.save(currentSettings)
        overlayPanel.resize(forDisplaySizePx: currentSettings.displaySizePx)
        configureSkinRuntime(currentSkin)
        menuBarController.rebuildMenu()
    }

    public func menuBarDidToggleSound() {
        currentSettings.soundEnabled.toggle()
        settingsStore.save(currentSettings)
        configureSoundFromSettings()
        menuBarController.rebuildMenu()
    }

    public func menuBarDidSelectVolume(_ volume: Double) {
        currentSettings.volume = max(0.0, min(1.0, volume))
        currentSettings.soundEnabled = currentSettings.volume > 0
        settingsStore.save(currentSettings)
        configureSoundFromSettings()
        menuBarController.rebuildMenu()
    }

    public func menuBarDidTriggerTestVoice() {
        let vol = currentSettings.soundEnabled ? currentSettings.volume : 0.0
        let snap = stateMachine.step(.voiceTrigger(volume: vol, dtMs: 0))
        playSnapshotSoundIfNeeded(snap)
        overlayPanel.petView.update(snapshot: snap, clockSec: ProcessInfo.processInfo.systemUptime)
    }

    public func menuBarDidSelectLanguage(_ language: AppLanguage) {
        currentSettings.language = language
        settingsStore.save(currentSettings)
        overlayPanel.petView.language = language
        menuBarController.rebuildMenu()
    }

    public func menuBarDidRequestImportPetPack() {
        isMenuOrDialogOpen = true
        restoreSystemCursor()

        let panel = NSOpenPanel()
        panel.title = L10n.importPanelTitle(currentSettings.language)
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false

        var allowedTypes: [UTType] = [.zip]
        if let petPackType = UTType(filenameExtension: "petpack") {
            allowedTypes.insert(petPackType, at: 0)
        }
        panel.allowedContentTypes = allowedTypes

        if #available(macOS 14.0, *) {
            NSApp.activate()
        } else {
            NSApp.activate(ignoringOtherApps: true)
        }

        let response = panel.runModal()
        isMenuOrDialogOpen = false
        updateSystemCursorVisibility()

        guard response == .OK, let selectedURL = panel.url else { return }
        installAndActivatePetPack(from: selectedURL)
    }

    public func menuBarDidRequestOpenSkinsFolder() {
        skinLoader.ensureUserSkinsDirectory()
        NSWorkspace.shared.open(SkinLoader.userSkinsDirectory)
    }

    public func menuBarDidRequestReloadSkins() {
        availableSkins = skinLoader.discoverSkins()
        if let reloaded = skinLoader.loadSkin(id: currentSettings.skinId) {
            currentSkin = reloaded
            configureSkinRuntime(reloaded)
            overlayPanel.petView.skin = reloaded
        }
        menuBarController.rebuildMenu()
    }

    public func menuBarDidRequestQuit() {
        shutdown()
        NSApplication.shared.terminate(nil)
    }

    public func menuBarWillOpenMenu() {
        isMenuOrDialogOpen = true
        restoreSystemCursor()
    }

    public func menuBarDidCloseMenu() {
        isMenuOrDialogOpen = false
        updateSystemCursorVisibility()
    }
}
