import Foundation

// MARK: - Canonical Core Enums (mirroring packages/core-spec/state-machine.spec.json v1.0.0)

public enum PetState: String, CaseIterable, Codable, Sendable {
    case idle
    case sit
    case lie_down
    case sleep
    case walk
    case run
    case stretch
    case loading
    case roll
    case voice
    case purr_turn
    case left_paw
    case right_paw
    case both_paws
    case wake_up
    case drag_toy
    case spin_fall

    public var priority: Int {
        switch self {
        case .idle, .sit, .lie_down, .sleep: return 10
        case .walk: return 20
        case .run: return 30
        case .stretch: return 45
        case .loading: return 60
        case .roll: return 65
        case .voice: return 70
        case .purr_turn: return 75
        case .left_paw, .right_paw, .both_paws: return 80
        case .wake_up: return 85
        case .drag_toy: return 90
        case .spin_fall: return 100
        }
    }

    public var defaultDurationMs: Double? {
        switch self {
        case .wake_up: return StateMachineConstants.durationWakeUpMs
        case .stretch: return StateMachineConstants.durationStretchMs
        case .left_paw: return StateMachineConstants.durationLeftPawMs
        case .right_paw: return StateMachineConstants.durationRightPawMs
        case .both_paws: return StateMachineConstants.durationBothPawsMs
        case .purr_turn: return StateMachineConstants.durationPurrTurnMs
        case .spin_fall: return StateMachineConstants.durationSpinFallMs
        case .voice: return StateMachineConstants.durationVoiceMs
        case .roll: return StateMachineConstants.durationRollMs
        case .idle, .sit, .lie_down, .sleep, .walk, .run, .loading, .drag_toy:
            return nil
        }
    }

    public var isLooping: Bool {
        switch self {
        case .idle, .sit, .lie_down, .sleep, .walk, .run, .loading, .roll, .drag_toy:
            return true
        case .stretch, .voice, .purr_turn, .left_paw, .right_paw, .both_paws, .wake_up, .spin_fall:
            return false
        }
    }

    public var nextState: PetState? {
        switch self {
        case .wake_up: return .stretch
        case .stretch: return .idle
        default: return nil
        }
    }

    public var expression: PetExpression {
        switch self {
        case .idle, .walk, .stretch: return .neutral
        case .sit: return .puppy_plead
        case .lie_down, .sleep: return .sleepy
        case .run, .left_paw, .right_paw, .drag_toy: return .cheeky
        case .loading, .voice, .both_paws: return .chaotic_rage
        case .roll, .purr_turn: return .happy_purr
        case .wake_up: return .surprised
        case .spin_fall: return .dizzy
        }
    }

    public var effect: PetEffect {
        switch self {
        case .sleep: return .zzz
        case .run: return .dust
        case .loading: return .sweat
        case .voice: return .speech_bubble
        case .purr_turn: return .hearts
        case .left_paw: return .impact_left
        case .right_paw: return .impact_right
        case .both_paws: return .impact_both
        case .spin_fall: return .stars
        case .idle, .sit, .lie_down, .walk, .stretch, .roll, .wake_up, .drag_toy:
            return .none
        }
    }

    public var entrySound: String? {
        switch self {
        case .sleep: return "sleep"
        case .loading: return "loading"
        case .roll: return "roll"
        case .voice: return "voice"
        case .purr_turn: return "purr_turn"
        case .left_paw: return "left_paw"
        case .right_paw: return "right_paw"
        case .both_paws: return "both_paws"
        case .wake_up: return "wake_up"
        case .drag_toy: return "drag_toy"
        case .spin_fall: return "spin_fall"
        case .idle, .sit, .lie_down, .walk, .run, .stretch:
            return nil
        }
    }

    public var isPassive: Bool {
        switch self {
        case .idle, .sit, .lie_down, .sleep: return true
        default: return false
        }
    }
}

public enum PetDirection: String, CaseIterable, Codable, Sendable {
    case S
    case SW
    case W
    case NW
    case N
    case NE
    case E
    case SE

    public static let angleSectorsClockwiseFromEast: [PetDirection] = [
        .E, .SE, .S, .SW, .W, .NW, .N, .NE
    ]

    public var canonicalView: PetDirection {
        switch self {
        case .S: return .S
        case .SW, .SE: return .SW
        case .W, .E: return .W
        case .NW, .NE: return .NW
        case .N: return .N
        }
    }

    public var flipX: Bool {
        switch self {
        case .SE, .E, .NE: return true
        case .S, .SW, .W, .NW, .N: return false
        }
    }

    /// After a short rest the idle pet turns, one view at a time, until its face is visible.
    public func turnedTowardViewer(idleMs: Double) -> PetDirection {
        let ring = PetDirection.allCases
        let steps = Int(((idleMs - 350.0) / 90.0).rounded(.down)) + 1
        guard let i = ring.firstIndex(of: self) else { return self }
        let away = i > 4 ? 8 - i : i
        if steps <= 0 || away <= 1 { return self }
        let now = max(1, away - steps)
        return ring[i > 4 ? 8 - now : now]
    }

    /// Computes 8-way compass direction from Y-down logical delta `(dx, dy)`.
    /// Formula matches `state-machine.spec.json`: E = 0 deg, S = 90 deg, W = 180 deg, N = 270 deg.
    public static func fromDelta(dx: Double, dy: Double) -> PetDirection {
        let angleDeg = atan2(dy, dx) * 180.0 / Double.pi
        var norm = angleDeg.truncatingRemainder(dividingBy: 360.0)
        if norm < 0 {
            norm += 360.0
        }
        var shifted = (norm + 22.5).truncatingRemainder(dividingBy: 360.0)
        if shifted < 0 {
            shifted += 360.0
        }
        let sector = Int(floor(shifted / 45.0)) % 8
        return angleSectorsClockwiseFromEast[sector]
    }
}

public enum PetExpression: String, CaseIterable, Codable, Sendable {
    case neutral
    case happy_purr
    case puppy_plead
    case cheeky
    case chaotic_rage
    case sleepy
    case surprised
    case dizzy
}

public enum PetEffect: String, CaseIterable, Codable, Sendable {
    case none
    case zzz
    case hearts
    case stars
    case speech_bubble
    case impact_left
    case impact_right
    case impact_both
    case sweat
    case dust
}

public enum MouseButton: String, Codable, Sendable {
    case left
    case right
    case middle

    public var pawState: PetState {
        switch self {
        case .left: return .left_paw
        case .right: return .right_paw
        case .middle: return .both_paws
        }
    }
}

// MARK: - Spec Constants

public enum StateMachineConstants {
    // Stillness thresholds (ms)
    public static let sitAfterMs: Double = 3000.0
    public static let lieDownAfterMs: Double = 8000.0
    public static let sleepAfterMs: Double = 14000.0

    // Movement thresholds
    public static let directionMinDeltaPx: Double = 2.0
    public static let directionLeashPx: Double = 10.0
    public static let directionHysteresisDeg: Double = 6.0
    public static let movementActiveThresholdPx: Double = 2.0
    public static let wakeMovementThresholdPx: Double = 4.0
    public static let walkSpeedPxPerSec: Double = 40.0
    public static let runSpeedPxPerSec: Double = 650.0
    public static let runToWalkSpeedPxPerSec: Double = 480.0
    public static let locomotionStopGraceMs: Double = 120.0

    // Shake detection
    public static let shakeWindowMs: Double = 600.0
    public static let shakeHardWindowMs: Double = 900.0
    public static let shakeMinSegmentPx: Double = 18.0
    public static let gentleMinReversals: Int = 3
    public static let gentleMinDistancePx: Double = 120.0
    public static let hardMinReversals: Int = 5
    public static let hardMinDistancePx: Double = 420.0
    public static let purrCooldownMs: Double = 800.0

    // Scroll roll
    public static let rollHoldMs: Double = 450.0
    public static let rollDegPerWheelUnit: Double = 1.5
    public static let rollMinDtMsForSpeed: Double = 16.0
    public static let rollMaxSpeedDegPerSec: Double = 1080.0

    // Timed state durations (ms)
    public static let durationWakeUpMs: Double = 550.0
    public static let durationStretchMs: Double = 800.0
    public static let durationLeftPawMs: Double = 350.0
    public static let durationRightPawMs: Double = 350.0
    public static let durationBothPawsMs: Double = 550.0
    public static let durationPurrTurnMs: Double = 1100.0
    public static let durationSpinFallMs: Double = 1400.0
    public static let durationVoiceMs: Double = 700.0
    public static let durationRollMs: Double = 450.0
}

// MARK: - Input Events & Output Snapshot

public enum StateEvent: Sendable {
    case tick(dtMs: Double)
    case pointerMove(x: Double, y: Double, dtMs: Double)
    case mouseDown(button: MouseButton, dtMs: Double)
    case wheel(deltaY: Double, deltaX: Double = 0, dtMs: Double)
    case dragStart(propId: String? = nil, dtMs: Double)
    case dragEnd(dtMs: Double)
    case voiceTrigger(volume: Double? = nil, dtMs: Double)
    case loadingStart(durationMs: Double? = nil, dtMs: Double)
    case loadingEnd(dtMs: Double)
    case forceState(state: PetState, direction: PetDirection? = nil, durationMs: Double? = nil, dtMs: Double)
    case setReducedMotion(enabled: Bool, dtMs: Double)
    case reset(dtMs: Double = 0)

    public var dtMs: Double {
        switch self {
        case .tick(let dt),
             .pointerMove(_, _, let dt),
             .mouseDown(_, let dt),
             .wheel(_, _, let dt),
             .dragStart(_, let dt),
             .dragEnd(let dt),
             .voiceTrigger(_, let dt),
             .loadingStart(_, let dt),
             .loadingEnd(let dt),
             .forceState(_, _, _, let dt),
             .setReducedMotion(_, let dt),
             .reset(let dt):
            return dt
        }
    }
}

public struct StateSnapshot: Equatable, Sendable {
    public let state: PetState
    public var direction: PetDirection
    public var canonicalView: PetDirection
    public var flipX: Bool
    public let expression: PetExpression
    public var effect: PetEffect
    public let sound: String?
    public var rollAngleDeg: Double
    public let rollDirection: Int
    public let rollSpeedDegPerSec: Double
    public var stateElapsedMs: Double
    public let stillMs: Double
    public let loadingActive: Bool
    public let dragging: Bool
    public let reducedMotion: Bool

    public init(
        state: PetState,
        direction: PetDirection,
        canonicalView: PetDirection,
        flipX: Bool,
        expression: PetExpression,
        effect: PetEffect,
        sound: String?,
        rollAngleDeg: Double,
        rollDirection: Int,
        rollSpeedDegPerSec: Double,
        stateElapsedMs: Double,
        stillMs: Double,
        loadingActive: Bool,
        dragging: Bool,
        reducedMotion: Bool
    ) {
        self.state = state
        self.direction = direction
        self.canonicalView = canonicalView
        self.flipX = flipX
        self.expression = expression
        self.effect = effect
        self.sound = sound
        self.rollAngleDeg = rollAngleDeg
        self.rollDirection = rollDirection
        self.rollSpeedDegPerSec = rollSpeedDegPerSec
        self.stateElapsedMs = stateElapsedMs
        self.stillMs = stillMs
        self.loadingActive = loadingActive
        self.dragging = dragging
        self.reducedMotion = reducedMotion
    }
}

// MARK: - Deterministic Cursor State Machine

public final class CursorStateMachine {
    private struct ShakeSample {
        let timeMs: Double
        let dx: Double
        let dy: Double
        let dist: Double
    }

    private enum DurationOverride {
        case useDefault
        case indefinite
        case fixed(Double)
    }

    private enum SoundOverride {
        case automatic(emitSound: Bool)
        case explicit(String?)
    }

    private(set) public var state: PetState = .idle
    private(set) public var direction: PetDirection = .S
    private(set) public var canonicalView: PetDirection = .S
    private(set) public var flipX: Bool = false
    private(set) public var expression: PetExpression = .neutral
    private(set) public var effect: PetEffect = .none
    private(set) public var sound: String? = nil

    private var nowMs: Double = 0
    private var stateElapsedMs: Double = 0
    private var stateDurationMs: Double? = nil
    private var stillMs: Double = 0
    private var noMoveMs: Double = 0

    private var hasPointer: Bool = false
    private var pointerX: Double = 0
    private var pointerY: Double = 0
    /// Trails the pointer on a short leash, so hand jitter does not flip the facing direction.
    private var anchorX: Double = 0
    private var anchorY: Double = 0

    private var shakeSamples: [ShakeSample] = []
    private var purrCooldownUntilMs: Double = 0

    private var rollAngleDeg: Double = 0
    private var rollDirection: Int = 0
    private var rollSpeedDegPerSec: Double = 0

    private var dragging: Bool = false
    private var activePropId: String? = nil
    private var loadingActive: Bool = false
    private var loadingRemainingMs: Double? = nil
    private var reducedMotion: Bool = false
    /// When `false`, stillness caps at `lie_down` instead of transitioning into `.sleep`.
    /// Defaults to `true` to preserve exact `core-spec` Golden Test Vector semantics.
    public var allowSleep: Bool = true

    public init() {
        reset()
    }

    public func reset() {
        state = .idle
        setDirection(.S)
        expression = PetState.idle.expression
        effect = PetState.idle.effect
        sound = nil
        nowMs = 0
        stateElapsedMs = 0
        stateDurationMs = PetState.idle.defaultDurationMs
        stillMs = 0
        noMoveMs = 0
        hasPointer = false
        pointerX = 0
        pointerY = 0
        anchorX = 0
        anchorY = 0
        shakeSamples.removeAll(keepingCapacity: true)
        purrCooldownUntilMs = 0
        rollAngleDeg = 0
        rollDirection = 0
        rollSpeedDegPerSec = 0
        dragging = false
        activePropId = nil
        loadingActive = false
        loadingRemainingMs = nil
        reducedMotion = false
    }

    public func snapshot() -> StateSnapshot {
        StateSnapshot(
            state: state,
            direction: direction,
            canonicalView: canonicalView,
            flipX: flipX,
            expression: expression,
            effect: effect,
            sound: sound,
            rollAngleDeg: rollAngleDeg,
            rollDirection: rollDirection,
            rollSpeedDegPerSec: rollSpeedDegPerSec,
            stateElapsedMs: stateElapsedMs,
            stillMs: stillMs,
            loadingActive: loadingActive,
            dragging: dragging,
            reducedMotion: reducedMotion
        )
    }

    private func setDirection(_ dir: PetDirection) {
        direction = dir
        canonicalView = dir.canonicalView
        flipX = dir.flipX
    }

    private var currentPriority: Int {
        state.priority
    }

    private func enterState(
        _ nextState: PetState,
        duration: DurationOverride = .useDefault,
        sound soundOverride: SoundOverride = .automatic(emitSound: true)
    ) {
        state = nextState
        stateElapsedMs = 0

        switch duration {
        case .useDefault:
            stateDurationMs = nextState.defaultDurationMs
        case .indefinite:
            stateDurationMs = nil
        case .fixed(let value):
            stateDurationMs = value
        }

        expression = nextState.expression
        effect = nextState.effect

        switch soundOverride {
        case .automatic(let emitSound):
            sound = emitSound ? nextState.entrySound : nil
        case .explicit(let explicitSound):
            sound = explicitSound
        }

        if nextState == .spin_fall {
            shakeSamples.removeAll(keepingCapacity: true)
        }
        if nextState == .purr_turn {
            let purrDur = stateDurationMs ?? StateMachineConstants.durationPurrTurnMs
            purrCooldownUntilMs = nowMs + purrDur + StateMachineConstants.purrCooldownMs
        }
        if nextState == .idle {
            noMoveMs = 0
            rollDirection = 0
            rollSpeedDegPerSec = 0
        }
        if !nextState.isPassive {
            stillMs = 0
        }
    }

    private func returnToRestingState() {
        if let chainedNext = state.nextState,
           let duration = stateDurationMs,
           stateElapsedMs >= duration {
            enterState(chainedNext, duration: .useDefault, sound: .automatic(emitSound: true))
            return
        }
        if dragging {
            enterState(.drag_toy, duration: .useDefault, sound: .automatic(emitSound: false))
        } else if loadingActive {
            enterState(.loading, duration: .useDefault, sound: .automatic(emitSound: false))
        } else {
            stillMs = 0
            enterState(.idle, duration: .useDefault, sound: .automatic(emitSound: false))
        }
    }

    /// Faces along (dx, dy), but on a step shorter than the leash keeps the current view until the angle is clearly past the sector edge.
    private func turn(dx: Double, dy: Double, dist: Double) {
        let center = Double(PetDirection.angleSectorsClockwiseFromEast.firstIndex(of: direction) ?? 0) * 45.0
        let off = abs((atan2(dy, dx) * 180.0 / Double.pi - center).remainder(dividingBy: 360.0))
        if dist >= StateMachineConstants.directionLeashPx || off > 22.5 + StateMachineConstants.directionHysteresisDeg {
            setDirection(PetDirection.fromDelta(dx: dx, dy: dy))
        }
    }

    private func evaluateShake(windowMs: Double) -> (reversals: Int, totalDistancePx: Double) {
        let cutoff = nowMs - StateMachineConstants.shakeHardWindowMs
        let from = nowMs - windowMs
        shakeSamples.removeAll { $0.timeMs < cutoff }

        var totalDistancePx: Double = 0
        var accX: Double = 0
        var lastDirX: Int = 0
        var reversalsX: Int = 0
        var accY: Double = 0
        var lastDirY: Int = 0
        var reversalsY: Int = 0

        let minSeg = StateMachineConstants.shakeMinSegmentPx

        for sample in shakeSamples where sample.timeMs >= from {
            totalDistancePx += sample.dist

            accX += sample.dx
            if abs(accX) >= minSeg {
                let dir = accX > 0 ? 1 : -1
                if lastDirX != 0 && dir != lastDirX {
                    reversalsX += 1
                }
                lastDirX = dir
                accX = 0
            }

            accY += sample.dy
            if abs(accY) >= minSeg {
                let dir = accY > 0 ? 1 : -1
                if lastDirY != 0 && dir != lastDirY {
                    reversalsY += 1
                }
                lastDirY = dir
                accY = 0
            }
        }

        return (max(reversalsX, reversalsY), totalDistancePx)
    }

    /// The pointer moved without the pet reacting to it: later motion is measured from here.
    public func syncPointer(x: Double, y: Double) {
        hasPointer = true
        pointerX = x
        pointerY = y
        anchorX = x
        anchorY = y
    }

    /// Discards buffered shake motion so synthetic pointer trajectories (such as toy chase)
    /// or post-pause jumps cannot trigger dizzy `purr_turn` or `spin_fall`.
    public func forgetShake() {
        shakeSamples.removeAll(keepingCapacity: true)
    }

    @discardableResult
    public func step(_ event: StateEvent) -> StateSnapshot {
        let dtMs = event.dtMs
        sound = nil

        // 1. Reset
        if case .reset = event {
            reset()
            return snapshot()
        }

        // 2. Advance clock and timed loading countdown
        nowMs += dtMs
        var transitionedByExpiry = false
        if loadingActive, let remaining = loadingRemainingMs {
            let nextRemaining = remaining - dtMs
            if nextRemaining <= 0 {
                loadingActive = false
                loadingRemainingMs = nil
                if state == .loading {
                    returnToRestingState()
                    transitionedByExpiry = true
                }
            } else {
                loadingRemainingMs = nextRemaining
            }
        }

        // 3. Control events
        switch event {
        case .setReducedMotion(let enabled, _):
            reducedMotion = enabled
            if reducedMotion {
                shakeSamples.removeAll(keepingCapacity: true)
                dragging = false
                activePropId = nil
                loadingActive = false
                loadingRemainingMs = nil
                stillMs = 0
                enterState(.idle, duration: .useDefault, sound: .automatic(emitSound: false))
            }
            return snapshot()

        case .forceState(let targetState, let optDirection, let optDurationMs, _):
            if let dir = optDirection {
                setDirection(dir)
            }
            // A timed drag ends by itself; only an open-ended one waits for drag_end.
            dragging = targetState == .drag_toy && (optDurationMs ?? 0) <= 0
            if targetState == .loading {
                loadingActive = true
                if let dur = optDurationMs, dur > 0 {
                    loadingRemainingMs = dur
                } else {
                    loadingRemainingMs = nil
                }
            } else {
                loadingActive = false
                loadingRemainingMs = nil
            }
            switch targetState {
            case .sit:
                stillMs = StateMachineConstants.sitAfterMs
            case .lie_down:
                stillMs = StateMachineConstants.lieDownAfterMs
            case .sleep:
                stillMs = StateMachineConstants.sleepAfterMs
            default:
                stillMs = 0
            }
            let durationOverride: DurationOverride
            if let dur = optDurationMs {
                durationOverride = dur < 0 ? .indefinite : .fixed(dur)
            } else {
                durationOverride = .useDefault
            }
            enterState(targetState, duration: durationOverride, sound: .automatic(emitSound: true))
            return snapshot()

        default:
            break
        }

        // 4. Reduced motion guard
        if reducedMotion {
            return snapshot()
        }

        // 5. Advance active timed state expiry
        stateElapsedMs += dtMs
        if let duration = stateDurationMs, stateElapsedMs >= duration {
            returnToRestingState()
            transitionedByExpiry = true
        }

        // 6. Dispatch input event
        var isStationary = false

        switch event {
        case .tick:
            isStationary = true

        case .loadingStart(let optDurationMs, _):
            loadingActive = true
            if let dur = optDurationMs, dur > 0 {
                loadingRemainingMs = dur
            } else {
                loadingRemainingMs = nil
            }
            if currentPriority <= PetState.loading.priority {
                enterState(.loading, duration: .indefinite, sound: .automatic(emitSound: state != .loading))
            }

        case .loadingEnd:
            loadingActive = false
            loadingRemainingMs = nil
            if state == .loading {
                returnToRestingState()
            }

        case .dragStart(let propId, _):
            dragging = true
            activePropId = propId ?? "default"
            stillMs = 0
            if currentPriority < PetState.drag_toy.priority {
                enterState(.drag_toy, duration: .useDefault, sound: .automatic(emitSound: true))
            }

        case .dragEnd:
            dragging = false
            activePropId = nil
            if state == .drag_toy {
                returnToRestingState()
            }

        case .mouseDown(let button, _):
            let target = button.pawState
            if currentPriority <= target.priority {
                enterState(target, duration: .useDefault, sound: .automatic(emitSound: true))
            }

        case .voiceTrigger(let volume, _):
            if currentPriority <= PetState.voice.priority {
                let muted = (volume != nil && volume! <= 0)
                enterState(.voice, duration: .useDefault, sound: .explicit(muted ? nil : "voice"))
            }

        case .wheel(let deltaY, _, let wheelDtMs):
            if deltaY != 0 && currentPriority <= PetState.roll.priority {
                let dAngle = deltaY * StateMachineConstants.rollDegPerWheelUnit
                var nextAngle = (rollAngleDeg + dAngle).truncatingRemainder(dividingBy: 360.0)
                if nextAngle < 0 {
                    nextAngle += 360.0
                }
                if nextAngle == 0 {
                    nextAngle = 0
                }
                rollAngleDeg = nextAngle
                rollDirection = deltaY > 0 ? 1 : -1

                let effDt = max(wheelDtMs, StateMachineConstants.rollMinDtMsForSpeed)
                let rawSpeed = (dAngle / effDt) * 1000.0
                let maxSpd = StateMachineConstants.rollMaxSpeedDegPerSec
                rollSpeedDegPerSec = max(-maxSpd, min(maxSpd, rawSpeed))
                stillMs = 0

                if state == .roll {
                    stateElapsedMs = 0
                    stateDurationMs = StateMachineConstants.rollHoldMs
                } else {
                    enterState(
                        .roll,
                        duration: .fixed(StateMachineConstants.rollHoldMs),
                        sound: .automatic(emitSound: true)
                    )
                }
            }

        case .pointerMove(let x, let y, let moveDtMs):
            var dx: Double = 0
            var dy: Double = 0
            var dist: Double = 0
            var speedPxPerSec: Double = 0

            if !hasPointer {
                hasPointer = true
                pointerX = x
                pointerY = y
                anchorX = x
                anchorY = y
            } else {
                dx = x - pointerX
                dy = y - pointerY
                dist = hypot(dx, dy)
                pointerX = x
                pointerY = y
                speedPxPerSec = moveDtMs > 0 ? (dist / moveDtMs) * 1000.0 : 0
            }

            let leashX = x - anchorX
            let leashY = y - anchorY
            let leash = hypot(leashX, leashY)
            let taut = leash > StateMachineConstants.directionLeashPx
            if (dist >= StateMachineConstants.directionMinDeltaPx || taut) && leash >= StateMachineConstants.directionMinDeltaPx {
                turn(dx: leashX, dy: leashY, dist: dist)
            }
            if taut {
                anchorX = x - leashX / leash * StateMachineConstants.directionLeashPx
                anchorY = y - leashY / leash * StateMachineConstants.directionLeashPx
            }

            if dist > 0 && state != .spin_fall {
                shakeSamples.append(ShakeSample(timeMs: nowMs, dx: dx, dy: dy, dist: dist))
                let hardShake = evaluateShake(windowMs: StateMachineConstants.shakeHardWindowMs)
                if hardShake.reversals >= StateMachineConstants.hardMinReversals &&
                    hardShake.totalDistancePx >= StateMachineConstants.hardMinDistancePx {
                    enterState(.spin_fall, duration: .useDefault, sound: .automatic(emitSound: true))
                    return snapshot()
                }
                let shakeResult = evaluateShake(windowMs: StateMachineConstants.shakeWindowMs)
                if shakeResult.reversals >= StateMachineConstants.gentleMinReversals &&
                    shakeResult.totalDistancePx >= StateMachineConstants.gentleMinDistancePx &&
                    nowMs >= purrCooldownUntilMs &&
                    currentPriority < PetState.purr_turn.priority {
                    enterState(.purr_turn, duration: .useDefault, sound: .automatic(emitSound: true))
                    return snapshot()
                }
            }

            if dist < StateMachineConstants.movementActiveThresholdPx {
                isStationary = true
            } else {
                if state == .sleep {
                    if dist >= StateMachineConstants.wakeMovementThresholdPx {
                        noMoveMs = 0
                        enterState(.wake_up, duration: .useDefault, sound: .automatic(emitSound: true))
                    }
                } else if currentPriority <= PetState.run.priority {
                    stillMs = 0
                    var target = state
                    if speedPxPerSec >= StateMachineConstants.runSpeedPxPerSec {
                        noMoveMs = 0
                        target = .run
                    } else if state == .run && speedPxPerSec >= StateMachineConstants.runToWalkSpeedPxPerSec {
                        noMoveMs = 0
                        target = .run
                    } else if speedPxPerSec >= StateMachineConstants.walkSpeedPxPerSec {
                        noMoveMs = 0
                        target = .walk
                    } else if state == .sit || state == .lie_down {
                        if dist >= StateMachineConstants.wakeMovementThresholdPx {
                            noMoveMs = 0
                            target = .idle
                        }
                    } else if state == .walk || state == .run {
                        isStationary = true
                    }

                    if !isStationary && target != state {
                        enterState(target, duration: .useDefault, sound: .automatic(emitSound: true))
                    }
                }
            }

        case .forceState, .setReducedMotion, .reset:
            break
        }

        // 7. Stationary progression (locomotion stop grace & stillness chain)
        if isStationary && !transitionedByExpiry {
            if state == .walk || state == .run {
                noMoveMs += dtMs
                if stateDurationMs == nil && noMoveMs >= StateMachineConstants.locomotionStopGraceMs {
                    returnToRestingState()
                }
            } else if state.isPassive {
                stillMs += dtMs
                if !allowSleep && state != .sleep {
                    stillMs = min(stillMs, StateMachineConstants.lieDownAfterMs)
                }
                if allowSleep && stillMs >= StateMachineConstants.sleepAfterMs && state != .sleep {
                    enterState(.sleep, duration: .useDefault, sound: .automatic(emitSound: true))
                } else if stillMs >= StateMachineConstants.lieDownAfterMs &&
                    stillMs < StateMachineConstants.sleepAfterMs &&
                    state != .lie_down {
                    enterState(.lie_down, duration: .useDefault, sound: .automatic(emitSound: true))
                } else if stillMs >= StateMachineConstants.sitAfterMs &&
                    stillMs < StateMachineConstants.lieDownAfterMs &&
                    state != .sit {
                    enterState(.sit, duration: .useDefault, sound: .automatic(emitSound: true))
                }
            }
        }

        return snapshot()
    }
}
