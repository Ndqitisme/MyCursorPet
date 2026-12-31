import AppKit
import ObjectiveC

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
