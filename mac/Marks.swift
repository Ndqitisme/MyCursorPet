import AppKit
import CoreImage

// What can be drawn on a picture, by the capture tool and by drawing on the live screen. Points are in view coordinates, y down.
enum MarkKind: Int, CaseIterable {
    case rect, roundRect, ellipse, line, arrow, curve, pen, highlighter, mosaicBrush, mosaic, blur, blackout, step, text, card

    var tip: String {
        ["TipShapeRect", "TipShapeRoundRect", "TipShapeEllipse", "TipShapeLine", "TipArrowStraight", "TipArrowCurved", "TipPenFreehand", "TipPenHighlighter", "TipPrivacyBrushMosaic",
         "TipPrivacyRectMosaic", "TipPrivacyRectBlur", "TipPrivacyRectBlackout", "TipGroupStep", "TipTextOutlined", "TipTextCard"][rawValue]
    }
    var symbol: String {
        ["rectangle", "app", "circle", "line.diagonal", "arrow.up.right", "arrow.turn.up.right", "pencil.tip", "highlighter", "paintbrush.pointed", "square.grid.3x3.fill", "drop.halffull",
         "rectangle.fill", "1.circle.fill", "textformat", "text.bubble.fill"][rawValue]
    }
    static let groups: [[MarkKind]] = [[.rect, .roundRect, .ellipse, .line], [.arrow, .curve], [.pen, .highlighter], [.mosaicBrush, .mosaic, .blur, .blackout], [.step], [.text, .card]]
    var isFreehand: Bool { self == .pen || self == .highlighter || self == .mosaicBrush }
    var isText: Bool { self == .text || self == .card }
}

struct Mark {
    static let colors = [0xEE3E3E, 0xEA7E36, 0xF5C62A, 0x2EB26C, 0x3088F0, 0x9452E8, 0xFAFAFC, 0x1C1E26] // SnipThemePalette.AnnotationColors
    static let widths: [CGFloat] = [2, 4, 7], fonts: [CGFloat] = [16, 22, 30], brushes: [CGFloat] = [10, 18, 28]

    var kind: MarkKind, color: Int, size: Int, points: [CGPoint]
    var text = "", number = 0
    var width: CGFloat { Self.widths[size] }
    var box: CGRect { CGRect(x: min(points[0].x, points.last!.x), y: min(points[0].y, points.last!.y), width: abs(points.last!.x - points[0].x), height: abs(points.last!.y - points[0].y)) }

    // `source` is the untouched picture under the view, `frame` the area it covers; mosaic and blur are made from it.
    func draw(in g: CGContext, source: CGImage?, frame: CGRect) {
        let ink = NSColor(rgb: color)
        g.saveGState()
        defer { g.restoreGState() }
        g.setStrokeColor(ink.cgColor); g.setFillColor(ink.cgColor); g.setLineWidth(width); g.setLineCap(.round); g.setLineJoin(.round)
        if kind.rawValue < MarkKind.highlighter.rawValue { g.setShadow(offset: CGSize(width: 0, height: -1), blur: 2, color: CGColor(gray: 0, alpha: 0.28)) }
        switch kind {
        case .rect: g.stroke(box)
        case .roundRect: g.addPath(CGPath(roundedRect: box, cornerWidth: min(10, box.width / 2), cornerHeight: min(10, box.height / 2), transform: nil)); g.strokePath()
        case .ellipse: g.strokeEllipse(in: box)
        case .line: g.addLines(between: [points[0], points.last!]); g.strokePath()
        case .arrow: arrow(g, points[0], points.last!, from: points[0])
        case .curve:
            let a = points[0], b = points.last!, bend = CGPoint(x: (a.x + b.x) / 2 - (b.y - a.y) * 0.25, y: (a.y + b.y) / 2 + (b.x - a.x) * 0.25)
            g.move(to: a); g.addQuadCurve(to: b, control: bend); g.strokePath()
            arrow(g, a, b, from: bend, shaft: false)
        case .pen: smooth(g); g.strokePath()
        case .highlighter:
            g.setBlendMode(.multiply); g.setAlpha(0.45); g.setLineWidth(width * 4 + 6); g.setLineCap(.butt)
            smooth(g); g.strokePath()
        case .mosaicBrush:
            guard let source else { return }
            g.setLineWidth(Self.brushes[size] * 2)
            g.addLines(between: points.count > 1 ? points : [points[0], CGPoint(x: points[0].x + 0.1, y: points[0].y)])
            g.replacePathWithStrokedPath(); g.clip()
            Self.pixelated(source, frame, g, cell: 10)
        case .mosaic:
            guard let source else { return }
            g.clip(to: box); Self.pixelated(source, frame, g, cell: 10)
        case .blur:
            guard let source, box.width > 2, box.height > 2 else { return }
            g.clip(to: box)
            let scale = CGFloat(source.width) / frame.width
            let around = box.insetBy(dx: -24, dy: -24).intersection(frame)
            let cut = CGRect(x: (around.minX - frame.minX) * scale, y: (around.minY - frame.minY) * scale, width: around.width * scale, height: around.height * scale).integral
            guard let part = source.cropping(to: cut) else { return }
            let soft = CIImage(cgImage: part).clampedToExtent().applyingGaussianBlur(sigma: 9 * scale).cropped(to: CGRect(x: 0, y: 0, width: part.width, height: part.height))
            if let out = Self.ci.createCGImage(soft, from: soft.extent) { Self.upright(out, around, g) }
        case .blackout: g.setShadow(offset: .zero, blur: 0, color: nil); g.setFillColor(CGColor(gray: 0.05, alpha: 1)); g.fill(box)
        case .step:
            let r: CGFloat = [13, 17, 22][size], c = points[0]
            g.fillEllipse(in: CGRect(x: c.x - r, y: c.y - r, width: r * 2, height: r * 2))
            g.setStrokeColor(.white); g.setLineWidth(2); g.strokeEllipse(in: CGRect(x: c.x - r, y: c.y - r, width: r * 2, height: r * 2))
            Self.write("\(number)", at: CGPoint(x: c.x, y: c.y), font: .systemFont(ofSize: r * 1.15, weight: .bold), NSColor(rgb: Self.isLight(color) ? 0x1C1E26 : 0xFFFFFF), g, centred: true)
        case .text, .card:
            let font = NSFont.systemFont(ofSize: Self.fonts[size], weight: .semibold), p = points[0]
            if kind == .card {
                let s = Self.measure(text, font), plate = CGRect(x: p.x - 10, y: p.y - 6, width: s.width + 20, height: s.height + 12)
                g.addPath(CGPath(roundedRect: plate, cornerWidth: min(12, plate.height / 2), cornerHeight: min(12, plate.height / 2), transform: nil)); g.fillPath()
                Self.write(text, at: p, font: font, NSColor(rgb: Self.isLight(color) ? 0x1C1E26 : 0xFFFFFF), g)
            } else {
                Self.write(text, at: p, font: font, NSColor(rgb: Self.isLight(color) ? 0x1C1E26 : 0xFFFFFF), g, outline: 4)
                Self.write(text, at: p, font: font, ink, g)
            }
        }
    }

    private func arrow(_ g: CGContext, _ a: CGPoint, _ b: CGPoint, from: CGPoint, shaft: Bool = true) {
        let angle = atan2(b.y - from.y, b.x - from.x), head = 8 + width * 2.6
        let neck = CGPoint(x: b.x - cos(angle) * head * 0.8, y: b.y - sin(angle) * head * 0.8)
        if shaft { g.addLines(between: [a, neck]); g.strokePath() }
        g.move(to: b)
        for side in [-0.42, 0.42] { g.addLine(to: CGPoint(x: b.x - cos(angle + side) * head * 1.25, y: b.y - sin(angle + side) * head * 1.25)) }
        g.closePath(); g.fillPath()
    }
    private func smooth(_ g: CGContext) {
        g.move(to: points[0])
        if points.count < 3 { g.addLine(to: points.last!) ; return }
        for i in 1..<(points.count - 1) { g.addQuadCurve(to: CGPoint(x: (points[i].x + points[i + 1].x) / 2, y: (points[i].y + points[i + 1].y) / 2), control: points[i]) }
        g.addLine(to: points.last!)
    }

    static let ci = CIContext()
    static func isLight(_ rgb: Int) -> Bool { (rgb >> 16 & 255) * 299 + (rgb >> 8 & 255) * 587 + (rgb & 255) * 114 > 170_000 }
    // The context has y pointing down, pictures want it up.
    static func upright(_ image: CGImage, _ r: CGRect, _ g: CGContext) {
        g.saveGState(); g.translateBy(x: r.minX, y: r.maxY); g.scaleBy(x: 1, y: -1)
        g.draw(image, in: CGRect(origin: .zero, size: r.size)); g.restoreGState()
    }
    private static func pixelated(_ source: CGImage, _ frame: CGRect, _ g: CGContext, cell: CGFloat) {
        let small = Pixels.context(max(1, Int(frame.width / cell)), max(1, Int(frame.height / cell)))
        small.interpolationQuality = .medium
        small.draw(source, in: CGRect(x: 0, y: 0, width: small.width, height: small.height))
        g.interpolationQuality = .none
        g.setShadow(offset: .zero, blur: 0, color: nil)
        upright(small.makeImage()!, frame, g)
    }
    static func measure(_ text: String, _ font: NSFont) -> CGSize {
        let r = (text.isEmpty ? " " : text).boundingRect(font)
        return CGSize(width: ceil(r.width), height: ceil(r.height))
    }
    static func write(_ text: String, at p: CGPoint, font: NSFont, _ color: NSColor, _ g: CGContext, outline: CGFloat = 0, centred: Bool = false) {
        var attributes: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color]
        if outline > 0 { attributes[.strokeColor] = color; attributes[.strokeWidth] = outline * 100 / font.pointSize }
        let s = measure(text, font), old = NSGraphicsContext.current
        NSGraphicsContext.current = NSGraphicsContext(cgContext: g, flipped: true)
        (text as NSString).draw(with: CGRect(x: centred ? p.x - s.width / 2 : p.x, y: centred ? p.y - s.height / 2 : p.y, width: s.width + 4, height: s.height + 4), options: .usesLineFragmentOrigin, attributes: attributes)
        NSGraphicsContext.current = old
    }
}

private extension String {
    func boundingRect(_ font: NSFont) -> CGRect {
        (self as NSString).boundingRect(with: CGSize(width: 1200, height: 4000), options: .usesLineFragmentOrigin, attributes: [.font: font])
    }
}

// A small text box for typing onto a picture. Return ends it, Shift+Return starts a new line.
final class InlineText: NSTextView {
    var finished: (String) -> Void = { _ in }, changed: () -> Void = {}
    private var done = false

    static func begin(in view: NSView, at p: CGPoint, font: NSFont, color: NSColor, text: String = "", _ finished: @escaping (String) -> Void) -> InlineText {
        let t = InlineText(frame: CGRect(x: p.x - 5, y: p.y, width: 300, height: font.pointSize * 1.5))
        t.font = font; t.textColor = color; t.insertionPointColor = color; t.string = text
        t.drawsBackground = true; t.backgroundColor = NSColor(white: Mark.isLight(color.rgb) ? 0 : 1, alpha: 0.35)
        t.isRichText = false; t.allowsUndo = true
        t.textContainerInset = .zero
        t.finished = finished
        view.addSubview(t)
        view.window?.makeFirstResponder(t)
        return t
    }
    override func keyDown(with e: NSEvent) {
        if e.keyCode == 53 || e.keyCode == 36 && !e.modifierFlags.contains(.shift) && !hasMarkedText() { end(); return }
        super.keyDown(with: e)
    }
    override func didChangeText() {
        super.didChangeText()
        let s = Mark.measure(string, font!)
        setFrameSize(CGSize(width: max(120, s.width + 40), height: s.height + 6))
    }
    func end() {
        guard !done else { return }
        done = true
        let v = superview
        finished(string.trimmingCharacters(in: .newlines))
        removeFromSuperview()
        v?.window?.makeFirstResponder(v)
    }
}
