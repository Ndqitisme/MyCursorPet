import AppKit
import CoreMedia
import ScreenCaptureKit
import UniformTypeIdentifiers

// Pictures of the screen. Everything here needs the Screen Recording permission; callers have asked for it.
enum Shot {
    private static let lock = NSLock()
    private static var known: (content: SCShareableContent, at: Double)?

    static func content(fresh: Bool = false) async throws -> SCShareableContent {
        let now = ProcessInfo.processInfo.systemUptime
        if !fresh, let k = lock.withLock({ known }), now - k.at < 5 { return k.content }
        let c = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        lock.withLock { known = (c, now) }
        return c
    }

    // A filter for one display without the windows of this app, except the ones in `keeping`.
    static func filter(_ display: SCDisplay, _ content: SCShareableContent, keeping: [Int]) -> SCContentFilter {
        let own = content.applications.filter { $0.processID == ProcessInfo.processInfo.processIdentifier }
        let kept = content.windows.filter { keeping.contains(Int($0.windowID)) }
        return SCContentFilter(display: display, excludingApplications: own, exceptingWindows: kept)
    }

    // `area` is in global points from the top left corner of the first display and has to lie on one display.
    static func take(_ area: CGRect, scale: Double, keeping: [Int] = [], fresh: Bool = false) async -> CGImage? {
        guard let content = try? await content(fresh: fresh || !keeping.isEmpty),
              let display = content.displays.max(by: { $0.frame.intersection(area).size.area < $1.frame.intersection(area).size.area }) else { return nil }
        let c = SCStreamConfiguration()
        c.sourceRect = area.offsetBy(dx: -display.frame.minX, dy: -display.frame.minY)
        c.width = max(1, Int((area.width * scale).rounded())); c.height = max(1, Int((area.height * scale).rounded()))
        c.showsCursor = false
        c.captureResolution = .best
        c.colorSpaceName = CGColorSpace.sRGB
        return try? await SCScreenshotManager.captureImage(contentFilter: filter(display, content, keeping: keeping), configuration: c)
    }

    // For the core's own thread: pixels of the core in, a picture out.
    static func wait(_ pixels: CGRect) -> CGImage? {
        guard let d = Desktop.current else { return nil }
        let done = DispatchSemaphore(value: 0)
        var picture: CGImage?
        let area = d.global(pixels)
        Task.detached { picture = await take(area, scale: d.density); done.signal() }
        return done.wait(timeout: .now() + 2) == .success ? picture : nil
    }
}

extension CGSize { var area: CGFloat { max(0, width) * max(0, height) } }

extension NSScreen {
    // The frame in the coordinates of ScreenCaptureKit and Core Graphics.
    var globalFrame: CGRect { CGRect(x: frame.minX, y: NSScreen.screens[0].frame.maxY - frame.maxY, width: frame.width, height: frame.height) }
}

// Saved pictures: ~/Library/Application Support/MyCursorPet/Captures, the newest 48 of which the history shows.
enum CaptureStore {
    static let folder: URL = {
        let base = Settings.shared.store == .standard ? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0] : FileManager.default.temporaryDirectory
        let f = base.appendingPathComponent("MyCursorPet/Captures")
        try? FileManager.default.createDirectory(at: f, withIntermediateDirectories: true)
        return f
    }()

    static func name() -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyyMMdd_HHmmss"
        return "MyCursorPet_\(f.string(from: Date()))"
    }

    @discardableResult static func keep(_ image: CGImage) -> URL? {
        var url = folder.appendingPathComponent(name() + ".png"), n = 2
        while FileManager.default.fileExists(atPath: url.path) { url = folder.appendingPathComponent("\(name())_\(n).png"); n += 1 }
        do { try Pixels.png(image).write(to: url) } catch { return nil }
        Core.ask("captured")
        History.shared.reload()
        return url
    }

    static func recent() -> [URL] {
        let all = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.contentModificationDateKey])) ?? []
        func date(_ u: URL) -> Date { (try? u.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate) ?? .distantPast }
        return Array(all.filter { ["png", "gif"].contains($0.pathExtension) }.map { ($0, date($0)) }.sorted { $0.1 > $1.1 }.map(\.0).prefix(48))
    }

    static func saveAs(_ data: Data, _ type: UTType, _ ext: String) {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [type]
        panel.nameFieldStringValue = name() + "." + ext
        NSApp.activate(ignoringOtherApps: true)
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do { try data.write(to: url); Pet.shared.say(Core.snip("SavedToast"), 3) } catch { NSAlert(error: error).runModal() }
    }
}

enum Clip {
    static func copy(_ image: CGImage) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.writeObjects([NSImage(cgImage: image, size: .zero)])
        NSPasteboard.general.setData(Pixels.png(image), forType: .png)
    }
    static func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
    static func image() -> CGImage? {
        guard let i = NSPasteboard.general.readObjects(forClasses: [NSImage.self])?.first as? NSImage else { return nil }
        return i.cgImage(forProposedRect: nil, context: nil, hints: nil)
    }
}
