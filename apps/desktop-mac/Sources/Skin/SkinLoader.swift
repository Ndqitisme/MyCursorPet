import CoreGraphics
import Foundation
import ImageIO
import MyCursorPetCore

// MARK: - Language & Manifest Models (packages/core-spec/schemas/manifest.schema.json v1.0.0)

public enum AppLanguage: String, Codable, CaseIterable, Sendable {
    case vi
    case en
}

public struct LocalizedText: Codable, Equatable, Sendable {
    public let vi: String
    public let en: String

    public init(vi: String, en: String) {
        self.vi = vi
        self.en = en
    }

    public func text(for language: AppLanguage) -> String {
        switch language {
        case .vi: return vi
        case .en: return en
        }
    }
}

public struct LocalizedLines: Codable, Equatable, Sendable {
    public let vi: [String]
    public let en: [String]

    public init(vi: [String], en: [String]) {
        self.vi = vi
        self.en = en
    }

    public func lines(for language: AppLanguage) -> [String] {
        switch language {
        case .vi: return vi.isEmpty ? en : vi
        case .en: return en.isEmpty ? vi : en
        }
    }
}

public struct Point2D: Codable, Equatable, Sendable {
    public let x: Double
    public let y: Double

    public init(x: Double, y: Double) {
        self.x = x
        self.y = y
    }
}

public struct OutlineTheme: Codable, Equatable, Sendable {
    public let innerHex: String
    public let outerHex: String
    public let innerWidthPx: Double?
    public let outerWidthPx: Double?
    public let shadowRgba: String

    public init(
        innerHex: String,
        outerHex: String,
        innerWidthPx: Double? = 1.5,
        outerWidthPx: Double? = 3.0,
        shadowRgba: String = "rgba(15, 23, 42, 0.16)"
    ) {
        self.innerHex = innerHex
        self.outerHex = outerHex
        self.innerWidthPx = innerWidthPx
        self.outerWidthPx = outerWidthPx
        self.shadowRgba = shadowRgba
    }
}

public struct PropSpec: Codable, Equatable, Sendable {
    public let id: String
    public let label: LocalizedText
    public let icon: String
    public let sprite: String
    public let displaySizePx: Int?
    public let anchor: Point2D?
}

public struct AnimationSpec: Codable, Equatable, Sendable {
    public let mode: String
    public let fps: Double
    public let loop: Bool
    public let frameCount: Int
    public let directional: Bool
    public let directions: [String]?
    public let mirrorMap: [String: String]?
    public let expression: String?
    public let effect: String?
    public let sound: String?
    public let sheetPath: String?
}

public struct ActClip: Codable, Equatable, Sendable {
    public let fps: Double
    public let loop: Bool
    public let frameCount: Int
    public let directional: Bool
    public let effect: String?
    public let sound: String?
}

public struct ActsSpec: Codable, Equatable, Sendable {
    public let atlasPath: String
    public let clips: [String: ActClip]
}

public struct SkinManifest: Codable, Equatable, Sendable {
    public let schemaVersion: String
    public let id: String
    public let version: String
    public let author: String?
    public let license: String?
    public let homepage: String?
    public let tags: [String]?
    public let name: LocalizedText
    public let description: LocalizedText
    public let accentColorHex: String?
    public let avatar: String?
    public let defaultMode: String
    public let companionOffsetPx: Point2D?
    public let hotspotAnchor: Point2D
    public let displaySizePx: Int
    public let outlineTheme: OutlineTheme
    public let atlasPath: String?
    public let rigPath: String?
    public let prop: PropSpec
    public let actionLabels: [String: LocalizedText]
    public let speechLines: LocalizedLines
    public let stateSpeechLines: [String: LocalizedLines]?
    public let soundSynthPreset: String?
    public let volumeScale: Double?
    public let sounds: [String: String]
    public let animations: [String: AnimationSpec]
    /// Optional extra movements played on top of the 17 states.
    public let acts: ActsSpec?

    public var resolvedCompanionOffset: Point2D {
        companionOffsetPx ?? Point2D(x: 30.0, y: 4.0)
    }

    /// Fraction of `displaySizePx` between the pet's visual middle and its ground-contact baseline.
    public var resolvedFeetDipRatio: Double {
        let anchorY = hotspotAnchor.y.isFinite ? hotspotAnchor.y : 0.875
        return max(0.15, min(0.45, anchorY - 0.5))
    }

    public var resolvedAtlasPath: String {
        atlasPath ?? "atlas/atlas.json"
    }

    public var resolvedVolumeScale: Float {
        let raw = volumeScale ?? 1.0
        return Float(max(0.0, min(1.0, raw)))
    }

    public var resolvedDefaultMode: CursorMode {
        CursorMode(rawValue: defaultMode) ?? .companion
    }

    public func speechLines(for state: PetState, language: AppLanguage) -> [String] {
        if let perState = stateSpeechLines?[state.rawValue] {
            let specific = perState.lines(for: language)
            if !specific.isEmpty {
                return specific
            }
        }
        return speechLines.lines(for: language)
    }

    public func actionLabel(for state: PetState, language: AppLanguage) -> String {
        if let localized = actionLabels[state.rawValue] {
            return localized.text(for: language)
        }
        return state.rawValue
    }
}

// MARK: - Atlas Models (packages/core-spec/schemas/atlas.schema.json v1.0.0)

public struct AtlasFrameRect: Codable, Equatable, Sendable {
    public let index: Int
    public let x: Int
    public let y: Int
    public let w: Int
    public let h: Int
    public let anchorX: Double
    public let anchorY: Double
    public let trimmed: Bool?
    public let sourceW: Int?
    public let sourceH: Int?
    public let offsetX: Int?
    public let offsetY: Int?
    public let durationMs: Double?
}

public struct AtlasData: Codable, Equatable, Sendable {
    public let schemaVersion: String
    public let skinId: String
    public let imageWebp: String
    public let imagePng: String
    public let atlasWidth: Int
    public let atlasHeight: Int
    public let frameWidth: Int
    public let frameHeight: Int
    public let baselineY: Double
    public let baselineTolerancePx: Double?
    public let paddingPx: Int?
    public let pixelRatio: Double?
    public let alphaCutoff: Int?
    public let generatedAt: String?
    public let frames: [String: [String: [AtlasFrameRect]]]
}

// MARK: - Loaded Skin Runtime Representation

public struct ResolvedSpriteFrame {
    public let image: CGImage
    public let rect: AtlasFrameRect
    public let frameWidth: Int
    public let frameHeight: Int
    public let baselineY: Double
    public let flipX: Bool
    public let frameCount: Int
}

public enum SkinSource: String, Sendable {
    case userInstalled
    case appBundle
    case workspace
}

public struct SkinSummary: Equatable, Sendable {
    public let id: String
    public let name: LocalizedText
    public let rootURL: URL
    public let source: SkinSource
}

public final class LoadedSkin {
    public let id: String
    public let rootURL: URL
    public let manifest: SkinManifest
    public let atlas: AtlasData?
    public let atlasImage: CGImage?
    public let propImage: CGImage?
    public let avatarImage: CGImage?
    public let soundURLs: [String: URL]
    /// Length in ms of each extra movement this skin can really draw.
    public let actDurations: [PetAct: Double]
    private let actsAtlas: AtlasData?
    private let actsImage: CGImage?

    private var croppedFrameCache: [String: CGImage] = [:]

    public init(
        rootURL: URL,
        manifest: SkinManifest,
        atlas: AtlasData?,
        atlasImage: CGImage?,
        propImage: CGImage?,
        avatarImage: CGImage?,
        soundURLs: [String: URL],
        actsAtlas: AtlasData? = nil,
        actsImage: CGImage? = nil
    ) {
        self.id = manifest.id
        self.rootURL = rootURL
        self.manifest = manifest
        self.atlas = atlas
        self.atlasImage = atlasImage
        self.propImage = propImage
        self.avatarImage = avatarImage
        self.soundURLs = soundURLs
        self.actsAtlas = actsAtlas
        self.actsImage = actsImage
        var durations: [PetAct: Double] = [:]
        if let actsAtlas, actsImage != nil {
            for (name, clip) in manifest.acts?.clips ?? [:] {
                guard let act = PetAct(rawValue: name), clip.fps > 0, actsAtlas.frames[name]?["S"]?.isEmpty == false else { continue }
                durations[act] = Double(clip.frameCount) / clip.fps * 1000
            }
        }
        self.actDurations = durations
    }

    /// Deterministic fallback direction order (avoids hash-randomized `Dictionary.values.first`).
    private static let deterministicDirectionOrder: [String] = ["S", "SW", "W", "NW", "N", "NE", "E", "SE"]

    private static func firstNonEmptySequence(in views: [String: [AtlasFrameRect]]) -> [AtlasFrameRect]? {
        for key in deterministicDirectionOrder {
            if let seq = views[key], !seq.isEmpty {
                return seq
            }
        }
        for key in views.keys.sorted() {
            if let seq = views[key], !seq.isEmpty {
                return seq
            }
        }
        return nil
    }

    private static func resolveSequence(
        in views: [String: [AtlasFrameRect]],
        direction: PetDirection,
        isDirectional: Bool,
        mirrorMap: [String: String]?
    ) -> (frames: [AtlasFrameRect], flipX: Bool)? {
        guard !views.isEmpty else { return nil }

        if !isDirectional {
            if let front = views["S"], !front.isEmpty {
                return (front, false)
            }
            if let fallback = firstNonEmptySequence(in: views) {
                return (fallback, false)
            }
            return nil
        }

        // 1. Prefer native exact direction frames first (supports full 8-direction custom packs)
        if let native = views[direction.rawValue], !native.isEmpty {
            return (native, false)
        }

        // 2. Explicit mirrorMap entry (guard identity mapping: only mirror when source != target)
        if let mapped = mirrorMap?[direction.rawValue],
           let mirrored = views[mapped], !mirrored.isEmpty {
            return (mirrored, mapped != direction.rawValue)
        }

        // 3. Canonical 5-view mapping (SE->SW, E->W, NE->NW with flipX)
        if let canonical = views[direction.canonicalView.rawValue], !canonical.isEmpty {
            return (canonical, direction.flipX)
        }

        // 4. Deterministic fallback within the same view map
        if let fallback = firstNonEmptySequence(in: views) {
            return (fallback, direction.flipX)
        }

        return nil
    }

    public func actFrame(_ act: PetAct, direction: PetDirection, elapsedMs: Double) -> ResolvedSpriteFrame? {
        guard let actsAtlas, let actsImage,
              let clip = manifest.acts?.clips[act.rawValue],
              let views = actsAtlas.frames[act.rawValue],
              let resolved = Self.resolveSequence(
                  in: views,
                  direction: direction,
                  isDirectional: clip.directional,
                  mirrorMap: nil
              ) else { return nil }
        let rect = resolved.frames[resolveFrameIndex(frames: resolved.frames, elapsedMs: elapsedMs, fps: clip.fps, loop: clip.loop)]
        guard let cropped = croppedImage(from: actsImage, rect: rect, sheet: "acts") else { return nil }
        return ResolvedSpriteFrame(
            image: cropped,
            rect: rect,
            frameWidth: actsAtlas.frameWidth,
            frameHeight: actsAtlas.frameHeight,
            baselineY: actsAtlas.baselineY,
            flipX: resolved.flipX,
            frameCount: resolved.frames.count
        )
    }

    public func frame(
        for state: PetState,
        direction: PetDirection,
        elapsedMs: Double,
        rollAngleDeg: Double? = nil
    ) -> ResolvedSpriteFrame? {
        guard let atlas, let atlasImage else { return nil }

        let animSpec = manifest.animations[state.rawValue]
        let isDirectional = animSpec?.directional ?? true

        // Deterministic fallback hierarchy: own state views -> idle views -> lexicographically first atlas state
        let resolved: (frames: [AtlasFrameRect], flipX: Bool)?
        if let ownViews = atlas.frames[state.rawValue],
           let own = Self.resolveSequence(
               in: ownViews,
               direction: direction,
               isDirectional: isDirectional,
               mirrorMap: animSpec?.mirrorMap
           ) {
            resolved = own
        } else if let idleViews = atlas.frames[PetState.idle.rawValue],
                  let idleResolved = Self.resolveSequence(
                      in: idleViews,
                      direction: direction,
                      isDirectional: manifest.animations[PetState.idle.rawValue]?.directional ?? true,
                      mirrorMap: manifest.animations[PetState.idle.rawValue]?.mirrorMap
                  ) {
            resolved = idleResolved
        } else {
            var anyFallback: (frames: [AtlasFrameRect], flipX: Bool)? = nil
            for stateKey in atlas.frames.keys.sorted() {
                if let views = atlas.frames[stateKey],
                   let seq = Self.firstNonEmptySequence(in: views) {
                    anyFallback = (seq, isDirectional && direction.flipX)
                    break
                }
            }
            resolved = anyFallback
        }

        guard let (frames, shouldFlipX) = resolved, !frames.isEmpty else { return nil }

        let shouldLoop = animSpec?.loop ?? state.isLooping
        let fps = resolvePlaybackFps(for: state, animSpec: animSpec, frameCount: frames.count, loop: shouldLoop)
        let frameIndex: Int
        if state == .roll, frames.count >= 12, let angleDeg = rollAngleDeg {
            // True 3D somersault clips (>= 12 frames): scrub frame directly from scroll angle (1:1 scroll coupling).
            let wrapped = angleDeg.truncatingRemainder(dividingBy: 360.0)
            let positive = wrapped < 0 ? wrapped + 360.0 : wrapped
            frameIndex = Int(floor((positive / 360.0) * Double(frames.count))) % frames.count
        } else {
            frameIndex = resolveFrameIndex(frames: frames, elapsedMs: elapsedMs, fps: fps, loop: shouldLoop)
        }
        let rect = frames[frameIndex]

        guard let cropped = croppedImage(from: atlasImage, rect: rect, sheet: "atlas") else {
            return nil
        }

        return ResolvedSpriteFrame(
            image: cropped,
            rect: rect,
            frameWidth: atlas.frameWidth,
            frameHeight: atlas.frameHeight,
            baselineY: atlas.baselineY,
            flipX: shouldFlipX,
            frameCount: frames.count
        )
    }

    /// Computes natural sprite-atlas playback FPS.
    /// Sheet animations honor their authored `fps` directly; `mode: "rig"` animations that specify
    /// `fps: 60` for procedural interpolation are paced smoothly across their baked atlas keyframes.
    private func resolvePlaybackFps(
        for state: PetState,
        animSpec: AnimationSpec?,
        frameCount: Int,
        loop: Bool
    ) -> Double {
        let rawFps = max(1.0, animSpec?.fps ?? 12.0)
        guard animSpec?.mode == "rig", rawFps > 24.0, frameCount > 1 else {
            return rawFps
        }
        if !loop, let durMs = state.defaultDurationMs, durMs > 0 {
            return max(2.0, Double(frameCount) / (durMs / 1000.0))
        }
        switch state {
        case .idle, .sit, .lie_down, .sleep:
            return min(rawFps, 6.0)
        case .run:
            return min(rawFps, 15.0)
        default:
            return min(rawFps, 12.0)
        }
    }

    private func resolveFrameIndex(
        frames: [AtlasFrameRect],
        elapsedMs: Double,
        fps: Double,
        loop: Bool
    ) -> Int {
        guard frames.count > 1 else { return 0 }
        let safeElapsed = max(0.0, elapsedMs)
        let hasPerFrameDuration = frames.contains { ($0.durationMs ?? 0) > 0 }

        if hasPerFrameDuration {
            let defaultMs = 1000.0 / fps
            let totalDuration = frames.reduce(0.0) { $0 + ($1.durationMs ?? defaultMs) }
            guard totalDuration > 0 else { return 0 }
            let targetTime: Double
            if loop {
                targetTime = safeElapsed.truncatingRemainder(dividingBy: totalDuration)
            } else if safeElapsed >= totalDuration {
                return frames.count - 1
            } else {
                targetTime = safeElapsed
            }
            var acc: Double = 0
            for (idx, frame) in frames.enumerated() {
                acc += (frame.durationMs ?? defaultMs)
                if targetTime < acc {
                    return idx
                }
            }
            return frames.count - 1
        }

        let rawIdx = Int(floor((safeElapsed / 1000.0) * fps))
        if loop {
            return rawIdx % frames.count
        }
        return min(rawIdx, frames.count - 1)
    }

    private func croppedImage(from image: CGImage, rect: AtlasFrameRect, sheet: String) -> CGImage? {
        guard rect.w > 0, rect.h > 0,
              rect.x >= 0, rect.y >= 0,
              rect.x + rect.w <= image.width,
              rect.y + rect.h <= image.height else {
            return nil
        }
        let cacheKey = "\(sheet)_\(rect.x)_\(rect.y)_\(rect.w)_\(rect.h)"
        if let cached = croppedFrameCache[cacheKey] {
            return cached
        }
        let cgRect = CGRect(x: rect.x, y: rect.y, width: rect.w, height: rect.h)
        guard let cropped = image.cropping(to: cgRect) else {
            return nil
        }
        croppedFrameCache[cacheKey] = cropped
        return cropped
    }

    /// Creates a safe synthetic fallback skin if no skin directory is found on disk.
    public static func makeBuiltInFallback() -> LoadedSkin {
        var actionLabels: [String: LocalizedText] = [:]
        var animations: [String: AnimationSpec] = [:]
        for state in PetState.allCases {
            actionLabels[state.rawValue] = LocalizedText(vi: state.rawValue, en: state.rawValue)
            animations[state.rawValue] = AnimationSpec(
                mode: "sheet",
                fps: 12,
                loop: state.isLooping,
                frameCount: 1,
                directional: true,
                directions: ["S", "SW", "W", "NW", "N"],
                mirrorMap: ["SE": "SW", "E": "W", "NE": "NW"],
                expression: state.expression.rawValue,
                effect: state.effect.rawValue,
                sound: state.entrySound,
                sheetPath: nil
            )
        }
        let manifest = SkinManifest(
            schemaVersion: "1.0.0",
            id: "snowball-fallback",
            version: "1.0.0",
            author: "MyCursorPet",
            license: "MIT",
            homepage: nil,
            tags: ["fallback"],
            name: LocalizedText(vi: "Snowball (Dự phòng)", en: "Snowball (Fallback)"),
            description: LocalizedText(vi: "Thỏ trắng dự phòng khi chưa tìm thấy thư mục skins/.", en: "Fallback bunny when skins/ folder is unavailable."),
            accentColorHex: "#F97316",
            avatar: nil,
            defaultMode: "companion",
            companionOffsetPx: Point2D(x: 30, y: 4),
            hotspotAnchor: Point2D(x: 0.5, y: 0.88),
            displaySizePx: 64,
            outlineTheme: OutlineTheme(innerHex: "#2A303C", outerHex: "#FFFFFF", shadowRgba: "rgba(15, 23, 42, 0.16)"),
            atlasPath: nil,
            rigPath: nil,
            prop: PropSpec(
                id: "carrot",
                label: LocalizedText(vi: "Củ cà rốt", en: "Carrot"),
                icon: "props/carrot_icon.png",
                sprite: "props/carrot.png",
                displaySizePx: 36,
                anchor: Point2D(x: 0.5, y: 0.5)
            ),
            actionLabels: actionLabels,
            speechLines: LocalizedLines(
                vi: ["XÙ BÔNG ĐÂY!", "GRRR!", "CÀ RỐT ĐÂU!"],
                en: ["FLUFFY!", "GRRR!", "CARROT!"]
            ),
            stateSpeechLines: nil,
            soundSynthPreset: "bunny",
            volumeScale: 0.85,
            sounds: [:],
            animations: animations,
            acts: nil
        )
        return LoadedSkin(
            rootURL: SkinLoader.userSkinsDirectory,
            manifest: manifest,
            atlas: nil,
            atlasImage: nil,
            propImage: nil,
            avatarImage: nil,
            soundURLs: [:]
        )
    }
}

// MARK: - SkinLoader & Safe .petpack ZIP Importer

public enum SkinLoaderError: LocalizedError {
    case manifestNotFound(URL)
    case invalidSkinId(String)
    case unsafeRelativePath(String)
    case unsupportedArchive(String)
    case archiveInspectFailed(String)
    case archiveUnsafeEntry(String)
    case archiveExtractFailed(String)
    case atlasImageUnreadable

    public var errorDescription: String? {
        switch self {
        case .manifestNotFound(let url):
            return "Missing manifest.json at \(url.path)"
        case .invalidSkinId(let id):
            return "Invalid skin id '\(id)' (must be lowercase kebab-case)"
        case .unsafeRelativePath(let rel):
            return "Blocked unsafe relative path '\(rel)'"
        case .unsupportedArchive(let msg):
            return "Unsupported .petpack archive: \(msg)"
        case .archiveInspectFailed(let msg):
            return "Failed to inspect archive: \(msg)"
        case .archiveUnsafeEntry(let entry):
            return "Blocked unsafe archive entry (zip-slip protection): \(entry)"
        case .archiveExtractFailed(let msg):
            return "Failed to extract .petpack archive: \(msg)"
        case .atlasImageUnreadable:
            return "The atlas image in this .petpack could not be read"
        }
    }
}

public final class SkinLoader {
    public static var userAppSupportDirectory: URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support", isDirectory: true)
        return base.appendingPathComponent("MyCursorPet", isDirectory: true)
    }

    public static var userSkinsDirectory: URL {
        userAppSupportDirectory.appendingPathComponent("skins", isDirectory: true)
    }

    private let decoder = JSONDecoder()

    public init() {}

    public func ensureUserSkinsDirectory() {
        try? FileManager.default.createDirectory(at: Self.userSkinsDirectory, withIntermediateDirectories: true)
    }

    /// Returns candidate skin directories ordered from highest priority (user-installed) to workspace fallback.
    public func searchDirectories() -> [(url: URL, source: SkinSource)] {
        var result: [(url: URL, source: SkinSource)] = []
        var seenPaths = Set<String>()

        func appendIfUnique(_ url: URL, source: SkinSource) {
            let std = url.standardizedFileURL
            if seenPaths.insert(std.path).inserted {
                result.append((url: std, source: source))
            }
        }

        // 1. User Application Support skins (highest priority)
        appendIfUnique(Self.userSkinsDirectory, source: .userInstalled)

        // 2. App Bundle Resources/skins
        if let bundleResources = Bundle.main.resourceURL {
            appendIfUnique(bundleResources.appendingPathComponent("skins", isDirectory: true), source: .appBundle)
        }

        // 3. Adjacent to executable and ancestor project roots (handles swift run & repo dev)
        let anchors = [
            URL(fileURLWithPath: CommandLine.arguments[0]).deletingLastPathComponent(),
            URL(fileURLWithPath: FileManager.default.currentDirectoryPath),
        ]
        for anchor in anchors {
            var current = anchor.standardizedFileURL
            for _ in 0..<8 {
                let candidate = current.appendingPathComponent("skins", isDirectory: true)
                var isDir: ObjCBool = false
                if FileManager.default.fileExists(atPath: candidate.path, isDirectory: &isDir), isDir.boolValue {
                    appendIfUnique(candidate, source: .workspace)
                }
                let parent = current.deletingLastPathComponent()
                if parent.path == current.path { break }
                current = parent
            }
        }

        return result
    }

    /// Discovers all valid skin directories across all search roots (deduplicated by manifest.id).
    public func discoverSkins() -> [SkinSummary] {
        let fm = FileManager.default
        var found: [SkinSummary] = []
        var seenIds = Set<String>()

        for (dirURL, source) in searchDirectories() {
            guard let entries = try? fm.contentsOfDirectory(
                at: dirURL,
                includingPropertiesForKeys: [.isDirectoryKey],
                options: [.skipsHiddenFiles]
            ) else {
                continue
            }

            let sortedEntries = entries.sorted { $0.lastPathComponent < $1.lastPathComponent }
            for entry in sortedEntries {
                let values = try? entry.resourceValues(forKeys: [.isDirectoryKey])
                guard values?.isDirectory == true else { continue }
                let manifestURL = entry.appendingPathComponent("manifest.json")
                guard fm.fileExists(atPath: manifestURL.path) else { continue }
                guard let data = try? Data(contentsOf: manifestURL),
                      let manifest = try? decoder.decode(SkinManifest.self, from: data),
                      Self.isValidSkinId(manifest.id) else {
                    continue
                }
                if seenIds.insert(manifest.id).inserted {
                    found.append(SkinSummary(id: manifest.id, name: manifest.name, rootURL: entry, source: source))
                }
            }
        }

        // Put snowball first when present for consistent UX
        return found.sorted { lhs, rhs in
            if lhs.id == "snowball" && rhs.id != "snowball" { return true }
            if rhs.id == "snowball" && lhs.id != "snowball" { return false }
            return lhs.id < rhs.id
        }
    }

    public func loadSkin(id: String) -> LoadedSkin? {
        let summaries = discoverSkins()
        if let exact = summaries.first(where: { $0.id == id }),
           let loaded = try? loadSkin(at: exact.rootURL) {
            return loaded
        }
        if let first = summaries.first,
           let loaded = try? loadSkin(at: first.rootURL) {
            return loaded
        }
        return nil
    }

    public func loadSkin(at rootURL: URL) throws -> LoadedSkin {
        let manifestURL = rootURL.appendingPathComponent("manifest.json")
        guard FileManager.default.fileExists(atPath: manifestURL.path) else {
            throw SkinLoaderError.manifestNotFound(manifestURL)
        }
        let manifestData = try Data(contentsOf: manifestURL)
        let manifest = try decoder.decode(SkinManifest.self, from: manifestData)

        guard Self.isValidSkinId(manifest.id) else {
            throw SkinLoaderError.invalidSkinId(manifest.id)
        }

        // Load atlas JSON + PNG/WebP sprite sheet
        let (loadedAtlas, loadedAtlasImage) = loadAtlas(manifest.resolvedAtlasPath, in: rootURL)
        let (actsAtlas, actsImage): (AtlasData?, CGImage?) = manifest.acts.map { loadAtlas($0.atlasPath, in: rootURL) } ?? (nil, nil)

        // Load prop sprite & optional avatar
        var propImage: CGImage? = nil
        if Self.isSafeRelativePath(manifest.prop.sprite) {
            propImage = Self.loadCGImage(from: rootURL.appendingPathComponent(manifest.prop.sprite))
        }

        var avatarImage: CGImage? = nil
        if let avatarRel = manifest.avatar, Self.isSafeRelativePath(avatarRel) {
            avatarImage = Self.loadCGImage(from: rootURL.appendingPathComponent(avatarRel))
        }

        // Resolve valid sound URLs
        var soundURLs: [String: URL] = [:]
        for (cue, relPath) in manifest.sounds {
            guard Self.isSafeRelativePath(relPath) else { continue }
            let url = rootURL.appendingPathComponent(relPath)
            if FileManager.default.fileExists(atPath: url.path) {
                soundURLs[cue] = url
            }
        }

        return LoadedSkin(
            rootURL: rootURL,
            manifest: manifest,
            atlas: loadedAtlas,
            atlasImage: loadedAtlasImage,
            propImage: propImage,
            avatarImage: avatarImage,
            soundURLs: soundURLs,
            actsAtlas: actsAtlas,
            actsImage: actsImage
        )
    }

    private func loadAtlas(_ relativePath: String, in rootURL: URL) -> (AtlasData?, CGImage?) {
        guard Self.isSafeRelativePath(relativePath) else { return (nil, nil) }
        let atlasURL = rootURL.appendingPathComponent(relativePath)
        guard let data = try? Data(contentsOf: atlasURL),
              let atlas = try? decoder.decode(AtlasData.self, from: data) else { return (nil, nil) }
        let directory = atlasURL.deletingLastPathComponent()
        for name in [atlas.imagePng, atlas.imageWebp] where Self.isSafeRelativePath(name) {
            if let image = Self.loadCGImage(from: directory.appendingPathComponent(name)) { return (atlas, image) }
        }
        return (atlas, nil)
    }

    /// Safely validates and installs a `.petpack` (ZIP) into `~/Library/Application Support/MyCursorPet/skins/<id>/`.
    /// Defends against Zip-Slip (`..`, absolute paths, Unicode line-separator smuggling, control chars),
    /// symlinks (pre-scan via `zipinfo -l` + per-entry `unzip -p` streaming + post-extract `lstat` scan),
    /// encrypted archives (`B`/`T` flag rejection + `-P ""` + `FileHandle.nullDevice` stdin),
    /// ZIP-bombs (live streaming byte counters: manifest <= 2 MB, single file <= 32 MB, total <= 128 MB, <= 512 entries),
    /// and pipe deadlocks.
    public func installPetPack(from archiveURL: URL) throws -> LoadedSkin {
        let maxEntries = 512
        let maxManifestBytes: UInt64 = 2 * 1024 * 1024
        let maxSingleFileBytes: UInt64 = 32 * 1024 * 1024
        let maxTotalBytes: UInt64 = 128 * 1024 * 1024
        let fm = FileManager.default

        guard fm.fileExists(atPath: archiveURL.path) else {
            throw SkinLoaderError.unsupportedArchive("File does not exist: \(archiveURL.path)")
        }

        // 1. Pre-extraction long-listing audit via `/usr/bin/zipinfo -l` (ASCII `\n` split only)
        let inspectedEntries = try inspectZipEntriesLong(archiveURL: archiveURL)
        guard !inspectedEntries.isEmpty else {
            throw SkinLoaderError.unsupportedArchive("Archive contains no entries")
        }
        guard inspectedEntries.count <= maxEntries else {
            throw SkinLoaderError.unsupportedArchive("Archive exceeds maximum \(maxEntries) entries (\(inspectedEntries.count))")
        }

        var declaredTotalBytes: UInt64 = 0
        var seenNormalizedPaths = Set<String>()
        var validatedEntries: [ZipEntryMetadata] = []

        for entry in inspectedEntries {
            // Reject encrypted entries (Info-ZIP marks encrypted entries with uppercase `T` or `B` in flags column)
            if entry.isEncrypted {
                throw SkinLoaderError.unsupportedArchive("Encrypted .petpack archives are not supported: \(entry.path)")
            }

            // Reject symlinks (`l...`) and special Unix device/FIFO/socket modes; allow only regular files (`-`), dirs (`d`), or unmapped FAT (`?`)
            guard let modeChar = entry.permissions.first else {
                throw SkinLoaderError.archiveUnsafeEntry(entry.path)
            }
            if modeChar == "l" || modeChar == "L" {
                throw SkinLoaderError.archiveUnsafeEntry("Symlink entry blocked: \(entry.path)")
            }
            if modeChar != "-" && modeChar != "d" && modeChar != "?" {
                throw SkinLoaderError.archiveUnsafeEntry("Unsupported file mode '\(entry.permissions)' for \(entry.path)")
            }

            // Strict path validation (blocks control chars, Unicode newlines, Zip-Slip, flag/glob injection)
            try Self.validateArchiveEntryPath(entry.path)

            let normalizedKey = entry.path.trimmingCharacters(in: CharacterSet(charactersIn: "/")).lowercased()
            if !normalizedKey.isEmpty && !seenNormalizedPaths.insert(normalizedKey).inserted {
                throw SkinLoaderError.archiveUnsafeEntry("Duplicate archive entry path: \(entry.path)")
            }

            // Skip macOS Finder metadata entries without extracting
            if Self.isMacOSMetadataEntry(entry.path) {
                continue
            }

            let isDirectory = (modeChar == "d") || entry.path.hasSuffix("/")
            if !isDirectory {
                let entryLimit = Self.isManifestEntryPath(entry.path) ? maxManifestBytes : maxSingleFileBytes
                if entry.uncompressedBytes > entryLimit {
                    throw SkinLoaderError.unsupportedArchive(
                        "Entry '\(entry.path)' exceeds size limit (\(entryLimit / (1024 * 1024)) MB)"
                    )
                }
                let (nextTotal, overflow) = declaredTotalBytes.addingReportingOverflow(entry.uncompressedBytes)
                if overflow || nextTotal > maxTotalBytes {
                    throw SkinLoaderError.unsupportedArchive("Archive uncompressed size exceeds 128 MB limit")
                }
                declaredTotalBytes = nextTotal
            }

            validatedEntries.append(entry)
        }

        // 2. Extract each validated entry via streaming `/usr/bin/unzip -p -P ""` with live real-byte caps
        ensureUserSkinsDirectory()
        let stagingRoot = Self.userAppSupportDirectory
            .appendingPathComponent(".staging", isDirectory: true)
            .appendingPathComponent(UUID().uuidString, isDirectory: true)
        try fm.createDirectory(at: stagingRoot, withIntermediateDirectories: true)
        defer {
            try? fm.removeItem(at: stagingRoot)
        }

        let canonicalStaging = stagingRoot.resolvingSymlinksInPath().standardizedFileURL.path
        let stagingPrefix = canonicalStaging.hasSuffix("/") ? canonicalStaging : canonicalStaging + "/"
        var actualTotalExtractedBytes: UInt64 = 0

        for entry in validatedEntries {
            let isDirectory = (entry.permissions.first == "d") || entry.path.hasSuffix("/")
            let cleanRelative = entry.path.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            guard !cleanRelative.isEmpty else { continue }

            let destURL = stagingRoot.appendingPathComponent(cleanRelative)
            let parentURL = destURL.deletingLastPathComponent()

            if isDirectory {
                try fm.createDirectory(at: destURL, withIntermediateDirectories: true)
                let resolvedDir = destURL.resolvingSymlinksInPath().standardizedFileURL.path
                if resolvedDir != canonicalStaging && !resolvedDir.hasPrefix(stagingPrefix) {
                    throw SkinLoaderError.archiveUnsafeEntry("Directory escaped staging root: \(entry.path)")
                }
                continue
            }

            try fm.createDirectory(at: parentURL, withIntermediateDirectories: true)
            let resolvedParent = parentURL.resolvingSymlinksInPath().standardizedFileURL.path
            if resolvedParent != canonicalStaging && !resolvedParent.hasPrefix(stagingPrefix) {
                throw SkinLoaderError.archiveUnsafeEntry("Parent path escaped staging root: \(entry.path)")
            }

            let entryLimit = Self.isManifestEntryPath(entry.path) ? maxManifestBytes : maxSingleFileBytes
            let remainingTotalBudget = maxTotalBytes >= actualTotalExtractedBytes
                ? (maxTotalBytes - actualTotalExtractedBytes)
                : 0
            let effectiveLimit = min(entryLimit, remainingTotalBudget)

            let bytesWritten = try extractEntryStreaming(
                archiveURL: archiveURL,
                entryPath: entry.path,
                destinationURL: destURL,
                maxBytes: effectiveLimit
            )

            let (nextActualTotal, overflow) = actualTotalExtractedBytes.addingReportingOverflow(bytesWritten)
            if overflow || nextActualTotal > maxTotalBytes {
                throw SkinLoaderError.unsupportedArchive("Extracted archive exceeds 128 MB real byte budget")
            }
            actualTotalExtractedBytes = nextActualTotal
        }

        // 3. Defense-in-depth post-extraction filesystem audit via lstat (`attributesOfItem`)
        try verifyExtractedStagingTree(
            stagingRoot: stagingRoot,
            maxEntries: maxEntries,
            maxTotalBytes: maxTotalBytes
        )

        // 4. Locate manifest.json (at archive root or inside a single top-level directory)
        let candidateSkinRoot: URL
        let directManifest = stagingRoot.appendingPathComponent("manifest.json")
        if fm.fileExists(atPath: directManifest.path) {
            candidateSkinRoot = stagingRoot
        } else {
            let children = (try? fm.contentsOfDirectory(
                at: stagingRoot,
                includingPropertiesForKeys: [.isDirectoryKey],
                options: [.skipsHiddenFiles]
            )) ?? []
            let dirs = children.filter { url in
                url.lastPathComponent != "__MACOSX" &&
                (try? url.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true
            }
            guard dirs.count == 1,
                  fm.fileExists(atPath: dirs[0].appendingPathComponent("manifest.json").path) else {
                throw SkinLoaderError.manifestNotFound(directManifest)
            }
            candidateSkinRoot = dirs[0]
        }

        // 5. Validate manifest before atomically replacing destination in user skins directory
        let validated = try loadSkin(at: candidateSkinRoot)
        guard validated.atlasImage != nil else {
            throw SkinLoaderError.atlasImageUnreadable
        }
        let destination = Self.userSkinsDirectory.appendingPathComponent(validated.id, isDirectory: true)
        let backup = Self.userAppSupportDirectory
            .appendingPathComponent(".staging", isDirectory: true)
            .appendingPathComponent("backup-\(validated.id)-\(UUID().uuidString)", isDirectory: true)

        var movedExisting = false
        if fm.fileExists(atPath: destination.path) {
            try fm.moveItem(at: destination, to: backup)
            movedExisting = true
        }

        do {
            try fm.moveItem(at: candidateSkinRoot, to: destination)
            if movedExisting {
                try? fm.removeItem(at: backup)
            }
        } catch {
            if movedExisting && fm.fileExists(atPath: backup.path) {
                try? fm.moveItem(at: backup, to: destination)
            }
            throw error
        }

        return try loadSkin(at: destination)
    }

    // MARK: - Path Validation & Image / Process Helpers

    public static func isValidSkinId(_ id: String) -> Bool {
        guard id.count >= 2 && id.count <= 48 else { return false }
        return id.range(of: "^[a-z0-9]+(?:-[a-z0-9]+)*$", options: .regularExpression) != nil
    }

    public static func isSafeRelativePath(_ path: String) -> Bool {
        guard !path.isEmpty else { return false }
        if path.hasPrefix("/") || path.hasPrefix("\\") || path.contains("\\") || path.contains(":") {
            return false
        }
        let segments = path.split(separator: "/")
        if segments.contains("..") {
            return false
        }
        return path.range(of: "^[A-Za-z0-9._/-]+$", options: .regularExpression) != nil
    }

    public static func loadCGImage(from url: URL) -> CGImage? {
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return CGImageSourceCreateImageAtIndex(source, 0, nil)
    }

    private struct ZipEntryMetadata {
        let permissions: String
        let uncompressedBytes: UInt64
        let flags: String
        let path: String

        /// Info-ZIP `zipinfo -l` marks encrypted entries with an uppercase `T` or `B` in the flags column.
        var isEncrypted: Bool {
            guard let first = flags.first else { return false }
            return first == "T" || first == "B"
        }
    }

    private final class SendableDataBox: @unchecked Sendable {
        var data = Data()
        var exceededCap = false
    }

    public static func validateArchiveEntryPath(_ path: String) throws {
        guard !path.isEmpty else {
            throw SkinLoaderError.archiveUnsafeEntry("<empty>")
        }
        // Reject ASCII control chars (< 0x20, 0x7F), NEL (0x85), Unicode line/paragraph separators (U+2028, U+2029)
        for scalar in path.unicodeScalars {
            let v = scalar.value
            if v < 0x20 || v == 0x7F || v == 0x0085 || v == 0x2028 || v == 0x2029 {
                throw SkinLoaderError.archiveUnsafeEntry("Control or Unicode newline character blocked in entry path")
            }
        }
        // Reject absolute paths, backslashes, drive colons, option injection (`-`), and unzip glob metacharacters (`* ? [ ]`)
        if path.hasPrefix("/") || path.hasPrefix("\\") || path.hasPrefix("-") ||
            path.contains("\\") || path.contains(":") ||
            path.contains("*") || path.contains("?") || path.contains("[") || path.contains("]") {
            throw SkinLoaderError.archiveUnsafeEntry(path)
        }
        let segments = path.split(separator: "/", omittingEmptySubsequences: false)
        for (idx, seg) in segments.enumerated() {
            // Allow trailing slash for directory entries only
            if seg.isEmpty {
                if idx == segments.count - 1 && path.hasSuffix("/") {
                    continue
                }
                throw SkinLoaderError.archiveUnsafeEntry(path)
            }
            if seg == "." || seg == ".." {
                throw SkinLoaderError.archiveUnsafeEntry(path)
            }
        }
    }

    private static func isMacOSMetadataEntry(_ path: String) -> Bool {
        path == "__MACOSX" || path.hasPrefix("__MACOSX/") || path.hasSuffix("/.DS_Store") || path == ".DS_Store"
    }

    private static func isManifestEntryPath(_ path: String) -> Bool {
        let lower = path.lowercased()
        if lower == "manifest.json" { return true }
        let parts = lower.split(separator: "/")
        return parts.count == 2 && parts[1] == "manifest.json"
    }

    /// Parses `/usr/bin/zipinfo -l` output splitting STRICTLY on ASCII `\n` (never `.newlines`)
    /// to extract permissions, uncompressed byte sizes, encryption flags, and exact entry paths.
    private func inspectZipEntriesLong(archiveURL: URL) throws -> [ZipEntryMetadata] {
        let output = try runProcess(
            executable: "/usr/bin/zipinfo",
            arguments: ["-l", archiveURL.path],
            maxStdoutBytes: 4 * 1024 * 1024
        )
        // Strict ASCII LF split only — prevents U+2028 / U+2029 / U+0085 line-splitting attacks
        let rawLines = output.split(separator: "\n", omittingEmptySubsequences: false).map { sub -> String in
            var s = String(sub)
            if s.hasSuffix("\r") {
                s.removeLast()
            }
            return s
        }

        // Matches both 9-column (`zipinfo -l` with compressed size) and 8-column variants on Unix & FAT/DOS archives:
        // perms  ver  os  uncompSize  flags  [compSize]  method  date  time  filename
        let entryPattern = #"^([\-dlbcpsDLBCPS?][^\s]+)\s+\S+\s+\S+\s+(\d+)\s+([tTbB][^\s]*)\s+(?:\d+\s+)?\S+\s+\S+\s+\S+\s+(.+)$"#
        guard let regex = try? NSRegularExpression(pattern: entryPattern) else {
            throw SkinLoaderError.archiveInspectFailed("Internal regex error")
        }

        var entries: [ZipEntryMetadata] = []
        for line in rawLines {
            if line.isEmpty {
                continue
            }
            // Immediately reject any Unicode line/paragraph/next-line separator anywhere in zipinfo output
            if line.unicodeScalars.contains(where: { $0.value == 0x0085 || $0.value == 0x2028 || $0.value == 0x2029 }) {
                throw SkinLoaderError.archiveUnsafeEntry("Unicode line separator blocked in zipinfo output")
            }

            if line.hasPrefix("Archive:") ||
                line.hasPrefix("Zip file size:") ||
                line.hasPrefix("---------") ||
                line == "Empty zipfile." ||
                line.range(of: #"^\d+\s+files?,\s+\d+\s+bytes uncompressed"#, options: .regularExpression) != nil {
                continue
            }

            let nsLine = line as NSString
            let fullRange = NSRange(location: 0, length: nsLine.length)
            guard let match = regex.firstMatch(in: line, range: fullRange), match.numberOfRanges == 5 else {
                throw SkinLoaderError.archiveInspectFailed("Unexpected zipinfo -l line format: \(line)")
            }

            let perms = nsLine.substring(with: match.range(at: 1))
            let sizeStr = nsLine.substring(with: match.range(at: 2))
            let flags = nsLine.substring(with: match.range(at: 3))
            let pathStr = nsLine.substring(with: match.range(at: 4))
            guard let uncompressed = UInt64(sizeStr) else {
                throw SkinLoaderError.archiveInspectFailed("Invalid uncompressed size '\(sizeStr)' for \(pathStr)")
            }
            entries.append(
                ZipEntryMetadata(
                    permissions: perms,
                    uncompressedBytes: uncompressed,
                    flags: flags,
                    path: pathStr
                )
            )
        }
        return entries
    }

    /// Streams a single ZIP entry via `/usr/bin/unzip -p -P ""` into `destinationURL` while enforcing
    /// a hard real-byte cap (`maxBytes`), terminating the child process immediately on overrun.
    private func extractEntryStreaming(
        archiveURL: URL,
        entryPath: String,
        destinationURL: URL,
        maxBytes: UInt64
    ) throws -> UInt64 {
        let fm = FileManager.default
        if fm.fileExists(atPath: destinationURL.path) {
            try fm.removeItem(at: destinationURL)
        }
        guard fm.createFile(atPath: destinationURL.path, contents: nil) else {
            throw SkinLoaderError.archiveExtractFailed("Could not create staging file for '\(entryPath)'")
        }

        let outHandle = try FileHandle(forWritingTo: destinationURL)
        defer {
            try? outHandle.close()
        }

        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/unzip")
        process.arguments = ["-p", "-P", "", archiveURL.path, entryPath]
        process.standardInput = FileHandle.nullDevice

        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        process.standardOutput = stdoutPipe
        process.standardError = stderrPipe

        do {
            try process.run()
        } catch {
            throw SkinLoaderError.archiveExtractFailed("Could not launch /usr/bin/unzip: \(error.localizedDescription)")
        }

        // Drain stderr concurrently (capped at 64 KB) to prevent pipe deadlocks
        let errBox = SendableDataBox()
        let errGroup = DispatchGroup()
        errGroup.enter()
        DispatchQueue.global(qos: .userInitiated).async {
            let errHandle = stderrPipe.fileHandleForReading
            let maxStderrBytes = 64 * 1024
            while let chunk = try? errHandle.read(upToCount: 8192), !chunk.isEmpty {
                if errBox.data.count < maxStderrBytes {
                    let remaining = maxStderrBytes - errBox.data.count
                    errBox.data.append(chunk.prefix(remaining))
                }
            }
            errGroup.leave()
        }

        let stdoutHandle = stdoutPipe.fileHandleForReading
        let chunkSize = 64 * 1024
        var totalWritten: UInt64 = 0
        var exceededLimit = false
        var streamError: Error? = nil

        while true {
            var shouldBreak = false
            autoreleasepool {
                do {
                    guard let chunk = try stdoutHandle.read(upToCount: chunkSize), !chunk.isEmpty else {
                        shouldBreak = true
                        return
                    }
                    let (nextTotal, overflow) = totalWritten.addingReportingOverflow(UInt64(chunk.count))
                    if overflow || nextTotal > maxBytes {
                        exceededLimit = true
                        shouldBreak = true
                        return
                    }
                    try outHandle.write(contentsOf: chunk)
                    totalWritten = nextTotal
                } catch {
                    streamError = error
                    shouldBreak = true
                }
            }
            if shouldBreak {
                break
            }
        }

        if exceededLimit || streamError != nil {
            if process.isRunning {
                process.terminate()
            }
            try? stdoutHandle.close()
            process.waitUntilExit()
            errGroup.wait()
            try? outHandle.close()
            try? fm.removeItem(at: destinationURL)
            if exceededLimit {
                throw SkinLoaderError.unsupportedArchive(
                    "Streaming extraction aborted: '\(entryPath)' exceeded \(maxBytes) byte cap"
                )
            }
            throw SkinLoaderError.archiveExtractFailed(
                "Failed while extracting '\(entryPath)': \(streamError?.localizedDescription ?? "stream error")"
            )
        }

        process.waitUntilExit()
        errGroup.wait()

        if process.terminationStatus != 0 {
            try? outHandle.close()
            try? fm.removeItem(at: destinationURL)
            let stderrStr = String(data: errBox.data, encoding: .utf8) ?? ""
            throw SkinLoaderError.archiveExtractFailed(
                "/usr/bin/unzip failed for '\(entryPath)' (exit \(process.terminationStatus)): \(stderrStr)"
            )
        }

        return totalWritten
    }

    /// Walks the extracted staging directory with `lstat` (`attributesOfItem`) to guarantee
    /// 0 symlinks, strict file count (`<= maxEntries`), real extracted size (`<= maxTotalBytes`), and path containment.
    private func verifyExtractedStagingTree(
        stagingRoot: URL,
        maxEntries: Int,
        maxTotalBytes: UInt64
    ) throws {
        let fm = FileManager.default
        let canonicalRoot = stagingRoot.resolvingSymlinksInPath().standardizedFileURL.path
        let rootPrefix = canonicalRoot.hasSuffix("/") ? canonicalRoot : canonicalRoot + "/"

        guard let enumerator = fm.enumerator(
            at: stagingRoot,
            includingPropertiesForKeys: nil,
            options: []
        ) else {
            throw SkinLoaderError.archiveExtractFailed("Unable to enumerate extracted staging directory")
        }

        var itemCount = 0
        var totalBytes: UInt64 = 0

        for case let itemURL as URL in enumerator {
            itemCount += 1
            if itemCount > maxEntries {
                throw SkinLoaderError.unsupportedArchive("Extracted archive exceeds \(maxEntries) items")
            }

            let attrs = try fm.attributesOfItem(atPath: itemURL.path)
            let fileType = attrs[.type] as? FileAttributeType
            if fileType == .typeSymbolicLink {
                throw SkinLoaderError.archiveUnsafeEntry("Post-extract symlink rejected: \(itemURL.lastPathComponent)")
            }
            if fileType != .typeRegular && fileType != .typeDirectory {
                throw SkinLoaderError.archiveUnsafeEntry("Post-extract special file rejected: \(itemURL.lastPathComponent)")
            }

            let resolvedPath = itemURL.resolvingSymlinksInPath().standardizedFileURL.path
            if resolvedPath != canonicalRoot && !resolvedPath.hasPrefix(rootPrefix) {
                throw SkinLoaderError.archiveUnsafeEntry("Extracted path escaped staging root: \(itemURL.lastPathComponent)")
            }

            if fileType == .typeRegular, let sizeNum = attrs[.size] as? NSNumber {
                let (nextTotal, overflow) = totalBytes.addingReportingOverflow(sizeNum.uint64Value)
                if overflow || nextTotal > maxTotalBytes {
                    throw SkinLoaderError.unsupportedArchive("Extracted archive exceeds 128 MB real byte budget")
                }
                totalBytes = nextTotal
            }
        }
    }

    /// Runs a child process with `FileHandle.nullDevice` stdin while draining stdout (capped) and stderr concurrently.
    @discardableResult
    private func runProcess(
        executable: String,
        arguments: [String],
        maxStdoutBytes: Int = 4 * 1024 * 1024
    ) throws -> String {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: executable)
        process.arguments = arguments
        process.standardInput = FileHandle.nullDevice

        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        process.standardOutput = stdoutPipe
        process.standardError = stderrPipe

        do {
            try process.run()
        } catch {
            throw SkinLoaderError.archiveInspectFailed("Could not launch \(executable): \(error.localizedDescription)")
        }

        let outBox = SendableDataBox()
        let errBox = SendableDataBox()
        let group = DispatchGroup()

        group.enter()
        DispatchQueue.global(qos: .userInitiated).async {
            let handle = stdoutPipe.fileHandleForReading
            while let chunk = try? handle.read(upToCount: 65536), !chunk.isEmpty {
                if outBox.data.count + chunk.count > maxStdoutBytes {
                    outBox.exceededCap = true
                    process.terminate()
                    break
                }
                outBox.data.append(chunk)
            }
            group.leave()
        }

        group.enter()
        DispatchQueue.global(qos: .userInitiated).async {
            let handle = stderrPipe.fileHandleForReading
            let maxErr = 64 * 1024
            while let chunk = try? handle.read(upToCount: 8192), !chunk.isEmpty {
                if errBox.data.count < maxErr {
                    errBox.data.append(chunk.prefix(maxErr - errBox.data.count))
                }
            }
            group.leave()
        }

        process.waitUntilExit()
        group.wait()

        let stdoutStr = String(data: outBox.data, encoding: .utf8) ?? ""
        let stderrStr = String(data: errBox.data, encoding: .utf8) ?? ""

        if outBox.exceededCap {
            throw SkinLoaderError.unsupportedArchive("\(executable) output exceeded \(maxStdoutBytes) byte cap")
        }
        if process.terminationStatus != 0 {
            throw SkinLoaderError.archiveExtractFailed("\(executable) exited \(process.terminationStatus): \(stderrStr)")
        }
        return stdoutStr
    }
}
