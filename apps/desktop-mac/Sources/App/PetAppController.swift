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

/// Transfers a uniquely owned value across an async actor boundary when the producing task
/// never accesses it again after returning.
private struct SendableTransfer<Value>: @unchecked Sendable {
    let value: Value
}

/// Main application runtime orchestrating zero-Accessibility mouse tracking, adaptive 60/30/15Hz animation/physics,
/// sustained left-drag detection, graceful scroll monitoring, Replace Mode cursor safety,
/// Finder `.petpack` open handling, global hotkey, and bilingual menu bar UI.
@MainActor
public final class PetAppController: NSObject, MenuBarControllerDelegate {
    private static let stoppableStateCues: [PetState: String] = [
        .sleep: "sleep",
        .purr_turn: "purr_turn",
        .roll: "roll",
        .loading: "loading",
        .drag_toy: "drag_toy",
    ]

    private let settingsStore = SettingsStore()
    private let skinLoader = SkinLoader()
    private let soundEngine = SoundEngine()
    private let stateMachine = CursorStateMachine()
    private let followerPhysics = FollowerPhysics()
    private var actDirector = ActDirector()
    private var act = ActOutput()
    private var toy = ThrowToy()
    private var desktopSense = DesktopSense()
    private let menuBarController = MenuBarController()
    private let notificationTokens = NotificationTokenBag()

    private var overlayPanel: OverlayPanel!
    private var toyPanel: SpritePanel!
    private var pointerPanel: SpritePanel!
    private var pointerImage: CGImage?
    /// Opacity on screen now; follows `targetAlpha()`.
    private var petAlpha: Double = 1
    private var hotkeyManager: HotkeyManager?
    private var frameTimer: Timer?
    private var currentFrameHz: Int = 0
    private var scrollMonitor: Any?
    private var sigIntSource: DispatchSourceSignal?
    private var sigTermSource: DispatchSourceSignal?

    public private(set) var currentSettings: AppSettings
    public private(set) var currentSkin: LoadedSkin
    public private(set) var availableSkins: [SkinSummary] = []

    private var hasStarted: Bool = false
    private var pendingOpenURLs: [URL] = []
    private var pendingInstallURLs: [URL] = []
    private var isInstallingPetPack: Bool = false

    private var lastTickUptime: TimeInterval = 0
    private var lastMouseYDown: (x: Double, y: Double)? = nil
    private var lastPointerYDown: (x: Double, y: Double)? = nil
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
    /// The buttons now down went down on the toy: the pet does not react to them.
    private var isToyPress: Bool = false

    private var lastRenderedState: PetState = .idle
    private var activeActSoundCue: String? = nil

    // Locked click target for exact pointer-targeted LMB/RMB lunge & MMB parabolic leap-pounce
    private var clickTargetYDown: (x: Double, y: Double)? = nil
    private var clickLockedFlipX: Bool = false
    private var lastClickState: PetState? = nil
    private var lastClickElapsedMs: Double = 0.0

    private var isSystemCursorHidden: Bool = false
    private var isMenuOpen: Bool = false
    private var modalDialogDepth: Int = 0
    private var isMenuOrDialogOpen: Bool { isMenuOpen || modalDialogDepth > 0 }
    private var isHiddenByFullScreen: Bool { currentSettings.hideOnFullScreen && desktopSense.isFullScreen }

    public var isSystemReducedMotionActive: Bool {
        NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
    }

    public var isReducedMotionActive: Bool {
        currentSettings.reducedMotion || isSystemReducedMotionActive
    }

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

        toyPanel = SpritePanel()
        toyPanel.onPress = { [weak self] in
            guard let self else { return }
            self.isToyPress = true
            self.toy.grab()
        }
        toyPanel.onRightPress = { [weak self] in
            guard let self else { return }
            self.isToyPress = true
            self.toy.putAway()
        }
        pointerPanel = SpritePanel()
        pointerImage = Self.loadPointerImage(currentSettings.pointer)
        applyCaptureVisibility()

        menuBarController.delegate = self
        menuBarController.rebuildMenu()

        // Apply sleep preference & respect macOS System / app Reduced Motion setting
        stateMachine.allowSleep = currentSettings.allowSleep
        stateMachine.step(.setReducedMotion(enabled: isReducedMotionActive, dtMs: 0))

        // Snap pet to initial cursor position before showing panel
        let initialCocoa = NSEvent.mouseLocation
        let initialYDown = ScreenCoordinates.cocoaToYDown(initialCocoa)
        lastMouseYDown = initialYDown
        lastPointerYDown = initialYDown
        sampledPointer = initialYDown
        sampleMs = 0
        followPointer = initialYDown
        previousPressedButtons = NSEvent.pressedMouseButtons
        let snapped = followerPhysics.snap(toCursorX: initialYDown.x, cursorY: initialYDown.y)
        stateMachine.syncPointer(x: initialYDown.x, y: initialYDown.y)
        let initialSnap = stateMachine.step(.pointerMove(x: initialYDown.x, y: initialYDown.y, dtMs: 0))
        lastRenderedState = initialSnap.state
        let initialSize = Double(currentSettings.displaySizePx)
        let initialPlacement = computeClickPlacement(
            for: initialSnap,
            physicsState: snapped,
            pointer: initialYDown,
            size: initialSize
        )
        overlayPanel.updatePosition(
            petYDownX: initialPlacement.groundX,
            petYDownY: initialPlacement.groundY
        )
        overlayPanel.petView.update(
            snapshot: initialSnap,
            clockSec: ProcessInfo.processInfo.systemUptime,
            isCompanionMode: currentSettings.mode == .companion,
            clickMotion: initialPlacement.sample,
            pointerDeltaFromRenderedGround: initialPlacement.pointerDelta
        )

        registerGlobalHotkey()
        installScrollMonitorGracefully()
        installLifecycleAndSignalGuards()

        if currentSettings.enabled {
            overlayPanel.showOverlay()
            updateSystemCursorVisibility()
            updateFrameTimer(targetHz: 60)
        }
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
        stopFrameTimer()
        pendingInstallURLs.removeAll()

        if let scrollMonitor {
            NSEvent.removeMonitor(scrollMonitor)
            self.scrollMonitor = nil
        }

        notificationTokens.removeAll()

        hotkeyManager?.unregister()
        hotkeyManager = nil
        stopActiveActSound()
        soundEngine.stopAll()
        resetDragTracking(emitDragEnd: false)
        resetClickTracking()
        restoreSystemCursor()
        overlayPanel?.hideOverlay()
        toyPanel?.setShown(false)
        pointerPanel?.setShown(false)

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
            enqueuePetPackInstall(from: url)
        }
    }

    // MARK: - Adaptive Frame Loop (60Hz Active -> 30Hz Idle/Sit -> 15Hz Sleep; Stopped While Paused)

    private func stopFrameTimer() {
        frameTimer?.invalidate()
        frameTimer = nil
        currentFrameHz = 0
    }

    private func desiredFrameHz(
        for snapshot: StateSnapshot,
        physicsSpeed: Double,
        moveDist: Double,
        isChasingToy: Bool,
        alphaSettling: Bool,
        visualMotionActive: Bool
    ) -> Int {
        guard currentSettings.enabled else { return 0 }
        if toy.present || isChasingToy || act.act != nil || act.hold || alphaSettling || visualMotionActive || physicsSpeed > 1.0 || moveDist > 0.5 {
            return 60
        }
        switch snapshot.state {
        case .sleep:
            return 15
        case .idle, .sit, .lie_down:
            if snapshot.state == .idle && snapshot.stateElapsedMs < 900.0 && !snapshot.reducedMotion {
                return 60
            }
            return 30
        default:
            return 60
        }
    }

    private func updateFrameTimer(targetHz: Int) {
        guard targetHz != currentFrameHz else { return }
        if targetHz <= 0 {
            stopFrameTimer()
            return
        }
        let wasStopped = currentFrameHz == 0
        frameTimer?.invalidate()
        currentFrameHz = targetHz
        if wasStopped || lastTickUptime == 0 {
            lastTickUptime = ProcessInfo.processInfo.systemUptime
        }

        let interval = 1.0 / Double(targetHz)
        let timer = Timer(timeInterval: interval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.stepFrame()
            }
        }
        // Slight tolerance at lower rates allows macOS timer coalescing for lower idle/sleep power draw.
        timer.tolerance = targetHz >= 60 ? 0.0 : interval * 0.1
        // `.common` mode ensures updates continue smoothly even while menus or scrollbars track.
        RunLoop.main.add(timer, forMode: .common)
        frameTimer = timer
    }

    private func stepFrame() {
        let now = ProcessInfo.processInfo.systemUptime
        let rawDtMs = max(1.0, min(100.0, (now - lastTickUptime) * 1000.0))
        lastTickUptime = now

        guard currentSettings.enabled else {
            stopFrameTimer()
            return
        }

        let size = Double(currentSettings.displaySizePx)

        // 1. Read global cursor position & mouse button bitmask (0 Accessibility dialogs)
        let cocoaMouse = NSEvent.mouseLocation
        let mouseYDown = ScreenCoordinates.cocoaToYDown(cocoaMouse)
        let buttons = NSEvent.pressedMouseButtons
        let previousButtons = previousPressedButtons
        let newlyPressed = buttons & ~previousButtons
        previousPressedButtons = buttons
        if buttons == 0 {
            isToyPress = false
        } else if previousButtons == 0 && newlyPressed != 0 && !isToyPress && isPointerOnToy(mouseYDown, size: size) {
            isToyPress = true
        }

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
        lastMouseYDown = mouseYDown

        senseDesktop(now: now, mouse: mouseYDown)
        let alphaSettling = updateAlpha(now: now, dtMs: rawDtMs)
        let toyOutput = stepToy(mouse: mouseYDown, buttons: buttons, dtMs: rawDtMs, size: size)
        showPointerToy(at: mouseYDown)

        // While the pet plays with the toy it follows a stand-in pointer.
        let isChasingToy = toyOutput.look != nil
        let pointer: (x: Double, y: Double) = toyOutput.look ?? mouseYDown
        let pointerStill: Bool
        if let prevPtr = lastPointerYDown {
            pointerStill = (pointer.x == prevPtr.x && pointer.y == prevPtr.y)
        } else {
            pointerStill = true
        }
        lastPointerYDown = pointer

        var latestSnapshot = stateMachine.snapshot()

        // Extra movements: petting, idle rituals, pounce, startle. They work with the pet's middle, not its feet.
        let feet = currentFeetDip(forDisplaySize: size)
        let wasHeld = currentSettings.mode == .companion && act.hold
        let previousAct = act.act
        if latestSnapshot.reducedMotion || currentSettings.mode != .companion {
            if previousAct != nil {
                stopActiveActSound()
            }
            act = ActOutput()
        } else {
            let resting = followerPhysics.state
            let heading = followerPhysics.targetPosition(cursorX: followPointer?.x ?? pointer.x, cursorY: followPointer?.y ?? pointer.y)
            act = actDirector.update(
                ActInput(
                    dtMs: rawDtMs, state: latestSnapshot.state, stateElapsedMs: latestSnapshot.stateElapsedMs,
                    companion: true, size: size,
                    pointerX: pointer.x, pointerY: pointer.y,
                    petX: resting.x, petY: resting.y - feet, petVx: resting.vx, petVy: resting.vy,
                    targetX: heading.x, targetY: heading.y - feet
                ),
                durations: currentSkin.actDurations
            )
            if let prev = previousAct, prev != act.act {
                stopActiveActSound()
            }
            if act.started, let id = act.act, let cue = currentSkin.manifest.acts?.clips[id.rawValue]?.sound {
                playCue(cue)
                if id == .pet || cue == "purr_turn" || cue == "sleep" {
                    activeActSoundCue = cue
                }
            }
            if act.hold {
                // The pointer is reaching over to the pet: it stays, and the machine sees no motion.
                sampledPointer = pointer
                stateMachine.syncPointer(x: pointer.x, y: pointer.y)
            }
        }

        // 2. Advance deterministic StateMachine clock ONCE via pointerMove or tick
        if isChasingToy {
            // The stand-in pointer oscillates with the toy: never interpret toy chase as hand shake.
            stateMachine.forgetShake()
        }
        let sampled = sampledPointer ?? pointer
        sampledPointer = sampled
        let pending = hypot(pointer.x - sampled.x, pointer.y - sampled.y)
        sampleMs += rawDtMs
        if pending > 0.01 {
            if sampleMs >= 100 || (sampleMs >= 32 && pending >= 4) {
                latestSnapshot = stepMachineAndAudio(.pointerMove(x: pointer.x, y: pointer.y, dtMs: sampleMs))
                sampledPointer = pointer
                sampleMs = 0
            }
        } else {
            latestSnapshot = stepMachineAndAudio(.tick(dtMs: sampleMs))
            sampleMs = 0
        }
        if isChasingToy {
            stateMachine.forgetShake()
        }

        // 3. Rising-edge click detection (dtMs: 0 — clock already advanced in step 2)
        if isToyPress || isChasingToy {
            // The press belongs to the toy, or the pet is away chasing the toy.
        } else if (newlyPressed & (1 << 0)) != 0 {
            latestSnapshot = stepMachineAndAudio(.mouseDown(button: .left, dtMs: 0))
        } else if (newlyPressed & (1 << 1)) != 0 {
            latestSnapshot = stepMachineAndAudio(.mouseDown(button: .right, dtMs: 0))
        } else if (newlyPressed & (1 << 2)) != 0 {
            latestSnapshot = stepMachineAndAudio(.mouseDown(button: .middle, dtMs: 0))
        }

        if let paw = toyOutput.paw {
            latestSnapshot = stepMachineAndAudio(.mouseDown(button: paw, dtMs: 0))
        }

        // 4. Sustained left-button drag -> drag_toy (matches Windows OverlayWindow.cs: >=280ms & >=40px)
        let leftHeld = (buttons & (1 << 0)) != 0 && !isToyPress && !isChasingToy
        if leftHeld {
            if !leftWasHeld {
                leftWasHeld = true
                leftHeldMs = 0
                leftHeldDistPx = 0
            } else {
                leftHeldMs += rawDtMs
                leftHeldDistPx += moveDist
                if !syntheticDragActive && !toy.present && leftHeldMs >= 280.0 && leftHeldDistPx >= 40.0 {
                    syntheticDragActive = true
                    latestSnapshot = stepMachineAndAudio(.dragStart(propId: currentSkin.manifest.prop.id, dtMs: 0))
                }
            }
        } else {
            leftWasHeld = false
            leftHeldMs = 0
            leftHeldDistPx = 0
            if syntheticDragActive {
                syntheticDragActive = false
                latestSnapshot = stepMachineAndAudio(.dragEnd(dtMs: 0))
            }
        }

        // 5. Optional accumulated scroll wheel events (dtMs: 0 — prevents double-counting rawDtMs!)
        var consumedScrollDeltaY: Double = 0.0
        if isChasingToy {
            pendingScrollDeltaY = 0
            pendingScrollDeltaX = 0
        } else if abs(pendingScrollDeltaY) > 0.01 {
            let dy = pendingScrollDeltaY
            let dx = pendingScrollDeltaX
            pendingScrollDeltaY = 0
            pendingScrollDeltaX = 0
            consumedScrollDeltaY = dy
            latestSnapshot = stepMachineAndAudio(.wheel(deltaY: dy, deltaX: dx, dtMs: 0))
        }

        // 6. Smooth follower physics & overlay update
        // A dizzy pet stays where it fell unless the pointer has gone far away.
        var follow = followPointer ?? pointer
        let isFarAway = hypot(pointer.x - follow.x, pointer.y - follow.y) > size * 4
        let actHold = currentSettings.mode == .companion && act.hold
        let actLeap = currentSettings.mode == .companion ? act.leap : nil
        if !actHold && (currentSettings.mode == .replace || latestSnapshot.state != .spin_fall || isFarAway) {
            follow = pointer
            if wasHeld && currentSettings.mode == .companion {
                latestSnapshot = stepAfterHold(latestSnapshot, pointer: follow, size: size, pointerStill: pointerStill)
            }
        }
        followPointer = follow
        let physicsState: FollowerState
        if let leap = actLeap {
            physicsState = followerPhysics.place(atX: leap.x, y: leap.y + feet)
        } else {
            physicsState = followerPhysics.update(
                cursorX: follow.x,
                cursorY: follow.y,
                dtMs: rawDtMs,
                reducedMotion: latestSnapshot.reducedMotion
            )
        }
        let clickPlacement = computeClickPlacement(
            for: latestSnapshot,
            physicsState: physicsState,
            pointer: pointer,
            size: size
        )
        overlayPanel.updatePosition(
            petYDownX: clickPlacement.groundX,
            petYDownY: clickPlacement.groundY
        )

        // Waking up and stretching give way as soon as the pointer leaves the pet behind.
        if latestSnapshot.state == .wake_up || latestSnapshot.state == .stretch {
            let target = followerPhysics.targetPosition(cursorX: follow.x, cursorY: follow.y)
            if hypot(target.x - physicsState.x, target.y - physicsState.y) > size {
                latestSnapshot = stepMachineAndAudio(.forceState(state: .idle, dtMs: 0))
            }
        }
        if petAlpha > 0 {
            overlayPanel.petView.update(
                snapshot: latestSnapshot,
                clockSec: now,
                speedPxPerSec: physicsState.speedPxPerSec,
                velocityX: physicsState.vx,
                act: act,
                scrollDeltaY: consumedScrollDeltaY,
                isCompanionMode: currentSettings.mode == .companion,
                clickMotion: clickPlacement.sample,
                pointerDeltaFromRenderedGround: clickPlacement.pointerDelta
            )
        }

        // 7. Adaptive sleep/idle FPS throttling (stays 60Hz while visual roll finish-out / crossfade settles)
        let visualMotionActive = petAlpha > 0 && overlayPanel.petView.isVisualMotionActive
        let nextHz = desiredFrameHz(
            for: latestSnapshot,
            physicsSpeed: physicsState.speedPxPerSec,
            moveDist: moveDist,
            isChasingToy: isChasingToy,
            alphaSettling: alphaSettling,
            visualMotionActive: visualMotionActive
        )
        updateFrameTimer(targetHz: nextHz)
    }

    // MARK: - Toy, Pointer Picture & Desktop Awareness

    private func currentFeetDip(forDisplaySize size: Double) -> Double {
        size * currentSkin.manifest.resolvedFeetDipRatio
    }

    private func resetClickTracking() {
        clickTargetYDown = nil
        clickLockedFlipX = false
        lastClickState = nil
        lastClickElapsedMs = 0.0
    }

    /// Computes render-time ground placement for Replace Mode behind-dot stance, exact pointer-targeted
    /// LMB/RMB lunge (`<= 0.45*size`), and parabolic MMB leap-pounce (`550ms`, `<= 0.95*size`),
    /// keeping `FollowerPhysics`, `CursorStateMachine`, and `ActDirector` undisturbed.
    private func computeClickPlacement(
        for snapshot: StateSnapshot,
        physicsState: FollowerState,
        pointer: (x: Double, y: Double),
        size: Double
    ) -> (groundX: Double, groundY: Double, sample: PointerClickSample?, pointerDelta: (dx: Double, dy: Double)) {
        let k = size / 64.0
        let stanceX: Double
        let stanceY: Double
        if currentSettings.mode == .replace {
            let sideSign: Double = snapshot.flipX ? -1.0 : 1.0
            stanceX = physicsState.x + sideSign * 14.0 * k
            stanceY = physicsState.y + 8.0 * k
        } else {
            stanceX = physicsState.x
            stanceY = physicsState.y
        }

        guard PointerClickMotion.isClickState(snapshot.state) else {
            resetClickTracking()
            return (
                groundX: stanceX,
                groundY: stanceY,
                sample: nil,
                pointerDelta: (dx: pointer.x - stanceX, dy: pointer.y - stanceY)
            )
        }

        let isNewClick = (lastClickState != snapshot.state) ||
            (snapshot.stateElapsedMs < lastClickElapsedMs) ||
            (clickTargetYDown == nil)
        if isNewClick {
            clickTargetYDown = pointer
            clickLockedFlipX = PointerClickMotion.shouldMirrorClick(gapX: pointer.x - stanceX)
        }
        lastClickState = snapshot.state
        lastClickElapsedMs = snapshot.stateElapsedMs

        let target = clickTargetYDown ?? pointer
        let sample = PointerClickMotion.evaluate(
            state: snapshot.state,
            elapsedMs: snapshot.stateElapsedMs,
            gapX: target.x - stanceX,
            gapY: target.y - stanceY,
            displaySizePx: size,
            reducedMotion: snapshot.reducedMotion,
            flipXOverride: clickLockedFlipX
        )
        let groundX = stanceX + sample.offsetX
        let groundY = stanceY + sample.offsetY
        return (
            groundX: groundX,
            groundY: groundY,
            sample: sample,
            pointerDelta: (dx: target.x - groundX, dy: target.y - groundY)
        )
    }

    private func toyRadius(forDisplaySize size: Double) -> Double {
        let propSize: Int = currentSkin.manifest.prop.displaySizePx ?? 36
        let side: Double = Double(propSize) * size / 64.0
        return max(12.0, side / 2.0)
    }

    private func toyHitRadius(forDisplaySize size: Double) -> Double {
        max(16.0, toyRadius(forDisplaySize: size))
    }

    private func isPointerOnToy(_ mouse: (x: Double, y: Double), size: Double) -> Bool {
        guard currentSkin.propImage != nil, toy.present, petAlpha > 0, !isMenuOpen else { return false }
        let hitRadius = toyHitRadius(forDisplaySize: size)
        return hypot(mouse.x - toy.x, mouse.y - toy.y) <= hitRadius
    }

    /// Moves and shows the loose toy.
    private func stepToy(mouse: (x: Double, y: Double), buttons: Int, dtMs: Double, size: Double) -> ToyOutput {
        if currentSkin.propImage == nil { toy.putAway() }
        let radius: Double = toyRadius(forDisplaySize: size)
        let pet: FollowerState = followerPhysics.state
        let feet: Double = currentFeetDip(forDisplaySize: size)
        let restX: Double = followerPhysics.config.companionOffsetX
        let restY: Double = followerPhysics.config.companionOffsetY - feet
        let mayMove: Bool = !stateMachine.snapshot().reducedMotion && petAlpha > 0
        let canChase: Bool = currentSettings.mode == .companion && mayMove
        let bounds: ToyBounds = toy.present
            ? ScreenCoordinates.usableBounds(nearestToX: toy.x, y: toy.y)
            : ToyBounds(left: 0, top: 0, right: 0, bottom: 0)
        let output: ToyOutput = toy.update(
            ToyInput(
                dtMs: dtMs, unit: 1, size: size, radius: radius,
                pointerX: mouse.x, pointerY: mouse.y, down: (buttons & 1) != 0,
                petX: pet.x, petY: pet.y - feet,
                offsetX: restX, offsetY: restY, canChase: canChase, bounds: bounds
            )
        )

        var takesMouse = false
        if let image = currentSkin.propImage, toy.present, petAlpha > 0 {
            let hitRadius: Double = toyHitRadius(forDisplaySize: size)
            toyPanel.setPicture(image, side: radius * 2, hitRadius: hitRadius)
            toyPanel.place(centerX: output.x, centerY: output.y, spin: output.spin)
            toyPanel.setShown(true)
            // A drag that started elsewhere passes over the toy, and our menu stays usable under it.
            let isFree: Bool = !isMenuOpen && (buttons == 0 || isToyPress)
            let distance: Double = hypot(mouse.x - output.x, mouse.y - output.y)
            takesMouse = isFree && (output.held || distance <= hitRadius)
        } else {
            toyPanel.setShown(false)
        }
        if toyPanel.ignoresMouseEvents == takesMouse { toyPanel.ignoresMouseEvents = !takesMouse }
        return output
    }

    /// The arrow stays on top of everything, so the toy sits up and to the left of its tip, away from the arrow
    /// and the pet; the laser dot glows around the tip.
    private func showPointerToy(at mouse: (x: Double, y: Double)) {
        guard let image = pointerImage, currentSettings.mode == .companion, petAlpha > 0 else {
            pointerPanel.setShown(false)
            return
        }
        let side: Double = 32
        let shift: Double = currentSettings.pointer == .laser ? 0 : -side / 2
        pointerPanel.setPicture(image, side: side)
        pointerPanel.place(centerX: mouse.x + shift, centerY: mouse.y + shift)
        pointerPanel.setShown(true)
    }

    private func senseDesktop(now: TimeInterval, mouse: (x: Double, y: Double)) {
        if currentSettings.hideOnFullScreen {
            let wasFullScreen = desktopSense.isFullScreen
            desktopSense.checkFullScreen(now: now, pointer: mouse)
            if desktopSense.isFullScreen != wasFullScreen {
                if desktopSense.isFullScreen {
                    soundEngine.stopAll()
                }
                updateSystemCursorVisibility()
            }
        }
        if currentSettings.reactToVolume && desktopSense.volumeChanged(now: now) {
            let voice: Double = currentSettings.soundEnabled ? currentSettings.volume : 0
            stepMachineAndAudio(.voiceTrigger(volume: voice, dtMs: 0))
        }
    }

    private func targetAlpha(now: TimeInterval) -> Double {
        let full: Double = currentSettings.opacity
        if isHiddenByFullScreen { return 0 }
        if currentSettings.mode == .replace { return full }   // the pet is the pointer: it has to stay visible
        if isMenuOpen { return min(full, 0.25) }
        if currentSettings.fadeWhileTyping && desktopSense.isTyping(now: now) { return min(full, 0.2) }
        return full
    }

    private func updateAlpha(now: TimeInterval, dtMs: Double) -> Bool {
        let target: Double = targetAlpha(now: now)
        guard petAlpha != target else { return false }
        petAlpha += (target - petAlpha) * (1 - exp(-dtMs / 90))
        if abs(target - petAlpha) < 0.01 { petAlpha = target }
        let panels: [NSPanel] = [overlayPanel, toyPanel, pointerPanel]
        for panel in panels {
            panel.alphaValue = CGFloat(petAlpha)
        }
        return petAlpha != target
    }

    private func applyCaptureVisibility() {
        let panels: [NSPanel] = [overlayPanel, toyPanel, pointerPanel]
        let sharing: NSWindow.SharingType = currentSettings.hideFromCapture ? .none : .readOnly
        for panel in panels {
            panel.sharingType = sharing
        }
    }

    /// `Resources/pointers` sits beside the binary's folder in the app bundle, and above `.build` for `swift run`.
    private static func loadPointerImage(_ pointer: PointerToy) -> CGImage? {
        guard pointer != .arrow, var folder = Bundle.main.executableURL?.resolvingSymlinksInPath() else { return nil }
        for _ in 0..<7 {
            folder = folder.deletingLastPathComponent()
            let file = folder.appendingPathComponent("Resources/pointers/\(pointer.rawValue).png")
            if let image = SkinLoader.loadCGImage(from: file) { return image }
        }
        return nil
    }

    /// Let go after a hold with the pointer barely moving: the pet walks over instead of sliding.
    private func stepAfterHold(
        _ snapshot: StateSnapshot,
        pointer: (x: Double, y: Double),
        size: Double,
        pointerStill: Bool
    ) -> StateSnapshot {
        let target = followerPhysics.targetPosition(cursorX: pointer.x, cursorY: pointer.y)
        let dx = target.x - followerPhysics.state.x
        let dy = target.y - followerPhysics.state.y
        let gap = hypot(dx, dy) / size
        let isUp = snapshot.state == .idle || snapshot.state == .sit || snapshot.state == .lie_down
        // The smoothed speed is still high when the pointer has just stopped: no motion follows to make the pet walk.
        guard gap >= 0.25, (act.speed <= 60 || pointerStill), isUp else { return snapshot }
        let gait: PetState = gap > 3 ? .run : .walk
        let facing: PetDirection = PetDirection.fromDelta(dx: dx, dy: dy)
        let moved = stepMachineAndAudio(.forceState(state: gait, direction: facing, durationMs: 260, dtMs: 0))
        stopActiveActSound()
        act.act = nil   // a ritual chosen this very frame would flash for one frame
        return moved
    }

    private func resetDragTracking(emitDragEnd: Bool) {
        leftWasHeld = false
        leftHeldMs = 0
        leftHeldDistPx = 0
        if syntheticDragActive {
            syntheticDragActive = false
            if emitDragEnd {
                let snap = stepMachineAndAudio(.dragEnd(dtMs: 0))
                overlayPanel?.petView.update(
                    snapshot: snap,
                    clockSec: ProcessInfo.processInfo.systemUptime,
                    isCompanionMode: currentSettings.mode == .companion
                )
            }
        }
    }

    @discardableResult
    private func stepMachineAndAudio(_ event: StateEvent) -> StateSnapshot {
        let previousState = lastRenderedState
        let snap = stateMachine.step(event)
        stopExitedStateSounds(previousState: previousState, newState: snap.state)
        lastRenderedState = snap.state
        playSnapshotSoundIfNeeded(snap)
        return snap
    }

    private func stopExitedStateSounds(previousState: PetState, newState: PetState) {
        guard previousState != newState else { return }
        if let cue = Self.stoppableStateCues[previousState] {
            soundEngine.stop(cue: cue)
        }
    }

    private func stopActiveActSound() {
        if let cue = activeActSoundCue {
            soundEngine.stop(cue: cue)
            activeActSoundCue = nil
        }
    }

    private func playSnapshotSoundIfNeeded(_ snapshot: StateSnapshot) {
        if let cue = snapshot.sound { playCue(cue) }
    }

    /// Hidden behind a full-screen app: no sound from a pet nobody sees.
    private func playCue(_ cue: String) {
        if !isHiddenByFullScreen { soundEngine.play(cue: cue) }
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
            Task { @MainActor [weak self] in
                self?.shutdown()
                NSApplication.shared.terminate(nil)
            }
        }
        intSource.resume()
        self.sigIntSource = intSource

        let termSource = DispatchSource.makeSignalSource(signal: SIGTERM, queue: .main)
        termSource.setEventHandler { [weak self] in
            Task { @MainActor [weak self] in
                self?.shutdown()
                NSApplication.shared.terminate(nil)
            }
        }
        termSource.resume()
        self.sigTermSource = termSource
    }

    private func applyEffectiveReducedMotion() {
        let effective = isReducedMotionActive
        let snap = stepMachineAndAudio(.setReducedMotion(enabled: effective, dtMs: 0))
        if effective {
            stopActiveActSound()
            resetClickTracking()
            act = ActOutput()
            actDirector = ActDirector()
        } else {
            let mouseYDown = ScreenCoordinates.cocoaToYDown(NSEvent.mouseLocation)
            sampledPointer = mouseYDown
            sampleMs = 0
            stateMachine.syncPointer(x: mouseYDown.x, y: mouseYDown.y)
            stateMachine.forgetShake()
        }
        overlayPanel?.petView.update(
            snapshot: snap,
            clockSec: ProcessInfo.processInfo.systemUptime,
            act: act,
            isCompanionMode: currentSettings.mode == .companion
        )
    }

    private func handleAccessibilityOptionsChanged() {
        applyEffectiveReducedMotion()
        menuBarController.rebuildMenu()
    }

    private func withModalDialog<T>(_ body: () -> T) -> T {
        modalDialogDepth += 1
        restoreSystemCursor()
        defer {
            modalDialogDepth = max(0, modalDialogDepth - 1)
            updateSystemCursorVisibility()
        }
        return body()
    }

    private func updateSystemCursorVisibility() {
        let isPetVisible = !isHiddenByFullScreen
        let shouldHide = currentSettings.enabled && currentSettings.mode == .replace && !isMenuOrDialogOpen && isPetVisible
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
        let feetDip = size * skin.manifest.resolvedFeetDipRatio
        followerPhysics.config.companionOffsetX = offset.x * size / 64.0
        followerPhysics.config.companionOffsetY = offset.y * size / 64.0 + feetDip
        followerPhysics.mode = currentSettings.mode
        soundEngine.configure(for: skin)
    }

    private func configureSoundFromSettings() {
        soundEngine.isMuted = !currentSettings.soundEnabled
        soundEngine.volume = Float(currentSettings.volume)
    }

    private func enqueuePetPackInstall(from archiveURL: URL) {
        pendingInstallURLs.append(archiveURL)
        guard !isInstallingPetPack else { return }
        isInstallingPetPack = true
        Task { @MainActor [weak self] in
            await self?.drainPetPackInstallQueue()
        }
    }

    private func drainPetPackInstallQueue() async {
        defer { isInstallingPetPack = false }
        while !pendingInstallURLs.isEmpty {
            guard hasStarted else {
                pendingInstallURLs.removeAll()
                return
            }
            let url = pendingInstallURLs.removeFirst()
            await installAndActivatePetPack(from: url)
        }
    }

    private func installAndActivatePetPack(from archiveURL: URL) async {
        do {
            let outcome = try await Task.detached(priority: .userInitiated) { () throws -> (skin: SendableTransfer<LoadedSkin>, available: [SkinSummary]) in
                let workerLoader = SkinLoader()
                let installed = try workerLoader.installPetPack(from: archiveURL)
                let discovered = workerLoader.discoverSkins()
                return (SendableTransfer(value: installed), discovered)
            }.value
            guard hasStarted else { return }

            let installed = outcome.skin.value
            resetDragTracking(emitDragEnd: true)
            resetClickTracking()
            stopActiveActSound()
            act = ActOutput()
            actDirector = ActDirector()

            availableSkins = outcome.available
            currentSkin = installed
            currentSettings.skinId = installed.id
            settingsStore.save(currentSettings)

            configureSkinRuntime(installed)
            overlayPanel.petView.skin = installed
            menuBarController.rebuildMenu()

            showAlert(
                style: .informational,
                title: L10n.importSuccessTitle(currentSettings.language),
                text: L10n.importSuccessBody(
                    name: installed.manifest.name.text(for: currentSettings.language),
                    lang: currentSettings.language
                )
            )
        } catch {
            guard hasStarted else { return }
            showAlert(
                style: .warning,
                title: L10n.importErrorTitle(currentSettings.language),
                text: error.localizedDescription
            )
        }
    }

    // MARK: - MenuBarControllerDelegate

    public func menuBarDidToggleEnabled() {
        currentSettings.enabled.toggle()
        settingsStore.save(currentSettings)

        if currentSettings.enabled {
            let mouseYDown = ScreenCoordinates.cocoaToYDown(NSEvent.mouseLocation)
            lastMouseYDown = mouseYDown
            lastPointerYDown = mouseYDown
            sampledPointer = mouseYDown
            sampleMs = 0
            followPointer = mouseYDown
            pendingScrollDeltaY = 0
            pendingScrollDeltaX = 0
            resetClickTracking()
            actDirector = ActDirector()
            act = ActOutput()
            activeActSoundCue = nil
            isToyPress = false
            previousPressedButtons = NSEvent.pressedMouseButtons
            stateMachine.syncPointer(x: mouseYDown.x, y: mouseYDown.y)
            stateMachine.forgetShake()
            let snapped = followerPhysics.snap(toCursorX: mouseYDown.x, cursorY: mouseYDown.y)
            let resumeSnap = stateMachine.snapshot()
            let resumePlacement = computeClickPlacement(
                for: resumeSnap,
                physicsState: snapped,
                pointer: mouseYDown,
                size: Double(currentSettings.displaySizePx)
            )
            overlayPanel.updatePosition(
                petYDownX: resumePlacement.groundX,
                petYDownY: resumePlacement.groundY
            )
            overlayPanel.petView.update(
                snapshot: resumeSnap,
                clockSec: ProcessInfo.processInfo.systemUptime,
                act: act,
                isCompanionMode: currentSettings.mode == .companion,
                clickMotion: resumePlacement.sample,
                pointerDeltaFromRenderedGround: resumePlacement.pointerDelta
            )
            overlayPanel.showOverlay()
            updateFrameTimer(targetHz: 60)
        } else {
            stopFrameTimer()
            resetDragTracking(emitDragEnd: true)
            resetClickTracking()
            stopActiveActSound()
            soundEngine.stopAll()
            restoreSystemCursor()
            overlayPanel.hideOverlay()
            // Start over when the pet comes back: the toy is put away and nothing measured before the pause counts.
            toy = ThrowToy()
            toyPanel.setShown(false)
            toyPanel.ignoresMouseEvents = true
            pointerPanel.setShown(false)
            isToyPress = false
            desktopSense = DesktopSense()
            actDirector = ActDirector()
            act = ActOutput()
            sampledPointer = nil
            sampleMs = 0
            followPointer = nil
            lastMouseYDown = nil
            lastPointerYDown = nil
            pendingScrollDeltaY = 0
            pendingScrollDeltaX = 0
            stateMachine.forgetShake()
        }

        updateSystemCursorVisibility()
        menuBarController.rebuildMenu()
    }

    public func menuBarDidSelectSkin(id: String) {
        guard let loaded = skinLoader.loadSkin(id: id) else { return }
        resetDragTracking(emitDragEnd: true)
        resetClickTracking()
        stopActiveActSound()
        act = ActOutput()
        actDirector = ActDirector()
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
        resetClickTracking()
        if mode == .companion {
            restoreSystemCursor()
        } else {
            stopActiveActSound()
            act = ActOutput()
            actDirector = ActDirector()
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

    public var isToyOut: Bool { toy.present }

    public func menuBarDidSelectOpacity(_ opacity: Double) {
        currentSettings.opacity = opacity
        settingsStore.save(currentSettings)
        menuBarController.rebuildMenu()
    }

    public func menuBarDidSelectPointer(_ pointer: PointerToy) {
        pointerImage = Self.loadPointerImage(pointer)
        let isMissing = pointer != .arrow && pointerImage == nil
        currentSettings.pointer = isMissing ? .arrow : pointer
        settingsStore.save(currentSettings)
        menuBarController.rebuildMenu()
        if isMissing {
            showWarning(title: L10n.pointerErrorTitle(currentSettings.language), text: L10n.pointerErrorBody(currentSettings.language))
        }
    }

    public func menuBarDidPlayAct(_ act: PetAct) {
        guard currentSettings.enabled, currentSettings.mode == .companion, !isReducedMotionActive else { return }
        actDirector.play(act)
        if currentFrameHz > 0 && currentFrameHz < 60 {
            updateFrameTimer(targetHz: 60)
        }
    }

    public func menuBarDidToggleToy() {
        guard currentSettings.enabled else { return }
        if toy.present {
            toy.putAway()
        } else {
            let mouse = ScreenCoordinates.cocoaToYDown(NSEvent.mouseLocation)
            toy.toss(x: mouse.x, y: mouse.y)
            if currentFrameHz > 0 && currentFrameHz < 60 {
                updateFrameTimer(targetHz: 60)
            }
        }
        menuBarController.rebuildMenu()
    }

    public func menuBarDidToggleSetting(_ setting: WritableKeyPath<AppSettings, Bool>) {
        currentSettings[keyPath: setting].toggle()
        settingsStore.save(currentSettings)
        if setting == \AppSettings.allowSleep {
            stateMachine.allowSleep = currentSettings.allowSleep
            if !currentSettings.allowSleep && stateMachine.state == .sleep {
                let snap = stepMachineAndAudio(.forceState(state: .lie_down, dtMs: 0))
                overlayPanel?.petView.update(
                    snapshot: snap,
                    clockSec: ProcessInfo.processInfo.systemUptime,
                    act: act,
                    isCompanionMode: currentSettings.mode == .companion
                )
            }
        } else if setting == \AppSettings.reducedMotion {
            applyEffectiveReducedMotion()
        } else {
            desktopSense = DesktopSense()
            applyCaptureVisibility()
            updateSystemCursorVisibility()
        }
        menuBarController.rebuildMenu()
    }

    public func menuBarDidToggleOpenAtLogin() {
        do {
            try LoginItem.toggle()
        } catch {
            showWarning(title: L10n.openAtLoginErrorTitle(currentSettings.language), text: error.localizedDescription)
        }
        menuBarController.rebuildMenu()
    }

    private func showWarning(title: String, text: String) {
        showAlert(style: .warning, title: title, text: text)
    }

    private func showAlert(style: NSAlert.Style, title: String, text: String) {
        withModalDialog {
            if #available(macOS 14.0, *) {
                NSApp.activate()
            } else {
                NSApp.activate(ignoringOtherApps: true)
            }
            let alert = NSAlert()
            alert.alertStyle = style
            alert.messageText = title
            alert.informativeText = text
            alert.addButton(withTitle: L10n.okButton(currentSettings.language))
            alert.runModal()
        }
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
        guard currentSettings.enabled else { return }
        let vol = currentSettings.soundEnabled ? currentSettings.volume : 0.0
        if isReducedMotionActive {
            // Preserve audible voice test while staying in static Reduce Motion pose.
            if vol > 0.001 {
                playCue("voice")
            }
            return
        }
        let snap = stepMachineAndAudio(.voiceTrigger(volume: vol, dtMs: 0))
        overlayPanel.petView.update(
            snapshot: snap,
            clockSec: ProcessInfo.processInfo.systemUptime,
            act: act,
            isCompanionMode: currentSettings.mode == .companion
        )
        if currentFrameHz > 0 && currentFrameHz < 60 {
            updateFrameTimer(targetHz: 60)
        }
    }

    public func menuBarDidSelectLanguage(_ language: AppLanguage) {
        currentSettings.language = language
        settingsStore.save(currentSettings)
        overlayPanel.petView.language = language
        menuBarController.rebuildMenu()
    }

    public func menuBarDidRequestImportPetPack() {
        let selectedURL: URL? = withModalDialog {
            let panel = NSOpenPanel()
            panel.title = L10n.importPanelTitle(currentSettings.language)
            panel.canChooseFiles = true
            panel.canChooseDirectories = false
            panel.allowsMultipleSelection = false

            var allowedTypes: [UTType] = [.zip]
            if let exported = UTType("dev.mycursorpet.petpack") {
                allowedTypes.insert(exported, at: 0)
            }
            if let byExtension = UTType(filenameExtension: "petpack"), !allowedTypes.contains(byExtension) {
                allowedTypes.insert(byExtension, at: 0)
            }
            panel.allowedContentTypes = allowedTypes

            if #available(macOS 14.0, *) {
                NSApp.activate()
            } else {
                NSApp.activate(ignoringOtherApps: true)
            }

            let response = panel.runModal()
            return response == .OK ? panel.url : nil
        }

        guard let selectedURL else { return }
        enqueuePetPackInstall(from: selectedURL)
    }

    public func menuBarDidRequestOpenSkinsFolder() {
        skinLoader.ensureUserSkinsDirectory()
        NSWorkspace.shared.open(SkinLoader.userSkinsDirectory)
    }

    public func menuBarDidRequestReloadSkins() {
        resetDragTracking(emitDragEnd: true)
        resetClickTracking()
        stopActiveActSound()
        act = ActOutput()
        actDirector = ActDirector()

        availableSkins = skinLoader.discoverSkins()
        let reloaded = skinLoader.loadSkin(id: currentSettings.skinId) ?? LoadedSkin.makeBuiltInFallback()
        currentSkin = reloaded
        if !availableSkins.isEmpty && currentSettings.skinId != reloaded.id {
            currentSettings.skinId = reloaded.id
            settingsStore.save(currentSettings)
        }
        configureSkinRuntime(reloaded)
        overlayPanel.petView.skin = reloaded
        menuBarController.rebuildMenu()
    }

    public func menuBarDidRequestQuit() {
        shutdown()
        NSApplication.shared.terminate(nil)
    }

    public func menuBarWillOpenMenu() {
        isMenuOpen = true
        restoreSystemCursor()
        if currentFrameHz > 0 && currentFrameHz < 60 {
            updateFrameTimer(targetHz: 60)
        }
    }

    public func menuBarDidCloseMenu() {
        isMenuOpen = false
        updateSystemCursorVisibility()
        if currentFrameHz > 0 && currentFrameHz < 60 {
            updateFrameTimer(targetHz: 60)
        }
    }
}
