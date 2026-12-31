import AppKit
import Combine
import SwiftUI

// What the shared core knows, in Swift terms. See PetCore.h.
enum Core {
    static func text(_ field: String, _ index: Int = 0) -> String { text(field, index, language: Settings.shared.language) }
    static func text(_ field: String, _ index: Int = 0, language: Int) -> String {
        spoken(String(cString: pet_text(field, Int32(index), Int32(language), 0)))
    }
    static func snip(_ field: String) -> String { spoken(String(cString: pet_text(field, 0, Int32(Settings.shared.language), 1))) }
    // The shared texts name keys and parts of Windows.
    static func spoken(_ s: String) -> String {
        guard s.contains("Ctrl") || s.contains("Alt") || s.contains("Windows") || s.contains("D3D11") else { return s }
        return [("Ctrl ?\\+ ?Alt ?\\+ ?", "⌃⌥"), ("Ctrl ?\\+ ?(?=[A-Z])", "⌘"), ("(?<![A-Za-z])Ctrl(?![A-Za-z])", "Control"), ("(?<![A-Za-z])Alt ?\\+", "⌃⌥ +"), ("(?<![A-Za-z])Alt(?![A-Za-z])", "Command"), ("Windows", "macOS"), ("D3D11", "Metal")]
            .reduce(s) { $0.replacingOccurrences(of: $1.0, with: $1.1, options: .regularExpression) }
    }
    @discardableResult static func ask(_ question: String, _ argument: Any = "") -> String { String(cString: pet_ask(question, "\(argument)")) }
    static func numbers(_ question: String, _ argument: Any = "") -> [Int] { ask(question, argument).split(separator: ",").compactMap { Int($0) } }

    static let count = Int(pet_count())
    static let groups = (0..<5).map { numbers("group", $0) }
    static func character(_ id: Int) -> String { text("Coats", id) }
    static func key(_ id: Int) -> String { ask("key", id) }
    static let solalion = (0..<count).first { key($0) == "solalion" }!
}

// Words that only the macOS edition needs. Vietnamese for Vietnamese users, English for everybody else.
func local(_ vietnamese: String, _ english: String) -> String { Settings.shared.language == 0 ? vietnamese : english }

// The user's choices, kept in the app's preferences. Defaults are those of the Windows app.
final class Settings: ObservableObject {
    static let shared = Settings()
    let store: UserDefaults

    @Published var character: Int { didSet { save("character", character) } }
    @Published var size: Int { didSet { save("size", size) } }
    @Published var language: Int { didSet { save("language", language) } }
    @Published var volume: Int { didSet { save("volume", volume); if volume > 0 { save("lastVolume", volume) } } }
    @Published var opacity: Int { didSet { save("opacity", opacity) } }
    @Published var power: Int { didSet { save("power", power) } }
    @Published var toy: Int { didSet { save("toy", toy) } }
    @Published var toyImage: String { didSet { save("toyImage", toyImage) } }
    @Published var idleToy: Int { didSet { save("idleToy", idleToy) } }
    @Published var theme: Int { didSet { save("theme", theme) } }
    @Published var shading: Int { didSet { save("shading", shading) } }
    @Published var outline: Int { didSet { save("outline", outline) } }
    @Published var fur: Int { didSet { save("fur", fur) } }
    @Published var eyes: Int { didSet { save("eyes", eyes) } }
    @Published var variant: Int { didSet { save("variant", variant) } }
    @Published var marks: Int { didSet { save("marks", marks) } }
    @Published var marker: Int { didSet { save("marker", marker) } }
    @Published var markerSize: Int { didSet { save("markerSize", markerSize) } }
    @Published var reactions: Int { didSet { save("reactions", reactions) } }
    @Published var squad: Int { didSet { save("squad", squad) } }
    @Published var hidePet: Bool { didSet { save("hidePet", hidePet) } }
    @Published var avoidText: Bool { didSet { save("avoidText", avoidText) } }
    @Published var findSpace: Bool { didSet { save("findSpace", findSpace) } }
    @Published var typeAlong: Bool { didSet { save("typeAlong", typeAlong) } }
    @Published var fadeWhileTyping: Bool { didSet { save("fadeWhileTyping", fadeWhileTyping) } }
    @Published var hideInCapture: Bool { didSet { save("hideInCapture", hideInCapture) } }
    @Published var hideInFullscreen: Bool { didSet { save("hideInFullscreen", hideInFullscreen) } }
    @Published var shrinkForMenus: Bool { didSet { save("shrinkForMenus", shrinkForMenus) } }
    @Published var allowSleep: Bool { didSet { save("allowSleep", allowSleep) } }
    @Published var showBones: Bool { didSet { save("showBones", showBones) } }
    @Published var laserTrail: Bool { didSet { save("laserTrail", laserTrail) } }
    @Published var toyReaction: Bool { didSet { save("toyReaction", toyReaction) } }
    @Published var safeClick: Bool { didSet { save("safeClick", safeClick) } }
    @Published var glasses: Bool { didSet { save("glasses", glasses) } }
    @Published var musicDance: Bool { didSet { save("musicDance", musicDance) } }
    @Published var contextAware: Bool { didSet { save("contextAware", contextAware) } }
    @Published var eyeRest: Bool { didSet { save("eyeRest", eyeRest) } }
    @Published var water: Bool { didSet { save("water", water) } }
    @Published var captureWithPet: Bool { didSet { save("captureWithPet", captureWithPet) } }
    @Published var translate: Bool { didSet { save("translate", translate) } }
    @Published var webhook: String { didSet { save("webhook", webhook) } }

    static let allReactions = 511
    enum Reaction { static let dragYarn = 8, volumeCall = 16, busySpin = 32 } // ReactionFlags in Kitten.cs

    private func save(_ key: String, _ value: Any) { store.set(value, forKey: key) }

    init(_ store: UserDefaults = CommandLine.arguments.contains("--test") || CommandLine.arguments.contains("--gallery")
         ? UserDefaults(suiteName: "dev.mycursorpet.test")! : .standard) {
        self.store = store
        if store != .standard { store.removePersistentDomain(forName: "dev.mycursorpet.test") }
        let system = Locale.preferredLanguages.first ?? "en"
        let match = [
            ("vi", 0), ("en", 1), ("zh-Hant", 3), ("zh-TW", 3), ("zh-HK", 3), ("zh-MO", 3), ("zh", 2),
            ("ja", 4), ("ko", 5), ("es", 6), ("fr", 7), ("de", 8), ("pt", 9), ("ru", 10),
            ("id", 11), ("th", 12), ("it", 13), ("tr", 14), ("pl", 15), ("nl", 16), ("uk", 17), ("ms", 18), ("hi", 19)
        ].first { system.hasPrefix($0.0) }?.1 ?? 1
        // Version 1.3.0 only had an on/off switch for sound.
        let muted = store.object(forKey: "volume") == nil && store.object(forKey: "sound") != nil && !store.bool(forKey: "sound")
        store.register(defaults: [
            "character": Core.solalion, "size": 2, "language": match, "volume": muted ? 0 : 35, "lastVolume": 35, "opacity": 100, "power": 0,
            "toy": Toy.none, "toyImage": "", "idleToy": 1, "theme": 0, "shading": 0, "outline": 0, "fur": -1, "eyes": -1, "variant": 0, "marks": -1,
            "marker": -1, "markerSize": 1, "reactions": Self.allReactions, "squad": 1, "hidePet": false, "avoidText": true, "findSpace": false,
            "typeAlong": true, "fadeWhileTyping": true, "hideInCapture": true, "hideInFullscreen": true, "shrinkForMenus": true, "allowSleep": true,
            "showBones": false, "laserTrail": true, "toyReaction": true, "safeClick": false, "glasses": false, "musicDance": false,
            "contextAware": true, "eyeRest": false, "water": false, "captureWithPet": false, "translate": false, "webhook": ""
        ])
        func int(_ k: String, _ range: ClosedRange<Int>) -> Int { min(max(store.integer(forKey: k), range.lowerBound), range.upperBound) }
        character = int("character", 0...(Core.count - 1)); size = int("size", 0...4); language = int("language", 0...19)
        volume = int("volume", 0...100); opacity = int("opacity", 40...100); power = int("power", 0...13)
        toy = int("toy", 0...13); toyImage = store.string(forKey: "toyImage")!; idleToy = int("idleToy", 0...5); theme = int("theme", 0...2)
        shading = int("shading", 0...2); outline = int("outline", 0...3); fur = int("fur", -1...0xffffff); eyes = int("eyes", -1...0xffffff)
        variant = int("variant", 0...2); marks = int("marks", -1...0xffffff); marker = int("marker", -1...0xffffff); markerSize = int("markerSize", 0...2)
        reactions = int("reactions", 0...Self.allReactions); squad = int("squad", 1...3)
        hidePet = store.bool(forKey: "hidePet"); avoidText = store.bool(forKey: "avoidText"); findSpace = store.bool(forKey: "findSpace")
        typeAlong = store.bool(forKey: "typeAlong"); fadeWhileTyping = store.bool(forKey: "fadeWhileTyping")
        hideInCapture = store.bool(forKey: "hideInCapture"); hideInFullscreen = store.bool(forKey: "hideInFullscreen")
        shrinkForMenus = store.bool(forKey: "shrinkForMenus"); allowSleep = store.bool(forKey: "allowSleep"); showBones = store.bool(forKey: "showBones")
        laserTrail = store.bool(forKey: "laserTrail"); toyReaction = store.bool(forKey: "toyReaction"); safeClick = store.bool(forKey: "safeClick")
        glasses = store.bool(forKey: "glasses"); musicDance = store.bool(forKey: "musicDance"); contextAware = store.bool(forKey: "contextAware")
        eyeRest = store.bool(forKey: "eyeRest"); water = store.bool(forKey: "water"); captureWithPet = store.bool(forKey: "captureWithPet")
        translate = store.bool(forKey: "translate"); webhook = store.string(forKey: "webhook")!
    }

    var options: PetOptions { options(for: character) }
    func options(for character: Int, variant: Int? = nil) -> PetOptions {
        var habits = 0
        for (on, bit) in [
            (avoidText, PetAvoidText), (findSpace && Permission.canSeeScreen, PetFindSpace), (typeAlong, PetTypeAlong), (fadeWhileTyping, PetFadeWhileTyping),
            (showBones, PetShowBones), (allowSleep, PetAllowSleep), (toyReaction, PetToyReaction), (safeClick, PetSafeClick), (glasses, PetGlasses),
            (contextAware, PetContextAware), (laserTrail, PetLaserTrail), (hidePet, PetHidden), (musicDance, PetMusicDance)
        ] where on { habits |= Int(bit) }
        return PetOptions(
            character: Int32(character), size: Int32(size), opacity: Int32(opacity), power: Int32(power), toy: Int32(toy), idle_toy: Int32(idleToy),
            theme: Int32(theme), language: Int32(language), shading: Int32(shading), outline: Int32(outline), fur: Int32(fur), eyes: Int32(eyes),
            variant: Int32(variant ?? self.variant), marks: Int32(marks), reactions: Int32(reactions), squad: Int32(squad), marker: Int32(marker),
            marker_size: Int32(markerSize), habits: Int32(habits))
    }

    // The switches of the shared code: a reaction that is off is a cleared bit.
    func has(_ reaction: Int) -> Bool { reactions & reaction == reaction }
    func set(_ reaction: Int, _ on: Bool) { reactions = on ? reactions | reaction : reactions & ~reaction }

    func toggleSound() { volume = volume > 0 ? 0 : max(store.integer(forKey: "lastVolume"), 1) }
}

// Cursor toys by their number in CursorToys.cs.
enum Toy {
    static let none = 0, laser = 1, dot = 6, custom = 7, signature = 8, pawPrint = 13
    static let grid = [0, 2, 9, 10, 11, 12, 1, 3, 4, 5, 6, 7] // the order of CursorGridOrder in StudioWindow.cs
}

// The permissions macOS asks for. The pet itself needs none; each tool that does asks when it is first used.
enum Permission {
    case screen, keyboard, control

    static var canSeeScreen = false // looked up every two seconds by Senses, because asking the system is slow

    var granted: Bool {
        switch self {
        case .screen: return CGPreflightScreenCaptureAccess()
        case .keyboard: return CGPreflightListenEventAccess()
        case .control: return AXIsProcessTrusted()
        }
    }

    // True when it is there already. Otherwise macOS shows its own question and, once that was answered with no, the right page of System Settings.
    @discardableResult func request(quietly: Bool = false) -> Bool {
        if granted { return true }
        switch self {
        case .screen: CGRequestScreenCaptureAccess()
        case .keyboard: CGRequestListenEventAccess()
        case .control: AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
        }
        if !quietly { explain() }
        return false
    }

    private var pane: String {
        switch self {
        case .screen: return "Privacy_ScreenCapture"
        case .keyboard: return "Privacy_ListenEvent"
        case .control: return "Privacy_Accessibility"
        }
    }

    private func explain() {
        let what: String
        switch self {
        case .screen: what = local("Ghi màn hình", "Screen Recording")
        case .keyboard: what = local("Giám sát đầu vào", "Input Monitoring")
        case .control: what = local("Trợ năng", "Accessibility")
        }
        let alert = NSAlert()
        alert.messageText = local("macOS cần bạn cho phép \"\(what)\"", "macOS needs your permission: \(what)")
        alert.informativeText = local(
            "Mở Cài đặt hệ thống, bật MyCursorPet trong mục \(what), rồi dùng lại tính năng này. macOS có thể yêu cầu mở lại ứng dụng.",
            "Open System Settings, turn on MyCursorPet under \(what), then use this feature again. macOS may ask you to reopen the app.")
        alert.addButton(withTitle: local("Mở Cài đặt hệ thống", "Open System Settings"))
        alert.addButton(withTitle: local("Để sau", "Later"))
        NSApp.activate(ignoringOtherApps: true)
        if alert.runModal() == .alertFirstButtonReturn, let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(pane)") {
            NSWorkspace.shared.open(url)
        }
    }
}

extension NSColor {
    convenience init(rgb: Int, alpha: CGFloat = 1) {
        self.init(srgbRed: CGFloat(rgb >> 16 & 255) / 255, green: CGFloat(rgb >> 8 & 255) / 255, blue: CGFloat(rgb & 255) / 255, alpha: alpha)
    }
    var rgb: Int {
        guard let c = usingColorSpace(.sRGB) else { return 0 }
        func byte(_ v: CGFloat) -> Int { Int((min(max(v, 0), 1) * 255).rounded()) }
        return byte(c.redComponent) << 16 | byte(c.greenComponent) << 8 | byte(c.blueComponent)
    }
}
extension Color { init(rgb: Int, alpha: Double = 1) { self.init(nsColor: NSColor(rgb: rgb, alpha: alpha)) } }

extension NSScreen {
    static var underMouse: NSScreen {
        let p = NSEvent.mouseLocation
        return screens.first { NSMouseInRect(p, $0.frame, false) } ?? main ?? screens[0]
    }
    var id: CGDirectDisplayID { deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? CGMainDisplayID() }
}
