import AppKit
import CoreText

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
    var status: NSStatusItem!
    var overlays: [Overlay] = [], desktop = CGRect.zero, density = 2.0
    var sounds: [String: NSSound] = [:]
    var activity: NSObjectProtocol?
    var last = 0.0, rest = 0, buttons = 0, anchor: CGPoint?, scroll = 0.0
    var paused = false

    var coat: Int { get { store.integer(forKey: "character") } set { store.set(newValue, forKey: "character") } }
    var size: Int { get { store.integer(forKey: "size") } set { store.set(newValue, forKey: "size") } }
    var language: Int { get { store.integer(forKey: "language") } set { store.set(newValue, forKey: "language") } }
    var sound: Bool { get { store.bool(forKey: "sound") } set { store.set(newValue, forKey: "sound") } }

    func applicationDidFinishLaunching(_ note: Notification) {
        let system = Locale.preferredLanguages.first ?? "en"
        let match = [
            ("vi", 0), ("en", 1), ("zh-Hant", 3), ("zh-TW", 3), ("zh-HK", 3), ("zh-MO", 3), ("zh", 2),
            ("ja", 4), ("ko", 5), ("es", 6), ("fr", 7), ("de", 8), ("pt", 9), ("ru", 10),
            ("id", 11), ("th", 12), ("it", 13), ("tr", 14), ("pl", 15), ("nl", 16), ("uk", 17), ("ms", 18), ("hi", 19)
        ].first { system.hasPrefix($0.0) }
        let solalion = (0..<Int(pet_count())).first { text(9, $0) == "solalion" }!
        store.register(defaults: ["character": solalion, "size": 2, "language": match?.1 ?? 1, "sound": true])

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
    }

    func tick() {
        let now = ProcessInfo.processInfo.systemUptime
        let mouse = NSEvent.mouseLocation, down = NSEvent.pressedMouseButtons & 3
        let press = down & ~buttons
        buttons = down
        if press & 1 != 0 { anchor = mouse }
        if down & 1 == 0 { anchor = nil }
        guard !paused, !overlays.isEmpty else { scroll = 0; return }
        // Calm and sleeping pets need fewer frames; any input brings the full rate back.
        if press != 0 || scroll != 0 { rest = 0 }
        guard now - last >= [0, 0.030, 0.060][rest] else { return }

        let grab = anchor.map { abs(mouse.x - $0.x) + abs(mouse.y - $0.y) > 9 } ?? false
        let k = density
        let f = Frame(pet_frame(now, last == 0 ? 1 / 60.0 : now - last, (mouse.x - desktop.minX) * k, (desktop.maxY - mouse.y) * k,
                                desktop.width * k, desktop.height * k, sizeScales[size] * k, k,
                                Int32(press), Int32(scroll), grab ? 1 : 0, Int32(coat)))
        last = now; scroll = 0; rest = f.rest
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
        add(text(5, 0, language), menu, on: sound, #selector(toggleSound))
        add(text(6, 0, language), menu, on: paused, #selector(togglePause))
        menu.addItem(.separator())
        add(text(7, 0, language), menu, #selector(quit))
    }

    @objc func pickCharacter(_ item: NSMenuItem) { coat = item.tag }
    @objc func pickSize(_ item: NSMenuItem) { size = item.tag }
    @objc func pickLanguage(_ item: NSMenuItem) { language = item.tag }
    @objc func toggleSound() { sound.toggle(); if !sound { sounds.values.forEach { $0.stop() } } }
    @objc func togglePause() {
        paused.toggle()
        if paused { sounds.values.forEach { $0.stop() } }
        last = 0
        for o in overlays { o.pet.isHidden = paused }
    }
    @objc func quit() { NSApp.terminate(nil) }
}

// `MyCursorPet --test sheet.png` renders every character through the same path the app uses.
func selfTest(_ file: String) {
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
            f = Frame(pet_frame(time, 0.02, 600 + Double(step * (c % 4)), 400, 1920, 1080, 1.06, 1, step == 34 ? 1 : 0, 0, 0, Int32(c)))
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
