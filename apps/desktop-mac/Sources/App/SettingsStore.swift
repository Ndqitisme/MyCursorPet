import Foundation
import MyCursorPetCore
import MyCursorPetSkin

public struct AppSettings: Codable, Equatable, Sendable {
    public var skinId: String
    public var mode: CursorMode
    public var displaySizePx: Int
    public var soundEnabled: Bool
    public var volume: Double
    public var language: AppLanguage
    public var enabled: Bool

    public static let `default` = AppSettings(
        skinId: "snowball",
        mode: .companion,
        displaySizePx: 64,
        soundEnabled: true,
        volume: 0.8,
        language: .vi,
        enabled: true
    )

    public init(
        skinId: String = "snowball",
        mode: CursorMode = .companion,
        displaySizePx: Int = 64,
        soundEnabled: Bool = true,
        volume: Double = 0.8,
        language: AppLanguage = .vi,
        enabled: Bool = true
    ) {
        self.skinId = skinId
        self.mode = mode
        self.displaySizePx = max(24, min(256, displaySizePx))
        self.soundEnabled = soundEnabled
        self.volume = max(0.0, min(1.0, volume))
        self.language = language
        self.enabled = enabled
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
            return .default
        }
        return AppSettings(
            skinId: decoded.skinId.isEmpty ? "snowball" : decoded.skinId,
            mode: decoded.mode,
            displaySizePx: decoded.displaySizePx,
            soundEnabled: decoded.soundEnabled,
            volume: decoded.volume,
            language: decoded.language,
            enabled: decoded.enabled
        )
    }

    public func save(_ settings: AppSettings) {
        let dir = fileURL.deletingLastPathComponent()
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        guard let data = try? encoder.encode(settings) else { return }
        try? data.write(to: fileURL, options: [.atomic])
    }
}
