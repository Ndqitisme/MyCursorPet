import AppKit
import CoreText
import ObjectiveC

// One transparent click-through window per display; the pet is a layer that moves inside them.
final class Overlay {
    let panel: NSPanel
    let pet = CALayer()

    init(_ screen: NSScreen) {
        panel = NSPanel(contentRect: screen.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.setFrame(screen.frame, display: false)
        panel.level = .screenSaver
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.ignoresMouseEvents = true
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        let view = NSView(frame: NSRect(origin: .zero, size: screen.frame.size))
        view.wantsLayer = true
        pet.anchorPoint = .zero
        view.layer!.addSublayer(pet)
        panel.contentView = view
        panel.orderFrontRegardless()
    }
}

func text(_ kind: Int, _ index: Int = 0, _ language: Int = 0) -> String {
    String(cString: pet_text(Int32(kind), Int32(index), Int32(language)))
}

enum PointerKind: Int {
    case arrow = 0, text = 1, precise = 2
}

// Classifies NSCursor.currentSystem without Accessibility or Screen Recording permissions.
// WindowServer returns fresh NSCursor instances with display-scaled bitmaps, so comparison uses
// normalized 16x16 alpha+luma silhouettes and normalized hotspot coordinates.
final class CursorClassifier {
    static let side = 16
    static let pixelCount = side * side

    struct Sample {
        let kind: PointerKind
        let hx: Double, hy: Double
        let alpha: [UInt8], luma: [UInt8]
    }

    private let raw: UnsafeMutablePointer<UInt8>
    private let ctx: CGContext
    private let gCtx: NSGraphicsContext
    private var probeAlpha = [UInt8](repeating: 0, count: pixelCount)
    private var probeLuma = [UInt8](repeating: 0, count: pixelCount)
    private var samples: [Sample] = []

    var isEmpty: Bool { samples.isEmpty }

    init() {
        raw = UnsafeMutablePointer<UInt8>.allocate(capacity: Self.pixelCount * 4)
        raw.initialize(repeating: 0, count: Self.pixelCount * 4)
        ctx = CGContext(
            data: raw,
            width: Self.side,
            height: Self.side,
            bitsPerComponent: 8,
            bytesPerRow: Self.side * 4,
            space: CGColorSpace(name: CGColorSpace.sRGB)!,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        )!
        gCtx = NSGraphicsContext(cgContext: ctx, flipped: false)
    }

    deinit {
        raw.deallocate()
    }

    func reload() {
        samples.removeAll(keepingCapacity: true)
        func add(_ cursor: NSCursor?, _ kind: PointerKind) {
            guard let cursor = cursor, let s = rasterize(cursor, kind: kind) else { return }
            samples.append(s)
        }
        typealias ZeroArgCursorFn = @convention(c) (AnyObject, Selector) -> Unmanaged<NSCursor>?
        func addSelector(_ name: String, _ kind: PointerKind) {
            let sel = NSSelectorFromString(name)
            guard let m = class_getClassMethod(NSCursor.self, sel) else { return }
            let fn = unsafeBitCast(method_getImplementation(m), to: ZeroArgCursorFn.self)
            if let cur = fn(NSCursor.self, sel)?.takeUnretainedValue() {
                add(cur, kind)
            }
        }

        // Standard arrow and hand/action pointers.
        for cur in [
            NSCursor.arrow, NSCursor.pointingHand, NSCursor.openHand, NSCursor.closedHand,
            NSCursor.dragCopy, NSCursor.dragLink, NSCursor.contextualMenu,
            NSCursor.operationNotAllowed, NSCursor.disappearingItem
        ] {
            add(cur, .arrow)
        }

        // Text selection / editing pointers.
        add(NSCursor.iBeam, .text)
        add(NSCursor.iBeamCursorForVerticalLayout, .text)
        addSelector("_verticalIBeamCursor", .text)

        // Crosshair and edge/corner resize pointers across macOS 14 and macOS 15+.
        for cur in [
            NSCursor.crosshair, NSCursor.resizeLeft, NSCursor.resizeRight, NSCursor.resizeLeftRight,
            NSCursor.resizeUp, NSCursor.resizeDown, NSCursor.resizeUpDown
        ] {
            add(cur, .precise)
        }
        for name in [
            "columnResizeCursor", "rowResizeCursor", "_crosshairCursor",
            "_windowResizeNorthCursor", "_windowResizeSouthCursor", "_windowResizeNorthSouthCursor",
            "_windowResizeEastCursor", "_windowResizeWestCursor", "_windowResizeEastWestCursor",
            "_windowResizeNorthEastCursor", "_windowResizeSouthWestCursor", "_windowResizeNorthEastSouthWestCursor",
            "_windowResizeNorthWestCursor", "_windowResizeSouthEastCursor", "_windowResizeNorthWestSouthEastCursor"
        ] {
            addSelector(name, .precise)
        }
        let frameSel = NSSelectorFromString("frameResizeCursorFromPosition:inDirections:")
        if let m = class_getClassMethod(NSCursor.self, frameSel) {
            typealias FrameResizeFn = @convention(c) (AnyObject, Selector, UInt, UInt) -> Unmanaged<NSCursor>?
            let fn = unsafeBitCast(method_getImplementation(m), to: FrameResizeFn.self)
            for pos: UInt in [1, 2, 4, 8, 3, 9, 6, 12] {
                for dirs: UInt in [1, 2, 3] {
                    if let cur = fn(NSCursor.self, frameSel, pos, dirs)?.takeUnretainedValue() {
                        add(cur, .precise)
                    }
                }
            }
        }
    }

    private func drawIntoBuffer(_ cursor: NSCursor) -> (hx: Double, hy: Double)? {
        let img = cursor.image
        let size = img.size
        guard size.width > 0.5, size.height > 0.5 else { return nil }
        let rect = CGRect(x: 0, y: 0, width: Self.side, height: Self.side)
        ctx.clear(rect)
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = gCtx
        img.draw(in: rect, from: .zero, operation: .copy, fraction: 1.0)
        NSGraphicsContext.restoreGraphicsState()

        var maxAlpha: UInt8 = 0
        for p in 0..<Self.pixelCount {
            let a = raw[p * 4 + 3]
            if a > maxAlpha { maxAlpha = a }
        }
        if maxAlpha < 8, let cg = img.cgImage(forProposedRect: nil, context: nil, hints: nil) {
            ctx.clear(rect)
            ctx.draw(cg, in: rect)
            for p in 0..<Self.pixelCount {
                let a = raw[p * 4 + 3]
                if a > maxAlpha { maxAlpha = a }
            }
        }
        guard maxAlpha >= 8 else { return nil }

        for p in 0..<Self.pixelCount {
            let base = p * 4
            let r = Int(raw[base]), g = Int(raw[base + 1]), b = Int(raw[base + 2])
            probeAlpha[p] = raw[base + 3]
            probeLuma[p] = UInt8((r * 77 + g * 150 + b * 29) >> 8)
        }
        let hx = min(max(Double(cursor.hotSpot.x / size.width), 0.0), 1.0)
        let hy = min(max(Double(cursor.hotSpot.y / size.height), 0.0), 1.0)
        return (hx, hy)
    }

    private func rasterize(_ cursor: NSCursor, kind: PointerKind) -> Sample? {
        guard let spot = drawIntoBuffer(cursor) else { return nil }
        return Sample(kind: kind, hx: spot.hx, hy: spot.hy, alpha: probeAlpha, luma: probeLuma)
    }

    func classify(_ cursor: NSCursor?) -> PointerKind? {
        guard let cur = cursor else { return nil }
        if cur === NSCursor.iBeam || cur === NSCursor.iBeamCursorForVerticalLayout { return .text }
        if cur === NSCursor.arrow || cur === NSCursor.pointingHand { return .arrow }
        if cur === NSCursor.crosshair || cur === NSCursor.resizeLeftRight || cur === NSCursor.resizeUpDown ||
            cur === NSCursor.resizeLeft || cur === NSCursor.resizeRight || cur === NSCursor.resizeUp || cur === NSCursor.resizeDown {
            return .precise
        }
        guard let spot = drawIntoBuffer(cur) else { return nil }
        guard !samples.isEmpty else { return .arrow }
        var bestKind: PointerKind = .arrow
        var bestScore = 0.20
        let denom = Double(Self.pixelCount * 255)
        for s in samples {
            var aDiff = 0, lDiff = 0
            for i in 0..<Self.pixelCount {
                aDiff += abs(Int(probeAlpha[i]) - Int(s.alpha[i]))
                lDiff += abs(Int(probeLuma[i]) - Int(s.luma[i]))
            }
            let score = Double(aDiff) / denom + 0.35 * (Double(lDiff) / denom) + 0.45 * hypot(spot.hx - s.hx, spot.hy - s.hy)
            if score < bestScore {
                bestScore = score
                bestKind = s.kind
            }
        }
        return bestKind
    }
}

struct FrameDrive {
    let x: Double, y: Double
    let asideX: Double, asideY: Double
    let press: Int
    let grab: Bool
    let selecting: Bool
    let holdYarnActive: Bool
    let wake: Bool
}

// Permission-free polite pointer tracker:
// - Parks pet during text selection / edge resize drags (no press=1 misfire, no yarn across text).
// - Commits short left clicks (<= 6 pt, < 0.5s) on release at the initial press point; right-click stays immediate.
// - Holding left button still (<= 3 pt, no scroll) >= 0.5s on normal arrow then releasing plays yarn for 1.2s.
// - Gently steps aside below (or near bottom Dock, above) a resting I-beam text cursor.
struct PoliteInput {
    var buttons = 0
    var lastMouse = CGPoint.zero
    var hasMouse = false
    var stillFor = 0.0, textFor = 0.0, arrowFor = 0.0
    var yielding = false, selecting = false
    var yieldAnchor = CGPoint.zero
    var asideOffset = CGPoint.zero
    var parkedPx = CGPoint.zero
    var leftPending = false, leftHoldEligible = false
    var leftDownPt = CGPoint.zero, leftDownPx = CGPoint.zero
    var leftDownAt = 0.0, leftMaxMove = 0.0
    var leftDownKind: PointerKind = .arrow
    var holdYarnUntil = 0.0
    var holdYarnOrigin = CGPoint.zero

    mutating func reset(down: Int) {
        buttons = down
        hasMouse = false
        stillFor = 0; textFor = 0; arrowFor = 0
        yielding = false; selecting = false
        asideOffset = .zero
        leftPending = false; leftHoldEligible = false
        holdYarnUntil = 0
    }

    static func textAside(cursorPx: CGPoint, unit: Double, dpi: Double, workPx: CGRect) -> CGPoint {
        let halfWidth = 46.0 * unit, above = 92.0 * unit, below = 12.0 * unit
        let under = 24.0 * dpi + above
        let over = -(22.0 * dpi + 18.0 * unit)
        let rawY = (Double(cursorPx.y) + under + below <= Double(workPx.maxY)) ? under : over
        var targetY = Double(cursorPx.y) + rawY
        if Double(workPx.height) > above + below {
            targetY = min(max(targetY, Double(workPx.minY) + above), Double(workPx.maxY) - below)
        }
        var targetX = Double(cursorPx.x)
        if Double(workPx.width) > halfWidth * 2 {
            targetX = min(max(targetX, Double(workPx.minX) + halfWidth), Double(workPx.maxX) - halfWidth)
        }
        return CGPoint(x: targetX - Double(cursorPx.x), y: targetY - Double(cursorPx.y))
    }

    mutating func step(
        now: Double, dt: Double, mouse: CGPoint, down: Int, scroll: Double,
        kind: PointerKind?, avoidText: Bool, desktop: CGRect, work: CGRect,
        unit: Double, dpi: Double
    ) -> FrameDrive {
        let k = dpi
        let cursorPx = CGPoint(x: (mouse.x - desktop.minX) * k, y: (desktop.maxY - mouse.y) * k)
        let workPx = CGRect(
            x: (work.minX - desktop.minX) * k,
            y: (desktop.maxY - work.maxY) * k,
            width: work.width * k,
            height: work.height * k
        )
        let rawPress = down & ~buttons
        let rawRelease = buttons & ~down
        buttons = down
        let resolvedKind = kind ?? .arrow

        let stepMove = hasMouse ? Double(hypot(mouse.x - lastMouse.x, mouse.y - lastMouse.y)) : 0.0
        hasMouse = true
        lastMouse = mouse
        if stepMove > 1.5 {
            stillFor = 0
        } else {
            stillFor += dt
        }

        if !avoidText {
            textFor = 0; arrowFor = 0; yielding = false; selecting = false
        } else if (down & 1) == 0 {
            if kind == .text {
                textFor += dt
                arrowFor = 0
                if yielding && hypot(mouse.x - yieldAnchor.x, mouse.y - yieldAnchor.y) > 48 && stepMove > 3.0 {
                    yielding = false
                }
                if !yielding && textFor >= 0.10 && stillFor >= 0.08 {
                    yielding = true
                    yieldAnchor = mouse
                }
            } else if kind != nil {
                arrowFor += dt
                textFor = 0
                if arrowFor >= 0.28 {
                    yielding = false
                }
            }
        }

        if now < holdYarnUntil {
            let movedFromHold = hypot(mouse.x - holdYarnOrigin.x, mouse.y - holdYarnOrigin.y) > 3.0
            if rawPress != 0 || down != 0 || scroll != 0 || movedFromHold || resolvedKind != .arrow {
                holdYarnUntil = 0
            }
        }

        var firedPress = 0
        var useTapPx = false

        if (rawPress & 2) != 0 {
            firedPress |= 2
            holdYarnUntil = 0
            leftHoldEligible = false
        }

        if (rawPress & 1) != 0 {
            holdYarnUntil = 0
            leftDownPt = mouse
            leftDownPx = cursorPx
            leftDownAt = now
            leftMaxMove = 0
            leftDownKind = resolvedKind
            leftPending = true
            leftHoldEligible = (resolvedKind == .arrow) && scroll == 0 && (down & 2) == 0
            if avoidText && (resolvedKind == .text || resolvedKind == .precise) {
                selecting = true
                leftPending = false
                leftHoldEligible = false
                parkedPx = CGPoint(x: cursorPx.x + asideOffset.x, y: cursorPx.y + asideOffset.y)
            }
        }

        if (down & 1) != 0 {
            let dist = Double(hypot(mouse.x - leftDownPt.x, mouse.y - leftDownPt.y))
            if dist > leftMaxMove { leftMaxMove = dist }
            if avoidText && !selecting && leftMaxMove <= 6.0 && (resolvedKind == .text || resolvedKind == .precise) {
                selecting = true
                leftPending = false
                leftHoldEligible = false
                parkedPx = CGPoint(x: cursorPx.x + asideOffset.x, y: cursorPx.y + asideOffset.y)
            }
            if leftMaxMove > 3.0 || scroll != 0 || (down & 2) != 0 || resolvedKind != .arrow || selecting {
                leftHoldEligible = false
            }
            if leftMaxMove > 6.0 || scroll != 0 || (down & 2) != 0 || selecting {
                leftPending = false
            }
        }

        if (rawRelease & 1) != 0 {
            let dist = Double(hypot(mouse.x - leftDownPt.x, mouse.y - leftDownPt.y))
            if dist > leftMaxMove { leftMaxMove = dist }
            let heldDuration = now - leftDownAt
            if leftHoldEligible && !selecting && leftMaxMove <= 3.0 && scroll == 0 && heldDuration >= 0.5 {
                holdYarnUntil = now + 1.2
                holdYarnOrigin = mouse
            } else if leftPending && !selecting && leftMaxMove <= 6.0 && scroll == 0 && heldDuration < 0.5 {
                firedPress |= 1
                useTapPx = true
            }
            leftPending = false
            leftHoldEligible = false
            if selecting {
                selecting = false
                if avoidText && kind == .text {
                    yielding = true
                    yieldAnchor = mouse
                    stillFor = max(stillFor, 0.08)
                    textFor = max(textFor, 0.10)
                }
            }
        }

        if (down & 1) == 0 && selecting {
            selecting = false
        }

        let prevAside = asideOffset
        if selecting {
            asideOffset = CGPoint(x: parkedPx.x - cursorPx.x, y: parkedPx.y - cursorPx.y)
        } else {
            let goal: CGPoint
            if avoidText && yielding && (down & 1) == 0 {
                goal = Self.textAside(cursorPx: cursorPx, unit: unit, dpi: k, workPx: workPx)
            } else {
                goal = .zero
            }
            let gx = Double(goal.x - asideOffset.x), gy = Double(goal.y - asideOffset.y)
            let gap = hypot(gx, gy)
            let maxStep = min(2400 * k, max(260 * k, gap * 6)) * dt
            if gap <= maxStep {
                asideOffset = goal
            } else {
                asideOffset = CGPoint(
                    x: asideOffset.x + CGFloat(gx * maxStep / gap),
                    y: asideOffset.y + CGFloat(gy * maxStep / gap)
                )
            }
        }

        let holdYarnActive = now < holdYarnUntil
        let liveDragYarn = (down & 1) != 0 && !selecting && leftDownKind != .precise && resolvedKind != .precise && leftMaxMove > 9.0
        let grab = holdYarnActive || liveDragYarn

        let outX: Double, outY: Double, outAsideX: Double, outAsideY: Double
        if useTapPx {
            let targetPx = CGPoint(x: cursorPx.x + asideOffset.x, y: cursorPx.y + asideOffset.y)
            outX = Double(leftDownPx.x)
            outY = Double(leftDownPx.y)
            outAsideX = Double(targetPx.x - leftDownPx.x)
            outAsideY = Double(targetPx.y - leftDownPx.y)
        } else {
            outX = Double(cursorPx.x)
            outY = Double(cursorPx.y)
            outAsideX = Double(asideOffset.x)
            outAsideY = Double(asideOffset.y)
        }
        let asideMoving = hypot(asideOffset.x - prevAside.x, asideOffset.y - prevAside.y) > 0.25
        return FrameDrive(
            x: outX, y: outY, asideX: outAsideX, asideY: outAsideY,
            press: firedPress, grab: grab, selecting: selecting, holdYarnActive: holdYarnActive,
            wake: firedPress != 0 || grab || asideMoving
        )
    }
}

// Opcodes must match `Op` in web/Drawing.cs.
func replay(_ d: UnsafeBufferPointer<Double>, in g: CGContext) {
    let base = g.ctm
    var path = CGMutablePath(), i = 0
    func color(_ rgb: Double, _ alpha: Double) -> CGColor {
        let v = Int(rgb)
        return CGColor(srgbRed: CGFloat(v >> 16) / 255, green: CGFloat((v >> 8) & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: alpha)
    }
    while i < d.count {
        let op = Int(d[i]), a = i + 1
        func point(_ n: Int) -> CGPoint { CGPoint(x: d[a + n], y: d[a + n + 1]) }
        switch op {
        case 0: g.saveGState(); i = a
        case 1: g.restoreGState(); i = a
        case 2: g.concatenate(CGAffineTransform(a: d[a], b: d[a + 1], c: d[a + 2], d: d[a + 3], tx: d[a + 4], ty: d[a + 5])); i = a + 6
        case 3: g.concatenate(base.concatenating(g.ctm.inverted())); i = a
        case 4: path = CGMutablePath(); i = a
        case 5: path.move(to: point(0)); i = a + 2
        case 6: path.addLine(to: point(0)); i = a + 2
        case 7: path.addCurve(to: point(4), control1: point(0), control2: point(2)); i = a + 6
        case 8:
            let unit = CGAffineTransform(a: d[a + 2], b: 0, c: 0, d: d[a + 3], tx: d[a], ty: d[a + 1])
            path.addArc(center: .zero, radius: 1, startAngle: d[a + 4], endAngle: d[a + 5], clockwise: false, transform: unit)
            i = a + 6
        case 9: path.closeSubpath(); i = a
        case 10:
            g.setFillColor(color(d[a], d[a + 1])); g.addPath(path); g.fillPath(); i = a + 2
        case 11:
            g.setStrokeColor(color(d[a], d[a + 1])); g.setLineWidth(d[a + 2])
            g.setLineCap(d[a + 3] != 0 ? .round : .butt); g.setLineJoin(d[a + 4] != 0 ? .round : .miter)
            g.addPath(path); g.strokePath(); i = a + 5
        case 12: g.addPath(path); g.clip(); i = a
        case 13:
            let font = CTFontCreateWithName("Arial-BoldMT" as CFString, d[a + 1], nil)
            let run = NSAttributedString(string: String(UnicodeScalar(UInt16(d[a])).map(Character.init) ?? " "), attributes: [
                NSAttributedString.Key(kCTFontAttributeName as String): font,
                NSAttributedString.Key(kCTForegroundColorAttributeName as String): color(d[a + 4], d[a + 5]),
            ])
            g.textMatrix = CGAffineTransform(scaleX: 1, y: -1)
            g.textPosition = point(2)
            CTLineDraw(CTLineCreateWithAttributedString(run), g)
            i = a + 6
        default: fatalError("Unknown drawing opcode \(op)")
        }
    }
}

struct Frame {
    let image: CGImage, left: Double, top: Double, side: Double, rest: Int

    init(_ r: UnsafePointer<Double>) {
        left = r[0]; top = r[1]; side = r[2]; rest = Int(r[6])
        let n = Int(side)
        let g = CGContext(data: UnsafeMutableRawPointer(bitPattern: UInt(r[3])), width: n, height: n, bitsPerComponent: 8, bytesPerRow: n * 4,
                          space: CGColorSpace(name: CGColorSpace.sRGB)!,
                          bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
        g.translateBy(x: 0, y: side)
        g.scaleBy(x: 1, y: -1)
        replay(UnsafeBufferPointer(start: UnsafePointer(bitPattern: UInt(r[4])), count: Int(r[5])), in: g)
        image = g.makeImage()!
    }
}

// Same steps as `sizeScales` in Desktop.cs.
let sizeScales = [0.46, 0.70, 1.06, 1.42, 1.78]

final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let store = UserDefaults.standard
    let cursors = CursorClassifier()
    var input = PoliteInput()
    var status: NSStatusItem!
    var overlays: [Overlay] = [], desktop = CGRect.zero, density = 2.0
    var sounds: [String: NSSound] = [:]
    var activity: NSObjectProtocol?
    var last = 0.0, lastTick = 0.0, lastCursorCheck = 0.0
    var cachedKind: PointerKind? = .arrow
    var rest = 0, pendingPress = 0, scroll = 0.0, frameScroll = 0.0
    var pendingTap: (x: Double, y: Double, asideX: Double, asideY: Double)?
    var paused = false

    var coat: Int { get { store.integer(forKey: "character") } set { store.set(newValue, forKey: "character") } }
    var size: Int { get { store.integer(forKey: "size") } set { store.set(newValue, forKey: "size") } }
    var language: Int { get { store.integer(forKey: "language") } set { store.set(newValue, forKey: "language") } }
    var sound: Bool { get { store.bool(forKey: "sound") } set { store.set(newValue, forKey: "sound") } }
    var avoidText: Bool { get { store.bool(forKey: "avoidText") } set { store.set(newValue, forKey: "avoidText") } }

    func applicationDidFinishLaunching(_ note: Notification) {
        let system = Locale.preferredLanguages.first ?? "en"
        let match = [
            ("vi", 0), ("en", 1), ("zh-Hant", 3), ("zh-TW", 3), ("zh-HK", 3), ("zh-MO", 3), ("zh", 2),
            ("ja", 4), ("ko", 5), ("es", 6), ("fr", 7), ("de", 8), ("pt", 9), ("ru", 10),
            ("id", 11), ("th", 12), ("it", 13), ("tr", 14), ("pl", 15), ("nl", 16), ("uk", 17), ("ms", 18), ("hi", 19)
        ].first { system.hasPrefix($0.0) }
        let solalion = (0..<Int(pet_count())).first { text(9, $0) == "solalion" }!
        store.register(defaults: ["character": solalion, "size": 2, "language": match?.1 ?? 1, "sound": true, "avoidText": true])

        for url in Bundle.main.urls(forResourcesWithExtension: "wav", subdirectory: "sounds") ?? [] {
            let clip = NSSound(contentsOf: url, byReference: false)
            clip?.volume = 0.35
            sounds[url.deletingPathExtension().lastPathComponent] = clip
        }
        let icon = NSImage(contentsOf: Bundle.main.url(forResource: "brand_icon", withExtension: "png")!)!
        icon.size = NSSize(width: 18, height: 18)
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        status.button!.image = icon
        status.button!.toolTip = "MyCursorPet"
        status.menu = NSMenu()
        status.menu!.delegate = self

        buildOverlays()
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { _ in self.buildOverlays() }
        NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel) { e in
            // One wheel notch is 120 in the core.
            self.scroll += Double(e.scrollingDeltaY) * (e.hasPreciseScrollingDeltas ? 1.2 : 120)
        }
        // Without this App Nap slows the timer down: the app never has a focused window.
        activity = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "pet animation")
        let timer = Timer(timeInterval: 1 / 60.0, repeats: true) { _ in self.tick() }
        RunLoop.main.add(timer, forMode: .common)
    }

    func buildOverlays() {
        overlays.forEach { $0.panel.close() }
        overlays = NSScreen.screens.map(Overlay.init)
        desktop = NSScreen.screens.reduce(CGRect.null) { $0.union($1.frame) }
        density = Double(NSScreen.screens.map(\.backingScaleFactor).max() ?? 2)
        cursors.reload()
    }

    func tick() {
        let now = ProcessInfo.processInfo.systemUptime
        let tickDt = lastTick == 0 ? 1 / 60.0 : min(max(now - lastTick, 0.001), 0.1)
        lastTick = now
        let mouse = NSEvent.mouseLocation, down = NSEvent.pressedMouseButtons & 3
        guard !paused, !overlays.isEmpty else {
            scroll = 0; frameScroll = 0; pendingPress = 0; pendingTap = nil
            input.reset(down: down)
            return
        }
        if down != input.buttons || now - lastCursorCheck >= 0.033 {
            lastCursorCheck = now
            cachedKind = cursors.classify(NSCursor.currentSystem)
        }
        let visibleWork = (NSScreen.screens.first { $0.frame.insetBy(dx: -1, dy: -1).contains(mouse) } ?? NSScreen.main ?? NSScreen.screens.first)?.visibleFrame ?? overlays[0].panel.frame
        let tickScroll = scroll
        scroll = 0
        frameScroll += tickScroll
        let k = density
        let drive = input.step(
            now: now, dt: tickDt, mouse: mouse, down: down, scroll: tickScroll,
            kind: cachedKind, avoidText: avoidText, desktop: desktop, work: visibleWork,
            unit: sizeScales[size] * k, dpi: k
        )
        if drive.press != 0 {
            pendingPress |= drive.press
            if (drive.press & 1) != 0 {
                pendingTap = (drive.x, drive.y, drive.asideX, drive.asideY)
            }
        }
        // Calm and sleeping pets need fewer frames; any input or aside transition brings the full rate back.
        if pendingPress != 0 || frameScroll != 0 || drive.wake { rest = 0 }
        guard now - last >= [0, 0.030, 0.060][rest] else { return }

        let fx = pendingTap?.x ?? drive.x
        let fy = pendingTap?.y ?? drive.y
        let fasX = pendingTap?.asideX ?? drive.asideX
        let fasY = pendingTap?.asideY ?? drive.asideY
        let f = Frame(pet_frame(now, last == 0 ? 1 / 60.0 : now - last, fx, fy,
                                desktop.width * k, desktop.height * k, sizeScales[size] * k, k,
                                fasX, fasY,
                                Int32(pendingPress), Int32(frameScroll), drive.grab ? 1 : 0, Int32(coat)))
        last = now; frameScroll = 0; pendingPress = 0; pendingTap = nil; rest = f.rest
        play(String(cString: pet_sounds(now, Int32(coat))))

        let area = CGRect(x: desktop.minX + f.left / k, y: desktop.maxY - (f.top + f.side) / k, width: f.side / k, height: f.side / k)
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        for o in overlays {
            let screen = o.panel.frame
            o.pet.isHidden = !area.intersects(screen)
            o.pet.frame = area.offsetBy(dx: -screen.minX, dy: -screen.minY)
            o.pet.contents = o.pet.isHidden ? nil : f.image
        }
        CATransaction.commit()
    }

    func play(_ cues: String) {
        for cue in cues.split(separator: " ").map(String.init) {
            if cue == "-" { hush(); continue }
            guard sound, let clip = sounds[cue] else { continue }
            clip.stop()
            clip.play()
        }
    }

    func hush() { for long in ["sleep", "purr", "roll"] { sounds[long]?.stop() } }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        func add(_ title: String, _ to: NSMenu, tag: Int = 0, on: Bool = false, _ action: Selector) {
            let item = to.addItem(withTitle: title, action: action, keyEquivalent: "")
            item.target = self; item.tag = tag; item.state = on ? .on : .off
        }
        func submenu(_ title: String) -> NSMenu {
            let item = menu.addItem(withTitle: title, action: nil, keyEquivalent: "")
            item.submenu = NSMenu(title: title)
            return item.submenu!
        }
        for group in 0..<5 {
            let sub = submenu(text(0, group, language))
            for c in 0..<Int(pet_count()) where Int(pet_group(Int32(c))) == group {
                add(text(1, c, language), sub, tag: c, on: c == coat, #selector(pickCharacter))
            }
            if Int(pet_group(Int32(coat))) == group { menu.items.last!.state = .mixed }
        }
        menu.addItem(.separator())
        let sizes = submenu(text(4, 0, language))
        for s in sizeScales.indices { add(text(2, s, language), sizes, tag: s, on: s == size, #selector(pickSize)) }
        let languages = submenu(text(8, 0, language))
        for l in 0..<Int(pet_lang_count()) { add(text(3, l), languages, tag: l, on: l == language, #selector(pickLanguage)) }
        add(text(10, 0, language), menu, on: avoidText, #selector(toggleAvoidText))
        add(text(5, 0, language), menu, on: sound, #selector(toggleSound))
        add(text(6, 0, language), menu, on: paused, #selector(togglePause))
        menu.addItem(.separator())
        add(text(7, 0, language), menu, #selector(quit))
    }

    @objc func pickCharacter(_ item: NSMenuItem) { coat = item.tag }
    @objc func pickSize(_ item: NSMenuItem) { size = item.tag }
    @objc func pickLanguage(_ item: NSMenuItem) { language = item.tag }
    @objc func toggleAvoidText() { avoidText.toggle() }
    @objc func toggleSound() { sound.toggle(); if !sound { sounds.values.forEach { $0.stop() } } }
    @objc func togglePause() {
        paused.toggle()
        if paused { sounds.values.forEach { $0.stop() } }
        last = 0
        for o in overlays { o.pet.isHidden = paused }
    }
    @objc func quit() { NSApp.terminate(nil) }
}

func verifyPoliteMacInput() {
    func check(_ ok: Bool, _ msg: String) {
        if !ok { print("FAIL: \(msg)"); exit(1) }
    }
    let langs = Int(pet_lang_count())
    check(langs == 20, "expected 20 languages, got \(langs)")
    for l in 0..<langs {
        check(!text(10, 0, l).isEmpty, "empty AvoidTextLabel for language \(l)")
    }

    let classifier = CursorClassifier()
    check(classifier.isEmpty, "CursorClassifier must stay lazy before NSApplication.shared")
    check(classifier.classify(nil) == nil, "nil cursor must classify as nil")
    let _ = NSApplication.shared
    classifier.reload()
    func detachedCopy(_ src: NSCursor) -> NSCursor? {
        let sz = src.image.size
        guard sz.width > 0.5, sz.height > 0.5,
              let tiff = src.image.tiffRepresentation,
              let img = NSImage(data: tiff) else { return nil }
        img.size = sz
        return NSCursor(image: img, hotSpot: src.hotSpot)
    }
    if !classifier.isEmpty,
       let arrow = detachedCopy(NSCursor.arrow),
       let beam = detachedCopy(NSCursor.iBeam),
       let cross = detachedCopy(NSCursor.crosshair),
       let resizeLR = detachedCopy(NSCursor.resizeLeftRight) {
        check(classifier.classify(arrow) == .arrow, "arrow cursor misclassified")
        check(classifier.classify(beam) == .text, "iBeam cursor misclassified")
        check(classifier.classify(cross) == .precise, "crosshair cursor misclassified")
        check(classifier.classify(resizeLR) == .precise, "resizeLeftRight cursor misclassified")
    }

    let desk = CGRect(x: 0, y: 0, width: 1440, height: 900)
    let work = CGRect(x: 0, y: 60, width: 1440, height: 815)
    var p = PoliteInput()
    var t = 1.0, d: FrameDrive!

    // 1. Resting on I-beam shifts pet aside below the line (and above near the bottom Dock).
    for _ in 0..<30 {
        t += 0.016
        d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 500, y: 500), down: 0, scroll: 0, kind: .text, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    }
    check(d.asideY > 120, "expected positive asideY below mid-screen I-beam, got \(d.asideY)")
    let parkedX = d.x + d.asideX, parkedY = d.y + d.asideY

    // 2. Drag-selecting text holds pet parked, fires 0 press, and suppresses yarn grab.
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 500, y: 500), down: 1, scroll: 0, kind: .text, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0 && d.selecting && !d.grab, "text selection start misfired press=\(d.press) grab=\(d.grab)")
    for i in 1...25 {
        t += 0.016
        d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 500 + CGFloat(i * 6), y: 500), down: 1, scroll: 0, kind: .text, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
        check(d.press == 0 && !d.grab && d.selecting, "text drag triggered grab or press")
        check(hypot((d.x + d.asideX) - parkedX, (d.y + d.asideY) - parkedY) < 0.5, "pet drifted during text selection")
    }
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 650, y: 500), down: 0, scroll: 0, kind: .text, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0 && !d.selecting, "long text drag must not fire click on release")

    // Near bottom Dock (AppKit y=75 -> top-left y=1650 px), I-beam aside flips above the line.
    p.reset(down: 0)
    for _ in 0..<30 {
        t += 0.016
        d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 500, y: 75), down: 0, scroll: 0, kind: .text, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    }
    check(d.asideY < -40, "expected negative asideY above bottom-edge I-beam, got \(d.asideY)")

    // 3. Short left click (<= 6 pt) fires press=1 on release at initial down coordinate; right click is immediate.
    p.reset(down: 0)
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 300, y: 400), down: 1, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0, "left press must wait for release")
    t += 0.05
    d = p.step(now: t, dt: 0.05, mouse: CGPoint(x: 304, y: 403), down: 1, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0, "5 pt jitter while held must not fire early")
    t += 0.05
    d = p.step(now: t, dt: 0.05, mouse: CGPoint(x: 304, y: 403), down: 0, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 1 && abs(d.x - 600) < 0.5 && abs(d.y - 1000) < 0.5, "short click must fire at initial press pixel (600,1000), got (\(d.x),\(d.y))")
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 304, y: 403), down: 2, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 2, "right click must fire immediately")
    t += 0.016
    _ = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 304, y: 403), down: 0, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)

    // 4. Holding still >= 0.5s on normal arrow then releasing activates 1.2s yarn play, cancelled immediately if moved > 3 pt.
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 600, y: 450), down: 1, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    for _ in 0..<35 {
        t += 0.016
        d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 601, y: 451), down: 1, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    }
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 601, y: 451), down: 0, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0 && d.holdYarnActive && d.grab, "0.5s still hold on arrow must start 1.2s yarn play on release")
    t += 0.50
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 602, y: 451), down: 0, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.holdYarnActive && d.grab, "yarn play must remain active within 1.2s while <= 3 pt")
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 606, y: 451), down: 0, scroll: 0, kind: .arrow, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(!d.holdYarnActive && !d.grab, "moving > 3 pt must cancel hold-yarn immediately")

    // 5. Window-edge resize drag (.precise) and drag-out-and-back never misfire click or yarn grab.
    p.reset(down: 0)
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 700, y: 500), down: 1, scroll: 0, kind: .precise, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0 && d.selecting && !d.grab, "precise edge press must park quietly")
    t += 0.05
    d = p.step(now: t, dt: 0.05, mouse: CGPoint(x: 740, y: 500), down: 1, scroll: 0, kind: .precise, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0 && !d.grab, "precise edge drag must not trigger yarn grab")
    t += 0.05
    d = p.step(now: t, dt: 0.05, mouse: CGPoint(x: 700, y: 500), down: 0, scroll: 0, kind: .precise, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 0 && !d.grab && !d.holdYarnActive, "dragging out 40 pt and back to start must not misfire click")

    // 6. Short left click on .text and .precise with avoidText=true fires 0 press (matches Windows polite behavior); avoidText=false still fires 1.
    for politeKind in [PointerKind.text, PointerKind.precise] {
        p.reset(down: 0)
        t += 0.016
        d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 520, y: 480), down: 1, scroll: 0, kind: politeKind, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
        check(d.press == 0 && d.selecting, "short press on \(politeKind) with avoidText must park")
        t += 0.05
        d = p.step(now: t, dt: 0.05, mouse: CGPoint(x: 520, y: 480), down: 0, scroll: 0, kind: politeKind, avoidText: true, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
        check(d.press == 0 && !d.grab && !d.holdYarnActive, "short click on \(politeKind) with avoidText must not fire swat")
    }
    p.reset(down: 0)
    t += 0.016
    d = p.step(now: t, dt: 0.016, mouse: CGPoint(x: 520, y: 480), down: 1, scroll: 0, kind: .text, avoidText: false, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    t += 0.05
    d = p.step(now: t, dt: 0.05, mouse: CGPoint(x: 520, y: 480), down: 0, scroll: 0, kind: .text, avoidText: false, desktop: desk, work: work, unit: 2.12, dpi: 2.0)
    check(d.press == 1, "short click on .text with avoidText=false must still fire press=1")
}

// `MyCursorPet --test sheet.png` renders every character through the same path the app uses.
func selfTest(_ file: String) {
    verifyPoliteMacInput()
    let side = 246, columns = 7, count = Int(pet_count())
    let sheet = CGContext(data: nil, width: side * columns, height: side * ((count + columns - 1) / columns), bitsPerComponent: 8, bytesPerRow: 0,
                          space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    sheet.setFillColor(CGColor(srgbRed: 0.93, green: 0.92, blue: 0.9, alpha: 1))
    sheet.fill(CGRect(x: 0, y: 0, width: sheet.width, height: sheet.height))
    var time = 1.0, spent = 0.0, frames = 0
    for c in 0..<count {
        var f: Frame?
        for step in 0..<40 {
            time += 0.02
            let from = ProcessInfo.processInfo.systemUptime
            f = Frame(pet_frame(time, 0.02, 600 + Double(step * (c % 4)), 400, 1920, 1080, 1.06, 1, 0, 0, step == 34 ? 1 : 0, 0, 0, Int32(c)))
            _ = pet_sounds(time, Int32(c))
            spent += ProcessInfo.processInfo.systemUptime - from
            frames += 1
        }
        let pixels = f!.image.dataProvider!.data! as Data
        let painted = stride(from: 3, to: pixels.count, by: 4).reduce(0) { $0 + (pixels[$1] > 12 ? 1 : 0) }
        guard painted > 2000 else { print("FAIL: \(text(9, c)) rendered \(painted) pixels"); exit(1) }
        sheet.draw(f!.image, in: CGRect(x: (c % columns) * side, y: sheet.height - (c / columns + 1) * side, width: side, height: side))
    }
    let png = NSBitmapImageRep(cgImage: sheet.makeImage()!).representation(using: .png, properties: [:])!
    try! png.write(to: URL(fileURLWithPath: file))
    print(String(format: "PASS: %d characters, %d frames, %.2f ms per frame", count, frames, spent / Double(frames) * 1000))
}

if CommandLine.arguments.count == 3, CommandLine.arguments[1] == "--test" {
    selfTest(CommandLine.arguments[2])
} else {
    // A second copy started from another folder would put two pets on screen.
    let others = NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "")
    if others.contains(where: { $0 != .current }) { exit(0) }
    let delegate = App()
    NSApplication.shared.delegate = delegate // a weak reference
    NSApplication.shared.setActivationPolicy(.accessory)
    withExtendedLifetime(delegate) { NSApplication.shared.run() }
}
