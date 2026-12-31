import AppKit
import SwiftUI

// Things for showing something to other people: drawing on the live screen, a spotlight, a magnifier, and the keys that are pressed.

// A listen-only tap for key presses. macOS gives it only with Input Monitoring, and not from password boxes.
final class KeyTap {
    private var port: CFMachPort?, source: CFRunLoopSource?
    private let heard: (CGEvent) -> Void

    init?(_ heard: @escaping (CGEvent) -> Void) {
        self.heard = heard
        port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .tailAppendEventTap, options: .listenOnly, eventsOfInterest: 1 << CGEventType.keyDown.rawValue, callback: { _, type, event, me in
            let tap = Unmanaged<KeyTap>.fromOpaque(me!).takeUnretainedValue()
            if type == .keyDown { tap.heard(event) } else if let port = tap.port { CGEvent.tapEnable(tap: port, enable: true) } // macOS switches a slow listener off
            return Unmanaged.passUnretained(event)
        }, userInfo: Unmanaged.passUnretained(self).toOpaque())
        guard let port else { return nil }
        source = CFMachPortCreateRunLoopSource(nil, port, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
    }
    deinit {
        guard let port else { return }
        CGEvent.tapEnable(tap: port, enable: false)
        CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes)
        CFMachPortInvalidate(port)
    }
}

// MARK: Drawing on the live screen

final class Drawing: NSView {
    static let shared = Drawing()
    static let kinds: [(MarkKind, String)] = [(.pen, "p"), (.arrow, "a"), (.rect, "r"), (.ellipse, "e"), (.highlighter, "h")]
    let model = SnipModel()
    private var panel: KeyPanel?, marks: [Mark] = [], draft: Mark?
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    func toggle() {
        if panel != nil { return close() }
        let screen = NSScreen.underMouse
        setFrameSize(screen.frame.size)
        marks = []; model.tool = .pen; model.color = Mark.colors[0]; model.size = 1
        subviews.forEach { $0.removeFromSuperview() }
        let bar = NSHostingView(rootView: Themed { DrawingBar(model: self.model) })
        let size = bar.fittingSize
        bar.frame = CGRect(x: (bounds.width - size.width) / 2, y: screen.frame.maxY - screen.visibleFrame.maxY + 12, width: size.width, height: size.height)
        addSubview(bar)
        panel = KeyPanel.over(screen.frame, self)
        panel!.makeKeyAndOrderFront(nil)
        panel!.makeFirstResponder(self)
    }
    func close() { panel?.orderOut(nil); panel?.contentView = nil; panel = nil }
    func undo() { _ = marks.popLast(); needsDisplay = true }
    func clear() { marks = []; needsDisplay = true }

    override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }
    override func draw(_ dirty: NSRect) {
        guard let g = NSGraphicsContext.current?.cgContext else { return }
        g.setFillColor(CGColor(gray: 0, alpha: 0.01)); g.fill(bounds) // clear windows let clicks through
        for m in marks + (draft.map { [$0] } ?? []) {
            if m.kind == .highlighter { // no picture below to multiply with
                g.setStrokeColor(NSColor(rgb: m.color, alpha: 0.47).cgColor); g.setLineWidth(18); g.setLineCap(.round); g.setLineJoin(.round)
                g.addLines(between: m.points); g.strokePath()
            } else { m.draw(in: g, source: nil, frame: bounds) }
        }
    }
    override func mouseDown(with e: NSEvent) { let p = convert(e.locationInWindow, from: nil); draft = Mark(kind: model.tool ?? .pen, color: model.color, size: model.size, points: [p, p]) }
    override func mouseDragged(with e: NSEvent) {
        let p = convert(e.locationInWindow, from: nil)
        if draft?.kind.isFreehand == true { draft?.points.append(p) } else { draft?.points[1] = p }
        needsDisplay = true
    }
    override func mouseUp(with e: NSEvent) { if let d = draft, d.box.width + d.box.height > 3 || d.points.count > 3 { marks.append(d) }; draft = nil; needsDisplay = true }
    override func rightMouseDown(with e: NSEvent) { close() }
    override func scrollWheel(with e: NSEvent) { if e.phase == .began || e.phase == [] { model.size = min(2, max(0, model.size + (e.scrollingDeltaY > 0 ? 1 : -1))) } }
    override func keyDown(with e: NSEvent) {
        let k = e.charactersIgnoringModifiers?.lowercased() ?? ""
        if e.keyCode == 53 { close() }
        else if e.modifierFlags.contains(.command) { if k == "z" { undo() } }
        else if k == "c" { clear() }
        else if let tool = Self.kinds.first(where: { $0.1 == k }) { model.tool = tool.0 }
    }
}

struct DrawingBar: View {
    @ObservedObject var model: SnipModel
    @Environment(\.skin) var skin
    var body: some View {
        HStack(spacing: 5) {
            ForEach(Drawing.kinds, id: \.0) { k, key in Chip(label: "", symbol: k.symbol, on: model.tool == k) { model.tool = k }.frame(width: 36).help("\(Core.snip(k.tip)) (\(key.uppercased()))").accessibilityLabel(Core.snip(k.tip)) }
            Divider().frame(height: 22)
            ForEach([0xEE3E3E, 0xEA7E36, 0xF5C62A, 0x2EB26C, 0x3088F0, 0xFAFAFC], id: \.self) { c in
                Circle().fill(Color(rgb: c)).frame(width: 19, height: 19).overlay(Circle().strokeBorder(model.color == c ? skin.ink : skin.border, lineWidth: model.color == c ? 2.5 : 1)).onTapGesture { model.color = c }
            }
            Divider().frame(height: 22)
            ForEach(0..<3) { n in Circle().fill(model.size == n ? skin.accent : skin.muted).frame(width: [6, 10, 15][n], height: [6, 10, 15][n]).frame(width: 22, height: 26).contentShape(Rectangle()).onTapGesture { model.size = n } }
            Divider().frame(height: 22)
            Chip(label: "", symbol: "arrow.uturn.backward") { Drawing.shared.undo() }.frame(width: 36).help(Core.snip("TipActionUndo"))
            Chip(label: local("Xóa", "Clear"), symbol: "trash") { Drawing.shared.clear() }.fixedSize()
            Chip(label: "Esc", symbol: "xmark") { Drawing.shared.close() }.fixedSize()
        }.padding(7).fixedSize().background(RoundedRectangle(cornerRadius: 12).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(skin.accent, lineWidth: 1.5)))
    }
}

// MARK: Everything dark except around the pointer

final class Spotlight: ObservableObject {
    static let shared = Spotlight()
    @Published private(set) var on = false
    private var panels: [NSPanel] = [], timer: Timer?, radius: CGFloat = 145, shown = CGPoint(x: -1e6, y: 0)

    func toggle() {
        on.toggle()
        guard on else { timer?.invalidate(); panels.forEach { $0.close() }; panels = []; return }
        shown.x = -1e6
        panels = NSScreen.screens.map { s in
            let p = Overlay.makePanel(s.frame), v = NSView()
            v.wantsLayer = true
            let shade = CAShapeLayer()
            shade.fillRule = .evenOdd; shade.fillColor = CGColor(gray: 0, alpha: 165 / 255.0); shade.shadowColor = .black; shade.shadowRadius = 14; shade.shadowOpacity = 0.65; shade.shadowOffset = .zero
            v.layer!.addSublayer(shade)
            p.contentView = v
            p.orderFrontRegardless()
            return p
        }
        timer = Timer(timeInterval: 1 / 60, repeats: true) { [unowned self] _ in follow() }
        RunLoop.main.add(timer!, forMode: .common)
        follow()
    }
    func nextSize() { radius = radius < 150 ? 170 : radius < 230 ? 250 : radius < 310 ? 320 : 110; shown.x = -1e6 }

    private func follow() {
        let m = NSEvent.mouseLocation
        guard m != shown else { return }
        shown = m
        CATransaction.begin(); CATransaction.setDisableActions(true)
        for p in panels {
            let shade = p.contentView!.layer!.sublayers![0] as! CAShapeLayer, box = CGRect(origin: .zero, size: p.frame.size), path = CGMutablePath()
            path.addRect(box.insetBy(dx: -60, dy: -60))
            path.addEllipse(in: CGRect(x: m.x - p.frame.minX - radius, y: m.y - p.frame.minY - radius, width: radius * 2, height: radius * 2))
            shade.path = path
        }
        CATransaction.commit()
    }
}

// MARK: A lens that travels with the pointer

final class Magnifier: ObservableObject {
    static let shared = Magnifier(), side: CGFloat = 224
    @Published private(set) var on = false
    private var panel: NSPanel?, timer: Timer?, zoom: CGFloat = 2, busy = false

    func toggle() {
        if on { on = false; timer?.invalidate(); panel?.close(); panel = nil; return }
        guard Permission.screen.request() else { return }
        on = true
        let p = Overlay.makePanel(CGRect(x: 0, y: 0, width: Self.side, height: Self.side)), v = NSView(), l = CALayer()
        v.wantsLayer = true; v.layer = l
        l.cornerRadius = Self.side / 2; l.masksToBounds = true; l.borderWidth = 3; l.borderColor = NSColor(rgb: 0xEA7E36).cgColor
        l.backgroundColor = .white; l.contentsGravity = .resizeAspectFill; l.magnificationFilter = .nearest
        let mark = CAShapeLayer(), c = Self.side / 2, cross = CGMutablePath()
        cross.addLines(between: [CGPoint(x: c - 9, y: c), CGPoint(x: c + 9, y: c)]); cross.addLines(between: [CGPoint(x: c, y: c - 9), CGPoint(x: c, y: c + 9)])
        mark.path = cross; mark.strokeColor = NSColor(rgb: 0xEA7E36).cgColor; mark.lineWidth = 1.5
        l.addSublayer(mark)
        p.contentView = v; p.hasShadow = true
        panel = p
        timer = Timer(timeInterval: 1 / 30, repeats: true) { [unowned self] _ in follow() }
        RunLoop.main.add(timer!, forMode: .common)
    }
    func nextZoom() { zoom = zoom >= 6 ? 2 : zoom + 1; Pet.shared.say("\(Int(zoom))×", 1.2) }

    private func follow() {
        guard let panel else { return }
        let m = NSEvent.mouseLocation, screen = NSScreen.underMouse, side = Self.side
        var o = CGPoint(x: m.x + 34, y: m.y - side - 34)
        if o.x + side > screen.frame.maxX { o.x = m.x - side - 34 }
        if o.y < screen.frame.minY { o.y = m.y + 34 }
        panel.setFrameOrigin(o)
        guard !busy else { return }
        busy = true
        let part = side / zoom, scale = Double(screen.backingScaleFactor)
        var area = CGRect(x: m.x - part / 2, y: m.y - part / 2, width: part, height: part)
        // Near an edge the lens keeps looking at the screen instead of beyond it.
        area.origin.x = min(max(area.minX, screen.frame.minX), screen.frame.maxX - part); area.origin.y = min(max(area.minY, screen.frame.minY), screen.frame.maxY - part)
        Task { @MainActor in
            if let i = await Shot.take(area.flipped, scale: scale), on {
                CATransaction.begin(); CATransaction.setDisableActions(true)
                self.panel?.contentView?.layer?.contents = i
                CATransaction.commit()
                if self.panel?.isVisible == false { self.panel?.orderFrontRegardless() }
            }
            busy = false
        }
    }
}

// MARK: Clicks as ripples and shortcuts as a label. Plain typing is never shown.

final class KeyDisplay: ObservableObject {
    static let shared = KeyDisplay()
    @Published private(set) var on = false
    private var tap: KeyTap?, clicks: Any?, own: Any?, panels: [NSPanel] = [], label: NSPanel?, hide: DispatchWorkItem?

    func toggle() {
        on.toggle()
        if on {
            panels = NSScreen.screens.map { s in let p = Overlay.makePanel(s.frame), v = NSView(); v.wantsLayer = true; p.contentView = v; p.orderFrontRegardless(); return p }
            let kinds: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown, .otherMouseDown]
            clicks = NSEvent.addGlobalMonitorForEvents(matching: kinds) { [unowned self] e in ripple(e.type) }
            own = NSEvent.addLocalMonitorForEvents(matching: kinds) { [unowned self] e in ripple(e.type); return e }
            // The clicks work without it.
            if Permission.keyboard.request() { tap = KeyTap { [unowned self] e in pressed(e) } }
        } else {
            for m in [clicks, own] { if let m { NSEvent.removeMonitor(m) } }
            clicks = nil; own = nil; tap = nil
            panels.forEach { $0.close() }; panels = []
            label?.close(); label = nil
        }
    }

    private func ripple(_ type: NSEvent.EventType) {
        let m = NSEvent.mouseLocation
        guard let p = panels.first(where: { $0.frame.contains(m) }) else { return }
        let l = CAShapeLayer(), color = NSColor(rgb: type == .leftMouseDown ? 0xEA7E36 : type == .rightMouseDown ? 0x2EB2E0 : 0xF0C230)
        l.path = CGPath(ellipseIn: CGRect(x: -42, y: -42, width: 84, height: 84), transform: nil)
        l.position = CGPoint(x: m.x - p.frame.minX, y: m.y - p.frame.minY)
        l.strokeColor = color.cgColor; l.fillColor = color.withAlphaComponent(0.25).cgColor; l.lineWidth = 4; l.opacity = 0
        p.contentView!.layer!.addSublayer(l)
        let grow = CABasicAnimation(keyPath: "transform.scale"), fade = CABasicAnimation(keyPath: "opacity"), both = CAAnimationGroup()
        grow.fromValue = 0.19; grow.toValue = 1; fade.fromValue = 0.88; fade.toValue = 0
        both.animations = [grow, fade]; both.duration = 0.45; both.timingFunction = CAMediaTimingFunction(name: .easeOut)
        l.add(both, forKey: nil)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { l.removeFromSuperlayer() }
    }

    // Nil for anything that is just typing. Option alone makes characters, as AltGr does on a PC, so it counts as typing too.
    static func name(_ key: Int, _ flags: CGEventFlags) -> String? {
        let f = NSEvent.ModifierFlags(rawValue: UInt(flags.rawValue)).intersection([.control, .option, .shift, .command])
        guard f.contains(.command) || f.contains(.control) || key == 53 || Shortcut.functionKeys[key] != nil else { return nil }
        let symbols: [Int: String] = [36: "↩", 76: "⌅", 51: "⌫", 117: "⌦", 48: "⇥", 49: "␣", 53: "Esc"]
        let k = Shortcut(key: key, flags: f)
        return symbols[key].map { String(k.text.dropLast(Shortcut.name(key).count)) + $0 } ?? k.text
    }

    private func pressed(_ e: CGEvent) {
        guard let text = Self.name(Int(e.getIntegerValueField(.keyboardEventKeycode)), e.flags) else { return }
        let view = NSHostingView(rootView: Text(text).font(.system(size: 24, weight: .bold)).foregroundStyle(.white).padding(.horizontal, 20).padding(.vertical, 9).frame(minWidth: 92)
            .background(RoundedRectangle(cornerRadius: 12).fill(Color(rgb: 0x181A24).opacity(0.94)).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Color(rgb: 0xEA7E36), lineWidth: 1.8))).fixedSize())
        let size = view.fittingSize, free = NSScreen.underMouse.visibleFrame, p = label ?? Overlay.makePanel(.zero)
        p.contentView = view
        p.setFrame(CGRect(x: free.midX - size.width / 2, y: free.minY + 54, width: size.width, height: size.height), display: true)
        p.alphaValue = 1
        p.orderFrontRegardless()
        label = p
        hide?.cancel()
        let end = DispatchWorkItem { NSAnimationContext.runAnimationGroup { $0.duration = 0.25; p.animator().alphaValue = 0 } }
        hide = end
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.1, execute: end)
    }
}
