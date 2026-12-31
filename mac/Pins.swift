import AppKit
import CoreImage.CIFilterBuiltins
import Network
import SwiftUI
import UniformTypeIdentifiers

// Pictures that stay on top of everything, and that the pet likes to sit on.
enum Pins {
    private(set) static var all: [PinView] = []

    static func pin(_ image: CGImage, at frame: CGRect? = nil, text: String? = nil) {
        let screen = NSScreen.underMouse, k = screen.backingScaleFactor
        var size = frame?.size ?? CGSize(width: CGFloat(image.width) / k, height: CGFloat(image.height) / k)
        let limit = screen.visibleFrame.size, fit = min(1, limit.width * 0.7 / size.width, limit.height * 0.7 / size.height)
        if frame == nil { size = CGSize(width: size.width * fit, height: size.height * fit) }
        let n = CGFloat(all.count % 6) * 24, m = screen.visibleFrame
        let origin = frame?.origin ?? CGPoint(x: m.midX - size.width / 2 + n, y: m.midY - size.height / 2 - n)
        let v = PinView(image, size: size, text: text)
        v.open(at: origin)
        all.append(v)
        perch()
    }

    // Text from the clipboard becomes a small card.
    static func pinClipboard() {
        if let image = Clip.image() { return pin(image) }
        guard let text = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty else {
            return Pet.shared.say(local("Clipboard chưa có ảnh hoặc chữ để ghim.", "There is no picture or text on the clipboard to pin."), 3)
        }
        pin(card(text), text: text)
    }

    static func card(_ text: String) -> CGImage {
        let font = NSFont.systemFont(ofSize: 15), k: CGFloat = 2, short = String(text.prefix(2000))
        let words = NSAttributedString(string: short, attributes: [.font: font, .foregroundColor: NSColor(rgb: 0x2C2623)])
        let s = words.boundingRect(with: CGSize(width: 380, height: 700), options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine]).size
        let w = max(120, s.width.rounded(.up) + 36), h = min(700, s.height.rounded(.up)) + 30
        let g = Pixels.context(Int(w * k), Int(h * k))
        g.scaleBy(x: k, y: k)
        g.setFillColor(NSColor(rgb: 0xFFFDF8).cgColor); g.fill(CGRect(x: 0, y: 0, width: w, height: h))
        g.setFillColor(NSColor(rgb: 0xEA7E36).cgColor); g.fill(CGRect(x: 0, y: 0, width: 5, height: h))
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: g, flipped: false)
        words.draw(with: CGRect(x: 20, y: 15, width: w - 32, height: h - 30), options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine])
        NSGraphicsContext.restoreGraphicsState()
        return g.makeImage()!
    }

    static func remove(_ v: PinView) { all.removeAll { $0 === v }; perch() }
    static func perch() {
        guard let d = Desktop.current else { return }
        let r = all.flatMap { v -> [Int32] in let p = d.pixels(v.panel.frame); return [Int32(p.minX), Int32(p.minY), Int32(p.width), Int32(p.height)] }
        pet_perches(r, Int32(all.count))
    }
}

final class PinView: NSView, NSDraggingSource {
    private(set) var panel: KeyPanel!
    private var image: CGImage, natural: CGSize, zoom: CGFloat = 1, collapsed = false, grabbed = CGPoint.zero
    private let text: String?
    private let close = NSButton()
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    init(_ image: CGImage, size: CGSize, text: String?) {
        self.image = image; natural = size; self.text = text
        super.init(frame: CGRect(origin: .zero, size: size))
        wantsLayer = true
        layer!.cornerRadius = 8; layer!.masksToBounds = true; layer!.borderWidth = 1; layer!.borderColor = CGColor(gray: 0.5, alpha: 0.5)
        layer!.contentsGravity = .resize; layer!.contents = image
        close.image = NSImage(systemSymbolName: "xmark.circle.fill", accessibilityDescription: Core.snip("PinMenuClose"))
        close.isBordered = false; close.contentTintColor = .white; close.target = self; close.action = #selector(shut); close.isHidden = true
        close.shadow = { let s = NSShadow(); s.shadowBlurRadius = 3; s.shadowColor = .black; return s }()
        addSubview(close)
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self))
    }
    required init?(coder: NSCoder) { fatalError() }

    func open(at origin: CGPoint) {
        panel = KeyPanel.over(CGRect(origin: origin, size: natural), self, level: .floating)
        panel.hasShadow = true
        panel.orderFrontRegardless()
        layoutClose()
    }
    private func layoutClose() { close.frame = CGRect(x: bounds.width - 26, y: bounds.height - 26, width: 22, height: 22) }
    override func mouseEntered(with e: NSEvent) { close.isHidden = collapsed }
    override func mouseExited(with e: NSEvent) { close.isHidden = true }

    @objc private func shut() { panel.orderOut(nil); Pins.remove(self) }

    override func mouseDown(with e: NSEvent) {
        if e.clickCount == 2 { return toggleCollapse() }
        grabbed = e.locationInWindow
        panel.makeKey()
    }
    override func mouseDragged(with e: NSEvent) {
        // With Option held the picture itself is dragged out, as a PNG file.
        if e.modifierFlags.contains(.option) { return dragOut(e) }
        let p = NSEvent.mouseLocation
        panel.setFrameOrigin(CGPoint(x: p.x - grabbed.x, y: p.y - grabbed.y))
        Pins.perch()
    }
    override func scrollWheel(with e: NSEvent) {
        guard !collapsed, abs(e.scrollingDeltaY) > 0.1 else { return }
        let step = e.hasPreciseScrollingDeltas ? e.scrollingDeltaY / 200 : e.scrollingDeltaY > 0 ? 0.1 : -0.1
        if e.modifierFlags.contains(.command) || e.modifierFlags.contains(.control) { panel.alphaValue = min(1, max(0.2, panel.alphaValue + step)) }
        else { zoom = min(4, max(0.25, zoom * (1 + step))); resize(CGSize(width: natural.width * zoom, height: natural.height * zoom)) }
    }
    override func keyDown(with e: NSEvent) {
        if e.keyCode == 53 { shut() }
        else if e.modifierFlags.contains(.command), e.charactersIgnoringModifiers == "c" { copyImage() }
        else { super.keyDown(with: e) }
    }
    private func resize(_ s: CGSize) {
        let f = panel.frame
        panel.setFrame(CGRect(x: f.midX - s.width / 2, y: f.maxY - s.height, width: s.width, height: s.height), display: true)
        layoutClose()
        Pins.perch()
    }
    private func toggleCollapse() {
        collapsed.toggle()
        close.isHidden = true
        layer!.contentsGravity = collapsed ? .resizeAspectFill : .resize
        resize(collapsed ? CGSize(width: 64, height: 64) : CGSize(width: natural.width * zoom, height: natural.height * zoom))
        layer!.cornerRadius = collapsed ? 32 : 8
    }
    private func copyImage() { if let text { Clip.copy(text) } else { Clip.copy(image) }; Pet.shared.say(Core.snip("CopiedToast"), 2.5) }

    private func change(turn: Bool) {
        let w = turn ? image.height : image.width, h = turn ? image.width : image.height
        let g = Pixels.context(w, h)
        if turn { g.translateBy(x: 0, y: CGFloat(h)); g.rotate(by: -.pi / 2); natural = CGSize(width: natural.height, height: natural.width) }
        else { g.translateBy(x: CGFloat(w), y: 0); g.scaleBy(x: -1, y: 1) }
        g.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
        image = g.makeImage()!
        layer!.contents = image
        resize(CGSize(width: natural.width * zoom, height: natural.height * zoom))
    }

    override func menu(for e: NSEvent) -> NSMenu? {
        let m = NSMenu()
        func add(_ field: String, _ symbol: String, _ run: @escaping () -> Void) {
            let i = ActionItem(Core.snip(field), run)
            i.image = NSImage(systemSymbolName: symbol, accessibilityDescription: nil)
            m.addItem(i)
        }
        add("PinMenuOcr", "text.viewfinder") { [self] in TextWindow.show(image, near: panel.frame, translate: false) }
        add("PinMenuTranslate", "character.bubble") { [self] in TextWindow.show(image, near: panel.frame, translate: true) }
        m.addItem(.separator())
        add("PinMenuCopy", "doc.on.doc") { [self] in copyImage() }
        add("PinMenuSaveAs", "square.and.arrow.down") { [self] in CaptureStore.saveAs(Pixels.png(image), .png, "png") }
        add("PinMenuQrShare", "qrcode") { [self] in ShareWindow.show(Pixels.png(image), "png") }
        add("PinMenuReAnnotate", "pencil.tip.crop.circle") { [self] in shut(); Editor.open(image) }
        m.addItem(.separator())
        add("PinMenuRotate", "rotate.right") { [self] in change(turn: true) }
        add("PinMenuFlip", "arrow.left.and.right.righttriangle.left.righttriangle.right") { [self] in change(turn: false) }
        for o in [100, 75, 50, 30] {
            let i = ActionItem(Core.snip("PinMenuOpacityFormat").replacingOccurrences(of: "{0}", with: "\(o)")) { [self] in panel.alphaValue = CGFloat(o) / 100 }
            i.state = Int((panel.alphaValue * 100).rounded()) == o ? .on : .off
            m.addItem(i)
        }
        m.addItem(.separator())
        add("PinMenuCollapse", "arrow.down.right.and.arrow.up.left") { [self] in toggleCollapse() }
        add("PinMenuClose", "xmark") { [self] in shut() }
        return m
    }

    private func dragOut(_ e: NSEvent) {
        let file = FileManager.default.temporaryDirectory.appendingPathComponent(CaptureStore.name() + ".png")
        try? Pixels.png(image).write(to: file)
        let item = NSDraggingItem(pasteboardWriter: file as NSURL)
        item.setDraggingFrame(bounds, contents: NSImage(cgImage: image, size: bounds.size))
        beginDraggingSession(with: [item], event: e, source: self)
    }
    func draggingSession(_ s: NSDraggingSession, sourceOperationMaskFor c: NSDraggingContext) -> NSDragOperation { .copy }
}

// MARK: Pictures taken earlier

final class History: ObservableObject {
    static let shared = History()
    @Published private(set) var files: [URL] = CaptureStore.recent()
    private var thumbs: [URL: NSImage] = [:]
    func reload() { DispatchQueue.main.async { self.files = CaptureStore.recent() } }

    func thumb(_ u: URL) -> NSImage {
        if let t = thumbs[u] { return t }
        let options = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: 480] as CFDictionary
        guard let s = CGImageSourceCreateWithURL(u as CFURL, nil), let i = CGImageSourceCreateThumbnailAtIndex(s, 0, options) else { return NSImage() }
        let t = NSImage(cgImage: i, size: .zero)
        thumbs[u] = t
        return t
    }
    static func image(_ u: URL) -> CGImage? { CGImageSourceCreateWithURL(u as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, nil) } }
}

struct HistoryView: View {
    @ObservedObject var h = History.shared
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin

    var body: some View {
        VStack(spacing: 10) {
            HStack {
                Text(Core.snip("HistoryTitle")).font(.system(size: 14, weight: .bold))
                Spacer()
                Chip(label: Core.snip("HistoryOpenFolderBtn"), symbol: "folder") { NSWorkspace.shared.open(CaptureStore.folder) }.fixedSize()
                Chip(label: Core.snip("HistoryRefreshBtn"), symbol: "arrow.clockwise") { h.reload() }.fixedSize()
            }
            if h.files.isEmpty {
                Text(Core.snip("HistoryEmptyFormat").replacingOccurrences(of: "{0}", with: Hotkeys.shared.text(.snip))).foregroundStyle(skin.muted).frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView { LazyVGrid(columns: [GridItem(.adaptive(minimum: 210), spacing: 10)], spacing: 10) { ForEach(h.files, id: \.self) { cell($0) } }.padding(.bottom, 12) }
            }
        }.padding(14).frame(minWidth: 700, minHeight: 460).background(skin.bg)
    }

    func cell(_ u: URL) -> some View {
        let gif = u.pathExtension == "gif"
        func icon(_ symbol: String, _ tip: String, _ run: @escaping () -> Void) -> some View {
            Button(action: run) { Image(systemName: symbol).frame(width: 26, height: 24).contentShape(Rectangle()) }.buttonStyle(.plain).help(tip).accessibilityLabel(tip)
        }
        func image(_ use: (CGImage) -> Void) { if let i = History.image(u) { use(i) } }
        return VStack(spacing: 6) {
            Image(nsImage: h.thumb(u)).resizable().aspectRatio(contentMode: .fit).frame(height: 120).frame(maxWidth: .infinity).background(skin.stage).cornerRadius(8)
                .onDrag { NSItemProvider(contentsOf: u) ?? NSItemProvider() }
                .onTapGesture(count: 2) { NSWorkspace.shared.open(u) }
            HStack(spacing: 2) {
                icon("pin", Core.snip("HistoryPinBtn")) { image { Pins.pin($0) } }
                icon("doc.on.doc", Core.snip("HistoryCopyBtn")) {
                    if gif { NSPasteboard.general.clearContents(); NSPasteboard.general.writeObjects([u as NSURL]) } else { image(Clip.copy) }
                    Pet.shared.say(Core.snip("CopiedToast"), 2.5)
                }
                if !gif { icon("text.viewfinder", Core.snip("TipActionOcr")) { image { TextWindow.show($0, near: nil, translate: false) } } }
                icon("qrcode", Core.snip("TipActionQr")) { if let d = try? Data(contentsOf: u) { ShareWindow.show(d, u.pathExtension) } }
                if !gif { icon("pencil", Core.snip("HistoryEditBtn")) { image { Editor.open($0) } } }
                Spacer()
                icon("trash", local("Xóa", "Delete")) { remove(u) }
            }
            Text(u.lastPathComponent).font(.system(size: 10)).foregroundStyle(skin.muted).lineLimit(1)
        }.padding(8).background(RoundedRectangle(cornerRadius: 12).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(skin.border)))
    }

    func remove(_ u: URL) {
        let a = NSAlert()
        a.messageText = Core.snip("HistoryDeleteConfirm").replacingOccurrences(of: "{0}", with: u.lastPathComponent)
        a.addButton(withTitle: local("Xóa", "Delete")); a.addButton(withTitle: Core.snip("TranslateCancelBtn"))
        if a.runModal() == .alertFirstButtonReturn { try? FileManager.default.removeItem(at: u); h.reload() }
    }
}

// An ordinary window with SwiftUI inside that brings itself forward.
class PlainWindow {
    private(set) var window: NSWindow?
    func show<V: View>(_ title: String, size: CGSize, resizable: Bool = true, floating: Bool = false, _ view: V) {
        let w = window ?? NSWindow(contentRect: CGRect(origin: .zero, size: size), styleMask: resizable ? [.titled, .closable, .resizable] : [.titled, .closable], backing: .buffered, defer: false)
        if window == nil { w.isReleasedWhenClosed = false; w.center(); window = w }
        w.title = title
        w.level = floating ? .floating : .normal
        w.contentView = NSHostingView(rootView: Themed { view })
        w.setContentSize(size)
        NSApp.activate(ignoringOtherApps: true)
        w.makeKeyAndOrderFront(nil)
    }
    func hide() { window?.close() }
    var isOpen: Bool { window?.isVisible == true }
}

final class HistoryWindow: PlainWindow {
    static let shared = HistoryWindow()
    func open() { History.shared.reload(); show("MyCursorPet", size: CGSize(width: 760, height: 540), HistoryView()) }
}

// MARK: Handing a picture to a phone

enum QRCode {
    static func image(_ text: String, _ side: Int) -> CGImage {
        let f = CIFilter.qrCodeGenerator()
        f.message = Data(text.utf8); f.correctionLevel = "M"
        let code = Mark.ci.createCGImage(f.outputImage!, from: f.outputImage!.extent)!
        let g = Pixels.context(side, side)
        g.setFillColor(.white); g.fill(CGRect(x: 0, y: 0, width: side, height: side))
        g.interpolationQuality = .none
        let quiet = CGFloat(side) * 4 / CGFloat(code.width + 8)
        g.draw(code, in: CGRect(x: 0, y: 0, width: side, height: side).insetBy(dx: quiet, dy: quiet))
        return g.makeImage()!
    }
}

// Serves one file on the local network for five minutes, at an address nobody can guess.
final class LocalShare: ObservableObject {
    @Published private(set) var url = ""
    @Published private(set) var downloads = 0
    @Published private(set) var seconds = 300
    private var listener: NWListener?, timer: Timer?
    private let data: Data, name: String, type: String, token: String

    init(_ data: Data, _ ext: String) {
        self.data = data
        name = CaptureStore.name() + "." + ext
        type = ext == "gif" ? "image/gif" : "image/png"
        var bytes = [UInt8](repeating: 0, count: 16)
        _ = SecRandomCopyBytes(kSecRandomDefault, 16, &bytes)
        token = bytes.map { String(format: "%02x", $0) }.joined()
    }

    func start() {
        guard let address = Self.address(), let l = try? NWListener(using: .tcp, on: .any) else { return }
        l.newConnectionHandler = { [weak self] c in self?.serve(c) }
        l.stateUpdateHandler = { [weak self] state in
            guard let self, case .ready = state, let port = l.port else { return }
            self.url = "http://\(address):\(port.rawValue)/s/\(self.token)"
        }
        l.start(queue: .main)
        listener = l
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            guard let self else { return }
            self.seconds -= 1
            if self.seconds <= 0 { self.stop() }
        }
    }
    func stop() { listener?.cancel(); listener = nil; timer?.invalidate(); timer = nil; url = "" }

    private func serve(_ c: NWConnection) {
        c.start(queue: .main)
        c.receive(minimumIncompleteLength: 1, maximumLength: 8192) { [weak self] head, _, _, _ in
            guard let self, let head, let line = String(data: head, encoding: .utf8)?.components(separatedBy: "\r\n").first else { return c.cancel() }
            let (header, body) = self.answer(line)
            c.send(content: header + body, completion: .contentProcessed { _ in c.cancel() })
        }
    }

    // Split off so that the self-test can ask without a network.
    func answer(_ line: String) -> (header: Data, body: Data) {
        let p = line.split(separator: " ").map(String.init)
        func reply(_ status: String, _ type: String, _ body: Data, _ extra: String = "") -> (Data, Data) {
            (Data("HTTP/1.1 \(status)\r\nContent-Type: \(type)\r\nContent-Length: \(body.count)\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\(extra)\r\n".utf8), p.first == "HEAD" ? Data() : body)
        }
        guard p.count >= 2, p[0] == "GET" || p[0] == "HEAD" else { return reply("405 Method Not Allowed", "text/plain", Data()) }
        if p[1] == "/d/\(token)" {
            if p[0] == "GET" { downloads += 1 }
            return reply("200 OK", type, data, "Content-Disposition: attachment; filename=\"\(name)\"\r\n")
        }
        if p[1] == "/i/\(token)" { return reply("200 OK", type, data) }
        guard p[1] == "/s/\(token)" else { return reply("404 Not Found", "text/plain", Data("Not found".utf8)) }
        let page = """
            <!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>MyCursorPet</title></head>
            <body style="font-family:-apple-system,sans-serif;background:#f8f6f1;color:#2c2623;text-align:center;padding:24px 16px;margin:0">
            <img src="/i/\(token)" style="max-width:100%;border-radius:12px" alt=""><p>
            <a href="/d/\(token)" style="display:inline-block;margin-top:16px;padding:14px 28px;border-radius:12px;background:#ea7e36;color:#fff;font-weight:600;text-decoration:none">\(Core.snip("TipActionSave"))</a></p></body></html>
            """
        return reply("200 OK", "text/html; charset=utf-8", Data(page.utf8))
    }

    // The Mac's address on Wi-Fi or Ethernet.
    static func address() -> String? {
        var list: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&list) == 0 else { return nil }
        defer { freeifaddrs(list) }
        var found: [(String, String)] = [], p = list
        while let i = p?.pointee {
            p = i.ifa_next
            guard let a = i.ifa_addr, a.pointee.sa_family == UInt8(AF_INET), i.ifa_flags & UInt32(IFF_UP) != 0, i.ifa_flags & UInt32(IFF_LOOPBACK) == 0 else { continue }
            var host = [CChar](repeating: 0, count: Int(NI_MAXHOST))
            if getnameinfo(a, socklen_t(a.pointee.sa_len), &host, socklen_t(host.count), nil, 0, NI_NUMERICHOST) == 0 { found.append((String(cString: i.ifa_name), String(cString: host))) }
        }
        return (found.first { $0.0.hasPrefix("en") && !$0.1.hasPrefix("169.254") } ?? found.first)?.1
    }
}

struct ShareView: View {
    @ObservedObject var share: LocalShare
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin
    let data: Data, ext: String
    @State private var note = ""

    var body: some View {
        VStack(spacing: 12) {
            if share.url.isEmpty {
                Text(share.seconds <= 0 ? local("Đã hết 5 phút, liên kết đã đóng.", "The five minutes are over and the link is closed.") : local("Cần kết nối Wi-Fi hoặc mạng LAN để chia sẻ.", "Connect to Wi-Fi or a local network to share."))
                    .foregroundStyle(skin.muted).frame(height: 260)
            } else {
                Image(nsImage: NSImage(cgImage: QRCode.image(share.url, 560), size: CGSize(width: 240, height: 240))).cornerRadius(12).accessibilityLabel("QR")
                Text(local("Quét bằng điện thoại cùng mạng Wi-Fi", "Scan with a phone on the same Wi-Fi")).font(.system(size: 13, weight: .semibold))
                Text("\(share.seconds / 60):\(String(format: "%02d", share.seconds % 60)) · \(local("đã tải", "downloads")): \(share.downloads)").font(.system(size: 11).monospacedDigit()).foregroundStyle(skin.muted)
                Chip(label: local("Sao chép liên kết", "Copy link"), symbol: "link") { Clip.copy(share.url); note = Core.snip("CopiedToast") }.frame(width: 200)
            }
            Divider()
            HStack {
                TextField("Webhook https://…", text: $s.webhook).textFieldStyle(.roundedBorder)
                Chip(label: local("Gửi", "Send"), symbol: "paperplane", enabled: s.webhook.hasPrefix("https://")) { upload() }.fixedSize()
            }
            Text(note).font(.system(size: 11)).foregroundStyle(skin.muted).frame(minHeight: 14)
        }.padding(18).frame(width: 340).background(skin.bg).onDisappear { share.stop() }
    }

    // Only after a question that names where the picture goes.
    func upload() {
        guard let url = URL(string: s.webhook), url.scheme == "https", let host = url.host else { return }
        let a = NSAlert()
        a.messageText = local("Gửi ảnh này tới \(host)?", "Send this picture to \(host)?")
        a.addButton(withTitle: local("Gửi", "Send")); a.addButton(withTitle: Core.snip("TranslateCancelBtn"))
        guard a.runModal() == .alertFirstButtonReturn else { return }
        let mark = "mycursorpet-\(UUID().uuidString)"
        var r = URLRequest(url: url, timeoutInterval: 30)
        r.httpMethod = "POST"
        r.setValue("multipart/form-data; boundary=\(mark)", forHTTPHeaderField: "Content-Type")
        var body = Data("--\(mark)\r\nContent-Disposition: form-data; name=\"file\"; filename=\"\(CaptureStore.name()).\(ext)\"\r\nContent-Type: image/\(ext)\r\n\r\n".utf8)
        body.append(data); body.append(Data("\r\n--\(mark)--\r\n".utf8))
        note = "…"
        URLSession.shared.uploadTask(with: r, from: body) { _, response, error in
            let code = (response as? HTTPURLResponse)?.statusCode ?? 0
            DispatchQueue.main.async { note = (200..<300).contains(code) ? local("Đã gửi.", "Sent.") : local("Không gửi được: ", "Could not send: ") + (error?.localizedDescription ?? "HTTP \(code)") }
        }.resume()
    }
}

final class ShareWindow: PlainWindow {
    static let shared = ShareWindow()
    static func show(_ data: Data, _ ext: String) {
        let s = LocalShare(data, ext)
        s.start()
        shared.show("MyCursorPet", size: CGSize(width: 340, height: 480), resizable: false, floating: true, ShareView(share: s, data: data, ext: ext))
    }
}
