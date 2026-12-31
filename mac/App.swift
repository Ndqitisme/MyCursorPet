import AppKit
import ServiceManagement
import UniformTypeIdentifiers

// The menu bar item, and what happens when a tool is asked for.
final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    static var shared: App!
    var status: NSStatusItem!
    var activity: NSObjectProtocol?

    func applicationDidFinishLaunching(_ note: Notification) {
        App.shared = self
        let icon = NSImage(contentsOf: Bundle.main.url(forResource: "brand_icon", withExtension: "png")!)!
        icon.size = NSSize(width: 18, height: 18)
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        status.button!.image = icon
        status.button!.toolTip = "MyCursorPet"
        status.menu = NSMenu()
        status.menu!.delegate = self
        App.installMainMenu()

        // Without this App Nap slows the timer down: the app never has a focused window.
        activity = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "pet animation")
        Pet.shared.ownWindows = { StudioWindow.shared.visibleWindows }
        Pet.shared.start()
        Hotkeys.shared.pressed = { [unowned self] in run($0) }
        Hotkeys.shared.start()
        if !Hotkeys.shared.taken.isEmpty { Pet.shared.say(Core.text("HotkeyConflictMsg")) }
        ClipboardHistory.shared.start()
        Notes.shared.restore()
    }

    func applicationWillTerminate(_ notification: Notification) { Core.ask("flush"); Notes.shared.save() }
    func applicationShouldHandleReopen(_ app: NSApplication, hasVisibleWindows: Bool) -> Bool { StudioWindow.shared.open(); return true }
    func application(_ app: NSApplication, open urls: [URL]) { urls.first { $0.pathExtension == "petpack" }.map { Packs.install($0) } }

    // Text boxes only understand copy, paste and undo when a menu carries the shortcuts, even an invisible one.
    static func installMainMenu() {
        let bar = NSMenu(), edit = NSMenu(title: "Edit")
        for (title, action, key) in [("Undo", "undo:", "z"), ("Redo", "redo:", "Z"), ("Cut", "cut:", "x"), ("Copy", "copy:", "c"), ("Paste", "paste:", "v"), ("Select All", "selectAll:", "a")] {
            edit.addItem(withTitle: title, action: Selector((action)), keyEquivalent: key)
        }
        edit.addItem(withTitle: "Close", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        bar.addItem(withTitle: "Edit", action: nil, keyEquivalent: "").submenu = edit
        NSApp.mainMenu = bar
    }

    func run(_ tool: Tool) {
        switch tool {
        case .studio: StudioWindow.shared.toggle()
        case .pause: togglePause()
        case .snip: Snip.begin(.picture)
        case .pin: Pins.pinClipboard()
        case .ocr: Snip.begin(.text)
        case .color: Snip.begin(.color)
        case .ruler: Snip.begin(.ruler)
        case .clipboard: ClipboardHistory.shared.toggle()
        case .draw: Drawing.shared.toggle()
        case .spotlight: Spotlight.shared.toggle()
        case .magnifier: Magnifier.shared.toggle()
        case .note: Notes.shared.add()
        case .zoom: if Magnifier.shared.on { Magnifier.shared.nextZoom() } else if Spotlight.shared.on { Spotlight.shared.nextSize() }
        }
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        let s = Settings.shared
        menu.removeAllItems()
        func add(_ title: String, to: NSMenu? = nil, on: Bool = false, image: NSImage? = nil, symbol: String? = nil, tool: Tool? = nil, _ action: @escaping () -> Void) {
            let item = ActionItem(title, action)
            item.state = on ? .on : .off
            item.image = image ?? symbol.flatMap { NSImage(systemSymbolName: $0, accessibilityDescription: nil) }
            if let k = tool.flatMap({ Hotkeys.shared.keys[$0] }), Shortcut.functionKeys[k.key] == nil {
                item.keyEquivalent = Shortcut.name(k.key).lowercased(); item.keyEquivalentModifierMask = k.flags
            }
            (to ?? menu).addItem(item)
        }
        func submenu(_ title: String, symbol: String? = nil, in parent: NSMenu? = nil) -> NSMenu {
            let item = (parent ?? menu).addItem(withTitle: title, action: nil, keyEquivalent: "")
            item.image = symbol.flatMap { NSImage(systemSymbolName: $0, accessibilityDescription: nil) }
            item.submenu = NSMenu(title: title)
            return item.submenu!
        }

        add(Core.text("MenuCustomizeBtn"), symbol: "slider.horizontal.3", tool: .studio) { StudioWindow.shared.open() }
        add(Pet.shared.paused ? Core.text("Resume") : Core.text("Pause"), symbol: Pet.shared.paused ? "play.fill" : "pause.fill", tool: .pause) { self.togglePause() }
        menu.addItem(.separator())
        for (group, members) in Core.groups.enumerated() {
            let sub = submenu(Core.text("GroupNames", group))
            for c in members { add(Core.character(c), to: sub, on: c == s.character, image: Portraits.round(c, 22)) { s.character = c } }
            if members.contains(s.character) { menu.items.last!.state = .mixed }
        }
        add(Core.text("RandomCoat"), symbol: "dice") { self.randomCharacter() }
        let sizes = submenu(Core.text("SizeSection"), symbol: "arrow.up.left.and.arrow.down.right")
        for i in 0..<5 { add(Core.text("Sizes", i), to: sizes, on: i == s.size) { s.size = i } }
        menu.addItem(.separator())
        add(Pet.shared.ballOut ? Core.text("PutYarnBtn") : Core.text("ThrowYarnBtn"), symbol: "circle.dotted") { Pet.shared.toggleBall() }
        add(Core.text("CursorOnlyToggle"), on: s.hidePet) { s.hidePet.toggle() }
        add(Core.text("AvoidTextLabel"), on: s.avoidText) { s.avoidText.toggle() }
        add(Core.text("SoundToggleLabel"), on: s.volume > 0) { s.toggleSound() }
        menu.addItem(.separator())
        add(Core.text("TrayQuickSnip"), symbol: "camera.viewfinder", tool: .snip) { self.run(.snip) }
        add(Core.text("TrayQuickPin"), symbol: "pin", tool: .pin) { self.run(.pin) }
        add(Core.text("TrayQuickOcr"), symbol: "text.viewfinder", tool: .ocr) { self.run(.ocr) }
        add(Core.text("TrayQuickNote"), symbol: "note.text", tool: .note) { self.run(.note) }
        let more = submenu(Core.text("TabTools"), symbol: "wrench.and.screwdriver")
        add(Core.text("ToolHistory"), to: more, symbol: "photo.stack") { HistoryWindow.shared.open() }
        add(Core.text("ToolGif"), to: more, symbol: "record.circle") { Snip.begin(.gif) }
        add(Core.text("ToolDropShelf"), to: more, symbol: "tray.and.arrow.down") { Shelf.shared.toggle() }
        for (tool, symbol) in [(Tool.color, "eyedropper"), (.ruler, "ruler"), (.clipboard, "list.clipboard"), (.draw, "pencil.tip.crop.circle"), (.spotlight, "flashlight.on.fill"), (.magnifier, "plus.magnifyingglass")] {
            add(tool.title, to: more, symbol: symbol, tool: tool) { self.run(tool) }
        }
        add(Core.text("ToolPresHud"), to: more, on: KeyDisplay.shared.on, symbol: "keyboard") { KeyDisplay.shared.toggle() }
        let badge = Core.ask("badge", s.language)
        add(badge.isEmpty ? Core.text("ToolPomodoro") : badge, to: more, on: !badge.isEmpty, symbol: "timer") { Core.ask("focus") }
        let languages = submenu(Core.text("LanguageSection"), symbol: "globe")
        for l in 0..<20 { add(Core.ask("language", l), to: languages, on: l == s.language) { s.language = l } }
        menu.addItem(.separator())
        add(Core.text("Quit")) { NSApp.terminate(nil) }
    }

    func togglePause() { Pet.shared.paused.toggle(); StudioWindow.shared.changed() }
    func randomCharacter() {
        let s = Settings.shared
        s.character = (0..<Core.count).filter { $0 != s.character }.randomElement()!
    }
}

final class ActionItem: NSMenuItem {
    private let run: () -> Void
    init(_ title: String, _ run: @escaping () -> Void) {
        self.run = run
        super.init(title: title, action: #selector(go), keyEquivalent: "")
        target = self
    }
    required init(coder: NSCoder) { fatalError() }
    @objc private func go() { run() }
}

enum Login {
    static var on: Bool {
        get { SMAppService.mainApp.status == .enabled }
        set {
            do { if newValue { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { NSAlert(error: error).runModal() }
        }
    }
}

// Appearance packs, the same .petpack files as on Windows.
enum Packs {
    static let type = UTType(filenameExtension: "petpack") ?? .zip

    static func export() {
        let s = Settings.shared, panel = NSSavePanel()
        panel.title = Core.text("ToolExportPack")
        panel.allowedContentTypes = [type]
        panel.nameFieldStringValue = Core.key(s.character) + ".petpack"
        NSApp.activate(ignoringOtherApps: true)
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let look = ["character=\(s.character)", "size=\(s.size)", "power=\(s.power)", "idleToy=\(s.idleToy)", "theme=\(s.theme)", "toy=\(s.toy)", "glasses=\(s.glasses ? 1 : 0)",
                    "shading=\(s.shading)", "outline=\(s.outline)", "fur=\(s.fur)", "eyes=\(s.eyes)", "variant=\(s.variant)", "marks=\(s.marks)", "reactions=\(s.reactions)",
                    "marker=\(s.marker)", "markerSize=\(s.markerSize)", "safeClick=\(s.safeClick ? 1 : 0)"]
        let answer = Core.ask("export pack", ([url.path, url.deletingPathExtension().lastPathComponent, s.toyImage] + look).joined(separator: "\n"))
        if answer.hasPrefix("!") { fail(String(answer.dropFirst())) } else { Pet.shared.say(local("Đã xuất .petpack!", "Exported .petpack!"), 3) }
    }

    static func open() {
        let panel = NSOpenPanel()
        panel.title = Core.text("ToolImportPack")
        panel.allowedContentTypes = [type]
        NSApp.activate(ignoringOtherApps: true)
        if panel.runModal() == .OK, let url = panel.url { install(url) }
    }

    static func install(_ url: URL) {
        let s = Settings.shared, answer = Core.ask("import pack", "\(url.path)\n\(s.language)")
        if answer.hasPrefix("!") { return fail(String(answer.dropFirst())) }
        let lines = answer.components(separatedBy: "\n")
        var v: [String: Int] = [:]
        for l in lines.dropFirst(2) { let p = l.split(separator: "="); if p.count == 2 { v[String(p[0])] = Int(p[1]) } }
        s.character = v["character"] ?? s.character; s.size = v["size"] ?? s.size; s.power = v["power"] ?? 0; s.idleToy = v["idleToy"] ?? 1; s.theme = v["theme"] ?? 0
        s.glasses = v["glasses"] == 1; s.shading = v["shading"] ?? 0; s.outline = v["outline"] ?? 0; s.fur = v["fur"] ?? -1; s.eyes = v["eyes"] ?? -1
        s.variant = v["variant"] ?? 0; s.marks = v["marks"] ?? -1; s.reactions = v["reactions"] ?? Settings.allReactions
        s.marker = v["marker"] ?? -1; s.markerSize = v["markerSize"] ?? 1; s.safeClick = v["safeClick"] == 1
        // Windows cursor files cannot be drawn here; a picture can.
        let picture = NSImage(contentsOfFile: lines[1]) != nil
        if picture { s.toyImage = lines[1] }
        s.toy = v["toy"] == Toy.custom && !picture ? Toy.signature : v["toy"] ?? 0
        Pet.shared.say(local("Đã cài gói \(lines[0])!", "Loaded \(lines[0])!"), 3.5)
    }

    private static func fail(_ why: String) {
        let a = NSAlert()
        a.alertStyle = .warning
        a.messageText = "MyCursorPet .petpack"; a.informativeText = why
        NSApp.activate(ignoringOtherApps: true)
        a.runModal()
    }
}
