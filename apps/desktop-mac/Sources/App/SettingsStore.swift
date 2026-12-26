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

    public init() {}

    /// A file written by an older version lacks the newer keys: those keep their defaults.
    public init(from decoder: Decoder) throws {
        self.init()
        let box = try decoder.container(keyedBy: CodingKeys.self)
        let savedSkin: String = try box.decodeIfPresent(String.self, forKey: .skinId) ?? skinId
        let savedSize: Int = try box.decodeIfPresent(Int.self, forKey: .displaySizePx) ?? displaySizePx
        let savedVolume: Double = try box.decodeIfPresent(Double.self, forKey: .volume) ?? volume
        let savedOpacity: Double = try box.decodeIfPresent(Double.self, forKey: .opacity) ?? opacity
        skinId = savedSkin.isEmpty ? skinId : savedSkin
        displaySizePx = max(24, min(256, savedSize))
        volume = max(0.0, min(1.0, savedVolume))
        opacity = max(0.3, min(1.0, savedOpacity))
        mode = try box.decodeIfPresent(CursorMode.self, forKey: .mode) ?? mode
        soundEnabled = try box.decodeIfPresent(Bool.self, forKey: .soundEnabled) ?? soundEnabled
        language = try box.decodeIfPresent(AppLanguage.self, forKey: .language) ?? language
        enabled = try box.decodeIfPresent(Bool.self, forKey: .enabled) ?? enabled
        pointer = try box.decodeIfPresent(PointerToy.self, forKey: .pointer) ?? pointer
        hideOnFullScreen = try box.decodeIfPresent(Bool.self, forKey: .hideOnFullScreen) ?? hideOnFullScreen
        fadeWhileTyping = try box.decodeIfPresent(Bool.self, forKey: .fadeWhileTyping) ?? fadeWhileTyping
        reactToVolume = try box.decodeIfPresent(Bool.self, forKey: .reactToVolume) ?? reactToVolume
        hideFromCapture = try box.decodeIfPresent(Bool.self, forKey: .hideFromCapture) ?? hideFromCapture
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
