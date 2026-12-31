import AppKit
import Metal
import SwiftUI

// `--test sheet.png` checks what can be checked without a person; `--gallery folder` paints every window and overlay to look at.
enum Checks {
    static func check(_ ok: Bool, _ what: @autoclosure () -> String) { if !ok { print("FAIL: \(what())"); exit(1) } }

    static func run(_ file: String) {
        let shared = Core.ask("test")
        check(shared.isEmpty, "shared code: \(shared)")
        for l in 0..<20 {
            for f in ["StudioTitle", "TabTools", "ToolSnip", "HotkeyRecordPrompt"] { check(!Core.text(f, language: l).isEmpty, "\(f) is missing in language \(l)") }
            check(!Core.ask("language", l).isEmpty && !Core.ask("stats", l).isEmpty, "language \(l)")
        }
        check(Pet.shared.sounds.count == 25, "\(Pet.shared.sounds.count) sounds instead of 25")
        check(Senses.keyNames.count > 20 && Tool.allCases.allSatisfy { !$0.title.isEmpty }, "tool names")
        for t in Tool.allCases { if let k = Hotkeys.shared.usual(t) { check(k.allowed && Shortcut(k.stored) == k && k.text.hasPrefix("⌃⌥"), "shortcut of \(t): \(k.text)") } }
        check(KeyDisplay.name(0, []) == nil && KeyDisplay.name(0, .maskShift) == nil && KeyDisplay.name(0, .maskAlternate) == nil && KeyDisplay.name(0, .maskCommand)?.hasPrefix("⌘") == true, "plain typing must stay private")
        pointers()
        tools()
        sheet(file)
    }

    static func pointers() {
        let c = CursorClassifier()
        c.reload()
        for (cursor, kind) in [(NSCursor.arrow, PointerKind.arrow), (.iBeam, .text), (.crosshair, .precise)] { check(c.classify(cursor) == kind, "pointer \(kind) seen as \(String(describing: c.classify(cursor)))") }
    }

    static func tools() {
        check(Core.spoken("Copy (Ctrl+C) with Ctrl or Alt on Windows") == "Copy (⌘C) with Control or Command on macOS", Core.spoken("Copy (Ctrl+C) with Ctrl or Alt on Windows"))
        check(ColorText.all(0xEA7E36) == ["#EA7E36", "rgb(234, 126, 54)", "hsl(24, 81%, 56%)"], "\(ColorText.all(0xEA7E36))")
        check(Notes.task("- [x] a")?.done == true && Notes.task("[ ] b")?.text == "b" && Notes.task("c") == nil, "tasks in notes")
        let note = Note(text: "[ ] Việc\nx", theme: 1, frame: CGRect(x: 1, y: 2, width: 3, height: 4))
        check(Notes.load(try! JSONEncoder().encode([note])).first?.text == note.text && Notes.load(Data("{".utf8)).isEmpty, "saved notes")

        // Clipboard: pinned entries survive, the rest is capped.
        let clips = ClipboardHistory()
        clips.add(Clipping(text: "first", image: nil, png: nil)); clips.pin(clips.items[0])
        for i in 0..<60 { clips.add(Clipping(text: "\(i)", image: nil, png: nil)) }
        clips.add(Clipping(text: "59", image: nil, png: nil))
        check(clips.items.count == ClipboardHistory.most && clips.items[0].text == "first" && clips.items[1].text == "59", "clipboard history")

        // The share server answers only to its own address.
        let share = LocalShare(Data([1, 2, 3]), "png"), secret = share.answer("GET /s/0 HTTP/1.1")
        check(String(decoding: secret.header, as: UTF8.self).contains("404"), "share without the key")
        check(String(decoding: share.answer("POST / HTTP/1.1").header, as: UTF8.self).contains("405"), "share method")

        // Translation, without the network.
        check(try! Translator.answer(Data(#"[[["Xin chào\n","Hello\n",null],["bạn","you",null]],null,"en"]"#.utf8)) == "Xin chào\nbạn", "translation answer")
        check(try! String(decoding: Translator.request("a b&c", to: "vi").httpBody!, as: UTF8.self) == "q=a%20b%26c", "translation request")

        // The recognizer of macOS, on a picture made here.
        let words = Pins.card("Hello from the pet 2026")
        do {
            let found = try Reader.read(words, language: 3).map(\.text).joined(separator: " ")
            check(found.contains("2026"), "recognized: \(found)")
        }
        catch { print("NOTE: text recognition is not available here: \(error.localizedDescription)") } // virtual machines without a neural engine

        // QR codes can be read back.
        let code = CIDetector(ofType: CIDetectorTypeQRCode, context: nil, options: nil)!.features(in: CIImage(cgImage: QRCode.image("http://10.0.0.2:5/s/abc", 480))).first as? CIQRCodeFeature
        check(code?.messageString == "http://10.0.0.2:5/s/abc", "QR code: \(code?.messageString ?? "unreadable")")

        // A long page seen through a window that moves down, with a header and a footer that stay.
        let page = Self.page(400, 2000), view = 600
        func look(_ y: Int) -> CGImage {
            let g = Pixels.context(400, view)
            g.draw(page, in: CGRect(x: 0, y: view - page.height + y, width: 400, height: page.height))
            g.setFillColor(NSColor(rgb: 0x203040).cgColor); g.fill(CGRect(x: 0, y: view - 40, width: 400, height: 40)); g.fill(CGRect(x: 0, y: 0, width: 400, height: 30))
            return g.makeImage()!
        }
        let strip = Strip(look(0))
        for y in stride(from: 330, through: 1320, by: 330) { check(strip.add(look(y), expected: 330), "scroll step at \(y)"); check(strip.moved == 330, "scroll moved \(strip.moved)") }
        check(!strip.add(look(1320), expected: 330), "a page that stands still")
        check(strip.height == view + 1320, "glued page is \(strip.height) high")
        let glued = PixelReader(strip.image()!), whole = PixelReader(page)
        for y in stride(from: 60, to: strip.height - 40, by: 7) { for x in stride(from: 20, to: 380, by: 9) { check(glued[x, y] == whole[x, y], "glued page differs at \(x),\(y)") } }

        let ruler = PixelReader(look(0)).span(200, 20)
        check(ruler.left == 0 && ruler.right == 400 && ruler.top == 0 && ruler.bottom == 40, "ruler: \(ruler)")
        let gif = CGImageSourceCreateWithData(GifRecorder.encode([look(0), look(300), look(600)]) as CFData, nil)!
        check(CGImageSourceGetCount(gif) == 3, "GIF frames")
        let file = FileManager.default.temporaryDirectory.appendingPathComponent("mycursorpet-test.gif")
        try! GifRecorder.encode([look(0), look(300)]).write(to: file)
        let moving = Animation(file.path)
        check(moving.frames.count == 2 && moving.frame(at: 0.05) === moving.frames[0] && moving.frame(at: 0.15) === moving.frames[1] && Animation("/none").frame(at: 1) == nil, "animated pointer: \(moving.ends)")
    }

    // Lines of blocks that never repeat.
    static func page(_ w: Int, _ h: Int) -> CGImage {
        let g = Pixels.context(w, h)
        g.setFillColor(.white); g.fill(CGRect(x: 0, y: 0, width: w, height: h))
        var seed = UInt64(7)
        func random(_ n: Int) -> Int { seed = seed &* 6364136223846793005 &+ 1442695040888963407; return Int(seed >> 33) % n }
        for y in stride(from: 4, to: h, by: 22) { var x = 10; while x < w - 30 { let n = 8 + random(50); g.setFillColor(NSColor(rgb: random(0x909090)).cgColor); g.fill(CGRect(x: x, y: y, width: min(n, w - 20 - x), height: 6 + random(8))); x += n + 6 + random(10) } }
        return g.makeImage()!
    }

    // Every character through the path the app uses, with a power and company.
    static func sheet(_ file: String) {
        let cell = 230, columns = 7, d = Desktop.look(), s = Settings.shared
        let picture = Pixels.context(cell * columns, cell * ((Core.count + columns - 1) / columns))
        picture.setFillColor(CGColor(gray: 0.92, alpha: 1)); picture.fill(CGRect(x: 0, y: 0, width: picture.width, height: picture.height))
        var time = 1.0, spent = 0.0, frames = 0
        for c in 0..<Core.count {
            pet_forget()
            s.character = c; s.power = c % 14; s.squad = 1
            var options = s.options, count = Int32(0), layers: UnsafePointer<PetLayer>?
            for step in 0..<40 {
                time += 0.02
                let from = ProcessInfo.processInfo.systemUptime
                var input = PetInput(time: time, dt: 0.02, x: 600 + Double(step * (c % 4)), y: 500, dpi: d.density, music: 0, buttons: 0, clicks: step == 34 ? 1 : 0, wheel: 0, side_wheel: 0, pointer: 0, key: 0, volume: 0, now: Int32(PetMouseUsed), key_text: nil)
                pet_step(&options, &input)
                layers = pet_layers(&count)
                _ = pet_cues()
                for i in 0..<Int(count) where layers![i].spark_count == 0 { _ = Pixels.image(layers![i]) }
                spent += ProcessInfo.processInfo.systemUptime - from
                frames += 1
            }
            let all = UnsafeBufferPointer(start: layers, count: Int(count)).filter { $0.spark_count == 0 && $0.width > 60 }
            guard let l = all.max(by: { $0.width * $0.height < $1.width * $1.height }) else { check(false, "\(Core.character(c)) was not drawn"); return }
            let image = Pixels.image(l), r = PixelReader(image)
            var painted = 0
            for y in 0..<r.height { for x in 0..<r.width where r[x, y] != 0 { painted += 1 } }
            check(painted > 2000, "\(Core.character(c)) has only \(painted) pixels")
            let k = min(1, CGFloat(cell) / CGFloat(max(image.width, image.height)))
            picture.draw(image, in: CGRect(x: CGFloat(c % columns * cell), y: CGFloat(picture.height - (c / columns + 1) * cell), width: CGFloat(image.width) * k, height: CGFloat(image.height) * k))
        }
        try! Pixels.png(picture.makeImage()!).write(to: URL(fileURLWithPath: file))
        if MTLCreateSystemDefaultDevice() == nil { print("NOTE: no Metal device here, the powers were not tried") }
        else {
            check(SparkPainter.shared != nil, "the shader did not compile")
            for power in 2..<14 { check(scene(power, squad: 1).lit > 40, "\(Core.text("PowerNames", power)) painted nothing") }
        }
        print(String(format: "PASS: %d characters, %d frames, %.2f ms per frame", Core.count, frames, spent / Double(frames) * 1000))
    }

    // A walk across an imagined screen with everything on it: the moment when the power lit the most, and how many pixels that was.
    static func scene(_ power: Int, squad: Int) -> (image: CGImage, lit: Int) {
        let s = Settings.shared, box = CGRect(x: 500, y: 300, width: 1000, height: 640), g = Pixels.context(Int(box.width), Int(box.height))
        pet_screens([0, 0, 2880, 1800, 0, 50, 2880, 1650], 1)
        pet_forget()
        s.power = power; s.squad = squad
        var o = s.options, best: (image: CGImage, lit: Int)?
        for i in 0..<90 {
            var input = PetInput(time: 500 + Double(power) * 10 + Double(i) * 0.02, dt: 0.02, x: 700 + Double(min(i, 50)) * 9, y: 620 + sin(Double(i) / 6) * 50, dpi: 2, music: 0, buttons: 0, clicks: i % 30 == 20 ? 1 : 0, wheel: 0, side_wheel: 0, pointer: 0, key: 0, volume: 0, now: Int32(PetMouseUsed), key_text: nil)
            var count = Int32(0), lit = 0
            pet_step(&o, &input)
            let layers = UnsafeBufferPointer(start: pet_layers(&count), count: Int(count))
            guard i % 6 == 0 || i == 89 else { continue }
            g.setFillColor(NSColor(rgb: 0x2A3040).cgColor); g.fill(CGRect(origin: .zero, size: box.size))
            for l in layers {
                guard let picture = l.spark_count > 0 ? SparkPainter.shared?.image(l) : Pixels.image(l) else { continue }
                if l.spark_count > 0 { let r = PixelReader(picture); for y in 0..<r.height { for x in 0..<r.width where r[x, y] != 0 { lit += 1 } } }
                g.draw(picture, in: CGRect(x: l.x - box.minX, y: box.maxY - l.y - l.height, width: l.width, height: l.height))
            }
            if lit >= best?.lit ?? 0 { best = (g.makeImage()!, lit) }
        }
        return best!
    }

    static func gallery(_ folder: String) {
        let folder = URL(fileURLWithPath: folder)
        try! FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        func settle(_ seconds: Double) { RunLoop.main.run(until: Date(timeIntervalSinceNow: seconds)) }
        func shoot(_ name: String, _ view: NSView) {
            let rep = view.bitmapImageRepForCachingDisplay(in: view.bounds)!
            view.cacheDisplay(in: view.bounds, to: rep)
            try! rep.representation(using: .png, properties: [:])!.write(to: folder.appendingPathComponent(name + ".png"))
        }
        func paint<V: View>(_ name: String, _ size: CGSize?, dark: Bool = false, _ view: V) {
            let h = NSHostingView(rootView: Themed { view }), w = NSWindow(contentRect: CGRect(origin: CGPoint(x: 40, y: 40), size: size ?? h.fittingSize), styleMask: [.borderless], backing: .buffered, defer: false)
            w.isReleasedWhenClosed = false
            w.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
            w.contentView = h
            w.orderFrontRegardless()
            settle(0.7)
            shoot(name, h)
            w.close()
        }
        let s = Settings.shared
        for language in [0, 1] {
            s.language = language
            for tab in 0..<6 { StudioWindow.shared.tab = tab; paint("studio-\(language)-\(tab)", CGSize(width: 860, height: 690), dark: tab % 2 == 1, Studio()) }
        }
        s.language = 0
        let screen = CGRect(x: 0, y: 0, width: 1200, height: 750), g = Pixels.context(2400, 1500)
        g.draw(page(2400, 1500), in: CGRect(x: 0, y: 0, width: 2400, height: 1500))
        for (name, mode) in [("snip", Snip.Mode.picture), ("color", .color), ("ruler", .ruler)] {
            let v = SnipView(screen: screen, picture: g.makeImage()!, scale: 2, mode: mode, windows: [WindowBox(frame: CGRect(x: 200, y: 200, width: 500, height: 300))])
            v.pose(); v.panel.orderFrontRegardless(); settle(0.5); shoot(name, v); v.panel.orderOut(nil)
        }
        paint("clipboard", CGSize(width: 380, height: 460), { let c = ClipboardHistory.shared; c.add(Clipping(text: "Xin chào", image: nil, png: nil)); c.add(Clipping(text: "https://example.com", image: nil, png: nil)); return ClipboardView() }())
        paint("colors", CGSize(width: 320, height: 290), ColorView(color: 0xEA7E36))
        Shelf.shared.toggle(); Shelf.shared.hold([URL(fileURLWithPath: "/Applications"), URL(fileURLWithPath: "/etc/hosts")]); settle(0.4); shoot("shelf", Shelf.shared); Shelf.shared.close()
        let share = LocalShare(Pixels.png(Pins.card("QR")), "png"); share.start(); settle(1)
        paint("share", CGSize(width: 340, height: 480), ShareView(share: share, data: Data(), ext: "png"))
        paint("history", CGSize(width: 760, height: 540), { for t in ["Một", "Hai"] { CaptureStore.keep(Pins.card(t)) }; return HistoryView() }())
        paint("draw", nil, DrawingBar(model: SnipModel()))
        let words = WordsModel(Pins.card("Xin chào từ thú cưng\nHello 2026")); words.read(); settle(3)
        paint("words", CGSize(width: 780, height: 460), WordsView(m: words))
        let n = NoteWindow(Note(text: "Hôm nay\n[ ] Tưới cây\n[x] Gửi báo cáo", frame: CGRect(x: 60, y: 60, width: 260, height: 200))); settle(0.5); shoot("note", n.panel.contentView!); n.panel.close()
        for power in 2..<14 { s.character = (power * 3) % Core.count; try! Pixels.png(scene(power, squad: power % 3 + 1).image).write(to: folder.appendingPathComponent("power-\(power).png")) }
        print("PASS: gallery")
    }
}

let arguments = CommandLine.arguments
pet_start(Lettering.measure, readScreen) // before anything asks for a text
if arguments.count == 3, arguments[1] == "--live" { NSApplication.shared.setActivationPolicy(.accessory); NSApplication.shared.finishLaunching(); Checks.live(arguments[2]); exit(0) } // temporary
if arguments.count == 3, ["--test", "--gallery"].contains(arguments[1]) {
    NSApplication.shared.setActivationPolicy(.accessory)
    if arguments[1] == "--test" { Checks.run(arguments[2]) } else { Checks.gallery(arguments[2]) }
} else {
    // A second copy started from another folder would put two pets on screen.
    let others = NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "")
    if others.contains(where: { $0 != .current }) { exit(0) }
    let delegate = App()
    NSApplication.shared.delegate = delegate // a weak reference
    NSApplication.shared.setActivationPolicy(.accessory)
    withExtendedLifetime(delegate) { NSApplication.shared.run() }
}
