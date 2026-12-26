import AppKit
import CoreGraphics
import Foundation
import MyCursorPetCore
import MyCursorPetSkin
import QuartzCore

/// Retina-aware CoreGraphics renderer drawing sprite-atlas frames, horizontal mirroring (`SE/E/NE`),
/// ground-contact shadow, draggable prop, comic speech bubbles, and particle effects (`Zzz`, hearts, stars, impact, sweat, dust).
public final class PetRendererView: NSView {
    public var skin: LoadedSkin {
        didSet {
            speechLineIndex = 0
            activeSpeechText = nil
            rollMotion.reset()
            gaitMotion.reset()
            currentRenderFrame = nil
            crossfadeFromFrame = nil
            crossfadeElapsedMs = 0.0
            crossfadeDurationMs = 0.0
            vxLag = 0.0
            leanRad = 0.0
            squashPos = 0.0
            squashVel = 0.0
            needsDisplay = true
        }
    }

    public var displaySizePx: Int {
        didSet { needsDisplay = true }
    }

    public var language: AppLanguage {
        didSet {
            if snapshot.effect == .speech_bubble {
                refreshSpeechLine(advance: false)
            }
            needsDisplay = true
        }
    }

    /// Ground-contact anchor in flipped (top-left Y-down) view coordinates.
    public var anchorPoint: CGPoint = CGPoint(x: 120, y: 158)

    private struct CachedRenderFrame {
        let clipKey: String
        let view: PetDirection
        let frame: ResolvedSpriteFrame
        let flipX: Bool
        let rollRad: CGFloat
        let lift: CGFloat
    }

    private var snapshot: StateSnapshot
    private var renderedState: PetState = .idle
    private var renderedDirection: PetDirection = .SW
    private var renderedRollAngleDeg: Double = 0.0
    private var act = ActOutput()
    private var previousState: PetState = .idle
    private var previousAct: PetAct? = nil
    private var previousDirection: PetDirection = .SW
    private var clockSec: Double = 0
    private var speechLineIndex: Int = 0
    private var activeSpeechText: String? = nil

    // Track D visual motion controllers (all disabled under reducedMotion == true)
    private var rollMotion = VisualRollMotion()
    private var gaitMotion = ContinuousGaitMotion()
    private var rollTuckScaleX: Double = 1.0
    private var rollTuckScaleY: Double = 1.0
    private var activeClickMotion: PointerClickSample? = nil
    private var pointerDeltaFromGround: (dx: Double, dy: Double)? = nil

    // Zero-RAM clip/view transition crossfade (references already-cached CGImages)
    private var currentRenderFrame: CachedRenderFrame? = nil
    private var crossfadeFromFrame: CachedRenderFrame? = nil
    private var crossfadeElapsedMs: Double = 0.0
    private var crossfadeDurationMs: Double = 0.0

    // Clean-room runtime secondary motion (disabled when reducedMotion == true)
    private var lastEffectiveFlipX: Bool = false
    private var flipSqueezeElapsedMs: Double = 85.0
    private var frontPassRemainingMs: Double = 0.0
    private var vxLag: Double = 0.0
    private var leanRad: Double = 0.0
    private var squashPos: Double = 0.0
    private var squashVel: Double = 0.0
    private var pawContactKicked: Bool = false

    /// True while any visual-layer animation (roll upright finish-out, crossfade, click arc,
    /// brake lean, or squash spring) needs 60Hz updates even after `StateMachine` reports `.idle`.
    public var isVisualMotionActive: Bool {
        guard !snapshot.reducedMotion else { return false }
        if rollMotion.isActive || crossfadeFromFrame != nil || PointerClickMotion.isClickState(renderedState) {
            return true
        }
        return flipSqueezeElapsedMs < 85.0 ||
            frontPassRemainingMs > 0.0 ||
            abs(leanRad) > 0.001 ||
            abs(vxLag) > 2.0 ||
            abs(squashPos) > 0.001 ||
            abs(squashVel) > 0.01
    }

    public override var isFlipped: Bool { true }
    public override var isOpaque: Bool { false }

    public init(frame: NSRect, skin: LoadedSkin, displaySizePx: Int, language: AppLanguage) {
        self.skin = skin
        self.displaySizePx = displaySizePx
        self.language = language
        self.snapshot = CursorStateMachine().snapshot()
        super.init(frame: frame)

        wantsLayer = true
        layer?.isOpaque = false
        layer?.backgroundColor = NSColor.clear.cgColor
        layer?.contentsScale = NSScreen.main?.backingScaleFactor ?? 2.0
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("init(coder:) is not supported")
    }

    public func updateBackingScale(_ scale: CGFloat) {
        layer?.contentsScale = max(1.0, scale)
        needsDisplay = true
    }

    /// Deterministic direction fallback matching `SkinLoader` so `gaitPhase ∈ [0, 1)` maps 1:1 to atlas frames.
    private static let deterministicDirectionOrder: [String] = ["S", "SW", "W", "NW", "N", "NE", "E", "SE"]

    private func gaitElapsedMs(for state: PetState, direction: PetDirection, phase: Double) -> Double {
        let clampedPhase = max(0.0, min(0.999999, phase))
        guard let atlas = skin.atlas,
              let views = atlas.frames[state.rawValue], !views.isEmpty else {
            return clampedPhase * 1000.0
        }
        let animSpec = skin.manifest.animations[state.rawValue]
        let isDirectional = animSpec?.directional ?? true
        let frames: [AtlasFrameRect]?
        if !isDirectional {
            frames = (views["S"]?.isEmpty == false ? views["S"] : nil) ?? Self.firstSequence(in: views)
        } else if let native = views[direction.rawValue], !native.isEmpty {
            frames = native
        } else if let mapped = animSpec?.mirrorMap?[direction.rawValue],
                  let mirrored = views[mapped], !mirrored.isEmpty {
            frames = mirrored
        } else if let canonical = views[direction.canonicalView.rawValue], !canonical.isEmpty {
            frames = canonical
        } else {
            frames = Self.firstSequence(in: views)
        }

        guard let seq = frames, !seq.isEmpty else {
            return clampedPhase * 1000.0
        }

        let shouldLoop = animSpec?.loop ?? state.isLooping
        let rawFps = max(1.0, animSpec?.fps ?? 12.0)
        let fps: Double
        if animSpec?.mode == "rig", rawFps > 24.0, seq.count > 1 {
            if !shouldLoop, let durMs = state.defaultDurationMs, durMs > 0 {
                fps = max(2.0, Double(seq.count) / (durMs / 1000.0))
            } else if state == .run {
                fps = min(rawFps, 15.0)
            } else {
                fps = min(rawFps, 12.0)
            }
        } else {
            fps = rawFps
        }

        let defaultMs = 1000.0 / fps
        let totalDurationMs: Double
        if seq.contains(where: { ($0.durationMs ?? 0) > 0 }) {
            totalDurationMs = seq.reduce(0.0) { $0 + ($1.durationMs ?? defaultMs) }
        } else {
            totalDurationMs = Double(seq.count) * defaultMs
        }
        return totalDurationMs > 0 ? clampedPhase * totalDurationMs : 0.0
    }

    private static func firstSequence(in views: [String: [AtlasFrameRect]]) -> [AtlasFrameRect]? {
        for key in deterministicDirectionOrder {
            if let seq = views[key], !seq.isEmpty { return seq }
        }
        for key in views.keys.sorted() {
            if let seq = views[key], !seq.isEmpty { return seq }
        }
        return nil
    }

    private static func crossfadeDurationMs(
        fromClip: String,
        toClip: String,
        toState: PetState,
        isRollTransition: Bool,
        clipChanged: Bool
    ) -> Double {
        if isRollTransition || fromClip == "state:roll" || toClip == "state:roll" {
            return 95.0
        }
        if clipChanged {
            switch toState {
            case .sit, .lie_down, .sleep, .stretch, .wake_up:
                return 110.0
            case .left_paw, .right_paw, .both_paws:
                return 70.0
            case .idle, .walk, .run, .drag_toy:
                return 75.0
            default:
                return 85.0
            }
        }
        return 70.0
    }

    public func update(
        snapshot machineSnapshot: StateSnapshot,
        clockSec: Double,
        speedPxPerSec: Double = 0,
        velocityX: Double = 0,
        act: ActOutput = ActOutput(),
        scrollDeltaY: Double = 0,
        isCompanionMode: Bool = true,
        clickMotion: PointerClickSample? = nil,
        pointerDeltaFromRenderedGround: (dx: Double, dy: Double)? = nil
    ) {
        let prevAct = self.previousAct
        self.act = act
        self.activeClickMotion = clickMotion
        self.pointerDeltaFromGround = pointerDeltaFromRenderedGround

        var newSnapshot = machineSnapshot
        let dtMs: Double = self.clockSec > 0
            ? min(100.0, max(0.0, (clockSec - self.clockSec) * 1000.0))
            : 0.0

        // 1. Elastic velocity-driven scroll-roll with guaranteed upright finish-out (324 deg, >= 0.6 turns)
        let rollOut = rollMotion.step(
            snapshot: newSnapshot,
            dtMs: dtMs,
            scrollDeltaY: scrollDeltaY,
            speedPxPerSec: speedPxPerSec,
            actActive: act.act != nil
        )
        let renderState = rollOut.effectiveState
        self.renderedState = renderState
        self.renderedRollAngleDeg = rollOut.angleDeg
        self.rollTuckScaleX = newSnapshot.reducedMotion ? 1.0 : rollOut.entryTuckScaleX
        self.rollTuckScaleY = newSnapshot.reducedMotion ? 1.0 : rollOut.entryTuckScaleY
        if rollOut.isRolling {
            newSnapshot.rollAngleDeg = rollOut.angleDeg
        }

        // 2. Default resting Companion orientation to SW (facing cursor)
        if renderState == .idle {
            var facing = newSnapshot.direction.turnedTowardViewer(idleMs: newSnapshot.stateElapsedMs)
            if isCompanionMode && facing == .S {
                facing = .SW
            }
            newSnapshot.direction = facing
            newSnapshot.canonicalView = facing.canonicalView
            newSnapshot.flipX = facing.flipX
        }

        // 3. Continuous distance-coupled stride phase (zero 0.6 floor, preserved across walk <-> run)
        let currentGaitPhase = gaitMotion.step(
            state: renderState,
            speedPxPerSec: speedPxPerSec,
            displaySizePx: Double(max(24, min(256, displaySizePx))),
            dtMs: dtMs,
            reducedMotion: newSnapshot.reducedMotion
        )

        // 4. Optional extra acts override (pounce looks where it lands)
        if !newSnapshot.reducedMotion, let id = act.act, let clip = skin.manifest.acts?.clips[id.rawValue] {
            if let leap = act.leap, hypot(leap.dx, leap.dy) > 4 {
                let facing = PetDirection.fromDelta(dx: leap.dx, dy: leap.dy)
                newSnapshot.direction = facing
                newSnapshot.canonicalView = facing.canonicalView
                newSnapshot.flipX = facing.flipX
            }
            newSnapshot.effect = clip.effect.flatMap { PetEffect(rawValue: $0) } ?? PetEffect.none
            newSnapshot.stateElapsedMs = act.actMs
        }

        let stateChanged = renderState != previousState
        let effectBecameBubble = newSnapshot.effect == .speech_bubble &&
            (stateChanged || snapshot.effect != .speech_bubble || newSnapshot.stateElapsedMs < snapshot.stateElapsedMs)
        let isClickState = PointerClickMotion.isClickState(renderState) && act.act == nil

        // 5. Update clean-room secondary motion polish (disabled under reducedMotion)
        if newSnapshot.reducedMotion {
            flipSqueezeElapsedMs = 85.0
            frontPassRemainingMs = 0.0
            vxLag = 0.0
            leanRad = 0.0
            squashPos = 0.0
            squashVel = 0.0
            pawContactKicked = false
            lastEffectiveFlipX = false
        } else {
            let effectiveDirectional: Bool
            if let id = act.act, let clip = skin.manifest.acts?.clips[id.rawValue] {
                effectiveDirectional = clip.directional
            } else {
                effectiveDirectional = skin.manifest.animations[renderState.rawValue]?.directional ?? true
            }
            let effectiveFlip: Bool
            if isClickState {
                effectiveFlip = clickMotion?.flipX ?? false
            } else {
                effectiveFlip = effectiveDirectional && newSnapshot.flipX
            }
            if effectiveFlip != lastEffectiveFlipX {
                lastEffectiveFlipX = effectiveFlip
                flipSqueezeElapsedMs = 0.0
                let crossedHorizontally =
                    Self.horizontalSign(previousDirection) != 0 &&
                    Self.horizontalSign(newSnapshot.direction) == -Self.horizontalSign(previousDirection)
                if crossedHorizontally && act.act == nil &&
                    (renderState == .idle || renderState == .walk || renderState == .run) {
                    frontPassRemainingMs = 45.0
                }
            } else {
                flipSqueezeElapsedMs = min(85.0, flipSqueezeElapsedMs + dtMs)
            }

            if frontPassRemainingMs > 0 {
                frontPassRemainingMs = max(0.0, frontPassRemainingMs - dtMs)
            }

            // Steady velocity bank (±6 deg) + 2nd-order velocity-lag inertial braking/accel lean (±5 deg)
            let dtSec = dtMs / 1000.0
            if dtSec > 0 {
                vxLag += (velocityX - vxLag) * (1.0 - exp(-dtSec / 0.055))
            }
            let steadyBankDeg: Double
            if act.act == nil && (renderState == .walk || renderState == .run || renderState == .drag_toy) {
                steadyBankDeg = max(-1.0, min(1.0, velocityX / 450.0)) * 6.0
            } else {
                steadyBankDeg = 0.0
            }
            let brakeLeanDeg: Double
            if act.act == nil && renderState != .roll && renderState != .spin_fall && renderState != .sleep && renderState != .lie_down {
                brakeLeanDeg = max(-5.0, min(5.0, (velocityX - vxLag) * 0.012))
            } else {
                brakeLeanDeg = 0.0
            }
            let targetLeanRad = max(-10.0, min(10.0, steadyBankDeg + brakeLeanDeg)) * Double.pi / 180.0
            leanRad += (targetLeanRad - leanRad) * (1.0 - exp(-dtMs / 65.0))
            if abs(leanRad) < 0.0004 && abs(targetLeanRad) < 0.0004 {
                leanRad = 0.0
            }
            if abs(vxLag) < 0.5 && abs(velocityX) < 0.5 {
                vxLag = 0.0
            }

            // 1D transition squash-stretch spring kicks (omega = 26 rad/s critically damped)
            if !isClickState || stateChanged || newSnapshot.stateElapsedMs < snapshot.stateElapsedMs {
                pawContactKicked = false
            }
            if rollOut.justLandedUpright {
                squashVel -= 3.2
            }
            if stateChanged {
                if (previousState == .walk || previousState == .run) && renderState == .idle {
                    squashVel -= 2.2
                } else if renderState == .wake_up || renderState == .stretch {
                    squashVel += 3.6
                }
            }
            if prevAct == .pounce && act.act == nil {
                squashVel -= 3.2
            }
            if isClickState && !pawContactKicked {
                if renderState == .both_paws && newSnapshot.stateElapsedMs >= PointerClickMotion.mmbTouchdownMs {
                    pawContactKicked = true
                    squashVel -= 4.2
                } else if (renderState == .left_paw || renderState == .right_paw) &&
                    newSnapshot.stateElapsedMs >= PointerClickMotion.pawContactMs {
                    pawContactKicked = true
                    squashVel += 2.6
                }
            }

            // Unconditionally stable analytical critically-damped spring (omega = 26 rad/s)
            if dtMs > 0 && (abs(squashPos) > 1e-4 || abs(squashVel) > 1e-4) {
                let omega = 26.0
                let decay = exp(-omega * dtSec)
                let c1 = squashPos
                let c2 = squashVel + omega * squashPos
                squashPos = max(-0.18, min(0.18, (c1 + c2 * dtSec) * decay))
                squashVel = (c2 - omega * (c1 + c2 * dtSec)) * decay
                if abs(squashPos) < 1e-4 && abs(squashVel) < 1e-3 {
                    squashPos = 0.0
                    squashVel = 0.0
                }
            }
        }

        // 6. Resolve current sprite frame & drive Zero-RAM transition crossfade (70–110ms)
        let renderDirection: PetDirection
        if isClickState {
            renderDirection = .SW
        } else if !newSnapshot.reducedMotion && frontPassRemainingMs > 0 && act.act == nil &&
            (renderState == .idle || renderState == .walk || renderState == .run) {
            renderDirection = .S
        } else {
            renderDirection = newSnapshot.direction
        }
        self.renderedDirection = renderDirection

        let elapsedForAtlas: Double
        if newSnapshot.reducedMotion {
            elapsedForAtlas = 0.0
        } else if ContinuousGaitMotion.isGaitState(renderState) {
            elapsedForAtlas = gaitElapsedMs(for: renderState, direction: renderDirection, phase: currentGaitPhase)
        } else if renderState == .roll {
            elapsedForAtlas = rollOut.rollElapsedMs
        } else {
            elapsedForAtlas = newSnapshot.stateElapsedMs
        }

        let rollDegForAtlas: Double? = (renderState == .roll && !newSnapshot.reducedMotion) ? rollOut.angleDeg : nil
        let actElapsedMs: Double = newSnapshot.reducedMotion ? 0.0 : act.actMs
        let actFrame = act.act.flatMap { skin.actFrame($0, direction: renderDirection, elapsedMs: actElapsedMs) }
        let resolvedAtlas = actFrame ?? skin.frame(
            for: renderState,
            direction: renderDirection,
            elapsedMs: elapsedForAtlas,
            rollAngleDeg: rollDegForAtlas
        )

        let totalLift = newSnapshot.reducedMotion
            ? CGFloat(0.0)
            : CGFloat((act.leap?.lift ?? 0.0) + (clickMotion?.lift ?? 0.0))

        let effectiveDirectionalForClip: Bool
        if let id = act.act, let clip = skin.manifest.acts?.clips[id.rawValue] {
            effectiveDirectionalForClip = clip.directional
        } else {
            effectiveDirectionalForClip = skin.manifest.animations[renderState.rawValue]?.directional ?? true
        }
        let resolvedViewKey: PetDirection
        if isClickState {
            resolvedViewKey = .SW
        } else if !effectiveDirectionalForClip {
            resolvedViewKey = .S
        } else {
            resolvedViewKey = renderDirection.canonicalView
        }

        let nextRenderFrame: CachedRenderFrame? = resolvedAtlas.map { frame in
            let frameFlipX: Bool
            if actFrame != nil {
                frameFlipX = frame.flipX
            } else if isClickState {
                frameFlipX = clickMotion?.flipX ?? false
            } else {
                frameFlipX = frame.flipX
            }
            let frameRollRad: CGFloat = (actFrame == nil && renderState == .roll && !newSnapshot.reducedMotion && frame.frameCount < 12)
                ? CGFloat(rollOut.angleDeg * Double.pi / 180.0)
                : 0.0
            let clipKey = act.act.map { "act:\($0.rawValue)" } ?? "state:\(renderState.rawValue)"
            return CachedRenderFrame(
                clipKey: clipKey,
                view: resolvedViewKey,
                frame: frame,
                flipX: frameFlipX,
                rollRad: frameRollRad,
                lift: totalLift
            )
        }

        if newSnapshot.reducedMotion || nextRenderFrame == nil {
            crossfadeFromFrame = nil
            crossfadeElapsedMs = 0.0
            crossfadeDurationMs = 0.0
        } else if let prev = currentRenderFrame, let cur = nextRenderFrame {
            let clipChanged = prev.clipKey != cur.clipKey
            let viewChanged = prev.view != cur.view || prev.flipX != cur.flipX
            let isRollTransition = rollOut.justEntered || rollOut.justLandedUpright
            if clipChanged || viewChanged || isRollTransition {
                let dur = Self.crossfadeDurationMs(
                    fromClip: prev.clipKey,
                    toClip: cur.clipKey,
                    toState: renderState,
                    isRollTransition: isRollTransition,
                    clipChanged: clipChanged
                )
                crossfadeFromFrame = prev
                crossfadeDurationMs = dur
                crossfadeElapsedMs = min(dtMs, dur * 0.25)
            } else if crossfadeFromFrame != nil {
                crossfadeElapsedMs += dtMs
                if crossfadeElapsedMs >= crossfadeDurationMs {
                    crossfadeFromFrame = nil
                    crossfadeElapsedMs = 0.0
                    crossfadeDurationMs = 0.0
                }
            }
        }
        currentRenderFrame = nextRenderFrame

        self.snapshot = newSnapshot
        self.clockSec = clockSec
        self.previousState = renderState
        self.previousAct = act.act
        self.previousDirection = newSnapshot.direction

        if effectBecameBubble {
            refreshSpeechLine(advance: true)
        } else if newSnapshot.effect != .speech_bubble {
            activeSpeechText = nil
        }

        needsDisplay = true
    }

    private static func horizontalSign(_ dir: PetDirection) -> Int {
        switch dir {
        case .W, .SW, .NW: return -1
        case .E, .SE, .NE: return 1
        case .S, .N: return 0
        }
    }

    private func refreshSpeechLine(advance: Bool) {
        let lines = skin.manifest.speechLines(for: snapshot.state, language: language)
        guard !lines.isEmpty else {
            activeSpeechText = nil
            return
        }
        let idx = speechLineIndex % lines.count
        activeSpeechText = lines[idx]
        if advance {
            speechLineIndex = (speechLineIndex + 1) % lines.count
        }
    }

    // MARK: - CoreGraphics Drawing

    public override func draw(_ dirtyRect: NSRect) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }

        ctx.saveGState()
        ctx.clear(bounds)
        ctx.interpolationQuality = .high
        ctx.setShouldAntialias(true)

        let size = CGFloat(max(24, min(256, displaySizePx)))
        let groundX = anchorPoint.x
        let groundY = anchorPoint.y

        // 1. Resolve current frame (already cached by update(); fallback safely if draw() runs before first update)
        let activeRender: CachedRenderFrame?
        if let cached = currentRenderFrame {
            activeRender = cached
        } else if let fallbackFrame = skin.frame(for: renderedState, direction: renderedDirection, elapsedMs: 0.0) {
            let isClick = PointerClickMotion.isClickState(renderedState) && act.act == nil
            activeRender = CachedRenderFrame(
                clipKey: "state:\(renderedState.rawValue)",
                view: renderedDirection,
                frame: fallbackFrame,
                flipX: isClick ? (activeClickMotion?.flipX ?? false) : fallbackFrame.flipX,
                rollRad: 0.0,
                lift: 0.0
            )
        } else {
            activeRender = nil
        }

        // Ground-contact shadow (always pinned on ground while airborne during Act pounce or MMB leap-pounce)
        let totalLift: CGFloat = snapshot.reducedMotion
            ? 0.0
            : CGFloat((act.leap?.lift ?? 0.0) + (activeClickMotion?.lift ?? 0.0))
        let isAirborne = !snapshot.reducedMotion && (act.leap != nil || (activeClickMotion?.isAirborne ?? false))
        let petY = groundY - totalLift
        if activeRender == nil || isAirborne {
            let maxLift = max(CGFloat(1.0), size * 0.28)
            let airFraction = min(CGFloat(1.0), totalLift / maxLift)
            drawGroundShadow(in: ctx, groundX: groundX, groundY: groundY, displaySize: size, airFraction: airFraction)
        }

        // 2. Behind-character dust puffs during run
        if snapshot.effect == .dust && !snapshot.reducedMotion {
            drawDustEffect(in: ctx, groundX: groundX, groundY: groundY, displaySize: size)
        }

        // 3. Pet sprite from atlas (with zero-RAM clip/view crossfade) or crisp vector fallback
        let flipU = min(1.0, max(0.0, flipSqueezeElapsedMs / 85.0))
        let flipScaleX: Double = snapshot.reducedMotion ? 1.0 : (1.0 - 0.22 * (1.0 - flipU) * (1.0 - flipU))
        let squash: Double = snapshot.reducedMotion ? 0.0 : max(-0.18, min(0.18, squashPos))
        let tuckX: Double = snapshot.reducedMotion ? 1.0 : rollTuckScaleX
        let tuckY: Double = snapshot.reducedMotion ? 1.0 : rollTuckScaleY
        let coilX: Double = snapshot.reducedMotion ? 1.0 : (activeClickMotion?.coilScaleX ?? 1.0)
        let coilY: Double = snapshot.reducedMotion ? 1.0 : (activeClickMotion?.coilScaleY ?? 1.0)
        let motionScaleX = CGFloat((1.0 - squash) * flipScaleX * tuckX * coilX)
        let motionScaleY = CGFloat((1.0 + squash) * tuckY * coilY)
        let motionLean = snapshot.reducedMotion ? CGFloat(0.0) : CGFloat(leanRad)
        let hasMotionTransform = abs(motionLean) > 0.0005 || abs(motionScaleX - 1.0) > 0.0005 || abs(motionScaleY - 1.0) > 0.0005

        ctx.saveGState()
        if hasMotionTransform {
            ctx.translateBy(x: groundX, y: petY)
            if abs(motionLean) > 0.0005 {
                ctx.rotate(by: motionLean)
            }
            ctx.scaleBy(x: motionScaleX, y: motionScaleY)
            ctx.translateBy(x: -groundX, y: -petY)
        }
        var spriteTopY = groundY - size
        if let cur = activeRender {
            if !snapshot.reducedMotion, let prev = crossfadeFromFrame, crossfadeDurationMs > 0.0 {
                let u = min(1.0, max(0.0, crossfadeElapsedMs / crossfadeDurationMs))
                let w = u * u * (3.0 - 2.0 * u)
                let prevAlpha = CGFloat(1.0 - w)
                let curAlpha = CGFloat(w)
                if prevAlpha > 0.01 {
                    ctx.saveGState()
                    ctx.setAlpha(prevAlpha)
                    _ = drawAtlasFrame(
                        prev.frame,
                        flipX: prev.flipX,
                        rollRad: prev.rollRad,
                        in: ctx,
                        groundX: groundX,
                        groundY: groundY - prev.lift,
                        displaySize: size
                    )
                    ctx.restoreGState()
                }
                ctx.saveGState()
                ctx.setAlpha(curAlpha)
                spriteTopY = drawAtlasFrame(
                    cur.frame,
                    flipX: cur.flipX,
                    rollRad: cur.rollRad,
                    in: ctx,
                    groundX: groundX,
                    groundY: groundY - cur.lift,
                    displaySize: size
                )
                ctx.restoreGState()
            } else {
                spriteTopY = drawAtlasFrame(
                    cur.frame,
                    flipX: cur.flipX,
                    rollRad: cur.rollRad,
                    in: ctx,
                    groundX: groundX,
                    groundY: petY,
                    displaySize: size
                )
            }
        } else {
            spriteTopY = drawFallbackPet(in: ctx, groundX: groundX, groundY: petY, displaySize: size)
        }
        ctx.restoreGState()

        // 4. Draggable prop beside paws in drag_toy (skip if atlas already bakes dedicated drag_toy frames)
        let hasAtlasDragToy = !(skin.atlas?.frames[PetState.drag_toy.rawValue]?.isEmpty ?? true)
        if !hasAtlasDragToy, renderedState == .drag_toy, let propImg = skin.propImage {
            drawProp(propImg, in: ctx, groundX: groundX, groundY: groundY, displaySize: size)
        }

        // 5. Foreground visual effects
        switch snapshot.effect {
        case .zzz:
            drawZzzEffect(in: ctx, centerX: groundX, topY: spriteTopY, displaySize: size)
        case .hearts:
            drawHeartsEffect(in: ctx, centerX: groundX, topY: spriteTopY, displaySize: size)
        case .stars:
            drawStarsEffect(in: ctx, centerX: groundX, topY: spriteTopY, displaySize: size)
        case .speech_bubble:
            if let text = activeSpeechText, !text.isEmpty {
                drawSpeechBubble(text: text, in: ctx, centerX: groundX, topY: spriteTopY)
            }
        case .impact_left:
            drawImpactEffect(in: ctx, groundX: groundX, groundY: groundY, displaySize: size, side: -1)
        case .impact_right:
            drawImpactEffect(in: ctx, groundX: groundX, groundY: groundY, displaySize: size, side: 1)
        case .impact_both:
            drawImpactEffect(in: ctx, groundX: groundX, groundY: groundY, displaySize: size, side: 0)
        case .sweat:
            drawSweatEffect(in: ctx, centerX: groundX, topY: spriteTopY, displaySize: size)
        case .none, .dust:
            break
        }

        ctx.restoreGState()
    }

    // MARK: - Sprite & Prop Drawing

    private func drawGroundShadow(
        in ctx: CGContext,
        groundX: CGFloat,
        groundY: CGFloat,
        displaySize: CGFloat,
        airFraction: CGFloat = 0.0
    ) {
        let baseShadow = Self.parseRgbaColor(skin.manifest.outlineTheme.shadowRgba)
            ?? NSColor(srgbRed: 15.0 / 255.0, green: 23.0 / 255.0, blue: 42.0 / 255.0, alpha: 0.16)
        let clampedAir = max(CGFloat(0.0), min(CGFloat(1.0), airFraction))
        let shadowScale = CGFloat(1.0) - CGFloat(0.22) * clampedAir
        let shadowAlphaMul = CGFloat(1.0) - CGFloat(0.30) * clampedAir
        let shadowColor = baseShadow.withAlphaComponent(max(CGFloat(0.05), baseShadow.alphaComponent * shadowAlphaMul))
        let widthFactor: CGFloat = (renderedState == .lie_down || renderedState == .sleep) ? 0.72 : 0.56
        let shadowW = displaySize * widthFactor * shadowScale
        let shadowH = max(4.0, displaySize * 0.14 * shadowScale)
        let shadowRect = CGRect(
            x: groundX - shadowW * 0.5,
            y: groundY - shadowH * 0.45,
            width: shadowW,
            height: shadowH
        )
        ctx.saveGState()
        ctx.setFillColor(shadowColor.cgColor)
        ctx.fillEllipse(in: shadowRect)
        ctx.restoreGState()
    }

    private func drawAtlasFrame(
        _ frame: ResolvedSpriteFrame,
        flipX: Bool,
        rollRad: CGFloat,
        in ctx: CGContext,
        groundX: CGFloat,
        groundY: CGFloat,
        displaySize: CGFloat
    ) -> CGFloat {
        let baseFrameWidth = CGFloat(max(1, frame.frameWidth))
        let scale = displaySize / baseFrameWidth
        let drawW = CGFloat(frame.rect.w) * scale
        let drawH = CGFloat(frame.rect.h) * scale

        let trimX: Double = Double(frame.rect.offsetX ?? 0)
        let trimY: Double = Double(frame.rect.offsetY ?? 0)
        let rawAnchorX: CGFloat = CGFloat(frame.rect.anchorX - trimX) * scale
        let anchorX: CGFloat = flipX ? drawW - rawAnchorX : rawAnchorX
        let anchorY: CGFloat = CGFloat(frame.rect.anchorY - trimY) * scale

        let destRect = CGRect(
            x: groundX - anchorX,
            y: groundY - anchorY,
            width: drawW,
            height: drawH
        )

        ctx.saveGState()
        if rollRad != 0 {
            // Spin around the middle of the drawn ball; untrimmed frames use the usual body height.
            let pivotX = frame.rect.offsetX == nil ? groundX : destRect.midX
            let pivotY = frame.rect.offsetY == nil ? groundY - displaySize * 0.42 : destRect.midY
            ctx.translateBy(x: pivotX, y: pivotY)
            ctx.rotate(by: rollRad)
            ctx.translateBy(x: -pivotX, y: -pivotY)
        }
        // Move to center of destination rect
        ctx.translateBy(x: destRect.midX, y: destRect.midY)
        // Un-flip Y so CGContext.draw renders CGImage upright inside flipped NSView;
        // mirror X when flipX is true (SE/E/NE views or pointer-right click mirroring).
        ctx.scaleBy(x: flipX ? -1.0 : 1.0, y: -1.0)
        ctx.draw(
            frame.image,
            in: CGRect(x: -destRect.width * 0.5, y: -destRect.height * 0.5, width: destRect.width, height: destRect.height)
        )
        ctx.restoreGState()

        return destRect.minY
    }

    private func drawProp(
        _ propImage: CGImage,
        in ctx: CGContext,
        groundX: CGFloat,
        groundY: CGFloat,
        displaySize: CGFloat
    ) {
        let propSize: CGFloat = CGFloat(skin.manifest.prop.displaySizePx ?? 36) * displaySize / 64.0
        let dirSign: CGFloat = snapshot.flipX ? 1.0 : -1.0
        let bob: CGFloat = snapshot.reducedMotion ? 0.0 : CGFloat(sin(clockSec * 12.0) * 2.5)
        let cx: CGFloat = groundX + dirSign * displaySize * 0.36
        let cy: CGFloat = groundY - displaySize * 0.28 + bob

        ctx.saveGState()
        ctx.translateBy(x: cx, y: cy)
        ctx.scaleBy(x: dirSign, y: -1.0)
        ctx.draw(propImage, in: CGRect(x: -propSize * 0.5, y: -propSize * 0.5, width: propSize, height: propSize))
        ctx.restoreGState()
    }

    /// Clean procedural 2.5D sticker bunny fallback used only if atlas images are absent on disk.
    private func drawFallbackPet(in ctx: CGContext, groundX: CGFloat, groundY: CGFloat, displaySize: CGFloat) -> CGFloat {
        let innerColor = Self.parseHexColor(skin.manifest.outlineTheme.innerHex) ?? NSColor(srgbRed: 0.165, green: 0.188, blue: 0.235, alpha: 1.0)
        let outerColor = Self.parseHexColor(skin.manifest.outlineTheme.outerHex) ?? NSColor.white
        let furColor = NSColor(srgbRed: 0.98, green: 0.984, blue: 0.992, alpha: 1.0)
        let earPink = NSColor(srgbRed: 0.97, green: 0.69, blue: 0.76, alpha: 1.0)

        let bodyR = displaySize * 0.34
        let headR = displaySize * 0.28
        let breath: CGFloat = snapshot.reducedMotion ? 0.0 : CGFloat(sin(clockSec * 3.5) * 1.4)
        let bodyCenterY = groundY - bodyR * 0.95
        let headCenterY = bodyCenterY - bodyR * 0.78 + breath
        let topY = headCenterY - headR * 2.1

        ctx.saveGState()
        ctx.translateBy(x: groundX, y: groundY)
        if renderedState == .roll && !snapshot.reducedMotion {
            ctx.translateBy(x: 0, y: -displaySize * 0.45)
            ctx.rotate(by: CGFloat(renderedRollAngleDeg * Double.pi / 180.0))
            ctx.translateBy(x: 0, y: displaySize * 0.45)
        }
        let animSpec = skin.manifest.animations[renderedState.rawValue]
        let effectiveFlipX: Bool
        if PointerClickMotion.isClickState(renderedState) && act.act == nil {
            effectiveFlipX = activeClickMotion?.flipX ?? false
        } else {
            effectiveFlipX = snapshot.flipX && (animSpec?.directional ?? false)
        }
        if effectiveFlipX {
            ctx.scaleBy(x: -1.0, y: 1.0)
        }
        ctx.translateBy(x: -groundX, y: -groundY)

        let leftEar = CGRect(x: groundX - headR * 0.72, y: headCenterY - headR * 2.05, width: headR * 0.52, height: headR * 1.35)
        let rightEar = CGRect(x: groundX + headR * 0.20, y: headCenterY - headR * 2.05, width: headR * 0.52, height: headR * 1.35)
        let bodyRect = CGRect(x: groundX - bodyR, y: bodyCenterY - bodyR * 0.92, width: bodyR * 2.0, height: bodyR * 1.84)
        let headRect = CGRect(x: groundX - headR, y: headCenterY - headR, width: headR * 2.0, height: headR * 1.92)

        // White outer vinyl die-cut sticker border
        ctx.setStrokeColor(outerColor.cgColor)
        ctx.setLineWidth(5.5)
        for rect in [leftEar, rightEar, bodyRect, headRect] {
            ctx.strokeEllipse(in: rect)
        }

        // Fill fur + inner dark contour (readable on both #FFFFFF and #000000)
        ctx.setFillColor(furColor.cgColor)
        ctx.setStrokeColor(innerColor.cgColor)
        ctx.setLineWidth(1.8)
        for rect in [leftEar, rightEar, bodyRect, headRect] {
            ctx.fillEllipse(in: rect)
            ctx.strokeEllipse(in: rect)
        }

        // Pink inner ears
        ctx.setFillColor(earPink.cgColor)
        ctx.fillEllipse(in: leftEar.insetBy(dx: headR * 0.13, dy: headR * 0.22))
        ctx.fillEllipse(in: rightEar.insetBy(dx: headR * 0.13, dy: headR * 0.22))

        // Eyes & pink nose
        let eyeY = headCenterY - headR * 0.12
        let eyeOffset = headR * 0.38
        let eyeR = max(2.2, headR * 0.18)
        ctx.setFillColor(innerColor.cgColor)
        if snapshot.expression == .sleepy {
            ctx.setLineWidth(1.8)
            ctx.move(to: CGPoint(x: groundX - eyeOffset - eyeR, y: eyeY))
            ctx.addLine(to: CGPoint(x: groundX - eyeOffset + eyeR, y: eyeY))
            ctx.move(to: CGPoint(x: groundX + eyeOffset - eyeR, y: eyeY))
            ctx.addLine(to: CGPoint(x: groundX + eyeOffset + eyeR, y: eyeY))
            ctx.strokePath()
        } else {
            ctx.fillEllipse(in: CGRect(x: groundX - eyeOffset - eyeR, y: eyeY - eyeR, width: eyeR * 2, height: eyeR * 2))
            ctx.fillEllipse(in: CGRect(x: groundX + eyeOffset - eyeR, y: eyeY - eyeR, width: eyeR * 2, height: eyeR * 2))
            ctx.setFillColor(NSColor.white.cgColor)
            let shine = eyeR * 0.45
            ctx.fillEllipse(in: CGRect(x: groundX - eyeOffset - shine * 0.7, y: eyeY - eyeR * 0.65, width: shine, height: shine))
            ctx.fillEllipse(in: CGRect(x: groundX + eyeOffset - shine * 0.7, y: eyeY - eyeR * 0.65, width: shine, height: shine))
        }

        ctx.setFillColor(earPink.cgColor)
        let noseR = max(1.6, headR * 0.11)
        ctx.fillEllipse(in: CGRect(x: groundX - noseR, y: headCenterY + headR * 0.12, width: noseR * 2, height: noseR * 1.4))

        ctx.restoreGState()
        return topY
    }

    // MARK: - CoreGraphics Particle & Bubble Effects

    private func drawZzzEffect(in ctx: CGContext, centerX: CGFloat, topY: CGFloat, displaySize: CGFloat) {
        let count = 3
        let cycleSec = 2.4
        for i in 0..<count {
            let delay: Double = Double(i) * cycleSec / Double(count)
            let phase: Double = (clockSec + delay).truncatingRemainder(dividingBy: cycleSec) / cycleSec
            let progress: Double = snapshot.reducedMotion ? Double(i + 1) / Double(count + 1) : phase
            let alpha: Double = sin(progress * Double.pi)
            let part = CGFloat(progress)
            let sway = CGFloat(sin(progress * Double.pi * 2.0))
            let rise: CGFloat = part * displaySize * 0.65
            let driftX: CGFloat = part * displaySize * 0.35 + sway * 4.0
            let fontSize: CGFloat = 10.0 + part * 6.0

            let x: CGFloat = centerX + displaySize * 0.22 + driftX
            let y: CGFloat = topY + displaySize * 0.12 - rise

            let attrs: [NSAttributedString.Key: Any] = [
                .font: NSFont.systemFont(ofSize: fontSize, weight: .heavy),
                .foregroundColor: NSColor(srgbRed: 0.34, green: 0.56, blue: 0.96, alpha: CGFloat(alpha)),
                .strokeColor: NSColor(srgbRed: 1, green: 1, blue: 1, alpha: CGFloat(alpha * 0.9)),
                .strokeWidth: -3.0,
            ]
            NSAttributedString(string: "Z", attributes: attrs).draw(at: NSPoint(x: x, y: y))
        }
    }

    private func drawHeartsEffect(in ctx: CGContext, centerX: CGFloat, topY: CGFloat, displaySize: CGFloat) {
        let offsets: [(dx: CGFloat, delay: Double, scale: CGFloat, warmGold: Bool)] = [
            (-0.34, 0.0, 0.9, false),
            (0.06, 0.28, 1.15, true),
            (0.36, 0.56, 0.85, false),
            (-0.14, 0.78, 0.75, true),
        ]
        for item in offsets {
            let phase: Double = (clockSec * 1.15 + item.delay).truncatingRemainder(dividingBy: 1.0)
            let p: Double = snapshot.reducedMotion ? 0.45 : phase
            let alpha = CGFloat(sin(p * Double.pi))
            let sway = CGFloat(sin(p * 6.28))
            let hx: CGFloat = centerX + item.dx * displaySize + sway * 3.5
            let hy: CGFloat = topY - CGFloat(p) * displaySize * 0.55
            let r: CGFloat = 5.5 * item.scale

            let fill = item.warmGold
                ? NSColor(srgbRed: 0.96, green: 0.72, blue: 0.19, alpha: alpha)
                : NSColor(srgbRed: 0.96, green: 0.36, blue: 0.52, alpha: alpha)
            let stroke = NSColor(srgbRed: 1, green: 1, blue: 1, alpha: alpha * 0.95)
            drawHeart(in: ctx, center: CGPoint(x: hx, y: hy), size: r, fill: fill.cgColor, stroke: stroke.cgColor)
        }
    }

    private func drawHeart(in ctx: CGContext, center: CGPoint, size: CGFloat, fill: CGColor, stroke: CGColor) {
        ctx.saveGState()
        ctx.translateBy(x: center.x, y: center.y)
        let path = CGMutablePath()
        path.move(to: CGPoint(x: 0, y: size * 0.7))
        path.addCurve(
            to: CGPoint(x: -size, y: -size * 0.2),
            control1: CGPoint(x: -size * 0.95, y: size * 0.25),
            control2: CGPoint(x: -size, y: -size * 0.1)
        )
        path.addArc(
            center: CGPoint(x: -size * 0.5, y: -size * 0.25),
            radius: size * 0.5,
            startAngle: .pi,
            endAngle: 0,
            clockwise: false
        )
        path.addArc(
            center: CGPoint(x: size * 0.5, y: -size * 0.25),
            radius: size * 0.5,
            startAngle: .pi,
            endAngle: 0,
            clockwise: false
        )
        path.addCurve(
            to: CGPoint(x: 0, y: size * 0.7),
            control1: CGPoint(x: size, y: -size * 0.1),
            control2: CGPoint(x: size * 0.95, y: size * 0.25)
        )
        path.closeSubpath()

        ctx.addPath(path)
        ctx.setFillColor(fill)
        ctx.fillPath()
        ctx.addPath(path)
        ctx.setStrokeColor(stroke)
        ctx.setLineWidth(1.2)
        ctx.strokePath()
        ctx.restoreGState()
    }

    private func drawStarsEffect(in ctx: CGContext, centerX: CGFloat, topY: CGFloat, displaySize: CGFloat) {
        let starCount = 4
        let orbitRx = displaySize * 0.42
        let orbitRy = max(6.0, displaySize * 0.14)
        let haloY = topY - 4.0

        for i in 0..<starCount {
            let turn: Double = snapshot.reducedMotion ? 0.0 : clockSec * 5.2
            let angle: Double = turn + Double(i) * 2.0 * Double.pi / Double(starCount)
            let depth = CGFloat((sin(angle) + 1.0) * 0.5)
            let sx: CGFloat = centerX + CGFloat(cos(angle)) * orbitRx
            let sy: CGFloat = haloY + CGFloat(sin(angle)) * orbitRy
            let depthScale: CGFloat = 0.75 + 0.35 * depth
            drawFivePointStar(
                in: ctx,
                center: CGPoint(x: sx, y: sy),
                outerRadius: 6.0 * depthScale,
                innerRadius: 2.7 * depthScale,
                rotation: CGFloat(angle * 0.5)
            )
        }
    }

    private func drawFivePointStar(
        in ctx: CGContext,
        center: CGPoint,
        outerRadius: CGFloat,
        innerRadius: CGFloat,
        rotation: CGFloat
    ) {
        ctx.saveGState()
        ctx.translateBy(x: center.x, y: center.y)
        ctx.rotate(by: rotation)

        let path = CGMutablePath()
        for i in 0..<10 {
            let r = (i % 2 == 0) ? outerRadius : innerRadius
            let a: CGFloat = CGFloat(i) * CGFloat.pi / 5.0 - CGFloat.pi / 2.0
            let pt = CGPoint(x: cos(a) * r, y: sin(a) * r)
            if i == 0 {
                path.move(to: pt)
            } else {
                path.addLine(to: pt)
            }
        }
        path.closeSubpath()

        ctx.addPath(path)
        ctx.setFillColor(NSColor(srgbRed: 0.98, green: 0.78, blue: 0.18, alpha: 0.98).cgColor)
        ctx.fillPath()
        ctx.addPath(path)
        ctx.setStrokeColor(NSColor(srgbRed: 0.165, green: 0.188, blue: 0.235, alpha: 0.95).cgColor)
        ctx.setLineWidth(1.2)
        ctx.strokePath()
        ctx.restoreGState()
    }

    private func drawSpeechBubble(text: String, in ctx: CGContext, centerX: CGFloat, topY: CGFloat) {
        let font = NSFont.systemFont(ofSize: 12.0, weight: .bold)
        let textColor = NSColor(srgbRed: 0.11, green: 0.13, blue: 0.17, alpha: 1.0)
        let paragraph = NSMutableParagraphStyle()
        paragraph.alignment = .center
        paragraph.lineBreakMode = .byTruncatingTail
        let attrs: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: textColor,
            .paragraphStyle: paragraph,
        ]
        let attrStr = NSAttributedString(string: text, attributes: attrs)
        let measured = attrStr.size()

        let padX: CGFloat = 10.0
        let padY: CGFloat = 6.0
        let maxW = max(60.0, bounds.width - 16.0)
        let innerTextW = min(ceil(measured.width), maxW - padX * 2.0)
        let bubbleW = innerTextW + padX * 2.0
        let bubbleH = ceil(measured.height) + padY * 2.0
        let tailH: CGFloat = 7.0

        let centredX: CGFloat = centerX - bubbleW * 0.5
        let bx: CGFloat = max(8.0, min(bounds.width - bubbleW - 8.0, centredX))
        let by = max(6.0, topY - bubbleH - tailH - 6.0)
        let bubbleRect = CGRect(x: bx, y: by, width: bubbleW, height: bubbleH)
        let cornerR = min(10.0, bubbleH * 0.5)

        let path = CGMutablePath()
        path.addRoundedRect(in: bubbleRect, cornerWidth: cornerR, cornerHeight: cornerR)

        let tailMin: CGFloat = bx + cornerR + 4.0
        let tailMax: CGFloat = bx + bubbleW - cornerR - 4.0
        let tailBaseX: CGFloat = max(tailMin, min(tailMax, centerX))
        let tailPath = CGMutablePath()
        tailPath.move(to: CGPoint(x: tailBaseX - 5.0, y: bubbleRect.maxY - 1.0))
        tailPath.addLine(to: CGPoint(x: tailBaseX, y: bubbleRect.maxY + tailH))
        tailPath.addLine(to: CGPoint(x: tailBaseX + 5.0, y: bubbleRect.maxY - 1.0))
        tailPath.closeSubpath()

        ctx.saveGState()
        // Drop shadow for legibility on white & dark wallpapers
        ctx.setShadow(offset: CGSize(width: 0, height: -2), blur: 5, color: NSColor(white: 0, alpha: 0.18).cgColor)
        ctx.setFillColor(NSColor.white.cgColor)
        ctx.addPath(path)
        ctx.addPath(tailPath)
        ctx.fillPath()
        ctx.setShadow(offset: .zero, blur: 0, color: nil)

        ctx.setStrokeColor(NSColor(srgbRed: 0.165, green: 0.188, blue: 0.235, alpha: 0.95).cgColor)
        ctx.setLineWidth(1.6)
        ctx.addPath(path)
        ctx.strokePath()
        ctx.addPath(tailPath)
        ctx.strokePath()

        // Erase seam line where tail meets bubble
        ctx.setFillColor(NSColor.white.cgColor)
        ctx.fill(CGRect(x: tailBaseX - 4.0, y: bubbleRect.maxY - 2.5, width: 8.0, height: 3.0))

        let textRect = CGRect(
            x: bx + (bubbleW - innerTextW) * 0.5,
            y: by + (bubbleH - measured.height) * 0.5,
            width: innerTextW,
            height: measured.height
        )
        attrStr.draw(in: textRect)
        ctx.restoreGState()
    }

    private func drawImpactEffect(in ctx: CGContext, groundX: CGFloat, groundY: CGFloat, displaySize: CGFloat, side: Int) {
        // Trigger at exact paw contact (LMB/RMB t=0.38 = 133ms; MMB slam t=0.40 = 220ms)
        let contactMs = (side == 0) ? PointerClickMotion.mmbTouchdownMs : PointerClickMotion.pawContactMs
        let durationMs = (side == 0) ? PointerClickMotion.mmbImpactDurationMs : PointerClickMotion.pawImpactDurationMs
        guard snapshot.stateElapsedMs >= contactMs else { return }
        let rawProgress = (snapshot.stateElapsedMs - contactMs) / durationMs
        guard rawProgress >= 0.0, rawProgress <= 1.0 else { return }
        let progress = snapshot.reducedMotion ? 0.35 : rawProgress
        let alpha = CGFloat(1.0 - progress)
        guard alpha > 0.02 else { return }

        // Place impact burst & ground ripple AT exact (pointerX, pointerY) when provided
        let impactX: CGFloat
        let impactY: CGFloat
        if let delta = pointerDeltaFromGround {
            let margin: CGFloat = 18.0
            let rawX = groundX + CGFloat(delta.dx)
            let rawY = groundY + CGFloat(delta.dy)
            impactX = max(margin, min(max(margin, bounds.width - margin), rawX))
            impactY = max(margin, min(max(margin, bounds.height - margin), rawY))
        } else {
            impactX = groundX + CGFloat(side) * (displaySize * 0.18)
            impactY = groundY - displaySize * 0.05
        }

        let part = CGFloat(progress)
        let burstColor = (side == 0)
            ? NSColor(srgbRed: 0.98, green: 0.45, blue: 0.09, alpha: alpha)
            : NSColor(srgbRed: 0.96, green: 0.62, blue: 0.12, alpha: alpha)
        let ringColor = NSColor(srgbRed: 0.96, green: 0.62, blue: 0.08, alpha: alpha * 0.62)
        let burstY = impactY - displaySize * 0.04
        let innerR: CGFloat = displaySize * (0.07 + 0.08 * part)
        let outerR: CGFloat = displaySize * (0.16 + 0.16 * part)

        ctx.saveGState()
        // Expanding ground-contact ripple ring centered at exact (pointerX, pointerY)
        let ringRx = displaySize * ((side == 0 ? 0.15 : 0.10) + (side == 0 ? 0.32 : 0.24) * part)
        let ringRy = ringRx * 0.38
        ctx.setStrokeColor(ringColor.cgColor)
        ctx.setLineWidth(side == 0 ? 2.0 : 1.6)
        ctx.strokeEllipse(in: CGRect(
            x: impactX - ringRx,
            y: impactY - ringRy,
            width: ringRx * 2.0,
            height: ringRy * 2.0
        ))
        if side == 0 {
            let innerRingRx = ringRx * 0.58
            let innerRingRy = ringRy * 0.58
            ctx.setStrokeColor(NSColor(srgbRed: 0.98, green: 0.45, blue: 0.09, alpha: alpha * 0.42).cgColor)
            ctx.setLineWidth(1.4)
            ctx.strokeEllipse(in: CGRect(
                x: impactX - innerRingRx,
                y: impactY - innerRingRy,
                width: innerRingRx * 2.0,
                height: innerRingRy * 2.0
            ))
        }

        // Crisp paw-strike burst rays: paired L+R bursts straddling (pointerX, pointerY) for MMB,
        // or single radial burst dead-on (pointerX, pointerY) for LMB/RMB.
        let burstOffsets: [CGFloat] = (side == 0)
            ? [-displaySize * 0.13, displaySize * 0.13]
            : [0.0]
        ctx.setStrokeColor(burstColor.cgColor)
        ctx.setLineWidth(side == 0 ? 2.2 : 2.0)
        ctx.setLineCap(.round)
        for dxOff in burstOffsets {
            let cx = impactX + dxOff
            let rays = 5
            let baseAngle: CGFloat = (dxOff < 0)
                ? CGFloat.pi * 0.65
                : (dxOff > 0 ? -CGFloat.pi * 0.35 : -CGFloat.pi * 0.90)
            let spread: CGFloat = (side == 0) ? CGFloat.pi * 0.85 : CGFloat.pi * 1.80
            for i in 0..<rays {
                let angle: CGFloat = baseAngle + CGFloat(i) / CGFloat(rays) * spread
                let rayX: CGFloat = cos(angle)
                let rayY: CGFloat = sin(angle)
                ctx.move(to: CGPoint(x: cx + rayX * innerR, y: burstY + rayY * innerR))
                ctx.addLine(to: CGPoint(x: cx + rayX * outerR, y: burstY + rayY * outerR))
            }
        }
        ctx.strokePath()
        ctx.restoreGState()
    }

    private func drawSweatEffect(in ctx: CGContext, centerX: CGFloat, topY: CGFloat, displaySize: CGFloat) {
        let phase: Double = (clockSec * 1.8).truncatingRemainder(dividingBy: 1.0)
        let p: Double = snapshot.reducedMotion ? 0.35 : phase
        let alpha = CGFloat(sin(p * Double.pi))
        let sx: CGFloat = centerX + displaySize * 0.34 + CGFloat(p) * 8.0
        let sy: CGFloat = topY + displaySize * 0.18 + CGFloat(p) * 14.0

        ctx.saveGState()
        let drop = CGMutablePath()
        drop.move(to: CGPoint(x: sx, y: sy - 6.0))
        drop.addQuadCurve(to: CGPoint(x: sx, y: sy + 5.0), control: CGPoint(x: sx + 5.5, y: sy + 2.5))
        drop.addQuadCurve(to: CGPoint(x: sx, y: sy - 6.0), control: CGPoint(x: sx - 5.5, y: sy + 2.5))
        drop.closeSubpath()

        ctx.addPath(drop)
        ctx.setFillColor(NSColor(srgbRed: 0.38, green: 0.76, blue: 0.99, alpha: alpha).cgColor)
        ctx.fillPath()
        ctx.addPath(drop)
        ctx.setStrokeColor(NSColor(srgbRed: 1, green: 1, blue: 1, alpha: alpha * 0.9).cgColor)
        ctx.setLineWidth(1.1)
        ctx.strokePath()
        ctx.restoreGState()
    }

    private func drawDustEffect(in ctx: CGContext, groundX: CGFloat, groundY: CGFloat, displaySize: CGFloat) {
        let trailDir: CGFloat = snapshot.flipX ? -1.0 : 1.0
        for i in 0..<3 {
            let p: Double = (clockSec * 2.5 + Double(i) * 0.33).truncatingRemainder(dividingBy: 1.0)
            let part = CGFloat(p)
            let alpha: CGFloat = (1.0 - part) * 0.45
            let reach: CGFloat = displaySize * 0.28 + part * 18.0
            let dx: CGFloat = groundX + trailDir * reach
            let dy: CGFloat = groundY - 4.0 - part * 8.0
            let r: CGFloat = 3.5 + part * 4.5
            ctx.setFillColor(NSColor(srgbRed: 0.78, green: 0.80, blue: 0.85, alpha: alpha).cgColor)
            ctx.fillEllipse(in: CGRect(x: dx - r, y: dy - r, width: r * 2.0, height: r * 2.0))
        }
    }

    // MARK: - Color Parsing Helpers (Locale-Invariant)

    private static func parseHexColor(_ hex: String) -> NSColor? {
        let trimmed = hex.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "#", with: "")
        guard trimmed.count == 6, let value = UInt32(trimmed, radix: 16) else { return nil }
        let r = CGFloat((value >> 16) & 0xFF) / 255.0
        let g = CGFloat((value >> 8) & 0xFF) / 255.0
        let b = CGFloat(value & 0xFF) / 255.0
        return NSColor(srgbRed: r, green: g, blue: b, alpha: 1.0)
    }

    private static func parseRgbaColor(_ rgba: String) -> NSColor? {
        let lower = rgba.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard lower.hasPrefix("rgba("), lower.hasSuffix(")") else { return nil }
        let inner = lower.dropFirst(5).dropLast(1)
        let parts = inner.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
        guard parts.count == 4,
              let r = Double(parts[0]),
              let g = Double(parts[1]),
              let b = Double(parts[2]),
              let a = Double(parts[3]) else {
            return nil
        }
        let red: Double = max(0.0, min(255.0, r)) / 255.0
        let green: Double = max(0.0, min(255.0, g)) / 255.0
        let blue: Double = max(0.0, min(255.0, b)) / 255.0
        let alpha: Double = max(0.0, min(1.0, a))
        return NSColor(srgbRed: CGFloat(red), green: CGFloat(green), blue: CGFloat(blue), alpha: CGFloat(alpha))
    }
}
