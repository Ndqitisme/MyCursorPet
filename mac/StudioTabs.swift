import AppKit
import SwiftUI

struct LookTab: View {
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin
    @State private var group = Core.groups.firstIndex { $0.contains(Settings.shared.character) } ?? 0

    var body: some View {
        VStack(spacing: 10) {
            Segments(labels: (0..<5).map { Core.text("GroupNames", $0) }, size: 11.5, choice: $group)
            Grid2(data: Core.groups[group], columns: 4) { c in
                CharacterCell(name: Core.character(c), on: s.character == c, picture: Portraits.round(c, 34)) { s.character = c }
            }
            Card(Core.text("PowerSection"), trailing: "Metal") {
                Grid2(data: 0..<14, columns: 7, spacing: 5) { p in Chip(label: Core.text("PowerNames", p), on: s.power == p, size: 11) { s.power = p } }
            }
            Card {
                HStack {
                    Text(Core.text("SizeSection")).font(.system(size: 12, weight: .semibold)).foregroundStyle(skin.muted)
                    Spacer()
                    Chip(label: Core.text("RandomCoat"), symbol: "dice") { App.shared?.randomCharacter() }.fixedSize()
                }
                Segments(labels: (0..<5).map { Core.text("Sizes", $0) }, choice: $s.size)
            }
            Card {
                HStack(spacing: 12) {
                    Segments(labels: (0..<3).map { Core.text("ShadingNames", $0) }, size: 11, choice: $s.shading)
                    Segments(labels: (0..<4).map { Core.text("OutlineNames", $0) }, size: 11, choice: $s.outline)
                }
                HStack(spacing: 8) {
                    Text(Core.text("LookPatternLabel")).font(.system(size: 11)).foregroundStyle(skin.muted).lineLimit(1).frame(width: 62, alignment: .leading)
                    ForEach(0..<3) { v in
                        let name = Core.ask("variant", "\(s.character),\(v),\(s.language)")
                        Button { s.variant = v } label: {
                            HStack(spacing: 4) {
                                Image(nsImage: Portraits.card(s.character, variant: v, yaw: 0.5, 46))
                                Text(name).font(.system(size: 11, weight: .medium)).lineLimit(2).minimumScaleFactor(0.7)
                                Spacer(minLength: 0)
                            }
                            .padding(3).frame(maxWidth: .infinity)
                            .background(RoundedRectangle(cornerRadius: 10).fill(s.variant == v ? skin.soft : skin.stage)
                                .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(s.variant == v ? skin.accent : skin.border, lineWidth: s.variant == v ? 1.5 : 1)))
                            .contentShape(Rectangle())
                        }.buttonStyle(.plain).accessibilityLabel(name)
                    }
                }
                Swatches(label: Core.text("LookFurLabel"), colors: [0xF48C45, 0x1D1A29, 0xFFFDF8, 0xF49AC2, 0x68B8F0, 0xA78BFA], choice: $s.fur)
                Swatches(label: Core.text("LookMarkLabel"), colors: [0x5B4A42, 0xE67E35, 0x8F7AA8, 0x2F9E8F, 0xC94C6A, 0xF5D26A], choice: $s.marks)
                Swatches(label: Core.text("LookEyeLabel"), colors: [0xFFCC33, 0x2AB8FF, 0x4ADE80, 0xF472B6], choice: $s.eyes)
            }
        }
        .onChange(of: s.character) { _, c in if !Core.groups[group].contains(c) { group = Core.groups.firstIndex { $0.contains(c) } ?? group } }
    }
}

struct CharacterCell: View {
    @Environment(\.skin) var skin
    @State private var over = false
    let name: String, on: Bool, picture: NSImage, action: () -> Void
    var body: some View {
        Button(action: action) {
            HStack(spacing: 7) {
                Image(nsImage: picture)
                Text(name).font(.system(size: 11.5, weight: .medium)).lineLimit(2).minimumScaleFactor(0.75).multilineTextAlignment(.leading)
                Spacer(minLength: 0)
            }
            .padding(6).frame(maxWidth: .infinity, minHeight: 46)
            .background(RoundedRectangle(cornerRadius: 11).fill(on ? skin.soft : over ? skin.hover : skin.card)
                .overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(on || over ? skin.accent : skin.border, lineWidth: on ? 1.6 : 1)))
            .contentShape(Rectangle())
        }.buttonStyle(.plain).onHover { over = $0 }.help(name).accessibilityLabel(name).accessibilityAddTraits(on ? .isSelected : [])
    }
}

struct CursorTab: View {
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin
    var blocked: String? { s.hidePet ? Core.text("BlockedByHiddenPet") : nil }

    var body: some View {
        VStack(spacing: 10) {
            Card(Core.text("CursorSection")) {
                Text(local("macOS không cho ứng dụng thay con trỏ của máy, nên món đồ sẽ đi kèm ngay cạnh con trỏ.",
                           "macOS does not let an app replace the system pointer, so the toy travels right beside it."))
                    .font(.system(size: 11)).foregroundStyle(skin.muted).fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 6) {
                    toy(Toy.signature, Core.text("SignatureAutoTitle"), note: Core.text("PropNames", Core.numbers("prop", s.character).first ?? 0))
                    toy(Toy.pawPrint, Core.text("Cursors", Toy.pawPrint)).frame(width: 150)
                }
                Grid2(data: Toy.grid, columns: 3) { id in toy(id, Core.text("Cursors", id)) }
                Chip(label: local("Chọn ảnh PNG, GIF…", "Choose a picture…"), symbol: "photo") { pickImage() }
            }
            Card {
                Swatches(label: Core.text("MarkerStyleLabel"), colors: [0xE84B3C, 0xEA7E36, 0xE5B437, 0x22C55E, 0x3B82F6, 0x1D1A29], choice: $s.marker)
                Segments(labels: ["S", "M", "L"], choice: $s.markerSize)
            }
            Switch(label: Core.text("CursorOnlyToggle"), on: $s.hidePet)
            Grid2(data: 0..<3, columns: 3) { i in
                if i == 0 { Switch(label: Core.text("LaserTrailLabel"), on: $s.laserTrail) }
                else if i == 1 { Switch(label: Core.text("ToyReactionLabel"), blocked: blocked, on: $s.toyReaction) }
                else { Switch(label: Core.text("SafeClearanceLabel"), blocked: blocked, on: $s.safeClick) }
            }
        }
    }

    func toy(_ id: Int, _ name: String, note: String? = nil) -> some View {
        CharacterCell(name: note.map { "\(name)\n\($0)" } ?? name, on: s.toy == id, picture: Portraits.toy(id, 30)) {
            if id == Toy.custom && s.toyImage.isEmpty { pickImage() } else { s.toy = id }
        }
    }
    func pickImage() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.png, .gif, .jpeg, .tiff, .heic, .ico]
        guard panel.runModal() == .OK, let url = panel.url else { return }
        // Kept beside the settings, so that moving the original does not matter.
        let home = CaptureStore.folder.deletingLastPathComponent().appendingPathComponent("cursor-\(Int(Date().timeIntervalSince1970)).\(url.pathExtension)")
        do { try FileManager.default.copyItem(at: url, to: home) } catch { NSAlert(error: error).runModal(); return }
        s.toyImage = home.path
        s.toy = Toy.custom
    }
}

struct ActionsTab: View {
    @ObservedObject var s = Settings.shared
    @ObservedObject var stage = StageModel.shared
    @Environment(\.skin) var skin
    @State private var page = 0
    static let symbols = ["drop.fill", "hands.clap", "hare.fill", "speaker.wave.2.fill", "hand.point.left.fill", "hand.point.right.fill", "hands.sparkles.fill", "arrow.triangle.2.circlepath",
                          "arrow.clockwise", "tornado", "moon.zzz.fill", "sun.max.fill", "ear", "ladybug.fill", "circle.dotted", "exclamationmark.triangle.fill",
                          "figure.gymnastics", "wind", "eye.fill", "arrow.uturn.left", "hand.wave.fill", "nose.fill", "face.smiling", "bed.double.fill",
                          "party.popper.fill", "eyes", "music.note", "bolt.shield.fill"]

    var body: some View {
        VStack(spacing: 10) {
            Card(Core.text("IdleToySection")) {
                Grid2(data: 0..<6, columns: 6, spacing: 5) { i in
                    Button { s.idleToy = i } label: {
                        VStack(spacing: 2) {
                            Image(nsImage: Portraits.plaything(i, 32, accent: 0xEA7E36, muted: 0x87807A))
                            Text(Core.text("IdleToyNames", i)).font(.system(size: 10.5)).lineLimit(1).minimumScaleFactor(0.7)
                        }
                        .padding(5).frame(maxWidth: .infinity)
                        .background(RoundedRectangle(cornerRadius: 10).fill(s.idleToy == i ? skin.soft : skin.stage)
                            .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(s.idleToy == i ? skin.accent : skin.border, lineWidth: s.idleToy == i ? 1.6 : 1)))
                        .contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
            }
            Segments(labels: [Core.text("ActionTabBasic"), Core.text("ActionTabAdvanced"), Core.text("ActionTabTriggers")], choice: $page)
            if page < 2 {
                Grid2(data: page == 0 ? 0..<16 : 16..<28, columns: 2) { i in
                    let name = Core.text("StudioActions", i)
                    Chip(label: name, symbol: Self.symbols[i], on: stage.action == name) { stage.play(StageModel.actions[i], name) }
                }
            } else {
                Grid2(data: 0..<9, columns: 2) { i in Switch(label: Core.text("ReactionNames", i), on: reaction(1 << i)) }
                Chip(label: Core.text("ReactionsResetBtn"), symbol: "checkmark.circle") { s.reactions = Settings.allReactions }
            }
            Chip(label: (stage.showing ? "■ " : "▶ ") + Core.text("ShowcaseBtn"), on: stage.showing) { stage.toggleShowcase() }
        }
    }
    func reaction(_ bit: Int) -> Binding<Bool> { Binding(get: { s.has(bit) }, set: { s.set(bit, $0) }) }
}

struct SettingsTab: View {
    @ObservedObject var s = Settings.shared
    @ObservedObject var hotkeys = Hotkeys.shared
    @Environment(\.skin) var skin
    @State private var page = 0
    @State private var search = ""
    @State private var login = Login.on
    @State private var recording: Tool?
    @State private var warning = ""
    @State private var monitor: Any?
    static let opacities = [40, 60, 75, 90, 100]

    var body: some View {
        VStack(spacing: 10) {
            Segments(labels: [Core.text("SettingsPageGeneral"), Core.text("SettingsPageLanguages") + " (20)", Core.text("SettingsPageHotkeys")], choice: $page)
            switch page {
            case 0: general
            case 1: languages
            default: shortcuts
            }
        }
        .onChange(of: page) { stopRecording() }.onDisappear { stopRecording() }
    }

    var hidden: String? { s.hidePet ? Core.text("BlockedByHiddenPet") : nil }

    var general: some View {
        VStack(spacing: 10) {
            Card(Core.text("VolumeSection"), trailing: s.volume == 0 ? Core.text("Mute") : "\(s.volume)%") {
                HStack {
                    Button { s.toggleSound() } label: { Image(systemName: s.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2.fill") }.buttonStyle(.plain).accessibilityLabel(Core.text("Mute"))
                    Slider(value: Binding(get: { Double(s.volume) }, set: { s.volume = Int($0) }), in: 0...100) { editing in if !editing && s.volume > 0 { Pet.shared.demo("meow") } }
                }
            }
            Card(Core.text("OpacitySection"), trailing: "\(s.opacity)%") {
                HStack(spacing: 5) { ForEach(Self.opacities, id: \.self) { o in Chip(label: "\(o)%", on: s.opacity == o) { s.opacity = o } } }
            }
            Card(Core.text("ThemeSection")) { Segments(labels: (0..<3).map { Core.text("ThemeNames", $0) }, choice: $s.theme) }
            Card {
                HStack {
                    Text(Core.text("SquadSettingLabel")).font(.system(size: 12, weight: .medium))
                    Spacer()
                    Segments(labels: ["1", "2", "3"], choice: Binding(get: { s.squad - 1 }, set: { s.squad = $0 + 1 })).frame(width: 190)
                }
            }
            Grid2(data: 0..<12, columns: 2) { i in toggle(i) }
            Text(local("\"\(Core.text("FindSpaceLabel"))\" cần quyền Ghi màn hình. Phím hiện trên bàn phím của thú cưng cần quyền Giám sát đầu vào; không có quyền này thú cưng vẫn gõ theo bạn nhưng không biết phím nào.",
                       "\"\(Core.text("FindSpaceLabel"))\" needs Screen Recording. The keys on the pet's keyboard need Input Monitoring; without it the pet still types along but cannot tell which key."))
                .font(.system(size: 11)).foregroundStyle(skin.muted).fixedSize(horizontal: false, vertical: true)
            if !Permission.keyboard.granted {
                Chip(label: local("Cho thú cưng thấy phím bạn gõ…", "Let the pet see which keys you type…"), symbol: "keyboard") { Permission.keyboard.request() }
            }
        }
    }

    @ViewBuilder func toggle(_ i: Int) -> some View {
        switch i {
        case 0: Switch(label: Core.text("YarnLabel"), blocked: hidden, on: Binding(get: { s.has(Settings.Reaction.dragYarn) }, set: { s.set(Settings.Reaction.dragYarn, $0) }))
        case 1: Switch(label: Core.text("CaptureHideLabel"), on: Binding(get: { s.hideInCapture }, set: { s.hideInCapture = $0; Pet.shared.applySharing() }))
        case 2: Switch(label: Core.text("BongoOnTypeLabel"), blocked: hidden, on: $s.typeAlong)
        case 3: Switch(label: Core.text("HideTypingLabel"), blocked: hidden ?? (s.typeAlong ? Core.text("BlockedByTyping") : nil), on: $s.fadeWhileTyping)
        case 4: Switch(label: Core.text("HideFullscreenLabel"), on: $s.hideInFullscreen)
        case 5: Switch(label: Core.text("ShrinkMenuLabel"), blocked: hidden, on: $s.shrinkForMenus)
        case 6: Switch(label: Core.text("AvoidTextLabel"), blocked: hidden, on: $s.avoidText)
        case 7: Switch(label: Core.text("FindSpaceLabel"), blocked: hidden, on: Binding(get: { s.findSpace }, set: { s.findSpace = $0 && Permission.screen.request() }))
        case 8: Switch(label: Core.text("ReactSystemLabel"), blocked: hidden, on: Binding(
            get: { s.reactions & (Settings.Reaction.volumeCall | Settings.Reaction.busySpin) != 0 }, set: { s.set(Settings.Reaction.volumeCall | Settings.Reaction.busySpin, $0) }))
        case 9: Switch(label: Core.text("AllowSleepLabel"), blocked: hidden, on: $s.allowSleep)
        case 10: Switch(label: Core.text("StartLoginLabel"), on: Binding(get: { login }, set: { Login.on = $0; login = Login.on }))
        default: Switch(label: local("Đeo kính", "Wear glasses"), blocked: hidden, on: $s.glasses)
        }
    }

    var languages: some View {
        let found = Core.numbers("languages", search)
        return VStack(spacing: 10) {
            HStack {
                Image(systemName: "magnifyingglass").foregroundStyle(skin.muted)
                TextField(Core.text("LangSearchPlaceholder"), text: $search).textFieldStyle(.plain)
                Text("\(found.count)/20").font(.system(size: 11)).foregroundStyle(skin.muted)
                if !search.isEmpty { Button { search = "" } label: { Image(systemName: "xmark.circle.fill") }.buttonStyle(.plain).accessibilityLabel(Core.text("LangSearchClear")) }
            }
            .padding(10).background(RoundedRectangle(cornerRadius: 11).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(skin.border)))
            if found.isEmpty { Text(Core.text("LangSearchNoResult")).foregroundStyle(skin.muted).padding(30) }
            Grid2(data: found, columns: 2) { l in Chip(label: "\(Core.ask("language", l)) · \(Core.ask("code", l).uppercased())", on: s.language == l) { s.language = l } }
        }
    }

    var shortcuts: some View {
        VStack(spacing: 6) {
            ForEach(Tool.allCases, id: \.self) { t in
                HStack {
                    Text(t.title).font(.system(size: 12.5, weight: .medium))
                    Spacer()
                    Chip(label: recording == t ? Core.text("HotkeyRecordPrompt") : hotkeys.keys[t]?.text ?? "—", on: recording == t) { recording == t ? stopRecording() : record(t) }.frame(width: 200)
                    Chip(label: "", symbol: "arrow.counterclockwise") { _ = hotkeys.set(t, hotkeys.usual(t)) }.frame(width: 34).accessibilityLabel(Core.text("LookResetBtn"))
                }
                .padding(.leading, 12).padding(.trailing, 6).frame(minHeight: 38)
                .background(RoundedRectangle(cornerRadius: 10).fill(skin.card).overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(hotkeys.taken.contains(t) ? .red : skin.border)))
            }
            Text(warning.isEmpty ? hotkeys.taken.isEmpty ? Core.text("HotkeyHint") : Core.text("HotkeyConflictMsg") : warning)
                .font(.system(size: 11)).foregroundStyle(warning.isEmpty && hotkeys.taken.isEmpty ? skin.muted : .red)
        }
    }

    func record(_ t: Tool) {
        stopRecording()
        recording = t
        StudioWindow.shared.recording = true
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { e in
            if e.keyCode == 53 { stopRecording(); return nil }
            if e.keyCode == 51 { _ = hotkeys.set(t, nil); stopRecording(); return nil } // Delete takes the shortcut away
            let k = Shortcut(key: Int(e.keyCode), flags: e.modifierFlags)
            if !k.allowed { warning = local("Hãy giữ thêm Control hoặc Command.", "Hold Control or Command as well."); return nil }
            warning = hotkeys.set(t, k) ? "" : Core.text("HotkeyConflictMsg")
            stopRecording(keep: true)
            return nil
        }
    }
    func stopRecording(keep: Bool = false) {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil; recording = nil
        StudioWindow.shared.recording = false
        if !keep { warning = "" }
    }
}

struct ToolsTab: View {
    @ObservedObject var s = Settings.shared
    @ObservedObject var spotlight = Spotlight.shared
    @ObservedObject var magnifier = Magnifier.shared
    @ObservedObject var keys = KeyDisplay.shared
    @Environment(\.skin) var skin

    func tool(_ t: Tool, _ symbol: String, on: Bool = false) -> some View {
        let k = Hotkeys.shared.text(t)
        return Chip(label: k.isEmpty ? t.title : "\(t.title)  \(k)", symbol: symbol, on: on) { App.shared?.run(t) }
    }

    var body: some View {
        VStack(spacing: 10) {
            Card(Core.text("ToolsCapSection")) {
                Grid2(data: 0..<6, columns: 2) { i in
                    switch i {
                    case 0: tool(.snip, "camera.viewfinder")
                    case 1: tool(.pin, "pin.fill")
                    case 2: Chip(label: Core.text("ToolHistory"), symbol: "photo.stack") { HistoryWindow.shared.open() }
                    case 3: Chip(label: Core.text("ToolGif"), symbol: "record.circle") { Snip.begin(.gif) }
                    case 4: Switch(label: Core.text("ToolCaptureWithPet"), on: $s.captureWithPet)
                    default: Chip(label: Core.text("ToolDropShelf"), symbol: "tray.and.arrow.down.fill") { Shelf.shared.toggle() }
                    }
                }
            }
            Card(Core.text("ToolsProdSection")) {
                Grid2(data: 0..<8, columns: 2) { i in
                    switch i {
                    case 0: tool(.ocr, "text.viewfinder")
                    case 1: tool(.color, "eyedropper")
                    case 2: tool(.ruler, "ruler")
                    case 3: tool(.clipboard, "list.clipboard")
                    case 4: tool(.draw, "pencil.tip.crop.circle")
                    case 5: tool(.spotlight, "flashlight.on.fill", on: spotlight.on)
                    case 6: tool(.magnifier, "plus.magnifyingglass", on: magnifier.on)
                    default: Chip(label: Core.text("ToolPresHud"), symbol: "keyboard", on: keys.on) { KeyDisplay.shared.toggle() }
                    }
                }
            }
            TimelineView(.periodic(from: .now, by: 1)) { _ in
                Card(Core.text("ToolsCompSection")) {
                    let badge = Core.ask("badge", s.language)
                    HStack(spacing: 6) {
                        tool(.note, "note.text")
                        Chip(label: badge.isEmpty ? Core.text("ToolPomodoro") : badge, symbol: "timer", on: !badge.isEmpty) { Core.ask("focus"); s.objectWillChange.send() }
                    }
                    Grid2(data: 0..<4, columns: 2) { i in
                        switch i {
                        case 0: Switch(label: Core.text("ToolMusicDance"), on: Binding(get: { s.musicDance }, set: { s.musicDance = $0 && Permission.screen.request() }))
                        case 1: Switch(label: Core.text("ToolEyeRest"), on: $s.eyeRest)
                        case 2: Switch(label: Core.text("ToolHydration"), on: $s.water)
                        default: Switch(label: Core.text("ToolContextAware"), on: $s.contextAware)
                        }
                    }
                    HStack(spacing: 6) {
                        Chip(label: Core.text("ToolExportPack"), symbol: "square.and.arrow.up") { Packs.export() }
                        Chip(label: Core.text("ToolImportPack"), symbol: "square.and.arrow.down") { Packs.open() }
                    }
                    Text(Core.ask("stats", s.language)).font(.system(size: 11)).foregroundStyle(skin.muted)
                }
            }
        }
    }
}

struct SupportTab: View {
    @ObservedObject var s = Settings.shared
    @Environment(\.skin) var skin
    @State private var page = 0
    @State private var copied = ""

    var body: some View {
        VStack(spacing: 10) {
            Segments(labels: [Core.text("DonatePageWise"), Core.text("DonatePageSwift")], choice: $page)
            Card(page == 0 ? "Donate via Wise / Remitly" : "SWIFT", trailing: Core.text("DonateClickHint")) {
                ForEach(Core.ask(page == 0 ? "wise" : "swift").components(separatedBy: "\n"), id: \.self) { row in
                    let p = row.components(separatedBy: "\t")
                    Button { copy(p[1], row) } label: {
                        HStack(alignment: .firstTextBaseline) {
                            Text(p[0]).font(.system(size: 11)).foregroundStyle(skin.muted).frame(width: 150, alignment: .leading)
                            Text(p[1]).font(.system(size: 12.5, weight: .semibold)).multilineTextAlignment(.leading)
                            Spacer()
                            Image(systemName: copied == row ? "checkmark" : "doc.on.doc").foregroundStyle(copied == row ? skin.teal : skin.muted)
                        }.padding(8).background(RoundedRectangle(cornerRadius: 9).fill(skin.stage)).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
                Chip(label: copied == "all" ? Core.text("DonateCopied") : Core.text("DonateCopyAll"), symbol: "doc.on.doc", on: copied == "all") { copy(Core.ask(page == 0 ? "wise block" : "swift block"), "all") }
            }
            if page == 0 {
                Card {
                    HStack(alignment: .top, spacing: 16) {
                        Image(nsImage: NSImage(cgImage: QRCode.image(Core.ask("vietqr"), 480), size: NSSize(width: 160, height: 160))).padding(8).background(.white).cornerRadius(10).accessibilityLabel("VietQR")
                        VStack(alignment: .leading, spacing: 8) {
                            Text(Core.text("DonateQrTitle")).font(.system(size: 14, weight: .bold))
                            Text(Core.text("DonateQrDesc")).font(.system(size: 11.5)).foregroundStyle(skin.muted)
                            Text(Core.ask("bank")).font(.system(size: 11.5)).foregroundStyle(skin.muted)
                            Text(Core.ask("account")).font(.system(size: 17, weight: .bold, design: .monospaced))
                            HStack {
                                Chip(label: copied == "account" ? Core.text("DonateCopied") : Core.text("DonateCopyAcct"), on: copied == "account") { copy(Core.ask("account"), "account") }
                                Chip(label: Core.text("DonateSaveQr")) { CaptureStore.saveAs(Pixels.png(QRCode.image(Core.ask("vietqr"), 1024)), .png, "png") }
                            }
                        }
                    }
                }
            }
            Text(Core.text("DonateDirectNote")).font(.system(size: 11)).foregroundStyle(skin.muted)
        }
    }
    func copy(_ text: String, _ mark: String) {
        Clip.copy(text)
        copied = mark
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.6) { if copied == mark { copied = "" } }
    }
}
