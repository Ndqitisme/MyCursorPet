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

    private var snapshot: StateSnapshot
    private var act = ActOutput()
    private var previousState: PetState = .idle
    private var clockSec: Double = 0
    private var speechLineIndex: Int = 0
    private var activeSpeechText: String? = nil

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

    /// Step clock for walk/run/drag_toy: runs faster or slower with the pet's real speed.
    private var gaitMs: Double = 0

    /// Continuous roll: the state machine restarts its clock and jumps its angle on every wheel event.
    private var rollMs: Double = 0
    private var rollVisualDeg: Double = 0
    private var rollTargetDeg: Double = 0
    private var rollLastDeg: Double = 0

    /// Pet speed at which each gait plays at its authored fps; nil = not a gait.
    private static func gaitReferenceSpeed(_ state: PetState) -> Double? {
        switch state {
        case .walk, .drag_toy: return 220
        case .run: return 900
        default: return nil
        }
    }

    public func update(snapshot machineSnapshot: StateSnapshot, clockSec: Double, speedPxPerSec: Double = 0, act: ActOutput = ActOutput()) {
        self.act = act
        var newSnapshot = machineSnapshot
        let dtMs = min(100, max(0, (clockSec - self.clockSec) * 1000))
        if newSnapshot.state == .roll {
            rollMs += dtMs
            // The machine's angle wraps at 360: unwrap it along the wheel's own direction.
            var turned = (newSnapshot.rollAngleDeg - rollLastDeg).truncatingRemainder(dividingBy: 360)
            if turned < 0 { turned += 360 }
            if newSnapshot.rollDirection < 0 && turned > 0 { turned -= 360 }
            rollTargetDeg += turned
            rollLastDeg = newSnapshot.rollAngleDeg
            rollVisualDeg += (rollTargetDeg - rollVisualDeg) * (1 - exp(-dtMs / 70))
            newSnapshot.stateElapsedMs = rollMs
            newSnapshot.rollAngleDeg = rollVisualDeg
        } else {
            rollMs = 0
            rollVisualDeg = newSnapshot.rollAngleDeg
            rollTargetDeg = rollVisualDeg
            rollLastDeg = rollVisualDeg
        }
        if newSnapshot.state == .idle {
            let facing = newSnapshot.direction.turnedTowardViewer(idleMs: newSnapshot.stateElapsedMs)
            newSnapshot.direction = facing
            newSnapshot.canonicalView = facing.canonicalView
            newSnapshot.flipX = facing.flipX
        }
        if let reference = Self.gaitReferenceSpeed(newSnapshot.state) {
            gaitMs += dtMs * min(1.7, max(0.6, speedPxPerSec / reference))
        } else {
            gaitMs = 0
        }
        if let id = act.act, let clip = skin.manifest.acts?.clips[id.rawValue] {
            // A pounce looks where it lands
            if let leap = act.leap, hypot(leap.dx, leap.dy) > 4 {
                let facing = PetDirection.fromDelta(dx: leap.dx, dy: leap.dy)
                newSnapshot.direction = facing
                newSnapshot.canonicalView = facing.canonicalView
                newSnapshot.flipX = facing.flipX
            }
            newSnapshot.effect = clip.effect.flatMap { PetEffect(rawValue: $0) } ?? PetEffect.none
            newSnapshot.stateElapsedMs = act.actMs
        }
        let stateChanged = newSnapshot.state != previousState
        let effectBecameBubble = newSnapshot.effect == .speech_bubble &&
            (stateChanged || snapshot.effect != .speech_bubble || newSnapshot.stateElapsedMs < snapshot.stateElapsedMs)

        self.snapshot = newSnapshot
        self.clockSec = clockSec
        self.previousState = newSnapshot.state

        if effectBecameBubble {
            refreshSpeechLine(advance: true)
        } else if newSnapshot.effect != .speech_bubble {
            activeSpeechText = nil
        }

        needsDisplay = true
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

        // 1. Soft ground-contact oval shadow (atlas sprites already carry their own)
        let elapsedMs = Self.gaitReferenceSpeed(snapshot.state) == nil ? snapshot.stateElapsedMs : gaitMs
        let actFrame = act.act.flatMap { skin.actFrame($0, direction: snapshot.direction, elapsedMs: act.actMs) }
        let atlasFrame = actFrame ?? skin.frame(for: snapshot.state, direction: snapshot.direction, elapsedMs: elapsedMs)
        // The pounce clip has no shadow of its own: the pet leaves the ground.
        let petY = groundY - CGFloat(act.leap?.lift ?? 0)
        if atlasFrame == nil || act.leap != nil {
            drawGroundShadow(in: ctx, groundX: groundX, groundY: groundY, displaySize: size)
        }

        // 2. Behind-character dust puffs during run
        if snapshot.effect == .dust && !snapshot.reducedMotion {
            drawDustEffect(in: ctx, groundX: groundX, groundY: groundY, displaySize: size)
        }

        // 3. Pet sprite from atlas (or crisp vector fallback)
        var spriteTopY = groundY - size
        if let frame = atlasFrame {
            spriteTopY = drawAtlasFrame(frame, in: ctx, groundX: groundX, groundY: petY, displaySize: size)
        } else {
            spriteTopY = drawFallbackPet(in: ctx, groundX: groundX, groundY: groundY, displaySize: size)
        }

        // 4. Draggable prop beside paws in drag_toy (atlas frames already hold the toy)
        if atlasFrame == nil, snapshot.state == .drag_toy, let propImg = skin.propImage {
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

    private func drawGroundShadow(in ctx: CGContext, groundX: CGFloat, groundY: CGFloat, displaySize: CGFloat) {
        let shadowColor = Self.parseRgbaColor(skin.manifest.outlineTheme.shadowRgba)
            ?? NSColor(srgbRed: 15.0 / 255.0, green: 23.0 / 255.0, blue: 42.0 / 255.0, alpha: 0.16)
        let widthFactor: CGFloat = (snapshot.state == .lie_down || snapshot.state == .sleep) ? 0.72 : 0.56
        let shadowW = displaySize * widthFactor
        let shadowH = max(5.0, displaySize * 0.14)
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
        let anchorX: CGFloat = frame.flipX ? drawW - rawAnchorX : rawAnchorX
        let anchorY: CGFloat = CGFloat(frame.rect.anchorY - trimY) * scale

        let destRect = CGRect(
            x: groundX - anchorX,
            y: groundY - anchorY,
            width: drawW,
            height: drawH
        )

        let rollRad: CGFloat = (snapshot.state == .roll)
            ? CGFloat(snapshot.rollAngleDeg * Double.pi / 180.0)
            : 0.0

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
        // mirror X when flipX is true (SE/E/NE views).
        ctx.scaleBy(x: frame.flipX ? -1.0 : 1.0, y: -1.0)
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
        if snapshot.state == .roll {
            ctx.translateBy(x: 0, y: -displaySize * 0.45)
            ctx.rotate(by: CGFloat(snapshot.rollAngleDeg * Double.pi / 180.0))
            ctx.translateBy(x: 0, y: displaySize * 0.45)
        }
        if snapshot.flipX {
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
        let progress = min(1.0, max(0.0, snapshot.stateElapsedMs / 350.0))
        let alpha = CGFloat(1.0 - progress)
        guard alpha > 0.02 else { return }

        let baseColor = NSColor(srgbRed: 0.98, green: 0.55, blue: 0.12, alpha: alpha)
        let cx = groundX + CGFloat(side) * (displaySize * 0.44)
        let cy = groundY - displaySize * 0.42
        let part = CGFloat(progress)
        let innerR: CGFloat = displaySize * (0.10 + 0.08 * part)
        let outerR: CGFloat = displaySize * (0.22 + 0.16 * part)

        ctx.saveGState()
        ctx.setStrokeColor(baseColor.cgColor)
        ctx.setLineWidth(2.2)
        ctx.setLineCap(.round)
        let rays = (side == 0) ? 8 : 5
        for i in 0..<rays {
            var baseAngle: CGFloat = 0
            if side == -1 { baseAngle = CGFloat.pi * 0.65 }
            if side == 1 { baseAngle = -CGFloat.pi * 0.35 }
            let spread: CGFloat = side == 0 ? CGFloat.pi * 2.0 : CGFloat.pi * 0.75
            let angle: CGFloat = baseAngle + CGFloat(i) / CGFloat(rays) * spread
            let rayX: CGFloat = cos(angle)
            let rayY: CGFloat = sin(angle)
            ctx.move(to: CGPoint(x: cx + rayX * innerR, y: cy + rayY * innerR))
            ctx.addLine(to: CGPoint(x: cx + rayX * outerR, y: cy + rayY * outerR))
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
