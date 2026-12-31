import AppKit
import CoreText

// Opcodes must match `Op` in Drawing.cs.
func replay(_ d: UnsafeBufferPointer<Double>, in g: CGContext) {
    let base = g.ctm
    var path = CGMutablePath(), i = 0
    func color(_ rgb: Double, _ alpha: Double) -> CGColor {
        let v = Int(rgb)
        return CGColor(srgbRed: CGFloat(v >> 16 & 255) / 255, green: CGFloat(v >> 8 & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: alpha)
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
            path.addArc(center: .zero, radius: 1, startAngle: d[a + 4], endAngle: d[a + 5], clockwise: d[a + 5] < d[a + 4], transform: unit)
            i = a + 6
        case 9: path.closeSubpath(); i = a
        case 10:
            g.setFillColor(color(d[a], d[a + 1])); g.addPath(path); g.fillPath(); i = a + 2
        case 11:
            let width = d[a + 2]
            g.setStrokeColor(color(d[a], d[a + 1])); g.setLineWidth(width)
            g.setLineCap(d[a + 3] != 0 ? .round : .butt); g.setLineJoin(d[a + 4] != 0 ? .round : .miter)
            g.setLineDash(phase: 0, lengths: d[a + 5] != 0 ? [width * 3, width] : [])
            g.addPath(path); g.strokePath(); i = a + 6
        case 12: g.addPath(path); g.clip(); i = a
        case 13:
            let size = d[a], width = d[a + 5], height = d[a + 6], length = Int(d[a + 8])
            let units = (0..<length).map { UInt16(d[a + 9 + $0]) }
            let text = Lettering.styled(String(decoding: units, as: UTF16.self), size, color(d[a + 1], d[a + 2]))
            g.saveGState()
            g.textMatrix = .identity
            if width == 0 {
                g.translateBy(x: d[a + 3], y: d[a + 4]); g.scaleBy(x: 1, y: -1)
                g.textPosition = .zero
                CTLineDraw(CTLineCreateWithAttributedString(text), g)
            } else {
                Lettering.draw(text, in: CGRect(x: d[a + 3], y: d[a + 4], width: width, height: height), wrap: d[a + 7] != 0, g)
            }
            g.restoreGState()
            i = a + 9 + length
        case 14:
            let shade = CGGradient(colorsSpace: Pixels.space, colors: [color(d[a + 4], d[a + 5]), color(d[a + 6], d[a + 7])] as CFArray, locations: nil)!
            g.saveGState(); g.addPath(path); g.clip()
            g.drawLinearGradient(shade, start: point(0), end: point(2), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
            g.restoreGState(); i = a + 8
        case 15:
            let shade = CGGradient(colorsSpace: Pixels.space, colors: [color(d[a + 4], d[a + 5]), color(d[a + 6], d[a + 7])] as CFArray, locations: nil)!
            g.saveGState(); g.addPath(path); g.clip()
            g.drawRadialGradient(shade, startCenter: point(0), startRadius: d[a + 2] * d[a + 3], endCenter: point(0), endRadius: d[a + 2], options: .drawsBeforeStartLocation)
            g.restoreGState(); i = a + 8
        default: fatalError("Unknown drawing opcode \(op)")
        }
    }
}

// The text of speech bubbles, key caps and notes.
enum Lettering {
    static func styled(_ text: String, _ size: Double, _ color: CGColor) -> NSAttributedString {
        let paragraph = NSMutableParagraphStyle()
        paragraph.alignment = .center
        return NSAttributedString(string: text, attributes: [
            .font: NSFont.systemFont(ofSize: size, weight: .bold), .paragraphStyle: paragraph,
            NSAttributedString.Key(kCTForegroundColorAttributeName as String): color
        ])
    }

    static func size(_ text: NSAttributedString, width: Double) -> CGSize {
        let setter = CTFramesetterCreateWithAttributedString(text)
        let limit = CGSize(width: width > 0 ? width : .greatestFiniteMagnitude, height: .greatestFiniteMagnitude)
        return CTFramesetterSuggestFrameSizeWithConstraints(setter, CFRange(), nil, limit, nil)
    }

    // Centred both ways, in a context whose y axis points down.
    static func draw(_ text: NSAttributedString, in box: CGRect, wrap: Bool, _ g: CGContext) {
        let natural = size(text, width: wrap ? box.width : 0)
        let width = wrap ? box.width : max(box.width, natural.width + 2)
        g.translateBy(x: box.midX - width / 2, y: box.midY + natural.height / 2)
        g.scaleBy(x: 1, y: -1)
        let path = CGPath(rect: CGRect(x: 0, y: 0, width: width, height: natural.height + 1), transform: nil)
        CTFrameDraw(CTFramesetterCreateFrame(CTFramesetterCreateWithAttributedString(text), CFRange(), path, nil), g)
    }

    // Handed to the core, which asks for sizes in C terms.
    static let measure: @convention(c) (UnsafePointer<UInt16>?, Int32, Double, Double, UnsafeMutablePointer<Double>?) -> Void = { text, length, size, width, result in
        let string = String(decoding: UnsafeBufferPointer(start: text, count: Int(length)), as: UTF16.self)
        let s = Lettering.size(Lettering.styled(string, size, CGColor(gray: 0, alpha: 1)), width: width)
        result![0] = s.width.rounded(.up); result![1] = s.height.rounded(.up)
    }
}

enum Pixels {
    static let space = CGColorSpace(name: CGColorSpace.sRGB)!
    static let bgra = CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue

    static func context(_ width: Int, _ height: Int, _ data: UnsafeMutableRawPointer? = nil) -> CGContext {
        CGContext(data: data, width: width, height: height, bitsPerComponent: 8, bytesPerRow: data == nil ? 0 : width * 4, space: space, bitmapInfo: bgra)!
    }

    // The sparks of a power, or the pixels of a layer of the core with its drawing commands on top.
    static func image(_ layer: PetLayer) -> CGImage {
        if layer.spark_count > 0, let sparks = SparkPainter.shared?.image(layer) { return sparks }
        let w = max(1, Int(layer.width)), h = max(1, Int(layer.height))
        let g = context(w, h, UnsafeMutableRawPointer(mutating: layer.pixels))
        g.translateBy(x: 0, y: CGFloat(h))
        g.scaleBy(x: 1, y: -1)
        if layer.command_count > 0 { replay(UnsafeBufferPointer(start: layer.commands, count: Int(layer.command_count)), in: g) }
        return g.makeImage()!
    }

    static func png(_ image: CGImage) -> Data { NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:])! }
}

// Pictures of characters and toys for the Studio and the menu, kept until the look changes.
enum Portraits {
    private static var cache: [String: NSImage] = [:]

    static func round(_ character: Int, _ points: CGFloat) -> NSImage {
        let o = Settings.shared.options(for: character)
        return cached("r\(points)", o) { portrait(o, points, yaw: -0.18, circle: true) }
    }
    static func card(_ character: Int, variant: Int, yaw: Double, _ points: CGFloat) -> NSImage {
        let o = Settings.shared.options(for: character, variant: variant)
        return cached("c\(points)/\(Int(yaw * 40))", o) { portrait(o, points, yaw: yaw, circle: false) }
    }
    static func toy(_ id: Int, _ points: CGFloat) -> NSImage {
        let s = Settings.shared
        if id == Toy.custom, let own = NSImage(contentsOfFile: s.toyImage) { return own }
        return icon(0, id, points, s.options)
    }
    static func plaything(_ id: Int, _ points: CGFloat, accent: Int, muted: Int) -> NSImage { icon(1, id, points, Settings.shared.options, accent, muted) }

    private static func icon(_ kind: Int, _ id: Int, _ points: CGFloat, _ options: PetOptions, _ accent: Int = 0, _ muted: Int = 0) -> NSImage {
        cached("i\(kind)/\(id)/\(points)/\(accent)", options) {
            var o = options
            let layer = pet_icon(Int32(kind), Int32(id), Int32(points * 2), &o, Int32(accent), Int32(muted))!.pointee
            return NSImage(cgImage: Pixels.image(layer), size: NSSize(width: points, height: points))
        }
    }

    private static func cached(_ key: String, _ o: PetOptions, _ make: () -> NSImage) -> NSImage {
        let full = "\(key)|\(o.character)|\(o.shading)|\(o.outline)|\(o.fur)|\(o.eyes)|\(o.variant)|\(o.marks)|\(o.marker)|\(o.marker_size)"
        if let hit = cache[full] { return hit }
        if cache.count > 900 { cache.removeAll() }
        let image = make()
        cache[full] = image
        return image
    }

    private static func portrait(_ options: PetOptions, _ points: CGFloat, yaw: Double, circle: Bool) -> NSImage {
        var o = options
        let side = Int(points * 2), pet = Pixels.image(pet_portrait(&o, Int32(side), yaw, circle ? 0 : 1)!.pointee)
        guard circle else { return NSImage(cgImage: pet, size: NSSize(width: points, height: points)) }
        let g = Pixels.context(side, side), box = CGRect(x: 0, y: 0, width: side, height: side), tint = Int(pet_tint(&o))
        let light = (0.299 * Double(tint >> 16 & 255) + 0.587 * Double(tint >> 8 & 255) + 0.114 * Double(tint & 255)) / 255
        g.addEllipse(in: box.insetBy(dx: 1, dy: 1)); g.clip()
        g.setFillColor(NSColor(rgb: light > 0.88 ? 0xF4E8D6 : tint).cgColor); g.fill(box)
        g.draw(pet, in: box)
        g.resetClip()
        g.setStrokeColor(NSColor(rgb: 0x28201C, alpha: 0.25).cgColor); g.setLineWidth(max(1, CGFloat(side) * 0.04))
        g.strokeEllipse(in: box.insetBy(dx: 1, dy: 1))
        return NSImage(cgImage: g.makeImage()!, size: NSSize(width: points, height: points))
    }
}
