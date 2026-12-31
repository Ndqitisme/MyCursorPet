import AppKit
import ImageIO
import SwiftUI
import UniformTypeIdentifiers

extension CGRect {
    // AppKit's global frame in the coordinates of ScreenCaptureKit and Core Graphics, and back.
    var flipped: CGRect { CGRect(x: minX, y: NSScreen.screens[0].frame.maxY - maxY, width: width, height: height) }
}

// The frame around the part of the screen that is being recorded. It lies outside, and captures leave this app's windows out anyway.
final class RegionFrame {
    private let panel: NSPanel
    init(_ area: CGRect) {
        panel = Overlay.makePanel(area.insetBy(dx: -4, dy: -4))
        let v = NSView()
        v.wantsLayer = true
        v.layer!.borderWidth = 3; v.layer!.cornerRadius = 4; v.layer!.borderColor = NSColor(rgb: 0xEA7E36).cgColor
        panel.contentView = v
        panel.orderFrontRegardless()
    }
    func close() { panel.close() }

    // Below the area, or above it when there is no room.
    static func place(_ size: CGSize, by area: CGRect) -> CGRect {
        let free = (NSScreen.screens.first { $0.frame.intersects(area) } ?? .underMouse).visibleFrame
        var y = area.minY - size.height - 12
        if y < free.minY { y = area.maxY + 12 }
        if y + size.height > free.maxY { y = free.minY + 12 }
        return CGRect(x: min(max(free.minX + 8, area.midX - size.width / 2), free.maxX - size.width - 8), y: y, width: size.width, height: size.height)
    }
}

// MARK: Moving pictures: ten a second, at most 30 seconds and 800 × 600

final class GifRecorder: ObservableObject {
    static let fps = 10, longest = 30
    private(set) static var current: GifRecorder?
    @Published var seconds = 0.0
    @Published var encoding = false
    @Published var ripples = true
    private let area: CGRect, keep: Bool, size: CGSize
    private var frame: RegionFrame, panel: KeyPanel!, timer: Timer?, frames: [CGImage] = [], began = 0.0, busy = false, down = 0, click: (at: CGPoint, time: Double, color: Int)?

    static func begin(_ area: CGRect) {
        guard current == nil else { return }
        current = GifRecorder(area)
    }

    private init(_ area: CGRect) {
        self.area = area
        keep = Settings.shared.captureWithPet
        let k = min(1, 800 / area.width, 600 / area.height)
        size = CGSize(width: max(16, (area.width * k).rounded()), height: max(16, (area.height * k).rounded()))
        frame = RegionFrame(area)
        if keep { Pet.shared.exposed += 1 }
        let view = NSHostingView(rootView: Themed { GifBar(r: self) })
        panel = KeyPanel.over(RegionFrame.place(view.fittingSize, by: area), view)
        panel.orderFrontRegardless()
        began = Pet.shared.now
        timer = Timer(timeInterval: 1 / Double(Self.fps), repeats: true) { [unowned self] _ in step() }
        RunLoop.main.add(timer!, forMode: .common)
    }

    private func step() {
        let now = Pet.shared.now, buttons = NSEvent.pressedMouseButtons & 3
        seconds = now - began
        if ripples, buttons & ~down != 0 { click = (NSEvent.mouseLocation, now, buttons & 1 != 0 ? 0xEA7E36 : 0x3AB2E0) }
        down = buttons
        if seconds >= Double(Self.longest) { return finish() }
        guard !busy else { // the screen was slower than the clock: show the last picture for longer
            if let last = frames.last { frames.append(last) }
            return
        }
        busy = true
        let ids = keep ? Pet.shared.overlayNumbers : [], at = click, on = ripples
        Task { @MainActor in
            defer { busy = false }
            guard let shot = await Shot.take(area.flipped, scale: Double(size.width / area.width), keeping: ids), !encoding, timer != nil else { return }
            let g = Pixels.context(Int(size.width), Int(size.height))
            g.draw(shot, in: CGRect(origin: .zero, size: size))
            if on, let at, now - at.time < 0.35, area.contains(at.at) {
                let p = CGFloat((now - at.time) / 0.35), r = 6 + 22 * p, k = size.width / area.width
                g.setStrokeColor(NSColor(rgb: at.color, alpha: 0.86 * (1 - p)).cgColor); g.setLineWidth(2.5)
                g.strokeEllipse(in: CGRect(x: (at.at.x - area.minX) * k - r, y: (at.at.y - area.minY) * k - r, width: r * 2, height: r * 2))
            }
            if let i = g.makeImage() { frames.append(i) }
        }
    }

    func cancel() { guard !encoding else { return }; close() }
    private func close() {
        timer?.invalidate(); timer = nil
        frame.close(); panel.orderOut(nil)
        if keep { Pet.shared.exposed -= 1 }
        frames = []
        Self.current = nil
    }

    func finish() {
        guard !encoding else { return }
        timer?.invalidate(); timer = nil
        guard frames.count > 1 else { return close() }
        encoding = true
        let frames = self.frames, url = CaptureStore.folder.appendingPathComponent(CaptureStore.name() + ".gif")
        DispatchQueue.global(qos: .userInitiated).async {
            let data = Self.encode(frames)
            DispatchQueue.main.async {
                self.close()
                do { try data.write(to: url, options: .atomic) } catch { NSAlert(error: error).runModal(); return }
                Core.ask("captured")
                History.shared.reload()
                NSPasteboard.general.clearContents(); NSPasteboard.general.writeObjects([url as NSURL])
                Pet.shared.say(Core.snip("SavedToast"), 3)
                HistoryWindow.shared.open()
            }
        }
    }

    static func encode(_ frames: [CGImage]) -> Data {
        let data = NSMutableData(), d = CGImageDestinationCreateWithData(data, UTType.gif.identifier as CFString, frames.count, nil)!
        CGImageDestinationSetProperties(d, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
        for f in frames { CGImageDestinationAddImage(d, f, [kCGImagePropertyGIFDictionary: [kCGImagePropertyGIFDelayTime: 1 / Double(fps)]] as CFDictionary) }
        CGImageDestinationFinalize(d)
        return data as Data
    }
}

struct GifBar: View {
    @ObservedObject var r: GifRecorder
    @Environment(\.skin) var skin
    var body: some View {
        HStack(spacing: 10) {
            Text(r.encoding ? local("Đang xuất GIF…", "Encoding…") : String(format: "● %02d:%02d / %ds", Int(r.seconds) / 60, Int(r.seconds) % 60, GifRecorder.longest))
                .font(.system(size: 12.5, weight: .bold).monospacedDigit()).foregroundStyle(r.encoding ? skin.accentText : .red).frame(width: 112, alignment: .leading)
            Toggle(local("Vòng click", "Ripples"), isOn: $r.ripples).toggleStyle(.checkbox).font(.system(size: 12))
            Chip(label: local("Dừng & Lưu", "Stop & save"), symbol: "stop.fill", on: true, enabled: !r.encoding) { r.finish() }.fixedSize()
            Chip(label: Core.snip("TranslateCancelBtn"), enabled: !r.encoding) { r.cancel() }.fixedSize()
        }.padding(10).fixedSize().background(RoundedRectangle(cornerRadius: 12).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(skin.border)))
    }
}

// MARK: Long pages: scroll, look, and glue the new part below

final class ScrollCapture: ObservableObject {
    static let mostFrames = 80, tallest = 24000
    private(set) static var current: ScrollCapture?
    @Published var automatic: Bool
    @Published var paused = false
    @Published var count = 0
    @Published var height = 0
    @Published var message = ""
    @Published var preview: CGImage?
    private let area: CGRect, scale: Double
    private var frame: RegionFrame, panel: KeyPanel!, work: Task<Void, Never>?, ended = false, cancelled = false, monitors: [Any] = []
    private(set) var strip: Strip?

    static func begin(_ area: CGRect) {
        guard current == nil else { return }
        // Scrolling by itself means sending wheel events to the app under the frame, which macOS puts under Accessibility.
        current = ScrollCapture(area, automatic: Permission.control.request())
    }

    private init(_ area: CGRect, automatic: Bool) {
        self.area = area; self.automatic = automatic
        scale = Double((NSScreen.screens.first { $0.frame.intersects(area) } ?? .underMouse).backingScaleFactor)
        frame = RegionFrame(area)
        let view = NSHostingView(rootView: Themed { ScrollBar(c: self) })
        let size = view.fittingSize, free = (NSScreen.screens.first { $0.frame.intersects(area) } ?? .underMouse).visibleFrame
        // Beside the frame when there is room, like on Windows.
        var place = RegionFrame.place(size, by: area)
        let y = min(max(free.minY + 8, area.maxY - size.height), free.maxY - size.height - 8)
        if area.maxX + 14 + size.width < free.maxX { place.origin = CGPoint(x: area.maxX + 14, y: y) } else if area.minX - 14 - size.width > free.minX { place.origin = CGPoint(x: area.minX - 14 - size.width, y: y) }
        panel = KeyPanel.over(place, view)
        panel.orderFrontRegardless()
        monitors = [NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] e in self?.key(e.keyCode) } as Any,
                    NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in self?.key(e.keyCode); return nil } as Any]
        work = Task { @MainActor in await run() }
    }
    private func key(_ code: UInt16) { if code == 36 || code == 76 { finish() } else if code == 53 { cancel() } }
    func finish() { ended = true }
    func cancel() { ended = true; cancelled = true }

    private func look() async -> CGImage? { await Shot.take(area.flipped, scale: scale) }
    private func pause(_ ms: UInt64) async { try? await Task.sleep(nanoseconds: ms * 1_000_000) }

    @MainActor private func run() async {
        let hint = { [unowned self] in automatic ? Core.snip("ScrollAutoHint") : Core.snip("ScrollManualHint") }
        guard let first = await look() else { message = Core.snip("ScrollErrorMsg"); await pause(2500); return close(save: false) }
        let strip = Strip(first)
        self.strip = strip
        var stuck = 0, moved = 0
        while !ended {
            count = strip.frames; height = strip.height; preview = strip.tail()
            if strip.frames >= Self.mostFrames || strip.height >= Self.tallest { message = Core.snip("ScrollLimitReached"); await pause(1200); break }
            message = paused ? "⏸" : hint()
            if paused { await pause(120); continue }
            if automatic {
                // A little over half a view each time, so that two pictures always share enough rows.
                let step = area.height * 0.55, at = CGPoint(x: area.flipped.midX, y: area.flipped.midY)
                if !area.contains(NSEvent.mouseLocation) { CGWarpMouseCursorPosition(at) }
                CGEvent(scrollWheelEvent2Source: nil, units: .pixel, wheelCount: 1, wheel1: Int32(-step), wheel2: 0, wheel3: 0)?.post(tap: .cghidEventTap)
                await pause(160)
            } else { await pause(140) }
            guard var picture = await look() else { continue }
            for _ in 0..<8 where !ended { // wait until the page stands still
                await pause(70)
                guard let again = await look() else { break }
                let still = Strip.still(picture, again)
                picture = again
                if still { break }
            }
            if strip.add(picture, expected: automatic ? max(1, moved) : 0) { stuck = 0; moved = strip.moved }
            else if automatic { stuck += 1; if stuck >= 3 { automatic = false; stuck = 0 } } // the end of the page, or a place that wants a hand
        }
        close(save: !cancelled)
    }

    private func close(save: Bool) {
        monitors.forEach { NSEvent.removeMonitor($0) }; monitors = []
        frame.close(); panel.orderOut(nil)
        Self.current = nil
        guard save, let image = strip?.image() else { return }
        CaptureStore.keep(image); Clip.copy(image)
        Pet.shared.say(Core.snip("CopiedToast"), 3)
        Editor.open(image)
    }
}

// The pictures of one page, glued together where the core says they overlap.
final class Strip {
    private var last: PixelReader, parts: [(image: CGImage, height: Int)], footer = 0
    private let width: Int, view: Int
    private(set) var frames = 1, moved = 0
    var height: Int { parts.reduce(0) { $0 + $1.height } }

    init(_ first: CGImage) { last = PixelReader(first); width = first.width; view = first.height; parts = [(first, first.height)] }

    static func still(_ a: CGImage, _ b: CGImage) -> Bool {
        let a = PixelReader(a), b = PixelReader(b)
        return a.tight { pa in b.tight { pb in pet_scroll_still(pa, pb, Int32(a.width), Int32(a.height)) != 0 } }
    }

    func add(_ picture: CGImage, expected: Int) -> Bool {
        guard picture.width == width, picture.height == view else { return false }
        let next = PixelReader(picture)
        var fixed: [Int32] = [0, 0]
        let shift = Int(last.tight { a in next.tight { b in pet_scroll_shift(a, b, Int32(width), Int32(view), Int32(expected), &fixed) } })
        guard shift > 0 else { return false }
        // The join sits above anything pinned to the bottom, so a sticky footer appears once, at the end (StitchVertical in ScrollCapture.cs).
        let overlap = view - shift, guardRows = max(Int(fixed[1]) + 12, Int(Double(view) * 0.12))
        let keep = max(Int(fixed[1]), min(guardRows, overlap - Int(fixed[0]) - 12)), from = overlap - keep
        guard from >= 0, let part = picture.cropping(to: CGRect(x: 0, y: from, width: width, height: view - from)) else { return false }
        parts[parts.count - 1].height -= keep
        parts.append((part, view - from))
        last = next
        moved = shift
        frames += 1
        return true
    }

    func image() -> CGImage? {
        let total = min(height, ScrollCapture.tallest), g = Pixels.context(width, total)
        var y = 0
        for p in parts {
            g.saveGState()
            g.clip(to: CGRect(x: 0, y: total - y - p.height, width: width, height: p.height))
            g.draw(p.image, in: CGRect(x: 0, y: total - y - p.image.height, width: width, height: p.image.height))
            g.restoreGState()
            y += p.height
        }
        return g.makeImage()
    }
    func tail() -> CGImage? { parts.last?.image }
}

extension PixelReader {
    // The pixels without padding at the end of the rows, as the core wants them.
    func tight<T>(_ use: (UnsafeRawPointer) -> T) -> T {
        let copy = UnsafeMutablePointer<UInt32>.allocate(capacity: width * height)
        defer { copy.deallocate() }
        let g = Pixels.context(width, height, copy)
        g.setBlendMode(.copy)
        g.draw(picture, in: CGRect(x: 0, y: 0, width: width, height: height))
        return use(copy)
    }
}

struct ScrollBar: View {
    @ObservedObject var c: ScrollCapture
    @Environment(\.skin) var skin
    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            Text(Core.snip("ScrollTitle")).font(.system(size: 13, weight: .bold))
            ZStack { skin.stage; if let p = c.preview { Image(decorative: p, scale: 1).resizable().aspectRatio(contentMode: .fit) } }.frame(height: 150).cornerRadius(9)
            Text(Core.snip("ScrollProgressFormat").replacingOccurrences(of: "{0}", with: "\(c.count)").replacingOccurrences(of: "{1}", with: "\(c.preview?.width ?? 0)").replacingOccurrences(of: "{2}", with: "\(c.height)"))
                .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
            ProgressView(value: min(1, Double(c.height) / Double(ScrollCapture.tallest)))
            Text(c.message).font(.system(size: 11)).foregroundStyle(skin.muted).frame(height: 44, alignment: .top)
            HStack(spacing: 6) {
                Segments(labels: [local("Tự động", "Auto"), local("Thủ công", "Manual")], size: 11, choice: Binding(get: { c.automatic ? 0 : 1 }, set: { c.automatic = $0 == 0 && Permission.control.request() }))
                Chip(label: "", symbol: c.paused ? "play.fill" : "pause.fill") { c.paused.toggle() }.frame(width: 34).accessibilityLabel(Core.text(c.paused ? "Resume" : "Pause"))
            }
            HStack(spacing: 6) {
                Chip(label: Core.snip("ScrollCancelBtn")) { c.cancel() }
                Chip(label: Core.snip("ScrollDoneBtn"), symbol: "checkmark", on: true) { c.finish() }
            }
        }.padding(13).frame(width: 268).background(RoundedRectangle(cornerRadius: 14).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(skin.border)))
    }
}
