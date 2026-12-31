import AppKit
import SwiftUI
import Vision

// Reading text out of pictures with the recognizer that is part of macOS. Nothing leaves the Mac.
struct TextLine { let text: String, box: CGRect } // box: 0 to 1, y down

enum Reader {
    // The menu of the Windows version: automatic, Vietnamese, Chinese, English.
    static func languages(_ choice: Int, _ supported: [String]) -> [String] {
        let wanted = choice == 1 ? ["vi", "en"] : choice == 2 ? ["zh-Hans", "zh-Hant", "en"] : choice == 3 ? ["en"] : [Core.ask("code", Settings.shared.language), "en", "vi", "zh-Hans", "ja", "ko"]
        var found: [String] = []
        for w in wanted { if let s = supported.first(where: { $0.hasPrefix(w) }), !found.contains(s) { found.append(s) } }
        return found
    }

    static func read(_ image: CGImage, language: Int) throws -> [TextLine] {
        let r = VNRecognizeTextRequest()
        r.recognitionLevel = .accurate
        r.usesLanguageCorrection = true
        r.automaticallyDetectsLanguage = language == 0
        let names = languages(language, try r.supportedRecognitionLanguages())
        if !names.isEmpty { r.recognitionLanguages = names }
        try VNImageRequestHandler(cgImage: image).perform([r])
        return (r.results ?? []).compactMap { o in
            guard let t = o.topCandidates(1).first else { return nil }
            let b = o.boundingBox
            return TextLine(text: t.string.precomposedStringWithCanonicalMapping, box: CGRect(x: b.minX, y: 1 - b.maxY, width: b.width, height: b.height))
        }
    }
}

// Online, so only after a yes that is asked for once. Only the text is sent, never the picture.
enum Translator {
    static var endpoint: String {
        get { Settings.shared.store.string(forKey: "translateEndpoint") ?? "" }
        set { Settings.shared.store.set(newValue, forKey: "translateEndpoint") }
    }
    static var key = "" // not saved, as on Windows

    static func allowed() -> Bool {
        if Settings.shared.translate { return true }
        let a = NSAlert()
        a.messageText = Core.snip("TranslateConfirmTitle")
        a.informativeText = Core.snip("TranslateConfirmBody") + "\n\n" + (URL(string: endpoint)?.host ?? "translate.googleapis.com")
        let own = NSTextField(string: endpoint), secret = NSSecureTextField(string: key)
        own.placeholderString = Core.snip("TranslateEndpointLabel"); secret.placeholderString = Core.snip("TranslateApiKeyLabel")
        own.setAccessibilityLabel(own.placeholderString); secret.setAccessibilityLabel(secret.placeholderString)
        own.frame = CGRect(x: 0, y: 30, width: 380, height: 24); secret.frame = CGRect(x: 0, y: 0, width: 380, height: 24)
        let box = NSView(frame: CGRect(x: 0, y: 0, width: 380, height: 56))
        box.addSubview(own); box.addSubview(secret)
        a.accessoryView = box
        a.addButton(withTitle: Core.snip("TranslateAllowBtn")); a.addButton(withTitle: Core.snip("TranslateCancelBtn"))
        NSApp.activate(ignoringOtherApps: true)
        guard a.runModal() == .alertFirstButtonReturn else { return false }
        endpoint = own.stringValue.trimmingCharacters(in: .whitespaces); key = secret.stringValue.trimmingCharacters(in: .whitespaces)
        Settings.shared.translate = true
        return true
    }

    struct Trouble: LocalizedError { let errorDescription: String? }

    static func request(_ text: String, to language: String) throws -> URLRequest {
        var r: URLRequest
        if endpoint.isEmpty {
            r = URLRequest(url: URL(string: "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=\(language)&dt=t")!, timeoutInterval: 12)
            r.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
            // In the body, not the address: a long page would exceed the length servers accept for an address.
            let plain = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
            r.httpBody = Data("q=\(text.addingPercentEncoding(withAllowedCharacters: plain) ?? "")".utf8)
        } else {
            guard let url = URL(string: endpoint), let host = url.host else { throw Trouble(errorDescription: "Invalid translation endpoint URL.") }
            guard url.scheme == "https" || ["localhost", "127.0.0.1"].contains(host) else { throw Trouble(errorDescription: "Custom translation endpoint must use HTTPS (or localhost).") }
            r = URLRequest(url: url, timeoutInterval: 12)
            r.setValue("application/json", forHTTPHeaderField: "Content-Type")
            if !key.isEmpty { r.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization") }
            let body: [String: Any] = endpoint.contains("chat/completions")
                ? ["model": "gpt-4o-mini", "temperature": 0.1, "messages": [
                    ["role": "system", "content": "Translate every line to \(language). Return ONLY the translated lines in exact line order, no commentary."], ["role": "user", "content": text]]]
                : ["q": text, "source": "auto", "target": language]
            r.httpBody = try JSONSerialization.data(withJSONObject: body)
        }
        r.httpMethod = "POST"
        return r
    }

    static func answer(_ data: Data) throws -> String {
        let json = try JSONSerialization.jsonObject(with: data)
        if let parts = (json as? [Any])?.first as? [Any] { return parts.compactMap { ($0 as? [Any])?.first as? String }.joined() }
        if let d = json as? [String: Any] {
            if let m = ((d["choices"] as? [[String: Any]])?.first?["message"] as? [String: Any])?["content"] as? String { return m }
            for k in ["translatedText", "translation", "text"] { if let s = d[k] as? String { return s } }
        }
        throw Trouble(errorDescription: "Unrecognized translation JSON response.")
    }

    static func translate(_ text: String, to language: String) async throws -> String {
        let (data, response) = try await URLSession.shared.data(for: request(text, to: language))
        let code = (response as? HTTPURLResponse)?.statusCode ?? 0
        guard (200..<300).contains(code) else { throw Trouble(errorDescription: "HTTP \(code)") }
        return try answer(data)
    }
}

final class WordsModel: ObservableObject {
    let image: CGImage
    @Published var lines: [TextLine] = []
    @Published var text = ""
    @Published var translation = ""
    @Published var busy = true
    @Published var translating = false
    @Published var trouble = ""
    @Published var language = 0 { didSet { if language != oldValue { read() } } }
    @Published var target = Core.ask("code", Settings.shared.language)
    private var turn = 0

    init(_ image: CGImage) { self.image = image }

    func read(thenTranslate: Bool = false) {
        busy = true; trouble = ""; translation = ""; turn += 1
        let turn = self.turn, language = self.language, image = self.image
        // Vision is slow, but the languages come from the settings, which belong to the main thread.
        DispatchQueue.global(qos: .userInitiated).async {
            let found = Result { try Reader.read(image, language: language) }
            DispatchQueue.main.async {
                guard turn == self.turn else { return }
                self.busy = false
                switch found {
                case .success(let l):
                    self.lines = l; self.text = l.map(\.text).joined(separator: "\n")
                    if l.isEmpty { self.trouble = Core.snip("OcrNoTextFound"); return }
                    Core.ask("recognized")
                    if thenTranslate { self.translate() }
                case .failure(let e): self.trouble = e.localizedDescription
                }
            }
        }
    }

    func translate() {
        guard !text.isEmpty, !translating, Translator.allowed() else { return }
        translating = true; trouble = ""
        let text = self.text, target = self.target
        Task { @MainActor in
            do { translation = try await Translator.translate(text, to: target).precomposedStringWithCanonicalMapping }
            catch { trouble = Core.snip("TranslateErrorPrefix") + error.localizedDescription }
            translating = false
        }
    }
}

struct WordsView: View {
    @ObservedObject var m: WordsModel
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin
    @State private var note = ""
    @State private var picked: Int?

    func copy(_ t: String) { Clip.copy(t); note = Core.snip("CopiedShort"); DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { note = "" } }
    var best: String { m.translation.isEmpty ? m.text : m.translation }

    var body: some View {
        VStack(spacing: 10) {
            header
            HSplitView {
                GeometryReader { picture($0.size) }.frame(minWidth: 220).background(skin.stage).cornerRadius(10)
                texts.frame(minWidth: 260).padding(.leading, 8)
            }
            footer
        }.padding(14).frame(minWidth: 660, minHeight: 380).background(skin.bg)
    }

    var header: some View {
        HStack {
            Text(Core.snip("OcrPanelTitle")).font(.system(size: 14, weight: .bold))
            Text("Apple Vision").font(.system(size: 10.5, weight: .semibold)).padding(.horizontal, 8).padding(.vertical, 3).background(Capsule().fill(skin.soft)).foregroundStyle(skin.accentText)
            Spacer()
            Segments(labels: [Core.snip("OcrLangAuto"), Core.snip("OcrLangVietnamese"), Core.snip("OcrLangChinese"), Core.snip("OcrLangEnglish")], size: 11, choice: $m.language).frame(width: 320)
        }
    }

    // The picture with a box around every line; a click copies the line.
    func picture(_ room: CGSize) -> some View {
        let w = CGFloat(m.image.width), h = CGFloat(m.image.height), k = min(room.width / w, room.height / h), size = CGSize(width: w * k, height: h * k)
        return ZStack(alignment: .topLeading) {
            Image(decorative: m.image, scale: 1).resizable()
            ForEach(m.lines.indices, id: \.self) { i in line(i, size) }
        }.frame(width: size.width, height: size.height).frame(maxWidth: .infinity, maxHeight: .infinity)
    }
    func line(_ i: Int, _ size: CGSize) -> some View {
        let b = m.lines[i].box, text = m.lines[i].text, shape = RoundedRectangle(cornerRadius: 3)
        return shape.fill(skin.accent.opacity(picked == i ? 0.45 : 0.14)).overlay(shape.strokeBorder(skin.accent.opacity(0.7)))
            .frame(width: b.width * size.width, height: b.height * size.height)
            .offset(x: b.minX * size.width, y: b.minY * size.height)
            .onTapGesture { picked = i; copy(text) }.help(text)
    }

    var texts: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(Core.snip("TranslateOriginalLabel")).font(.system(size: 11)).foregroundStyle(skin.muted)
            box($m.text, skin.card)
            if !m.translation.isEmpty {
                Text(Core.snip("TranslateResultLabel")).font(.system(size: 11)).foregroundStyle(skin.muted)
                box($m.translation, skin.soft)
            }
        }
    }
    func box(_ text: Binding<String>, _ fill: Color) -> some View {
        TextEditor(text: text).font(.system(size: 13)).scrollContentBackground(.hidden).padding(6).background(RoundedRectangle(cornerRadius: 10).fill(fill))
    }

    var message: String { m.busy ? Core.snip("OcrScanning") : m.translating ? Core.snip("TranslateInProgress") : !m.trouble.isEmpty ? m.trouble : note }
    var footer: some View {
        HStack(spacing: 6) {
            if m.busy || m.translating { ProgressView().controlSize(.small) }
            Text(message).font(.system(size: 11.5)).foregroundStyle(skin.muted).lineLimit(2)
            Spacer()
            Picker("", selection: $m.target) { ForEach(0..<20, id: \.self) { l in Text(Core.ask("language", l)).tag(Core.ask("code", l)) } }.labelsHidden().frame(width: 130)
            Chip(label: Core.snip("OcrTranslateBtn"), symbol: "character.bubble", enabled: !m.text.isEmpty) { m.translate() }.fixedSize()
            Chip(label: Core.snip("OcrPinNoteBtn"), symbol: "pin", enabled: !m.text.isEmpty) { Pins.pin(Pins.card(best), text: best) }.fixedSize()
            Chip(label: Core.snip("OcrCopyAllBtn"), symbol: "doc.on.doc", on: true, enabled: !m.text.isEmpty) { copy(best) }.fixedSize()
        }
    }
}

final class TextWindow: PlainWindow {
    static let shared = TextWindow()
    static func show(_ image: CGImage, near: CGRect?, translate: Bool) {
        let m = WordsModel(image)
        shared.show("MyCursorPet", size: CGSize(width: 780, height: 460), floating: true, WordsView(m: m))
        m.read(thenTranslate: translate)
    }
}
