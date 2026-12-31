import AppKit
// temporary: tries the tools that need permissions on the real screen of the build machine
extension Checks {
    static func live(_ folder: String) {
        let f = URL(fileURLWithPath: folder)
        func settle(_ s: Double) { RunLoop.main.run(until: Date(timeIntervalSinceNow: s)) }
        func save(_ n: String, _ i: CGImage?) { if let i { try! Pixels.png(i).write(to: f.appendingPathComponent("tool-\(n).png")); print("LIVE \(n) \(i.width)x\(i.height)") } else { print("LIVE \(n) NOTHING") } }
        func screen(_ n: String) { let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); p.arguments = ["-x", f.appendingPathComponent("tool-\(n).png").path]; try! p.run(); p.waitUntilExit() }
        print("LIVE permissions", Permission.screen.granted, Permission.keyboard.granted, Permission.control.granted)
        let s = Settings.shared
        s.language = 0; s.hideInCapture = false; s.power = 3
        Pet.shared.start(); settle(1)
        guard Permission.screen.granted else { return }
        var all: CGImage?
        Task { @MainActor in all = await Shot.take(NSScreen.screens[0].globalFrame, scale: 1, fresh: true) }
        settle(2); save("shot", all)
        for (n, m) in [("snip", Snip.Mode.picture), ("ruler", .ruler)] { Snip.begin(m); settle(2); print("LIVE open \(n)", Snip.isOpen); screen(n); Snip.close(); settle(0.5) }
        CGWarpMouseCursorPosition(CGPoint(x: 500, y: 300))
        Magnifier.shared.toggle(); Spotlight.shared.toggle(); KeyDisplay.shared.toggle(); settle(1.5)
        for down in [true, false] { CGEvent(mouseEventSource: nil, mouseType: down ? .leftMouseDown : .leftMouseUp, mouseCursorPosition: CGPoint(x: 520, y: 320), mouseButton: .left)?.post(tap: .cghidEventTap) }
        for down in [true, false] { let e = CGEvent(keyboardEventSource: nil, virtualKey: 40, keyDown: down); e?.flags = [.maskControl, .maskShift]; e?.post(tap: .cghidEventTap) }
        settle(0.25); screen("present")
        Magnifier.shared.toggle(); Spotlight.shared.toggle(); KeyDisplay.shared.toggle()
        Drawing.shared.toggle(); settle(0.7); screen("drawing"); Drawing.shared.close()
        GifRecorder.begin(CGRect(x: 100, y: 100, width: 400, height: 300)); settle(1.6); GifRecorder.current?.finish(); settle(2)
        print("LIVE gif", CaptureStore.recent().map(\.lastPathComponent))
        HistoryWindow.shared.hide()
        // A long text in another app, scrolled and glued.
        for a in NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.TextEdit") { a.activate() }
        settle(1.5)
        if let w = WindowBox.all().first(where: { $0.frame.height > 200 }) {
            var r = w.frame.insetBy(dx: 12, dy: 20); r.size.height -= 50
            print("LIVE scroll over", r)
            ScrollCapture.begin(r); settle(3); screen("scroll")
            let c = ScrollCapture.current; settle(12); print("LIVE scroll", c?.count ?? -1, c?.height ?? -1, c?.automatic ?? false); c?.finish(); settle(2)
            save("long", CaptureStore.recent().first.flatMap(History.image))
        }
        let t = Pet.shared.now; Pet.shared.say("Xin chào!"); Pet.shared.toggleBall()
        while Pet.shared.now - t < 2.5 { let a = (Pet.shared.now - t) * 3; CGWarpMouseCursorPosition(CGPoint(x: 520 + cos(a) * 380, y: 380 + sin(a * 1.3) * 220)); settle(0.016) }
        screen("chase")
        StudioWindow.shared.open(); settle(1); StageModel.shared.play("pounce", "x"); s.squad = 3; settle(0.5); screen("studio"); StudioWindow.shared.toggle()
        Pet.shared.toggleBall()
        for window in NSApp.windows where window.title == "MyCursorPet" { window.close() }
        s.power = 11
        for mode in [false, true] {
            CGWarpMouseCursorPosition(CGPoint(x: 860, y: 600)); settle(2.5)
            for down in [true, false] { CGEvent(mouseEventSource: nil, mouseType: down ? .leftMouseDown : .leftMouseUp, mouseCursorPosition: CGPoint(x: 860, y: 600), mouseButton: .left)?.post(tap: .cghidEventTap); settle(0.03) }
            for i in 0..<4 { settle(0.14); print("LIVE sparks", mode, i); screen("click-\(mode)-\(i)") }
        }
        print("PASS: live")
    }
}
