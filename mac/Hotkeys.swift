import AppKit
import Carbon.HIToolbox

// Global shortcuts through the Carbon call that needs no permission. The numbers are those of Hotkeys.cs.
enum Tool: Int, CaseIterable {
    case studio = 1, pause, snip, pin, ocr, color, ruler, clipboard, draw, spotlight, magnifier, note, zoom

    var title: String {
        switch self {
        case .studio: return "Studio"
        case .pause: return Core.text("ToggleHotkeyLabel")
        case .snip: return Core.text("ToolSnip")
        case .pin: return Core.text("ToolPin")
        case .ocr: return Core.text("ToolOcr")
        case .color: return Core.text("ToolColor")
        case .ruler: return Core.text("ToolRuler")
        case .clipboard: return Core.text("ToolClip")
        case .draw: return Core.text("ToolLiveDraw")
        case .spotlight: return Core.text("ToolSpotlight")
        case .magnifier: return Core.text("ToolMagnifier")
        case .note: return Core.text("ToolStickyNote")
        case .zoom: return Core.text("HotkeyZoomLabel")
        }
    }
    // Option alone types a character on a Mac, so everything takes Control and Option. The letters are those of the Windows app.
    var usualKey: Int? {
        [.studio: kVK_ANSI_P, .pause: kVK_ANSI_X, .snip: kVK_ANSI_S, .pin: kVK_ANSI_T, .ocr: kVK_ANSI_O, .color: kVK_ANSI_C, .ruler: kVK_ANSI_R,
         .draw: kVK_ANSI_D, .spotlight: kVK_ANSI_L, .magnifier: kVK_ANSI_M, .note: kVK_ANSI_N, .zoom: kVK_ANSI_K][self]
    }
}

struct Shortcut: Equatable {
    var key: Int, flags: NSEvent.ModifierFlags

    init(key: Int, flags: NSEvent.ModifierFlags) { self.key = key; self.flags = flags.intersection([.control, .option, .shift, .command]) }
    init?(_ text: String) {
        let p = text.split(separator: ":").compactMap { Int($0) }
        guard p.count == 2 else { return nil }
        self.init(key: p[0], flags: NSEvent.ModifierFlags(rawValue: UInt(p[1])))
    }
    var stored: String { "\(key):\(flags.rawValue)" }
    var carbon: UInt32 {
        UInt32((flags.contains(.control) ? controlKey : 0) | (flags.contains(.option) ? optionKey : 0) | (flags.contains(.shift) ? shiftKey : 0) | (flags.contains(.command) ? cmdKey : 0))
    }
    // Something has to be held besides Shift, and plain Option would take letters away from typing.
    var allowed: Bool {
        Self.functionKeys[key] != nil ? true : (flags.contains(.control) || flags.contains(.command)) && !Self.name(key).isEmpty && key != kVK_Escape
    }
    var text: String {
        (flags.contains(.control) ? "⌃" : "") + (flags.contains(.option) ? "⌥" : "") + (flags.contains(.shift) ? "⇧" : "") + (flags.contains(.command) ? "⌘" : "") + Self.name(key)
    }

    static let functionKeys = [kVK_F1: "F1", kVK_F2: "F2", kVK_F3: "F3", kVK_F4: "F4", kVK_F5: "F5", kVK_F6: "F6", kVK_F7: "F7", kVK_F8: "F8", kVK_F9: "F9", kVK_F10: "F10", kVK_F11: "F11", kVK_F12: "F12"]

    // The letter printed on that key in the current keyboard layout.
    static func name(_ key: Int) -> String {
        if let f = functionKeys[key] { return f }
        if let s = Senses.keyNames[key] { return s }
        guard let source = TISCopyCurrentASCIICapableKeyboardLayoutInputSource()?.takeRetainedValue(),
              let raw = TISGetInputSourceProperty(source, kTISPropertyUnicodeKeyLayoutData) else { return "" }
        let data = Unmanaged<CFData>.fromOpaque(raw).takeUnretainedValue() as Data
        var dead = UInt32(0), units = [UniChar](repeating: 0, count: 4), length = 0
        let status = data.withUnsafeBytes {
            UCKeyTranslate($0.bindMemory(to: UCKeyboardLayout.self).baseAddress!, UInt16(key), UInt16(kUCKeyActionDisplay), 0, UInt32(LMGetKbdType()),
                           OptionBits(kUCKeyTranslateNoDeadKeysBit), &dead, 4, &length, &units)
        }
        return status == noErr ? String(utf16CodeUnits: units, count: length).uppercased().trimmingCharacters(in: .whitespacesAndNewlines) : ""
    }
}

final class Hotkeys: ObservableObject {
    static let shared = Hotkeys()
    @Published private(set) var keys: [Tool: Shortcut] = [:]
    @Published private(set) var taken: Set<Tool> = []
    var pressed: (Tool) -> Void = { _ in }
    private var registered: [Tool: EventHotKeyRef] = [:]

    private init() {
        for t in Tool.allCases {
            let saved = Settings.shared.store.string(forKey: "hotkey\(t.rawValue)")
            keys[t] = saved.flatMap(Shortcut.init) ?? (saved == nil ? usual(t) : nil)
        }
    }
    func usual(_ t: Tool) -> Shortcut? { t.usualKey.map { Shortcut(key: $0, flags: [.control, .option]) } }

    func start() {
        var kind = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil, MemoryLayout<EventHotKeyID>.size, nil, &id)
            if let tool = Tool(rawValue: Int(id.id)) { DispatchQueue.main.async { Hotkeys.shared.pressed(tool) } }
            return noErr
        }, 1, &kind, nil, nil)
        Tool.allCases.forEach(register)
    }

    private func register(_ t: Tool) {
        if let old = registered.removeValue(forKey: t) { UnregisterEventHotKey(old) }
        taken.remove(t)
        guard let k = keys[t] else { return }
        var ref: EventHotKeyRef?
        let status = RegisterEventHotKey(UInt32(k.key), k.carbon, EventHotKeyID(signature: OSType(0x4D435031), id: UInt32(t.rawValue)), GetApplicationEventTarget(), 0, &ref)
        if status == noErr, let ref { registered[t] = ref } else { taken.insert(t) }
    }

    // False when another tool has that combination already.
    func set(_ t: Tool, _ k: Shortcut?) -> Bool {
        if let k, keys.contains(where: { $0.key != t && $0.value == k }) { return false }
        keys[t] = k
        if k == usual(t) { Settings.shared.store.removeObject(forKey: "hotkey\(t.rawValue)") } else { Settings.shared.store.set(k?.stored ?? "none", forKey: "hotkey\(t.rawValue)") }
        register(t)
        return !taken.contains(t)
    }

    func text(_ t: Tool) -> String { keys[t]?.text ?? "" }
}
