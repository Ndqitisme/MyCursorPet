import AppKit
import SwiftUI

// Sticky notes. A line that starts with "[ ]" is a task; ticking it makes the pet celebrate.
struct Note: Codable, Identifiable {
    var id = UUID()
    var text: String
    var theme = 0
    var frame: CGRect
    var onTop = true
}

final class Notes {
    static let shared = Notes()
    static let most = 12
    private var windows: [UUID: NoteWindow] = [:]
    private var file: URL { CaptureStore.folder.deletingLastPathComponent().appendingPathComponent("notes.json") }
    private var pending: DispatchWorkItem?

    static func load(_ data: Data) -> [Note] { (try? JSONDecoder().decode([Note].self, from: data)) ?? [] }

    func restore() {
        guard let data = try? Data(contentsOf: file) else { return }
        let notes = Self.load(data)
        // A file that cannot be read is kept beside the new one instead of being written over.
        if notes.isEmpty, data.count > 4 { try? FileManager.default.copyItem(at: file, to: file.appendingPathExtension("bak")) }
        notes.prefix(Self.most).forEach { show($0) }
    }
    func add() {
        guard windows.count < Self.most else { return Pet.shared.say(local("Đã mở tối đa \(Self.most) ghi chú.", "\(Self.most) notes are open already."), 3) }
        let free = NSScreen.underMouse.visibleFrame, n = CGFloat(windows.count % 6) * 26
        let start = local("[ ] Ghi chú mới của bạn\n[ ] Tick vào đây để thú bắn pháo hoa!", "[ ] Your quick note\n[ ] Tick me for fireworks!")
        show(Note(text: start, theme: windows.count % 3, frame: CGRect(x: free.midX - 130 + n, y: free.midY - 100 - n, width: 260, height: 210)))
        NSApp.activate(ignoringOtherApps: true)
        changed()
    }
    private func show(_ note: Note) {
        var note = note
        // Bring back a note whose display is gone.
        if !NSScreen.screens.contains(where: { $0.visibleFrame.intersection(note.frame).size.area > 2000 }) {
            let free = NSScreen.screens[0].visibleFrame
            note.frame.origin = CGPoint(x: free.midX - note.frame.width / 2, y: free.midY - note.frame.height / 2)
        }
        windows[note.id] = NoteWindow(note)
    }
    func remove(_ id: UUID) {
        let a = NSAlert()
        a.messageText = local("Xóa ghi chú này?", "Delete this sticky note?")
        a.addButton(withTitle: local("Xóa", "Delete")); a.addButton(withTitle: Core.snip("TranslateCancelBtn"))
        NSApp.activate(ignoringOtherApps: true)
        guard a.runModal() == .alertFirstButtonReturn, let w = windows.removeValue(forKey: id) else { return }
        w.panel.close()
        changed()
    }
    func changed() {
        pending?.cancel()
        let w = DispatchWorkItem { [unowned self] in save() }
        pending = w
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6, execute: w)
    }
    func save() {
        guard !windows.isEmpty || FileManager.default.fileExists(atPath: file.path) else { return }
        try? JSONEncoder().encode(windows.values.map(\.model.note).sorted { $0.id.uuidString < $1.id.uuidString }).write(to: file, options: .atomic)
    }

    // What a line is: a task that is open or done, or plain text.
    static func task(_ line: String) -> (done: Bool, text: String)? {
        var s = line.trimmingCharacters(in: .whitespaces)
        if s.hasPrefix("- ") { s = String(s.dropFirst(2)) }
        for (mark, done) in [("[ ]", false), ("[x]", true), ("[X]", true)] where s.hasPrefix(mark) { return (done, s.dropFirst(3).trimmingCharacters(in: .whitespaces)) }
        return nil
    }
}

final class NoteModel: ObservableObject {
    @Published var note: Note { didSet { Notes.shared.changed() } }
    @Published var editing = false
    init(_ note: Note) { self.note = note; editing = !note.text.components(separatedBy: "\n").contains { Notes.task($0) != nil } }

    func tick(_ line: Int) {
        var lines = note.text.components(separatedBy: "\n")
        guard let t = Notes.task(lines[line]) else { return }
        lines[line] = (t.done ? "[ ] " : "[x] ") + t.text
        note.text = lines.joined(separator: "\n")
        if !t.done { Pet.shared.celebrate() }
    }
}

final class NoteWindow: NSObject, NSWindowDelegate {
    let model: NoteModel, panel: NSPanel
    init(_ note: Note) {
        model = NoteModel(note)
        panel = KeyNote(contentRect: note.frame, styleMask: [.borderless, .resizable, .nonactivatingPanel], backing: .buffered, defer: false)
        super.init()
        panel.isReleasedWhenClosed = false; panel.isOpaque = false; panel.backgroundColor = .clear; panel.hasShadow = true; panel.hidesOnDeactivate = false
        panel.isMovableByWindowBackground = true; panel.minSize = CGSize(width: 180, height: 120)
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.contentView = NSHostingView(rootView: NoteView(m: model, window: self))
        panel.delegate = self
        raise()
        panel.orderFrontRegardless()
    }
    func raise() { panel.level = model.note.onTop ? .floating : .normal }
    func windowDidMove(_ n: Notification) { model.note.frame = panel.frame }
    func windowDidResize(_ n: Notification) { model.note.frame = panel.frame }
}
final class KeyNote: NSPanel { override var canBecomeKey: Bool { true } }

struct NoteView: View {
    @ObservedObject var m: NoteModel
    unowned let window: NoteWindow
    static let paper = [0xFFF9E0, 0xE8F8EE, 0xE8F4FF], bar = [0xF5E4AE, 0xC0E8CE, 0xC0DEF8], edge = [0xDAC68C, 0x9CCCAC, 0x9CC0E0]

    func button(_ symbol: String, _ tip: String, _ run: @escaping () -> Void) -> some View {
        Button(action: run) { Image(systemName: symbol).font(.system(size: 12, weight: .medium)).frame(width: 25, height: 22).contentShape(Rectangle()) }.buttonStyle(.plain).help(tip).accessibilityLabel(tip)
    }
    var body: some View {
        let t = m.note.theme % 3, lines = m.note.text.components(separatedBy: "\n")
        VStack(spacing: 0) {
            HStack(spacing: 1) {
                button(m.editing ? "checkmark" : "pencil", m.editing ? local("Xem", "Done") : local("Sửa", "Edit")) { m.editing.toggle() }
                button("checklist", local("Thêm việc", "Add a task")) { m.note.text = m.note.text.trimmingCharacters(in: .whitespacesAndNewlines) + "\n[ ] "; m.editing = true }
                Spacer()
                button("paintpalette", Core.text("ThemeSection")) { m.note.theme = (t + 1) % 3 }
                button(m.note.onTop ? "pin.fill" : "pin.slash", local("Luôn ở trên cùng", "Keep on top")) { m.note.onTop.toggle(); window.raise() }
                button("trash", local("Xóa", "Delete")) { Notes.shared.remove(m.note.id) }
            }.padding(.horizontal, 6).frame(height: 28).background(Color(rgb: Self.bar[t]))
            if m.editing {
                TextEditor(text: $m.note.text).font(.system(size: 13)).scrollContentBackground(.hidden).padding(6)
            } else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 5) {
                        ForEach(lines.indices, id: \.self) { i in
                            if let task = Notes.task(lines[i]) {
                                Button { m.tick(i) } label: {
                                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                                        Image(systemName: task.done ? "checkmark.square.fill" : "square").foregroundStyle(Color(rgb: 0xEA7E36))
                                        Text(task.text).strikethrough(task.done).foregroundStyle(Color(rgb: task.done ? 0x807C76 : 0x221E1C)).multilineTextAlignment(.leading)
                                    }.contentShape(Rectangle())
                                }.buttonStyle(.plain)
                            } else { Text(lines[i].isEmpty ? " " : lines[i]) }
                        }
                    }.font(.system(size: 13)).padding(10).frame(maxWidth: .infinity, alignment: .leading)
                }.onTapGesture(count: 2) { m.editing = true }
            }
        }
        .foregroundStyle(Color(rgb: 0x221E1C)).background(Color(rgb: Self.paper[t])).clipShape(RoundedRectangle(cornerRadius: 10))
        .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(Color(rgb: Self.edge[t]))).environment(\.colorScheme, .light)
    }
}
