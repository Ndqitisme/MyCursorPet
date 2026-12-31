import AppKit
import AVFoundation
import QuartzCore

// The core counts in pixels from the top left corner of all displays together; AppKit in points from the bottom left.
struct Desktop {
    let frame: CGRect, density: Double
    static var current: Desktop?

    static func look() -> Desktop {
        let d = Desktop(frame: NSScreen.screens.reduce(.null) { $0.union($1.frame) }, density: Double(NSScreen.screens.map(\.backingScaleFactor).max() ?? 2))
        current = d
        let numbers = NSScreen.screens.flatMap { s in [d.pixels(s.frame), d.pixels(s.visibleFrame)].flatMap { [Int32($0.minX), Int32($0.minY), Int32($0.width), Int32($0.height)] } }
        pet_screens(numbers, Int32(NSScreen.screens.count))
        return d
    }

    func pixels(_ p: CGPoint) -> CGPoint { CGPoint(x: (p.x - frame.minX) * density, y: (frame.maxY - p.y) * density) }
    func pixels(_ r: CGRect) -> CGRect {
        CGRect(x: ((r.minX - frame.minX) * density).rounded(), y: ((frame.maxY - r.maxY) * density).rounded(), width: (r.width * density).rounded(), height: (r.height * density).rounded())
    }
    func points(_ l: PetLayer) -> CGRect {
        CGRect(x: frame.minX + l.x / density, y: frame.maxY - (l.y + l.height) / density, width: l.width / density, height: l.height / density)
    }
    // Pixels of the core to the global coordinates of Core Graphics: points from the top left corner of the first display.
    func global(_ r: CGRect) -> CGRect {
        let top = NSScreen.screens[0].frame.maxY - frame.maxY
        return CGRect(x: frame.minX + r.minX / density, y: top + r.minY / density, width: r.width / density, height: r.height / density)
    }
}

// One transparent click-through window per display. Every picture of the core is a layer that moves inside them.
final class Overlay {
    let panel: NSPanel, screen: CGRect
    private var layers: [Int64: CALayer] = [:]

    init(_ screen: NSScreen) {
        self.screen = screen.frame
        panel = Overlay.makePanel(screen.frame)
        let view = NSView(frame: NSRect(origin: .zero, size: screen.frame.size))
        view.wantsLayer = true
        panel.contentView = view
        panel.orderFrontRegardless()
    }

    static func makePanel(_ frame: CGRect) -> NSPanel {
        let panel = NSPanel(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.setFrame(frame, display: false)
        panel.level = .screenSaver
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.ignoresMouseEvents = true
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        return panel
    }

    func show(_ pictures: [(layer: PetLayer, frame: CGRect, image: CGImage?)]) {
        var seen = Set<Int64>()
        for (z, p) in pictures.enumerated() where p.frame.intersects(screen) {
            let id = p.layer.id
            seen.insert(id)
            var fresh = false
            // The power has a layer before its first spark, and only a Metal layer can show sparks.
            if Pet.plainSparks, let old = layers[id], old is CAMetalLayer { old.removeFromSuperlayer(); layers[id] = nil }
            if !Pet.plainSparks, p.layer.spark_count > 0, let old = layers[id], !(old is CAMetalLayer) { old.removeFromSuperlayer(); layers[id] = nil }
            let layer = layers[id] ?? {
                fresh = true
                let l: CALayer = p.layer.spark_count > 0 && !Pet.plainSparks ? SparkPainter.shared?.makeLayer() ?? CALayer() : CALayer()
                l.anchorPoint = .zero
                panel.contentView!.layer!.addSublayer(l)
                layers[id] = l
                return l
            }()
            layer.isHidden = false
            layer.zPosition = CGFloat(z)
            layer.opacity = Float(p.layer.opacity)
            layer.frame = p.frame.offsetBy(dx: -screen.minX, dy: -screen.minY)
            if Pet.plainSparks, p.layer.spark_count > 0 { layer.contents = SparkPainter.shared?.image(p.layer) }
            else if let metal = layer as? CAMetalLayer { if fresh || p.layer.changed != 0 { SparkPainter.shared?.draw(p.layer, into: metal) } }
            else if let image = p.image { layer.contents = image }
        }
        for (id, layer) in layers where !seen.contains(id) { layer.isHidden = true; layer.contents = nil }
    }
}

// The yarn ball is the one thing of the pet's that can be touched, so it has a small window that takes clicks.
final class BallCatcher: NSView {
    lazy var panel: NSPanel = {
        let p = Overlay.makePanel(CGRect(x: 0, y: 0, width: 40, height: 40))
        p.ignoresMouseEvents = false
        p.contentView = self
        return p
    }()
    func follow(_ frame: CGRect?) {
        guard let frame else { if panel.isVisible { panel.orderOut(nil) }; return }
        panel.setFrame(frame.insetBy(dx: frame.width * 0.2, dy: frame.height * 0.2), display: false)
        if !panel.isVisible { panel.orderFrontRegardless() }
    }
    override func draw(_ dirtyRect: NSRect) { NSColor(white: 0, alpha: 0.01).setFill(); NSBezierPath(ovalIn: bounds).fill() } // clear windows let clicks through
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) { pet_ball_touch(1) }
    override func rightMouseDown(with event: NSEvent) { pet_ball_touch(0) }
}

final class Sounds {
    private var players: [String: AVAudioPlayer] = [:]

    init() {
        for name in Core.ask("clips").split(separator: ",").map(String.init) {
            var rate = Int32(0), channels = Int32(0), length = Int32(0)
            guard let samples = pet_clip(name, &rate, &channels, &length) else { continue }
            var wav = Data()
            func put(_ v: Int, _ bytes: Int) { for i in 0..<bytes { wav.append(UInt8(v >> (8 * i) & 255)) } }
            let size = Int(length) * 2, frame = Int(channels) * 2
            wav.append(contentsOf: Array("RIFF".utf8)); put(36 + size, 4); wav.append(contentsOf: Array("WAVEfmt ".utf8))
            put(16, 4); put(1, 2); put(Int(channels), 2); put(Int(rate), 4); put(Int(rate) * frame, 4); put(frame, 2); put(16, 2)
            wav.append(contentsOf: Array("data".utf8)); put(size, 4); wav.append(Data(bytes: samples, count: size))
            players[name] = try? AVAudioPlayer(data: wav)
            players[name]?.prepareToPlay()
        }
    }
    var count: Int { players.count }

    func play(_ cues: String) {
        let volume = Float(Settings.shared.volume) / 100
        for cue in cues.split(separator: " ").map(String.init) {
            if cue == "-" { for long in ["sleep", "purr", "roll"] { players[long]?.stop() }; continue }
            guard volume > 0, let p = players[cue] else { continue }
            p.volume = cue.hasPrefix("step-") ? volume * 0.26 : volume // footsteps stay in the background, as on Windows
            p.currentTime = 0
            p.play()
        }
    }
    func hush() { players.values.forEach { $0.stop() } }
}

// Reads the screen for "stand in clear space". Runs on a thread of the core, which waits for the answer.
let readScreen: @convention(c) (Int32, Int32, Int32, Int32, UnsafeMutablePointer<Int32>?) -> Int32 = { x, y, w, h, out in
    guard let out, let picture = Shot.wait(CGRect(x: Int(x), y: Int(y), width: Int(w), height: Int(h))) else { return 0 }
    let g = Pixels.context(Int(w), Int(h), out)
    g.setBlendMode(.copy)
    g.draw(picture, in: CGRect(x: 0, y: 0, width: Int(w), height: Int(h)))
    return 1
}

// The frame loop.
final class Pet {
    static let shared = Pet()
    let senses = Senses(), sounds = Sounds()
    private let ball = BallCatcher()
    private var overlays: [Overlay] = [], images: [Int64: CGImage] = [:], own: Animation?
    private var last = 0.0, buttons = 0, clicks = 0, wheel = 0.0, sideWheel = 0.0, rest = Int32(0), lastMouse = CGPoint.zero, moved = false, tickAt = 0.0
    private var monitors: [Any] = []
    private(set) var desktop = Desktop.look()
    var paused = false { didSet { if paused { overlays.forEach { $0.show([]) }; ball.follow(nil); sounds.hush() }; pet_forget(); last = 0 } }
    var exposed = 0 { didSet { applySharing() } } // more than 0 while a capture is meant to include the pet
    var ballOut: Bool { pet_ball_out() != 0 }
    var overlayNumbers: [Int] { overlays.map(\.panel.windowNumber) }
    var ownWindows: () -> [NSWindow] = { [] } // windows the pet keeps its paws off

    var now: Double { ProcessInfo.processInfo.systemUptime }

    func start() {
        rebuild()
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { _ in self.rebuild() }
        monitors.append(NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel) { self.scrolled($0) } as Any)
        // A click can be shorter than a frame.
        monitors.append(NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]) { e in
            self.clicks |= e.type == .leftMouseDown ? 1 : e.type == .rightMouseDown ? 2 : 4
        } as Any)
        let timer = Timer(timeInterval: 1 / 60.0, repeats: true) { _ in self.tick() }
        RunLoop.main.add(timer, forMode: .common)
    }

    private func scrolled(_ e: NSEvent) {
        // One wheel notch is 120 in the core.
        let step = e.hasPreciseScrollingDeltas ? 1.2 : 120
        wheel += Double(e.scrollingDeltaY) * step
        sideWheel += Double(e.scrollingDeltaX) * step
    }

    func rebuild() {
        overlays.forEach { $0.panel.close() }
        overlays = NSScreen.screens.map(Overlay.init)
        desktop = Desktop.look()
        senses.pointer.reload()
        applySharing()
    }

    func applySharing() {
        let type: NSWindow.SharingType = Settings.shared.hideInCapture && exposed == 0 ? .none : .readOnly
        for o in overlays { o.panel.sharingType = type }
    }

    func demo(_ action: String) { if !paused && !Settings.shared.hidePet { pet_demo(action) } }
    func say(_ text: String, _ seconds: Double = 5.5) { pet_say(text, now + seconds) }
    func celebrate() { pet_celebrate(now + 2.2); demo("victoryDance") }
    func toggleBall() {
        let p = desktop.pixels(NSEvent.mouseLocation)
        pet_ball_toggle(Int32(p.x), Int32(p.y), desktop.density, Int32(Settings.shared.theme))
    }

    private func tick() {
        let now = self.now, s = Settings.shared, mouse = NSEvent.mouseLocation, down = NSEvent.pressedMouseButtons & 7
        if now - tickAt >= 1 {
            tickAt = now
            let due = Core.ask("tick", "\(s.eyeRest ? 1 : 0),\(s.water ? 1 : 0),\(s.language)").split(separator: "\n", maxSplits: 1).map(String.init)
            if due.count == 2 { say(due[1]); demo(due[0]); if due[0] == "victoryDance" { celebrate() } }
        }
        guard !paused, !overlays.isEmpty else { wheel = 0; sideWheel = 0; clicks = 0; buttons = down; return }
        let changed = down != buttons || clicks != 0
        senses.step(now, buttonsChanged: changed)
        let key = senses.nextKey(now)
        if mouse != lastMouse || changed { moved = true }
        if changed || wheel != 0 || sideWheel != 0 || key.typed || senses.volumeChange != 0 { rest = 0 }
        // The pointer has to be followed at once, a calm pet needs fewer frames and a sleeping one fewer still.
        let pause = [0, 0.030, 0.048][Int(rest)]
        guard now - last >= pause || mouse != lastMouse && now - last >= 0.015 else { return }
        buttons = down; lastMouse = mouse

        let own = ownWindows()
        var flags = 0
        for (on, bit) in [
            (s.hideInFullscreen && senses.fullscreen, PetFullscreen), (s.shrinkForMenus && senses.menuOpen, PetMenuOpen),
            (own.contains { $0.frame.contains(mouse) }, PetOverOwnWindow), (!own.isEmpty, PetOwnWindowOpen),
            (senses.developing, PetDeveloping), (senses.strained, PetStrained), (key.held, PetKeyHeld), (key.typed, PetTyped), (moved, PetMouseUsed)
        ] where on { flags |= Int(bit) }
        let p = desktop.pixels(mouse)
        var options = s.options
        var layers: UnsafePointer<PetLayer>?, count = Int32(0)
        func step(_ text: UnsafePointer<CChar>?) {
            var input = PetInput(time: now, dt: last == 0 ? 1 / 60.0 : now - last, x: p.x, y: p.y, dpi: desktop.density, music: senses.ears.level,
                                 buttons: Int32(down), clicks: Int32(clicks), wheel: Int32(wheel), side_wheel: Int32(sideWheel), pointer: senses.pointerKind,
                                 key: key.code, volume: senses.takeVolumeChange(), now: Int32(flags), key_text: text)
            rest = pet_step(&options, &input)
        }
        if let text = key.text { text.withCString { step($0) } } else { step(nil) }
        layers = pet_layers(&count)
        last = now; wheel = 0; sideWheel = 0; clicks = 0; moved = false
        sounds.play(String(cString: pet_cues()))
        show(UnsafeBufferPointer(start: layers, count: Int(count)))
    }

    var sparks = "" // temporary
    static var plainSparks = false
    private func show(_ layers: UnsafeBufferPointer<PetLayer>) {
        var kept: [Int64: CGImage] = [:], ballFrame: CGRect?
        let pictures = layers.map { l -> (layer: PetLayer, frame: CGRect, image: CGImage?) in
            var image: CGImage?
            if l.kind == 1 { image = toyImage() }
            else if l.spark_count == 0 { image = l.changed == 0 ? images[l.id] ?? Pixels.image(l) : Pixels.image(l) }
            kept[l.id] = image
            let frame = desktop.points(l)
            if l.kind == 2 { ballFrame = frame }
            return (l, frame, image)
        }
        images = kept
        sparks = layers.map { "\($0.id):\($0.spark_count):\($0.changed)@\(Int($0.x)),\(Int($0.y)) \(Int($0.width))x\(Int($0.height))" }.joined(separator: " ")
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        overlays.forEach { $0.show(pictures) }
        CATransaction.commit()
        ball.follow(ballFrame)
    }

    // The user's own picture; a GIF moves.
    private func toyImage() -> CGImage? {
        let path = Settings.shared.toyImage
        if own?.path != path { own = Animation(path) }
        return own?.frame(at: now)
    }
}

struct Animation {
    let path: String, frames: [CGImage], ends: [Double]
    init(_ path: String) {
        self.path = path
        let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil)
        var frames: [CGImage] = [], ends: [Double] = [], time = 0.0
        for i in 0..<min(120, source.map(CGImageSourceGetCount) ?? 0) {
            guard let f = CGImageSourceCreateImageAtIndex(source!, i, nil) else { continue }
            let all = CGImageSourceCopyPropertiesAtIndex(source!, i, nil) as? [CFString: Any], gif = all?[kCGImagePropertyGIFDictionary] as? [CFString: Any]
            let delay = gif?[kCGImagePropertyGIFUnclampedDelayTime] as? Double ?? 0
            time += delay < 0.011 ? 0.1 : delay // what browsers do with files that ask for no delay
            frames.append(f); ends.append(time)
        }
        self.frames = frames; self.ends = ends
    }
    func frame(at time: Double) -> CGImage? {
        guard frames.count > 1 else { return frames.first }
        let t = time.truncatingRemainder(dividingBy: ends.last!)
        return frames[ends.firstIndex { t < $0 } ?? 0]
    }
}
