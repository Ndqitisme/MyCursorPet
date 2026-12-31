import AppKit
import SwiftUI

// Choosing a part of the frozen screen and drawing on it. Also the colour picker and the pixel ruler, which look at the same frozen picture.
enum Snip {
    enum Mode { case picture, text, gif, color, ruler }
    private(set) static var views: [SnipView] = []
    private static var opening = false, earlier: NSRunningApplication?
    static var isOpen: Bool { !views.isEmpty }

    static func begin(_ mode: Mode) {
        if isOpen { return close() }
        guard !opening, Permission.screen.request() else { return }
        opening = true
        let keep = Settings.shared.captureWithPet && (mode == .picture || mode == .gif)
        let scales = NSScreen.screens.map { ($0, $0.globalFrame, Double($0.backingScaleFactor)) }
        let boxes = WindowBox.all()
        Task { @MainActor in
            defer { opening = false }
            let ids = keep ? Pet.shared.overlayNumbers : []
            if keep { Pet.shared.exposed += 1; try? await Task.sleep(nanoseconds: 60_000_000) }
            defer { if keep { Pet.shared.exposed -= 1 } }
            var made: [SnipView] = []
            for (screen, frame, scale) in scales {
                guard let picture = await Shot.take(frame, scale: scale, keeping: ids, fresh: true) else { continue }
                made.append(SnipView(screen: screen.frame, picture: picture, scale: CGFloat(scale), mode: mode, windows: boxes))
            }
            guard !made.isEmpty else { Pet.shared.say(Core.snip("SaveErrorMsg")); return }
            earlier = NSWorkspace.shared.frontmostApplication
            views = made
            NSApp.activate(ignoringOtherApps: true)
            for v in made { v.panel.orderFrontRegardless() }
            (made.first { $0.panel.frame.contains(NSEvent.mouseLocation) } ?? made[0]).panel.makeKeyAndOrderFront(nil)
        }
    }

    static func close() {
        for v in views { v.panel.orderOut(nil); v.panel.close() }
        views = []
        // Give the keyboard back to the app that had it.
        if let earlier, earlier != .current, StudioWindow.shared.visibleWindows.isEmpty { earlier.activate() }
        earlier = nil
    }
}

// The frames of the windows on screen, front to back, in AppKit coordinates.
struct WindowBox {
    let frame: CGRect
    static func all() -> [WindowBox] {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return [] }
        let own = ProcessInfo.processInfo.processIdentifier, top = NSScreen.screens[0].frame.maxY
        return list.compactMap { w in
            guard let pid = w[kCGWindowOwnerPID as String] as? pid_t, pid != own, w[kCGWindowLayer as String] as? Int == 0, w[kCGWindowAlpha as String] as? Double ?? 1 > 0.05,
                  let d = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: d), r.width > 40, r.height > 40 else { return nil }
            return WindowBox(frame: CGRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height))
        }
    }
}

final class KeyPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }

    static func over(_ frame: CGRect, _ view: NSView, level: NSWindow.Level = NSWindow.Level(rawValue: NSWindow.Level.screenSaver.rawValue + 1)) -> KeyPanel {
        let p = KeyPanel(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.level = level
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = false; p.hidesOnDeactivate = false; p.isReleasedWhenClosed = false
        p.acceptsMouseMovedEvents = true
        p.contentView = view
        p.setFrame(frame, display: false)
        return p
    }
}

final class SnipModel: ObservableObject {
    @Published var tool: MarkKind?
    @Published var color = Mark.colors[0]
    @Published var size = 1
    @Published var canUndo = false
    @Published var canRedo = false
}

final class SnipView: NSView {
    private(set) var panel: KeyPanel!
    let picture: CGImage, scale: CGFloat, mode: Snip.Mode, windows: [CGRect]
    let model = SnipModel()
    private struct Moment { var selection: CGRect?, marks: [Mark] }
    private var selection: CGRect?, marks: [Mark] = [], past: [Moment] = [], future: [Moment] = []
    private var draft: Mark?, typing: InlineText?, bar: NSView?, hover = CGPoint(x: -1, y: -1), under = 0
    private enum Drag { case new(CGPoint), move(CGPoint, CGRect), size(Int, CGRect), mark, ruler(CGPoint) }
    private var drag: Drag?, before: Moment?
    private var measured: CGRect?, pixels: PixelReader

    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    init(screen f: CGRect, picture: CGImage, scale: CGFloat, mode: Snip.Mode, windows: [WindowBox]) {
        self.picture = picture; self.scale = scale; self.mode = mode
        self.windows = windows.map { CGRect(x: $0.frame.minX - f.minX, y: f.maxY - $0.frame.maxY, width: $0.frame.width, height: $0.frame.height).intersection(CGRect(origin: .zero, size: f.size)) }.filter { !$0.isNull && $0.width > 20 && $0.height > 20 }
        pixels = PixelReader(picture)
        super.init(frame: CGRect(origin: .zero, size: f.size))
        panel = KeyPanel.over(f, self)
        let mouse = NSEvent.mouseLocation
        if f.contains(mouse) { hover = CGPoint(x: mouse.x - f.minX, y: f.maxY - mouse.y) }
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways, .inVisibleRect, .cursorUpdate], owner: self))
    }
    required init?(coder: NSCoder) { fatalError() }

    // For the picture gallery.
    func pose() {
        hover = CGPoint(x: 420, y: 260)
        guard mode == .picture else { return }
        selection = CGRect(x: 180, y: 90, width: 760, height: 380)
        let at = [(CGPoint(x: 210, y: 120), CGPoint(x: 330, y: 190)), (CGPoint(x: 350, y: 120), CGPoint(x: 470, y: 190)), (CGPoint(x: 490, y: 120), CGPoint(x: 610, y: 190)), (CGPoint(x: 630, y: 120), CGPoint(x: 750, y: 190)),
                  (CGPoint(x: 770, y: 180), CGPoint(x: 900, y: 120)), (CGPoint(x: 210, y: 290), CGPoint(x: 330, y: 220)), (CGPoint(x: 350, y: 220), CGPoint(x: 470, y: 290)), (CGPoint(x: 490, y: 250), CGPoint(x: 610, y: 250)),
                  (CGPoint(x: 630, y: 250), CGPoint(x: 750, y: 250)), (CGPoint(x: 770, y: 220), CGPoint(x: 900, y: 290)), (CGPoint(x: 210, y: 320), CGPoint(x: 330, y: 390)), (CGPoint(x: 350, y: 320), CGPoint(x: 470, y: 390)),
                  (CGPoint(x: 540, y: 350), CGPoint(x: 540, y: 350)), (CGPoint(x: 600, y: 330), CGPoint(x: 600, y: 330)), (CGPoint(x: 760, y: 330), CGPoint(x: 760, y: 330))]
        for (k, p) in zip(MarkKind.allCases, at) { marks.append(Mark(kind: k, color: Mark.colors[k.rawValue % 6], size: 1, points: [p.0, p.1], text: "Chữ Aa", number: 1)) }
        model.tool = .pen
        past = [Moment(selection: nil, marks: [])]
        placeBar(); sync()
    }

    override func cursorUpdate(with event: NSEvent) { NSCursor.crosshair.set() }

    // MARK: Drawing

    override func draw(_ dirty: NSRect) {
        guard let g = NSGraphicsContext.current?.cgContext else { return }
        g.interpolationQuality = .none
        Mark.upright(picture, bounds, g)
        let hole = selection ?? (drag == nil ? snapped : nil)
        if mode != .color && mode != .ruler {
            g.setFillColor(CGColor(gray: 0, alpha: 0.45))
            if let hole { g.addRect(bounds); g.addRect(hole); g.fillPath(using: .evenOdd) } else { g.fill(bounds) }
        }
        if let selection {
            g.saveGState(); g.clip(to: selection)
            for m in marks + (draft.map { [$0] } ?? []) { m.draw(in: g, source: picture, frame: bounds) }
            g.restoreGState()
        }
        let accent = NSColor(rgb: [0xEA7E36, 0xC23A54, 0xE5B437][Settings.shared.theme])
        if let hole, mode != .color, mode != .ruler {
            g.setStrokeColor(accent.cgColor); g.setLineWidth(selection == nil ? 2.5 : 1.5); g.stroke(hole)
            if selection != nil && model.tool == nil {
                for p in handles(hole) { g.setFillColor(.white); g.fillEllipse(in: CGRect(x: p.x - 4, y: p.y - 4, width: 8, height: 8)); g.strokeEllipse(in: CGRect(x: p.x - 4, y: p.y - 4, width: 8, height: 8)) }
            }
            label("\(Int((hole.width * scale).rounded())) × \(Int((hole.height * scale).rounded())) px", at: CGPoint(x: hole.minX, y: hole.minY > 30 ? hole.minY - 28 : hole.minY + 6), g)
        }
        if mode == .ruler { drawRuler(g, accent) }
        if selection == nil && drag == nil || mode == .color { drawLoupe(g, accent) }
    }

    func label(_ s: String, at p: CGPoint, _ g: CGContext) {
        let font = NSFont.monospacedDigitSystemFont(ofSize: 12, weight: .semibold), size = Mark.measure(s, font)
        var r = CGRect(x: p.x, y: p.y, width: size.width + 16, height: size.height + 8)
        r.origin.x = min(max(4, r.minX), bounds.maxX - r.width - 4); r.origin.y = min(max(4, r.minY), bounds.maxY - r.height - 4)
        g.setFillColor(CGColor(gray: 0.08, alpha: 0.86))
        g.addPath(CGPath(roundedRect: r, cornerWidth: 7, cornerHeight: 7, transform: nil)); g.fillPath()
        Mark.write(s, at: CGPoint(x: r.minX + 8, y: r.minY + 4), font: font, .white, g)
    }

    // A magnified view of the pixels at the pointer with their colour.
    private func drawLoupe(_ g: CGContext, _ accent: NSColor) {
        guard bounds.contains(hover), panel.isKeyWindow || mode == .color else { return }
        let side: CGFloat = 132, zoom: CGFloat = mode == .color ? 8 : 6, n = Int(side / zoom) | 1, cell = side / CGFloat(n)
        var r = CGRect(x: hover.x + 22, y: hover.y + 22, width: side, height: side)
        if r.maxX > bounds.maxX - 6 { r.origin.x = hover.x - 22 - side }
        if r.maxY > bounds.maxY - 84 { r.origin.y = hover.y - 22 - side - 60 }
        let px = Int(hover.x * scale), py = Int(hover.y * scale)
        g.saveGState()
        g.addPath(CGPath(roundedRect: r, cornerWidth: 12, cornerHeight: 12, transform: nil)); g.clip()
        for y in 0..<n { for x in 0..<n {
            g.setFillColor(NSColor(rgb: pixels[px + x - n / 2, py + y - n / 2]).cgColor)
            g.fill(CGRect(x: r.minX + CGFloat(x) * cell, y: r.minY + CGFloat(y) * cell, width: cell + 0.5, height: cell + 0.5))
        } }
        g.restoreGState()
        g.setStrokeColor(accent.cgColor); g.setLineWidth(2)
        g.addPath(CGPath(roundedRect: r, cornerWidth: 12, cornerHeight: 12, transform: nil)); g.strokePath()
        let middle = CGRect(x: r.midX - cell / 2, y: r.midY - cell / 2, width: cell, height: cell)
        g.setStrokeColor(.white); g.setLineWidth(1.5); g.stroke(middle)
        let c = pixels[px, py]
        label(mode == .color ? ColorText.all(c).prefix(2).joined(separator: "  ") : ColorText.hex(c) + "   C", at: CGPoint(x: r.minX, y: r.maxY + 6), g)
        if mode == .color {
            g.setFillColor(NSColor(rgb: c).cgColor); g.fill(CGRect(x: r.minX + 6, y: r.minY + 6, width: 22, height: 22))
            g.setStrokeColor(.white); g.setLineWidth(1); g.stroke(CGRect(x: r.minX + 6, y: r.minY + 6, width: 22, height: 22))
        }
    }

    private func drawRuler(_ g: CGContext, _ accent: NSColor) {
        g.setStrokeColor(accent.cgColor); g.setLineWidth(1)
        if let m = measured {
            g.setFillColor(accent.withAlphaComponent(0.18).cgColor); g.fill(m); g.stroke(m)
            label("\(Int((m.width * scale).rounded())) × \(Int((m.height * scale).rounded())) px   C", at: CGPoint(x: m.midX - 50, y: m.maxY + 8), g)
        } else if bounds.contains(hover) {
            // How far it is to the next edge in each direction.
            let s = pixels.span(Int(hover.x * scale), Int(hover.y * scale))
            let l = CGFloat(s.left) / scale, r = CGFloat(s.right) / scale, t = CGFloat(s.top) / scale, b = CGFloat(s.bottom) / scale
            g.addLines(between: [CGPoint(x: l, y: hover.y), CGPoint(x: r, y: hover.y)]); g.addLines(between: [CGPoint(x: hover.x, y: t), CGPoint(x: hover.x, y: b)]); g.strokePath()
            for (a, d) in [(CGPoint(x: l, y: hover.y), CGPoint(x: 0, y: 5)), (CGPoint(x: r, y: hover.y), CGPoint(x: 0, y: 5)), (CGPoint(x: hover.x, y: t), CGPoint(x: 5, y: 0)), (CGPoint(x: hover.x, y: b), CGPoint(x: 5, y: 0))] {
                g.addLines(between: [CGPoint(x: a.x - d.x, y: a.y - d.y), CGPoint(x: a.x + d.x, y: a.y + d.y)])
            }
            g.strokePath()
            label("↔ \(s.right - s.left)   ↕ \(s.bottom - s.top) px", at: CGPoint(x: hover.x + 14, y: hover.y + 14), g)
        }
    }

    // MARK: Choosing

    // The window under the pointer; the wheel steps through the ones behind it, and the whole screen comes last.
    private var snapped: CGRect? {
        guard mode != .color, mode != .ruler, bounds.contains(hover) else { return nil }
        let hit = windows.filter { $0.contains(hover) } + [bounds]
        return hit[min(under, hit.count - 1)]
    }
    private func handles(_ r: CGRect) -> [CGPoint] {
        [CGPoint(x: r.minX, y: r.minY), CGPoint(x: r.midX, y: r.minY), CGPoint(x: r.maxX, y: r.minY), CGPoint(x: r.maxX, y: r.midY),
         CGPoint(x: r.maxX, y: r.maxY), CGPoint(x: r.midX, y: r.maxY), CGPoint(x: r.minX, y: r.maxY), CGPoint(x: r.minX, y: r.midY)]
    }
    private func remember() { past.append(Moment(selection: selection, marks: marks)); future = []; sync() }
    private func sync() { model.canUndo = !past.isEmpty; model.canRedo = !future.isEmpty; needsDisplay = true }
    private func undo() { guard let m = past.popLast() else { return }; future.append(Moment(selection: selection, marks: marks)); restore(m) }
    private func redo() { guard let m = future.popLast() else { return }; past.append(Moment(selection: selection, marks: marks)); restore(m) }
    private func restore(_ m: Moment) { selection = m.selection; marks = m.marks; sync(); placeBar() }

    override func mouseMoved(with e: NSEvent) {
        if !panel.isKeyWindow && selection == nil && !Snip.views.contains(where: { $0.selection != nil }) { panel.makeKey() }
        hover = convert(e.locationInWindow, from: nil)
        (model.tool != nil || selection == nil ? NSCursor.crosshair : selection!.contains(hover) ? .openHand : .crosshair).set()
        needsDisplay = true
    }
    override func mouseExited(with e: NSEvent) { hover = CGPoint(x: -1, y: -1); needsDisplay = true }
    override func scrollWheel(with e: NSEvent) {
        guard selection == nil, abs(e.scrollingDeltaY) > 0.5 else { return }
        let count = windows.filter { $0.contains(hover) }.count
        under = min(max(0, under + (e.scrollingDeltaY < 0 ? 1 : -1)), count)
        needsDisplay = true
    }

    override func mouseDown(with e: NSEvent) {
        let p = convert(e.locationInWindow, from: nil)
        typing?.end()
        hover = p
        if mode == .color { pickColor(); return }
        if mode == .ruler { drag = .ruler(p); measured = nil; return }
        for v in Snip.views where v !== self && v.selection != nil { v.selection = nil; v.marks = []; v.placeBar(); v.needsDisplay = true }
        guard let r = selection else { drag = .new(p); return }
        if e.clickCount == 2, r.contains(p), model.tool == nil { return confirm() }
        if let tool = model.tool, r.contains(p) {
            if tool.isText { return beginText(tool, p) }
            before = Moment(selection: selection, marks: marks)
            var m = Mark(kind: tool, color: model.color, size: model.size, points: [p, p])
            if tool == .step { m.number = (marks.filter { $0.kind == .step }.map(\.number).max() ?? 0) + 1; m.points = [p] }
            draft = m; drag = .mark; needsDisplay = true
            return
        }
        before = Moment(selection: selection, marks: marks)
        if let i = handles(r).firstIndex(where: { hypot($0.x - p.x, $0.y - p.y) < 9 }) { drag = .size(i, r) }
        else if r.contains(p) { drag = .move(p, r); NSCursor.closedHand.set() }
        else { selection = nil; marks = []; drag = .new(p); placeBar() }
    }

    override func mouseDragged(with e: NSEvent) {
        var p = convert(e.locationInWindow, from: nil)
        p.x = min(max(0, p.x), bounds.width); p.y = min(max(0, p.y), bounds.height)
        hover = p
        switch drag {
        case .new(let a): if hypot(p.x - a.x, p.y - a.y) > 4 || selection != nil { selection = square(a, p, e) }
        case .ruler(let a): measured = square(a, p, e)
        case .move(let a, let r):
            selection = CGRect(x: min(max(0, r.minX + p.x - a.x), bounds.width - r.width), y: min(max(0, r.minY + p.y - a.y), bounds.height - r.height), width: r.width, height: r.height)
        case .size(let i, let r):
            let left = [0, 6, 7].contains(i) ? p.x : r.minX, right = [2, 3, 4].contains(i) ? p.x : r.maxX, top = [0, 1, 2].contains(i) ? p.y : r.minY, bottom = [4, 5, 6].contains(i) ? p.y : r.maxY
            selection = CGRect(x: min(left, right), y: min(top, bottom), width: max(1, abs(right - left)), height: max(1, abs(bottom - top)))
        case .mark:
            guard var m = draft else { return }
            if m.kind.isFreehand { m.points.append(p) }
            else if m.kind == .step { m.points = [p] }
            else { m.points[1] = constrained(m.points[0], p, m.kind, e) }
            draft = m
        case nil: break
        }
        placeBar(hidden: true)
        needsDisplay = true
    }

    override func mouseUp(with e: NSEvent) {
        defer { drag = nil; draft = nil; before = nil; placeBar(); sync() }
        switch drag {
        case .new:
            if selection == nil { selection = snapped }
            if let r = selection { selection = CGRect(x: (r.minX * scale).rounded() / scale, y: (r.minY * scale).rounded() / scale, width: max(1, (r.width * scale).rounded()) / scale, height: max(1, (r.height * scale).rounded()) / scale) }
            past = []; future = []
            if mode == .text { recognize(translate: false) }
            if mode == .gif { gif() }
        case .mark:
            guard let m = draft, let b = before else { return }
            if m.kind == .step || m.kind.isFreehand || m.box.width + m.box.height > 5 { past.append(b); future = []; marks.append(m) }
        case .move, .size: if let b = before, b.selection != selection { past.append(b); future = [] }
        default: break
        }
    }
    override func rightMouseDown(with e: NSEvent) { if selection != nil { typing?.end(); selection = nil; marks = []; past = []; future = []; placeBar(); sync() } else { Snip.close() } }

    private func square(_ a: CGPoint, _ b: CGPoint, _ e: NSEvent) -> CGRect {
        var w = b.x - a.x, h = b.y - a.y
        if e.modifierFlags.contains(.shift) { let s = min(abs(w), abs(h)); w = w < 0 ? -s : s; h = h < 0 ? -s : s }
        return CGRect(x: min(a.x, a.x + w), y: min(a.y, a.y + h), width: abs(w), height: abs(h))
    }
    // Shift: squares, circles, and lines at multiples of 45 degrees.
    private func constrained(_ a: CGPoint, _ b: CGPoint, _ kind: MarkKind, _ e: NSEvent) -> CGPoint {
        guard e.modifierFlags.contains(.shift) else { return b }
        if [.line, .arrow, .curve].contains(kind) {
            let angle = (atan2(b.y - a.y, b.x - a.x) / (.pi / 4)).rounded() * .pi / 4, d = hypot(b.x - a.x, b.y - a.y)
            return CGPoint(x: a.x + cos(angle) * d, y: a.y + sin(angle) * d)
        }
        let s = min(abs(b.x - a.x), abs(b.y - a.y))
        return CGPoint(x: a.x + (b.x < a.x ? -s : s), y: a.y + (b.y < a.y ? -s : s))
    }

    private func beginText(_ kind: MarkKind, _ p: CGPoint) {
        let color = model.color, size = model.size
        typing = InlineText.begin(in: self, at: p, font: .systemFont(ofSize: Mark.fonts[size], weight: .semibold), color: NSColor(rgb: color)) { [unowned self] s in
            typing = nil
            guard !s.isEmpty else { return }
            remember()
            marks.append(Mark(kind: kind, color: color, size: size, points: [p], text: s))
            sync()
        }
    }

    // MARK: Keys

    override func keyDown(with e: NSEvent) {
        let command = e.modifierFlags.contains(.command), shift = e.modifierFlags.contains(.shift), key = e.charactersIgnoringModifiers?.lowercased() ?? ""
        if e.keyCode == 53 { if model.tool != nil { model.tool = nil; needsDisplay = true } else { Snip.close() }; return }
        if mode == .ruler { if key == "c", let m = measured { Clip.copy("\(Int((m.width * scale).rounded())) × \(Int((m.height * scale).rounded()))"); Snip.close(); Pet.shared.say(Core.snip("CopiedToast"), 2.5) }; return }
        if mode == .color { if key == "c" || e.keyCode == 36 { pickColor() } else { nudgePointer(e) }; return }
        if selection == nil {
            if key == "c" { let c = pixels[Int(hover.x * scale), Int(hover.y * scale)]; Clip.copy(ColorText.hex(c)); RecentColors.add(c); Snip.close(); Pet.shared.say(Core.snip("CopiedToast"), 2.5) } else { nudgePointer(e) }
            return
        }
        switch (e.keyCode, command, key) {
        case (36, _, _), (76, _, _), (_, true, "c"): confirm()
        case (_, true, "s"): save()
        case (_, true, "z"): shift ? redo() : undo()
        case (_, true, "y"): redo()
        case (123...126, _, _):
            guard var r = selection else { return }
            remember()
            let step = (shift ? 10 : 1) / scale, dx = e.keyCode == 123 ? -step : e.keyCode == 124 ? step : 0, dy = e.keyCode == 126 ? -step : e.keyCode == 125 ? step : 0
            if e.modifierFlags.contains(.option) { r.size.width = max(1, r.width + dx); r.size.height = max(1, r.height + dy) } else { r = r.offsetBy(dx: dx, dy: dy) }
            selection = r.intersection(bounds)
            placeBar(); sync()
        default: super.keyDown(with: e)
        }
    }
    private func nudgePointer(_ e: NSEvent) {
        let move: [UInt16: (CGFloat, CGFloat)] = [123: (-1, 0), 124: (1, 0), 125: (0, 1), 126: (0, -1)]
        guard let (x, y) = move[e.keyCode] else { return }
        let step = (e.modifierFlags.contains(.shift) ? 10 : 1) / scale
        hover = CGPoint(x: min(max(0, hover.x + x * step), bounds.width - 1), y: min(max(0, hover.y + y * step), bounds.height - 1))
        let g = panel.screen?.globalFrame ?? .zero
        CGWarpMouseCursorPosition(CGPoint(x: g.minX + hover.x, y: g.minY + hover.y))
        needsDisplay = true
    }

    // MARK: Results

    private func pickColor() {
        let c = pixels[Int(hover.x * scale), Int(hover.y * scale)]
        Clip.copy(ColorText.hex(c))
        RecentColors.add(c)
        Snip.close()
        ColorPanel.shared.show(c)
    }

    // The chosen part with everything drawn on it.
    func result() -> CGImage? {
        typing?.end()
        guard let r = selection else { return nil }
        let px = CGRect(x: (r.minX * scale).rounded(), y: (r.minY * scale).rounded(), width: max(1, (r.width * scale).rounded()), height: max(1, (r.height * scale).rounded()))
        guard let part = picture.cropping(to: px) else { return nil }
        if marks.isEmpty { return part }
        let g = Pixels.context(part.width, part.height)
        g.draw(part, in: CGRect(x: 0, y: 0, width: part.width, height: part.height))
        g.translateBy(x: 0, y: CGFloat(part.height)); g.scaleBy(x: scale, y: -scale); g.translateBy(x: -px.minX / scale, y: -px.minY / scale)
        for m in marks { m.draw(in: g, source: picture, frame: bounds) }
        return g.makeImage()
    }

    // The selection in AppKit's global coordinates.
    private var onScreen: CGRect { let r = selection ?? .zero, f = panel.frame; return CGRect(x: f.minX + r.minX, y: f.maxY - r.maxY, width: r.width, height: r.height) }

    private func finish(_ message: String? = nil, _ use: (CGImage) -> Void) {
        guard let image = result() else { return }
        Snip.close()
        use(image)
        if let message { Pet.shared.say(message, 3) }
    }
    func confirm() { finish(Core.snip("CopiedToast")) { Clip.copy($0); CaptureStore.keep($0) } }
    func save() { finish { CaptureStore.keep($0); CaptureStore.saveAs(Pixels.png($0), .png, "png") } }
    func pin() { let at = onScreen; finish(Core.snip("PinnedToast")) { CaptureStore.keep($0); Pins.pin($0, at: at) } }
    func share() { finish { CaptureStore.keep($0); ShareWindow.show(Pixels.png($0), "png") } }
    func recognize(translate: Bool) {
        let at = onScreen
        finish { TextWindow.show($0, near: at, translate: translate) }
    }
    func gif() { let at = onScreen; Snip.close(); GifRecorder.begin(at) }
    func scroll() { let at = onScreen; Snip.close(); ScrollCapture.begin(at) }

    // MARK: The toolbar

    private func placeBar(hidden: Bool = false) {
        guard mode == .picture, let r = selection else { bar?.removeFromSuperview(); bar = nil; model.tool = nil; return }
        if bar == nil {
            let b = NSHostingView(rootView: Themed { [unowned self] in SnipBar(model: model, view: self) })
            addSubview(b); bar = b
        }
        guard let bar else { return }
        bar.isHidden = hidden
        let size = bar.fittingSize
        var o = CGPoint(x: r.maxX - size.width, y: r.maxY + 10)
        if o.y + size.height > bounds.maxY - 8 { o.y = r.minY - size.height - 10 }
        if o.y < 8 { o.y = r.maxY - size.height - 10 }
        bar.frame = CGRect(origin: CGPoint(x: min(max(8, o.x), bounds.maxX - size.width - 8), y: max(8, o.y)), size: size)
    }
    func toolChanged() { typing?.end(); needsDisplay = true; DispatchQueue.main.async { self.placeBar() } }
    func act(_ action: String) {
        switch action {
        case "Undo": undo()
        case "Redo": redo()
        case "Ocr": recognize(translate: false)
        case "Translate": recognize(translate: true)
        case "Scroll": scroll()
        case "Gif": gif()
        case "Save": save()
        case "Pin": pin()
        case "Qr": share()
        case "Cancel": Snip.close()
        default: confirm()
        }
    }
}

struct SnipBar: View {
    @ObservedObject var model: SnipModel
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin
    unowned let view: SnipView
    @State private var last: [MarkKind] = MarkKind.groups.map { $0[0] }

    func button(_ symbol: String, _ tip: String, on: Bool = false, enabled: Bool = true, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: 14, weight: .medium)).frame(width: 30, height: 30)
                .foregroundStyle(on ? skin.onAccent : skin.ink).background(RoundedRectangle(cornerRadius: 8).fill(on ? skin.accent : .clear)).contentShape(Rectangle())
        }.buttonStyle(.plain).disabled(!enabled).opacity(enabled ? 1 : 0.35).help(tip).accessibilityLabel(tip)
    }
    var body: some View {
        VStack(alignment: .trailing, spacing: 6) {
            HStack(spacing: 2) {
                ForEach(MarkKind.groups.indices, id: \.self) { i in
                    let group = MarkKind.groups[i], on = model.tool.map(group.contains) ?? false
                    button((on ? model.tool! : last[i]).symbol, Core.snip(["TipGroupShape", "TipGroupArrow", "TipGroupPen", "TipGroupPrivacy", "TipGroupStep", "TipGroupText"][i]), on: on) {
                        model.tool = on ? nil : last[i]; view.toolChanged()
                    }
                }
                Divider().frame(height: 20)
                button("text.viewfinder", Core.snip("TipActionOcr")) { view.act("Ocr") }
                button("character.bubble", Core.snip("TipActionTranslate")) { view.act("Translate") }
                button("arrow.up.and.down.text.horizontal", Core.snip("TipActionScroll")) { view.act("Scroll") }
                button("record.circle", Core.snip("TipActionGif")) { view.act("Gif") }
                Divider().frame(height: 20)
                button("arrow.uturn.backward", Core.snip("TipActionUndo"), enabled: model.canUndo) { view.act("Undo") }
                button("arrow.uturn.forward", Core.snip("TipActionRedo"), enabled: model.canRedo) { view.act("Redo") }
                button("square.and.arrow.down", Core.snip("TipActionSave")) { view.act("Save") }
                button("pin", Core.snip("TipActionPin")) { view.act("Pin") }
                button("qrcode", Core.snip("TipActionQr")) { view.act("Qr") }
                button("xmark", Core.snip("TipActionCancel")) { view.act("Cancel") }
                button("checkmark", Core.snip("TipActionConfirm"), on: true) { view.act("Confirm") }
            }.padding(5).background(plate)
            if let tool = model.tool, let i = MarkKind.groups.firstIndex(where: { $0.contains(tool) }) {
                HStack(spacing: 2) {
                    if MarkKind.groups[i].count > 1 {
                        ForEach(MarkKind.groups[i], id: \.self) { k in button(k.symbol, Core.snip(k.tip), on: tool == k) { model.tool = k; last[i] = k; view.toolChanged() } }
                        Divider().frame(height: 20)
                    }
                    ForEach(0..<3) { n in
                        Button { model.size = n } label: {
                            Circle().fill(model.size == n ? skin.accent : skin.muted).frame(width: [6, 10, 15][n], height: [6, 10, 15][n]).frame(width: 24, height: 28).contentShape(Rectangle())
                        }.buttonStyle(.plain).help(Core.snip(["TipSizeSmall", "TipSizeMedium", "TipSizeLarge"][n])).accessibilityLabel(Core.snip(["TipSizeSmall", "TipSizeMedium", "TipSizeLarge"][n]))
                    }
                    if i != 3 {
                        Divider().frame(height: 20)
                        ForEach(Mark.colors, id: \.self) { c in
                            Circle().fill(Color(rgb: c)).frame(width: 18, height: 18).overlay(Circle().strokeBorder(model.color == c ? skin.ink : skin.border, lineWidth: model.color == c ? 2.5 : 1))
                                .frame(width: 23, height: 28).contentShape(Rectangle()).onTapGesture { model.color = c }
                                .accessibilityElement().accessibilityLabel(String(format: "#%06X", c)).accessibilityAddTraits(.isButton)
                        }
                    }
                }.padding(5).background(plate)
            }
        }.fixedSize()
    }
    var plate: some View { RoundedRectangle(cornerRadius: 12).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(skin.border)).shadow(color: .black.opacity(0.25), radius: 8, y: 3) }
}

// Quick access to single pixels of a picture.
final class PixelReader {
    let width: Int, height: Int, picture: CGImage
    private let g: CGContext, data: UnsafeMutablePointer<UInt32>, stride: Int
    init(_ image: CGImage) {
        width = image.width; height = image.height; picture = image
        g = Pixels.context(width, height)
        g.setBlendMode(.copy)
        g.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        data = g.data!.assumingMemoryBound(to: UInt32.self)
        stride = g.bytesPerRow / 4
    }
    subscript(x: Int, y: Int) -> Int { Int(data[min(max(0, y), height - 1) * stride + min(max(0, x), width - 1)] & 0xFFFFFF) }

    // The nearest edges around a pixel: where the colour changes by more than the threshold of the Windows ruler.
    func span(_ x: Int, _ y: Int) -> (left: Int, right: Int, top: Int, bottom: Int) {
        let x = min(max(0, x), width - 1), y = min(max(0, y), height - 1), home = self[x, y]
        func same(_ c: Int) -> Bool { max(abs((c >> 16 & 255) - (home >> 16 & 255)), abs((c >> 8 & 255) - (home >> 8 & 255)), abs((c & 255) - (home & 255))) <= 28 }
        var l = x, r = x, t = y, b = y
        while l > 0, same(self[l - 1, y]) { l -= 1 }
        while r < width - 1, same(self[r + 1, y]) { r += 1 }
        while t > 0, same(self[x, t - 1]) { t -= 1 }
        while b < height - 1, same(self[x, b + 1]) { b += 1 }
        return (l, r + 1, t, b + 1)
    }
}

enum ColorText {
    static func hex(_ c: Int) -> String { String(format: "#%06X", c) }
    static func all(_ c: Int) -> [String] {
        let r = Double(c >> 16 & 255) / 255, g = Double(c >> 8 & 255) / 255, b = Double(c & 255) / 255
        let high = max(r, g, b), low = min(r, g, b), d = high - low, l = (high + low) / 2
        var h = 0.0
        if d > 0 { h = high == r ? ((g - b) / d).truncatingRemainder(dividingBy: 6) : high == g ? (b - r) / d + 2 : (r - g) / d + 4 }
        h = (h * 60 + 360).truncatingRemainder(dividingBy: 360)
        let s = d == 0 ? 0 : d / (1 - abs(2 * l - 1))
        return [hex(c), "rgb(\(c >> 16 & 255), \(c >> 8 & 255), \(c & 255))", "hsl(\(Int(h.rounded())), \(Int((s * 100).rounded()))%, \(Int((l * 100).rounded()))%)"]
    }
}
