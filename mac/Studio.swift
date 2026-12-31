import AppKit
import Combine
import SwiftUI

// The colours of StudioWindow.GetThemeColors: warm amber, red yarn, golden cat, each light and dark.
struct Skin {
    let bg, title, stage, card, hover, border, accent, soft, onAccent, accentText, ink, muted: Color
    let teal = Color(rgb: 0x0D9488)

    init(_ theme: Int, dark: Bool) {
        let c: [Int]
        switch (theme, dark) {
        case (1, true): c = [0x1E161B, 0x261C22, 0x22191F, 0x2E232A, 0x3E2E38, 0x4E3A44, 0xDE5670, 0x4C222E, 0xFFFFFF, 0xFFB8C6, 0xF6EEEE, 0xAE9AA2]
        case (1, false): c = [0xFBF3EC, 0xFFFAF6, 0xF4EAE0, 0xFFFDFB, 0xFFF2F5, 0xE4D4CE, 0xC23A54, 0xFEE8ED, 0xFFFFFF, 0x962038, 0x2A1C20, 0x7C666C]
        case (2, true): c = [0x1C1A16, 0x24221C, 0x201E19, 0x2C2922, 0x3A352A, 0x4A4436, 0xE5B437, 0x44381C, 0x1E180E, 0xFCDA6C, 0xF6F2E8, 0xACA490]
        case (2, false): c = [0xFFFAEC, 0xFFFDF5, 0xF7EED4, 0xFFFEF9, 0xFFF7DC, 0xE2D6B2, 0xE5B437, 0xFEF3CD, 0x1E180E, 0x7E5406, 0x262016, 0x766C56]
        case (_, true): c = [0x1A1920, 0x22202A, 0x1E1C25, 0x282631, 0x343140, 0x423E4E, 0xF2984A, 0x423026, 0x1C1610, 0xFCB876, 0xF2EFEC, 0xA49EAE]
        default: c = [0xF8F6F1, 0xFFFDFA, 0xF2EFE9, 0xFFFEFC, 0xFFF7EF, 0xE0D9D0, 0xEA7E36, 0xFFF0E0, 0xFFFFFF, 0x944212, 0x2C2623, 0x786E66]
        }
        func at(_ i: Int) -> Color { Color(rgb: c[i]) }
        bg = at(0); title = at(1); stage = at(2); card = at(3); hover = at(4); border = at(5)
        accent = at(6); soft = at(7); onAccent = at(8); accentText = at(9); ink = at(10); muted = at(11)
    }
}
private struct SkinKey: EnvironmentKey { static let defaultValue = Skin(0, dark: false) }
extension EnvironmentValues { var skin: Skin { get { self[SkinKey.self] } set { self[SkinKey.self] = newValue } } }

// Sets the theme for everything inside and follows the system's light or dark appearance.
struct Themed<Content: View>: View {
    @ObservedObject var s = Settings.shared
    @Environment(\.colorScheme) var scheme
    @ViewBuilder var content: () -> Content
    var body: some View {
        let skin = Skin(s.theme, dark: scheme == .dark)
        content().environment(\.skin, skin).foregroundStyle(skin.ink).tint(skin.accent)
    }
}

// MARK: Pieces

struct Card<Content: View>: View {
    @Environment(\.skin) var skin
    var title: String?, trailing: String?
    @ViewBuilder var content: () -> Content
    init(_ title: String? = nil, trailing: String? = nil, @ViewBuilder content: @escaping () -> Content) { self.title = title; self.trailing = trailing; self.content = content }
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let title {
                HStack {
                    Text(title).font(.system(size: 12, weight: .semibold)).foregroundStyle(skin.muted)
                    Spacer()
                    if let trailing { Text(trailing).font(.system(size: 11)).foregroundStyle(skin.muted) }
                }
            }
            content()
        }
        .padding(12).frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 13).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 13).strokeBorder(skin.border)))
    }
}

// A button that is pale until it is chosen.
struct Chip: View {
    @Environment(\.skin) var skin
    @State private var over = false
    let label: String
    var symbol: String?, on = false, enabled = true, size: CGFloat = 12
    let action: () -> Void
    var body: some View {
        Button(action: action) {
            HStack(spacing: 5) {
                if let symbol { Image(systemName: symbol).font(.system(size: size)) }
                if !label.isEmpty { Text(label).font(.system(size: size, weight: .medium)).lineLimit(1).minimumScaleFactor(0.7) }
            }
            .padding(.horizontal, 8).frame(maxWidth: .infinity, minHeight: 28)
            .foregroundStyle(on ? skin.accentText : skin.ink)
            .background(RoundedRectangle(cornerRadius: 9).fill(on ? skin.soft : over ? skin.hover : skin.stage)
                .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(on || over ? skin.accent : skin.border, lineWidth: on ? 1.5 : 1)))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain).disabled(!enabled).opacity(enabled ? 1 : 0.45).onHover { over = $0 }.help(label)
        .accessibilityAddTraits(on ? .isSelected : [])
    }
}

// One choice out of a few, side by side.
struct Segments: View {
    let labels: [String]
    var size: CGFloat = 12
    @Binding var choice: Int
    var body: some View {
        HStack(spacing: 5) { ForEach(labels.indices, id: \.self) { i in Chip(label: labels[i], on: choice == i, size: size) { choice = i } } }
    }
}

struct Switch: View {
    @Environment(\.skin) var skin
    let label: String
    var blocked: String?
    @Binding var on: Bool
    var body: some View {
        Toggle(isOn: $on) { Text(label).font(.system(size: 12, weight: .medium)).lineLimit(1).minimumScaleFactor(0.75).frame(maxWidth: .infinity, alignment: .leading) }
            .toggleStyle(.switch).controlSize(.mini).disabled(blocked != nil).opacity(blocked == nil ? 1 : 0.5).help(blocked ?? label)
            .padding(.horizontal, 10).frame(minHeight: 30)
            .background(RoundedRectangle(cornerRadius: 9).fill(skin.stage).overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(skin.border)))
    }
}

// The character's own colour, a few swatches and any other colour.
struct Swatches: View {
    @Environment(\.skin) var skin
    let label: String, colors: [Int]
    @Binding var choice: Int
    var body: some View {
        HStack(spacing: 6) {
            Text(label).font(.system(size: 11)).foregroundStyle(skin.muted).lineLimit(1).frame(width: 62, alignment: .leading)
            Chip(label: Core.text("LookResetBtn"), on: choice < 0, size: 11) { choice = -1 }.frame(width: 82)
            ForEach(colors, id: \.self) { c in
                Circle().fill(Color(rgb: c)).frame(width: 20, height: 20)
                    .overlay(Circle().strokeBorder(choice == c ? skin.accent : skin.border, lineWidth: choice == c ? 2.5 : 1))
                    .onTapGesture { choice = c }
                    .accessibilityElement().accessibilityLabel(String(format: "#%06X", c)).accessibilityAddTraits(.isButton)
            }
            Spacer(minLength: 0)
            ColorPicker("", selection: Binding(get: { Color(rgb: choice < 0 ? colors[0] : choice) }, set: { choice = NSColor($0).rgb }), supportsOpacity: false).labelsHidden()
        }
    }
}

// Lays views out in rows that wrap.
struct Grid2<Data: RandomAccessCollection, Cell: View>: View where Data.Element: Hashable {
    let data: Data, columns: Int
    var spacing: CGFloat = 6
    @ViewBuilder let cell: (Data.Element) -> Cell
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: spacing), count: columns), spacing: spacing) { ForEach(Array(data), id: \.self) { cell($0) } }
    }
}

// MARK: The live stage

final class StageModel: ObservableObject {
    static let shared = StageModel()
    static let actions = ["wash", "knead", "pounce", "meow", "pawLeft", "pawRight", "pawBoth", "roll", "purr360", "spinFall", "sleep", "wake", "earScratch", "peekBug", "playToy", "startle",
                          "backflip", "drift", "stalk", "chaseTail", "waveHello", "sneeze", "bigYawn", "bellyFlop", "victoryDance", "edgePeek", "bongoPaws", "heroHover"]
    static let showcase = ["walk", "pawBoth", "roll", "backflip", "waveHello", "victoryDance", "heroHover", "sleep"]
    @Published var action = ""
    @Published var showing = false
    @Published var turn = 0.0 // the pattern cards turn along with the pet
    var queued = "", press = Int32(0), pointer = CGPoint(x: 155, y: 214)
    private var step = 0, stepAt = 0.0

    func play(_ name: String, _ label: String, onDesktop: Bool = true) {
        showing = false
        queued = name == "swats3" ? "pawBoth" : name
        action = label
        if onDesktop { Pet.shared.demo(name) }
    }
    func toggleShowcase() { showing.toggle(); step = -1; stepAt = 0; if !showing { action = "" } }
    func tick(_ now: Double) {
        guard showing, now >= stepAt else { return }
        stepAt = now + 2.4
        step = (step + 1) % Self.showcase.count
        let name = Self.showcase[step]
        queued = name
        action = Self.actions.firstIndex(of: name).map { Core.text("StudioActions", $0) } ?? ""
    }
}

final class StageView: NSView {
    private let sparks = SparkPainter.shared?.makeLayer(), pet = CALayer()
    private var timer: Timer?, last = 0.0
    private let model = StageModel.shared
    override var isFlipped: Bool { true }

    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        layer!.masksToBounds = true
        if let sparks { layer!.addSublayer(sparks) }
        pet.anchorPoint = .zero
        layer!.addSublayer(pet)
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .activeAlways, .inVisibleRect, .mouseEnteredAndExited], owner: self))
        setAccessibilityLabel(Core.text("StageTitle"))
    }
    required init?(coder: NSCoder) { fatalError() }

    override func viewDidMoveToWindow() {
        timer?.invalidate(); timer = nil
        guard window != nil else { return }
        let t = Timer(timeInterval: 1 / 60.0, repeats: true) { [weak self] _ in if self?.window?.isVisible == true { self?.step() } }
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    private func units(_ e: NSEvent) -> CGPoint {
        let p = convert(e.locationInWindow, from: nil)
        return CGPoint(x: p.x / bounds.width * 248, y: p.y / bounds.height * 260)
    }
    override func mouseMoved(with e: NSEvent) { model.pointer = units(e) }
    override func mouseDragged(with e: NSEvent) { model.pointer = units(e) }
    override func mouseDown(with e: NSEvent) { model.press = 1; if e.clickCount == 2 { model.pointer = CGPoint(x: 155, y: 214) } }
    override func rightMouseDown(with e: NSEvent) { model.press = 2 }

    func step(_ now: Double = ProcessInfo.processInfo.systemUptime) {
        let dt = last == 0 ? 1 / 60.0 : min(max(now - last, 0.008), 0.05)
        last = now
        model.tick(now)
        var o = Settings.shared.options
        let scale = Double(window?.backingScaleFactor ?? 2) * Double(bounds.width) / 248
        guard scale > 0.1, let l = pet_preview(&o, now, dt, scale, model.pointer.x, model.pointer.y, model.press, model.queued) else { return }
        model.queued = ""; model.press = 0
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        pet.frame = bounds
        pet.contents = Pixels.image(l[1])
        if let sparks { sparks.frame = bounds; SparkPainter.shared?.draw(l[0], into: sparks) }
        CATransaction.commit()
    }
}
struct Stage: NSViewRepresentable {
    func makeNSView(context: Context) -> StageView { StageView(frame: NSRect(x: 0, y: 0, width: 248, height: 260)) }
    func updateNSView(_ v: StageView, context: Context) {}
}

// MARK: The window

struct Studio: View {
    @ObservedObject var s = Settings.shared
    @ObservedObject var stage = StageModel.shared
    @ObservedObject var window = StudioWindow.shared
    @Environment(\.skin) var skin

    static let tabs = ["TabLook", "TabCursor", "TabActions", "TabSettings", "TabTools", "TabSupport"]
    static let symbols = ["pawprint.fill", "cursorarrow", "figure.play", "gearshape.fill", "wrench.and.screwdriver.fill", "heart.fill"]

    var body: some View {
        VStack(spacing: 0) {
            header
            HStack(alignment: .top, spacing: 16) {
                left.frame(width: 248)
                VStack(spacing: 10) {
                    HStack(spacing: 5) {
                        ForEach(0..<6) { i in Chip(label: Core.text(Self.tabs[i]), symbol: Self.symbols[i], on: window.tab == i, size: 11.5) { window.tab = i } }
                    }
                    ScrollView {
                        Group {
                            switch window.tab {
                            case 0: LookTab()
                            case 1: CursorTab()
                            case 2: ActionsTab()
                            case 3: SettingsTab()
                            case 4: ToolsTab()
                            default: SupportTab()
                            }
                        }.padding(.bottom, 14)
                    }.scrollIndicators(.automatic)
                }
            }
            .padding(.horizontal, 16).padding(.top, 12)
        }
        .frame(width: 860, height: 690)
        .background(skin.bg)
        .onDrop(of: [.fileURL], isTargeted: nil) { items in
            _ = items.first?.loadObject(ofClass: URL.self) { url, _ in if let url, url.pathExtension.lowercased() == "petpack" { DispatchQueue.main.async { Packs.install(url) } } }
            return true
        }
    }

    var header: some View {
        HStack(spacing: 10) {
            Image(nsImage: Portraits.round(s.character, 30)).accessibilityHidden(true)
            Text(Core.text("StudioTitle")).font(.system(size: 15, weight: .bold))
            Text(Hotkeys.shared.text(.studio)).font(.system(size: 11)).foregroundStyle(skin.muted)
            ForEach(0..<3) { t in
                Circle().fill(Color(rgb: [0xEA7E36, 0xC23A54, 0xE5B437][t])).frame(width: 16, height: 16)
                    .overlay(Circle().strokeBorder(s.theme == t ? skin.ink : .clear, lineWidth: 2)).onTapGesture { s.theme = t }
                    .help(Core.text("ThemeNames", t)).accessibilityElement().accessibilityLabel(Core.text("ThemeNames", t)).accessibilityAddTraits(.isButton)
            }
            Spacer()
            Chip(label: s.hidePet ? Core.text("CursorOnlyShowBtn") : Core.text("CursorOnlyBtn"), symbol: s.hidePet ? "eye" : "eye.slash", on: s.hidePet) { s.hidePet.toggle() }.fixedSize()
            Chip(label: Pet.shared.paused ? Core.text("Resume") : Core.text("Pause"), symbol: Pet.shared.paused ? "play.fill" : "pause.fill", on: Pet.shared.paused) { App.shared?.togglePause() }.fixedSize()
        }
        .padding(.leading, 78).padding(.trailing, 16).frame(height: 48).background(skin.title)
        .overlay(alignment: .bottom) { Rectangle().fill(skin.border).frame(height: 1) }
    }

    var left: some View {
        VStack(spacing: 10) {
            HStack { Text(Core.text("StageTitle")).font(.system(size: 12, weight: .semibold)); Spacer(); Text(Core.text("StageDragHint")).font(.system(size: 10)).lineLimit(1).minimumScaleFactor(0.7) }.foregroundStyle(skin.muted)
            Stage().frame(width: 248, height: 260)
                .background(RoundedRectangle(cornerRadius: 16).fill(skin.stage).overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(skin.border)))
            Text(Core.character(s.character)).font(.system(size: 15, weight: .bold))
            Text(status).font(.system(size: 11)).foregroundStyle(skin.muted).lineLimit(2).multilineTextAlignment(.center).frame(minHeight: 28)
            Grid2(data: 0..<4, columns: 2) { i in
                if i == 3 { Chip(label: Core.text("QuickChips", 3), on: s.showBones) { s.showBones.toggle() } }
                else { Chip(label: Core.text("QuickChips", i)) { stage.play(["wash", "playToy", "swats3"][i], Core.text("QuickChips", i)) } }
            }
            Chip(label: window.ballOut ? Core.text("PutYarnBtn") : Core.text("ThrowYarnBtn"), symbol: "circle.dotted", on: window.ballOut, enabled: !Pet.shared.paused && !s.hidePet) {
                Pet.shared.toggleBall(); window.changed()
            }
            Spacer(minLength: 0)
            Chip(label: Core.text("Quit"), symbol: "power") { NSApp.terminate(nil) }
        }.padding(.bottom, 14)
    }

    var status: String {
        if stage.showing { return "▶ " + Core.text("ShowcaseBtn") + (stage.action.isEmpty ? "" : " · " + stage.action) }
        if !stage.action.isEmpty { return stage.action }
        return Pet.shared.paused ? Core.text("PausedNote") : s.hidePet ? Core.text("CursorOnlyNote") : Core.text("RunningNote")
    }
}

final class StudioWindow: NSObject, ObservableObject, NSWindowDelegate {
    static let shared = StudioWindow()
    @Published var tab = 0
    @Published var ballOut = false
    var recording = false // a shortcut is being typed
    private var window: NSWindow?, keys: Any?
    var visibleWindows: [NSWindow] { window.map { $0.isVisible && !$0.isMiniaturized ? [$0] : [] } ?? [] }

    func changed() { ballOut = Pet.shared.ballOut; objectWillChange.send() }
    func toggle() { if window?.isKeyWindow == true { window?.close() } else { open() } }

    func open(tab: Int? = nil) {
        if let tab { self.tab = tab }
        let w = window ?? {
            let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 860, height: 690), styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView], backing: .buffered, defer: false)
            w.title = "MyCursorPet Studio"
            w.titleVisibility = .hidden
            w.titlebarAppearsTransparent = true
            w.isReleasedWhenClosed = false
            w.contentView = NSHostingView(rootView: Themed { Studio() }.ignoresSafeArea())
            w.setContentSize(NSSize(width: 860, height: 690))
            w.center()
            w.setFrameAutosaveName("Studio")
            w.delegate = self
            window = w
            return w
        }()
        changed()
        NSApp.setActivationPolicy(.regular) // a Dock icon and Command-Tab while the window is open
        NSApp.activate(ignoringOtherApps: true)
        w.makeKeyAndOrderFront(nil)
        if keys == nil { keys = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in self?.key(e) == true ? nil : e } }
    }

    func windowWillClose(_ n: Notification) {
        if let keys { NSEvent.removeMonitor(keys) }
        keys = nil
        StageModel.shared.showing = false
        NSApp.setActivationPolicy(.accessory)
    }

    // The same keys as in the Windows Studio: arrows change the pet, 1 to 6 the tab, Space swats, B shows the bones.
    private func key(_ e: NSEvent) -> Bool {
        guard !recording, e.window === window, !(window?.firstResponder is NSText), e.modifierFlags.intersection([.command, .control, .option]).isEmpty else { return false }
        let s = Settings.shared
        switch e.keyCode {
        case 123: s.character = (s.character + Core.count - 1) % Core.count
        case 124: s.character = (s.character + 1) % Core.count
        case 49: StageModel.shared.play("swats3", Core.text("QuickChips", 2))
        case 11: s.showBones.toggle()
        default:
            guard let n = Int(e.charactersIgnoringModifiers ?? ""), (1...6).contains(n) else { return false }
            tab = n - 1
        }
        return true
    }
}
