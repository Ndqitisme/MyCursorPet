import Foundation
import MyCursorPetCore
import MyCursorPetSkin

/// Toy drawn beside the pointer in companion mode. Pictures: `Resources/pointers/<rawValue>.png`.
public enum PointerToy: String, Codable, CaseIterable, Sendable {
    /// The macOS pointer alone.
    case arrow = "default"
    case laser
    case fish
    case yarn
    case feather
    case mouse
}

public struct AppSettings: Codable, Equatable, Sendable {
    public var skinId: String = "snowball"
    public var mode: CursorMode = .companion
    public var displaySizePx: Int = 64
    public var soundEnabled: Bool = true
    public var volume: Double = 0.8
    public var language: AppLanguage = .vi
    public var enabled: Bool = true
    public var opacity: Double = 1.0
    public var pointer: PointerToy = .arrow
    public var hideOnFullScreen: Bool = false
    public var fadeWhileTyping: Bool = true
    public var reactToVolume: Bool = true
    public var hideFromCapture: Bool = false
    public var allowSleep: Bool = true
    public var reducedMotion: Bool = false

    public init() {}

    /// Each field decodes independently: missing keys from older versions and single corrupt/unknown
    /// values fall back to defaults without wiping the rest of `settings.json`.
    public init(from decoder: Decoder) throws {
        self.init()
        let box = try decoder.container(keyedBy: CodingKeys.self)
        if let savedSkin = try? box.decode(String.self, forKey: .skinId), !savedSkin.isEmpty {
            skinId = savedSkin
        }
        if let savedSize = try? box.decode(Int.self, forKey: .displaySizePx) {
            displaySizePx = max(24, min(256, savedSize))
        }
        if let savedVolume = try? box.decode(Double.self, forKey: .volume), savedVolume.isFinite {
            volume = max(0.0, min(1.0, savedVolume))
        }
        if let savedOpacity = try? box.decode(Double.self, forKey: .opacity), savedOpacity.isFinite {
            opacity = max(0.3, min(1.0, savedOpacity))
        }
        if let savedMode = try? box.decode(CursorMode.self, forKey: .mode) {
            mode = savedMode
        }
        if let savedSound = try? box.decode(Bool.self, forKey: .soundEnabled) {
            soundEnabled = savedSound
        }
        if let savedLang = try? box.decode(AppLanguage.self, forKey: .language) {
            language = savedLang
        }
        if let savedEnabled = try? box.decode(Bool.self, forKey: .enabled) {
            enabled = savedEnabled
        }
        if let savedPointer = try? box.decode(PointerToy.self, forKey: .pointer) {
            pointer = savedPointer
        }
        if let savedFullScreen = try? box.decode(Bool.self, forKey: .hideOnFullScreen) {
            hideOnFullScreen = savedFullScreen
        }
        if let savedTyping = try? box.decode(Bool.self, forKey: .fadeWhileTyping) {
            fadeWhileTyping = savedTyping
        }
        if let savedReact = try? box.decode(Bool.self, forKey: .reactToVolume) {
            reactToVolume = savedReact
        }
        if let savedCapture = try? box.decode(Bool.self, forKey: .hideFromCapture) {
            hideFromCapture = savedCapture
        }
        if let savedAllowSleep = try? box.decode(Bool.self, forKey: .allowSleep) {
            allowSleep = savedAllowSleep
        }
        if let savedReducedMotion = try? box.decode(Bool.self, forKey: .reducedMotion) {
            reducedMotion = savedReducedMotion
        }
    }

    /// Run by `--logictest`: a file from version 1.0.0 keeps every value it has.
    static func oldFileStillLoads() -> Bool {
        let old = """
        {"displaySizePx": 96, "enabled": false, "language": "en", "mode": "replace", "skinId": "muc", "soundEnabled": false, "volume": 0.5}
        """
        var expected = AppSettings()
        expected.displaySizePx = 96
        expected.enabled = false
        expected.language = .en
        expected.mode = .replace
        expected.skinId = "muc"
        expected.soundEnabled = false
        expected.volume = 0.5
        let loaded: AppSettings? = try? JSONDecoder().decode(AppSettings.self, from: Data(old.utf8))
        return loaded == expected
    }

    /// Run by `--logictest`: one unknown enum or corrupt field falls back to default without wiping valid settings.
    static func corruptFieldPreservesOtherSettings() -> Bool {
        let mixed = """
        {"skinId": "muc", "language": "en", "pointer": "unknown_future_toy", "displaySizePx": "bad", "allowSleep": false, "reducedMotion": true, "volume": 0.4}
        """
        var expected = AppSettings()
        expected.skinId = "muc"
        expected.language = .en
        expected.pointer = .arrow
        expected.displaySizePx = 64
        expected.allowSleep = false
        expected.reducedMotion = true
        expected.volume = 0.4
        let loaded: AppSettings? = try? JSONDecoder().decode(AppSettings.self, from: Data(mixed.utf8))
        return loaded == expected
    }
}

/// Persists user settings atomically at `~/Library/Application Support/MyCursorPet/settings.json`.
public final class SettingsStore {
    public let fileURL: URL
    private let encoder: JSONEncoder
    private let decoder: JSONDecoder

    public init(fileURL: URL? = nil) {
        self.fileURL = fileURL ?? SkinLoader.userAppSupportDirectory.appendingPathComponent("settings.json")
        self.encoder = JSONEncoder()
        self.encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        self.decoder = JSONDecoder()
    }

    public func load() -> AppSettings {
        guard FileManager.default.fileExists(atPath: fileURL.path),
              let data = try? Data(contentsOf: fileURL),
              let decoded = try? decoder.decode(AppSettings.self, from: data) else {
            return AppSettings()
        }
        return decoded
    }

    public func save(_ settings: AppSettings) {
        let dir = fileURL.deletingLastPathComponent()
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        guard let data = try? encoder.encode(settings) else { return }
        try? data.write(to: fileURL, options: [.atomic])
    }
}
