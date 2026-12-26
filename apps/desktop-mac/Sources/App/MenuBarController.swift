import AppKit
import CoreGraphics
import Foundation
import MyCursorPetCore
import MyCursorPetSkin

// MARK: - Bilingual UI Strings (Vietnamese default / English)

enum L10n {
    static func statusHeader(
        skinName: String,
        mode: CursorMode,
        enabled: Bool,
        reducedMotion: Bool,
        lang: AppLanguage
    ) -> String {
        switch lang {
        case .vi:
            guard enabled else { return "\(skinName) — Đang tạm dừng" }
            let modeText = mode == .companion ? "Đồng hành" : "Thay con trỏ"
            return reducedMotion ? "\(skinName) — \(modeText) · Giảm chuyển động" : "\(skinName) — \(modeText)"
        case .en:
            guard enabled else { return "\(skinName) — Paused" }
            let modeText = mode == .companion ? "Companion" : "Replace"
            return reducedMotion ? "\(skinName) — \(modeText) · Reduced Motion" : "\(skinName) — \(modeText)"
        }
    }

    static func statusTooltip(skinName: String, enabled: Bool, reducedMotion: Bool, lang: AppLanguage) -> String {
        switch lang {
        case .vi:
            if !enabled { return "MyCursorPet — Đang tạm dừng (\(skinName))" }
            if reducedMotion { return "MyCursorPet — Giảm chuyển động (\(skinName))" }
            return "MyCursorPet — Đang chạy (\(skinName))"
        case .en:
            if !enabled { return "MyCursorPet — Paused (\(skinName))" }
            if reducedMotion { return "MyCursorPet — Reduced Motion (\(skinName))" }
            return "MyCursorPet — Active (\(skinName))"
        }
    }

    static func togglePet(enabled: Bool, lang: AppLanguage) -> String {
        switch lang {
        case .vi: return enabled ? "Tạm dừng thú cưng (⌃⌥⌘P)" : "Bật thú cưng (⌃⌥⌘P)"
        case .en: return enabled ? "Pause Pet (⌃⌥⌘P)" : "Enable Pet (⌃⌥⌘P)"
        }
    }

    static func skinMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Chọn Skin" : "Skin"
    }

    static func noSkinsFound(_ lang: AppLanguage) -> String {
        lang == .vi ? "(Chưa tìm thấy gói skin)" : "(No skin packs found)"
    }

    static func modeMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Chế độ con trỏ" : "Cursor Mode"
    }

    static func modeCompanion(_ lang: AppLanguage) -> String {
        lang == .vi ? "Đồng hành (Giữ mũi tên gốc)" : "Companion (Keep OS Cursor)"
    }

    static func modeReplace(_ lang: AppLanguage) -> String {
        lang == .vi ? "Thay con trỏ" : "Replace Cursor"
    }

    static func sizeMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Kích thước" : "Size"
    }

    static func opacityMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Độ đậm" : "Opacity"
    }

    static func pointerMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Hình con trỏ (chế độ đồng hành)" : "Pointer Picture (Companion Mode)"
    }

    static func pointerToy(_ toy: PointerToy, lang: AppLanguage) -> String {
        switch toy {
        case .arrow: return lang == .vi ? "Con trỏ macOS" : "macOS Pointer"
        case .laser: return lang == .vi ? "Chấm laser" : "Laser Dot"
        case .fish: return lang == .vi ? "Con cá" : "Fish"
        case .yarn: return lang == .vi ? "Cuộn len" : "Yarn Ball"
        case .feather: return lang == .vi ? "Lông vũ" : "Feather"
        case .mouse: return lang == .vi ? "Chuột đồ chơi" : "Toy Mouse"
        }
    }

    static func actMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Diễn động tác" : "Play Movement"
    }

    static func noActs(_ lang: AppLanguage) -> String {
        lang == .vi ? "(Skin này không có động tác phụ)" : "(Not available in this skin)"
    }

    static func act(_ act: PetAct, lang: AppLanguage) -> String {
        switch act {
        case .pet: return lang == .vi ? "Được vuốt ve" : "Being Petted"
        case .wash: return lang == .vi ? "Rửa mặt" : "Wash Face"
        case .knead: return lang == .vi ? "Nhồi chân" : "Knead"
        case .ear_scratch: return lang == .vi ? "Gãi tai" : "Scratch Ear"
        case .peek_bug: return lang == .vi ? "Ngó con bọ" : "Watch a Bug"
        case .pounce: return lang == .vi ? "Nhảy vồ" : "Pounce"
        case .startle: return lang == .vi ? "Giật mình" : "Startle"
        }
    }

    static func throwToy(isOut: Bool, lang: AppLanguage) -> String {
        if isOut { return lang == .vi ? "Cất đồ chơi" : "Put Toy Away" }
        return lang == .vi ? "Ném đồ chơi" : "Throw Toy"
    }

    static func behaviorMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Hành vi" : "Behavior"
    }

    static func allowSleep(_ lang: AppLanguage) -> String {
        lang == .vi ? "Ngủ khi rảnh" : "Nap when away"
    }

    static func reducedMotion(_ lang: AppLanguage) -> String {
        lang == .vi ? "Giảm chuyển động (tắt hoạt ảnh)" : "Reduce Motion (Static Pose)"
    }

    static func hideOnFullScreen(_ lang: AppLanguage) -> String {
        lang == .vi ? "Ẩn khi ứng dụng chạy toàn màn hình" : "Hide on Full-Screen Apps"
    }

    static func fadeWhileTyping(_ lang: AppLanguage) -> String {
        lang == .vi ? "Làm mờ khi gõ phím" : "Fade While Typing"
    }

    static func reactToVolume(_ lang: AppLanguage) -> String {
        lang == .vi ? "Phản ứng khi đổi âm lượng" : "React to Volume Changes"
    }

    static func hideFromCapture(_ lang: AppLanguage) -> String {
        lang == .vi ? "Ẩn khỏi ảnh chụp và chia sẻ màn hình" : "Hide from Screenshots and Screen Sharing"
    }

    static func openAtLogin(_ lang: AppLanguage) -> String {
        lang == .vi ? "Mở khi đăng nhập" : "Open at Login"
    }

    static func openAtLoginErrorTitle(_ lang: AppLanguage) -> String {
        lang == .vi ? "Không thể đổi thiết lập mở khi đăng nhập" : "Could Not Change the Login Setting"
    }

    static func pointerErrorTitle(_ lang: AppLanguage) -> String {
        lang == .vi ? "Không thể áp dụng hình con trỏ này" : "Could Not Apply This Pointer Picture"
    }

    static func pointerErrorBody(_ lang: AppLanguage) -> String {
        lang == .vi
            ? "Không tìm thấy tệp hình. Tải lại MyCursorPet, sau đó chọn lại hình con trỏ."
            : "The picture file is missing. Download MyCursorPet again, then choose the pointer picture again."
    }

    static func soundMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Âm thanh" : "Sound"
    }

    static func soundEnabled(_ lang: AppLanguage) -> String {
        lang == .vi ? "Bật âm thanh" : "Sound Enabled"
    }

    static func volumePercent(_ pct: Int, lang: AppLanguage) -> String {
        lang == .vi ? "Âm lượng \(pct)%" : "Volume \(pct)%"
    }

    static func testVoice(_ lang: AppLanguage) -> String {
        lang == .vi ? "Thử giọng kêu" : "Test Voice"
    }

    static func languageMenu(_ lang: AppLanguage) -> String {
        lang == .vi ? "Ngôn ngữ / Language" : "Language / Ngôn ngữ"
    }

    static func importPetPack(_ lang: AppLanguage) -> String {
        lang == .vi ? "Nạp gói .petpack..." : "Import .petpack..."
    }

    static func openSkinsFolder(_ lang: AppLanguage) -> String {
        lang == .vi ? "Mở thư mục Skin" : "Open Skins Folder"
    }

    static func reloadSkins(_ lang: AppLanguage) -> String {
        lang == .vi ? "Tải lại danh sách Skin" : "Reload Skins"
    }

    static func quitApp(_ lang: AppLanguage) -> String {
        lang == .vi ? "Thoát MyCursorPet" : "Quit MyCursorPet"
    }

    static func importPanelTitle(_ lang: AppLanguage) -> String {
        lang == .vi ? "Chọn gói skin .petpack hoặc .zip" : "Choose a .petpack or .zip skin pack"
    }

    static func importSuccessTitle(_ lang: AppLanguage) -> String {
        lang == .vi ? "Đã nạp gói skin thành công" : "Skin Pack Imported"
    }

    static func importSuccessBody(name: String, lang: AppLanguage) -> String {
        lang == .vi
            ? "Đã cài và chuyển sang skin \"\(name)\"."
            : "Installed and switched to skin \"\(name)\"."
    }

    static func importErrorTitle(_ lang: AppLanguage) -> String {
        lang == .vi ? "Không thể nạp gói .petpack" : "Could Not Import .petpack"
    }

    static func okButton(_ lang: AppLanguage) -> String {
        lang == .vi ? "Đóng" : "OK"
    }
}

// MARK: - MenuBarController Delegate Protocol

@MainActor
public protocol MenuBarControllerDelegate: AnyObject {
    var currentSettings: AppSettings { get }
    var currentSkin: LoadedSkin { get }
    var availableSkins: [SkinSummary] { get }
    var isToyOut: Bool { get }
    var isReducedMotionActive: Bool { get }
    var isSystemReducedMotionActive: Bool { get }

    func menuBarDidToggleEnabled()
    func menuBarDidSelectSkin(id: String)
    func menuBarDidSelectMode(_ mode: CursorMode)
    func menuBarDidSelectDisplaySize(_ sizePx: Int)
    func menuBarDidSelectOpacity(_ opacity: Double)
    func menuBarDidSelectPointer(_ pointer: PointerToy)
    func menuBarDidPlayAct(_ act: PetAct)
    func menuBarDidToggleToy()
    func menuBarDidToggleSetting(_ setting: WritableKeyPath<AppSettings, Bool>)
    func menuBarDidToggleOpenAtLogin()
    func menuBarDidToggleSound()
    func menuBarDidSelectVolume(_ volume: Double)
    func menuBarDidTriggerTestVoice()
    func menuBarDidSelectLanguage(_ language: AppLanguage)
    func menuBarDidRequestImportPetPack()
    func menuBarDidRequestOpenSkinsFolder()
    func menuBarDidRequestReloadSkins()
    func menuBarDidRequestQuit()
    func menuBarWillOpenMenu()
    func menuBarDidCloseMenu()
}

// MARK: - Bilingual macOS Status Bar Menu Controller

@MainActor
public final class MenuBarController: NSObject, NSMenuDelegate {
    private struct StatusIconKey: Equatable {
        let enabled: Bool
    }

    private let statusItem: NSStatusItem
    private let menu: NSMenu
    private var cachedIconKey: StatusIconKey?
    private var cachedStatusImage: NSImage?
    private lazy var brandSourceCGImage: CGImage? = loadUnifiedBrandCGImage()
    public weak var delegate: MenuBarControllerDelegate?

    public override init() {
        self.statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        self.menu = NSMenu()
        super.init()

        self.menu.delegate = self
        self.menu.autoenablesItems = false
        self.statusItem.menu = menu
        configureStatusButton(enabled: true, tooltip: "MyCursorPet")
    }

    public func rebuildMenu() {
        guard let delegate else { return }
        let settings = delegate.currentSettings
        let lang = settings.language
        let activeSkin = delegate.currentSkin
        let skins = delegate.availableSkins
        let isReducedMotion = delegate.isReducedMotionActive
        let skinName = activeSkin.manifest.name.text(for: lang)

        configureStatusButton(
            enabled: settings.enabled,
            tooltip: L10n.statusTooltip(
                skinName: skinName,
                enabled: settings.enabled,
                reducedMotion: isReducedMotion,
                lang: lang
            )
        )
        menu.removeAllItems()

        // 1. Header status item
        let headerItem = NSMenuItem(
            title: L10n.statusHeader(
                skinName: skinName,
                mode: settings.mode,
                enabled: settings.enabled,
                reducedMotion: isReducedMotion,
                lang: lang
            ),
            action: nil,
            keyEquivalent: ""
        )
        headerItem.isEnabled = false
        menu.addItem(headerItem)

        // 2. Enable / Pause toggle
        let toggleItem = NSMenuItem(
            title: L10n.togglePet(enabled: settings.enabled, lang: lang),
            action: #selector(handleToggleEnabled),
            keyEquivalent: ""
        )
        toggleItem.target = self
        toggleItem.state = settings.enabled ? .on : .off
        menu.addItem(toggleItem)

        menu.addItem(.separator())

        // 3. Skin picker submenu
        let skinParent = NSMenuItem(title: L10n.skinMenu(lang), action: nil, keyEquivalent: "")
        let skinSubmenu = NSMenu()
        if skins.isEmpty {
            let emptyItem = NSMenuItem(title: L10n.noSkinsFound(lang), action: nil, keyEquivalent: "")
            emptyItem.isEnabled = false
            skinSubmenu.addItem(emptyItem)
        } else {
            for summary in skins {
                let item = NSMenuItem(
                    title: summary.name.text(for: lang),
                    action: #selector(handleSelectSkin(_:)),
                    keyEquivalent: ""
                )
                item.target = self
                item.representedObject = summary.id
                item.state = (summary.id == activeSkin.id) ? .on : .off
                skinSubmenu.addItem(item)
            }
        }
        skinParent.submenu = skinSubmenu
        menu.addItem(skinParent)

        // 4. Cursor mode submenu (Companion / Replace)
        let modeParent = NSMenuItem(title: L10n.modeMenu(lang), action: nil, keyEquivalent: "")
        let modeSubmenu = NSMenu()

        let companionItem = NSMenuItem(
            title: L10n.modeCompanion(lang),
            action: #selector(handleSelectCompanionMode),
            keyEquivalent: ""
        )
        companionItem.target = self
        companionItem.state = (settings.mode == .companion) ? .on : .off
        modeSubmenu.addItem(companionItem)

        let replaceItem = NSMenuItem(
            title: L10n.modeReplace(lang),
            action: #selector(handleSelectReplaceMode),
            keyEquivalent: ""
        )
        replaceItem.target = self
        replaceItem.state = (settings.mode == .replace) ? .on : .off
        modeSubmenu.addItem(replaceItem)

        modeParent.submenu = modeSubmenu
        menu.addItem(modeParent)

        // 5. Display size submenu (48px / 64px / 96px / 128px)
        let sizeParent = NSMenuItem(title: L10n.sizeMenu(lang), action: nil, keyEquivalent: "")
        let sizeSubmenu = NSMenu()
        for px in [48, 64, 96, 128] {
            let item = NSMenuItem(
                title: "\(px) px",
                action: #selector(handleSelectSize(_:)),
                keyEquivalent: ""
            )
            item.target = self
            item.tag = px
            item.state = (settings.displaySizePx == px) ? .on : .off
            sizeSubmenu.addItem(item)
        }
        sizeParent.submenu = sizeSubmenu
        menu.addItem(sizeParent)

        // 6. Opacity submenu
        let opacityParent = NSMenuItem(title: L10n.opacityMenu(lang), action: nil, keyEquivalent: "")
        let opacitySubmenu = NSMenu()
        let currentOpacityPct = Int(round(settings.opacity * 100.0))
        for pct in [100, 80, 60, 40] {
            let item = NSMenuItem(
                title: "\(pct)%",
                action: #selector(handleSelectOpacity(_:)),
                keyEquivalent: ""
            )
            item.target = self
            item.tag = pct
            item.state = (currentOpacityPct == pct) ? .on : .off
            opacitySubmenu.addItem(item)
        }
        opacityParent.submenu = opacitySubmenu
        menu.addItem(opacityParent)

        // 7. Toy beside the pointer (companion mode only)
        let pointerParent = NSMenuItem(title: L10n.pointerMenu(lang), action: nil, keyEquivalent: "")
        let pointerSubmenu = NSMenu()
        for toy in PointerToy.allCases {
            let item = NSMenuItem(
                title: L10n.pointerToy(toy, lang: lang),
                action: #selector(handleSelectPointer(_:)),
                keyEquivalent: ""
            )
            item.target = self
            item.representedObject = toy.rawValue
            item.state = (settings.pointer == toy) ? .on : .off
            pointerSubmenu.addItem(item)
        }
        pointerParent.submenu = pointerSubmenu
        pointerParent.isEnabled = settings.mode == .companion
        menu.addItem(pointerParent)

        // 8. Extra movements of the active skin
        let actParent = NSMenuItem(title: L10n.actMenu(lang), action: nil, keyEquivalent: "")
        let actSubmenu = NSMenu()
        for act in PetAct.allCases where activeSkin.actDurations[act] != nil {
            let item = NSMenuItem(
                title: L10n.act(act, lang: lang),
                action: #selector(handlePlayAct(_:)),
                keyEquivalent: ""
            )
            item.target = self
            item.representedObject = act.rawValue
            actSubmenu.addItem(item)
        }
        if activeSkin.actDurations.isEmpty {
            actSubmenu.addItem(NSMenuItem(title: L10n.noActs(lang), action: nil, keyEquivalent: ""))
        }
        actParent.submenu = actSubmenu
        actParent.isEnabled = settings.enabled && settings.mode == .companion && !isReducedMotion
        menu.addItem(actParent)

        // 9. Throwable toy
        let toyItem = NSMenuItem(
            title: L10n.throwToy(isOut: delegate.isToyOut, lang: lang),
            action: #selector(handleToggleToy),
            keyEquivalent: ""
        )
        toyItem.target = self
        toyItem.isEnabled = settings.enabled && activeSkin.propImage != nil
        menu.addItem(toyItem)

        // 10. Behavior submenu
        let behaviorParent = NSMenuItem(title: L10n.behaviorMenu(lang), action: nil, keyEquivalent: "")
        let behaviorSubmenu = NSMenu()
        behaviorSubmenu.autoenablesItems = false
        let switches: [(title: String, setting: WritableKeyPath<AppSettings, Bool>)] = [
            (title: L10n.allowSleep(lang), setting: \AppSettings.allowSleep),
            (title: L10n.hideOnFullScreen(lang), setting: \AppSettings.hideOnFullScreen),
            (title: L10n.fadeWhileTyping(lang), setting: \AppSettings.fadeWhileTyping),
            (title: L10n.reactToVolume(lang), setting: \AppSettings.reactToVolume),
            (title: L10n.hideFromCapture(lang), setting: \AppSettings.hideFromCapture),
        ]
        for entry in switches {
            let item = NSMenuItem(title: entry.title, action: #selector(handleToggleSetting(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = entry.setting
            item.state = settings[keyPath: entry.setting] ? .on : .off
            behaviorSubmenu.addItem(item)
        }
        let reducedMotionItem = NSMenuItem(
            title: L10n.reducedMotion(lang),
            action: #selector(handleToggleSetting(_:)),
            keyEquivalent: ""
        )
        reducedMotionItem.target = self
        reducedMotionItem.representedObject = \AppSettings.reducedMotion
        reducedMotionItem.state = isReducedMotion ? .on : .off
        reducedMotionItem.isEnabled = !delegate.isSystemReducedMotionActive
        behaviorSubmenu.addItem(reducedMotionItem)

        let loginItem = NSMenuItem(title: L10n.openAtLogin(lang), action: #selector(handleToggleOpenAtLogin), keyEquivalent: "")
        loginItem.target = self
        loginItem.isEnabled = LoginItem.isAvailable
        switch LoginItem.status {
        case .enabled: loginItem.state = .on
        case .requiresApproval: loginItem.state = .mixed
        default: loginItem.state = .off
        }
        behaviorSubmenu.addItem(loginItem)
        behaviorParent.submenu = behaviorSubmenu
        menu.addItem(behaviorParent)

        // 11. Sound & Volume submenu
        let soundParent = NSMenuItem(title: L10n.soundMenu(lang), action: nil, keyEquivalent: "")
        let soundSubmenu = NSMenu()
        soundSubmenu.autoenablesItems = false

        let soundToggle = NSMenuItem(
            title: L10n.soundEnabled(lang),
            action: #selector(handleToggleSound),
            keyEquivalent: ""
        )
        soundToggle.target = self
        soundToggle.state = settings.soundEnabled ? .on : .off
        soundSubmenu.addItem(soundToggle)

        soundSubmenu.addItem(.separator())

        let currentVolPct = Int(round(settings.volume * 100.0))
        for pct in [100, 75, 50, 25] {
            let volItem = NSMenuItem(
                title: L10n.volumePercent(pct, lang: lang),
                action: #selector(handleSelectVolume(_:)),
                keyEquivalent: ""
            )
            volItem.target = self
            volItem.tag = pct
            volItem.state = (abs(currentVolPct - pct) <= 6) ? .on : .off
            soundSubmenu.addItem(volItem)
        }

        soundSubmenu.addItem(.separator())

        let testVoiceItem = NSMenuItem(
            title: L10n.testVoice(lang),
            action: #selector(handleTestVoice),
            keyEquivalent: ""
        )
        testVoiceItem.target = self
        testVoiceItem.isEnabled = settings.enabled
        soundSubmenu.addItem(testVoiceItem)

        soundParent.submenu = soundSubmenu
        menu.addItem(soundParent)

        // 12. Language submenu (VI / EN)
        let langParent = NSMenuItem(title: L10n.languageMenu(lang), action: nil, keyEquivalent: "")
        let langSubmenu = NSMenu()

        let viItem = NSMenuItem(title: "Tiếng Việt (VI)", action: #selector(handleSelectVietnamese), keyEquivalent: "")
        viItem.target = self
        viItem.state = (lang == .vi) ? .on : .off
        langSubmenu.addItem(viItem)

        let enItem = NSMenuItem(title: "English (EN)", action: #selector(handleSelectEnglish), keyEquivalent: "")
        enItem.target = self
        enItem.state = (lang == .en) ? .on : .off
        langSubmenu.addItem(enItem)

        langParent.submenu = langSubmenu
        menu.addItem(langParent)

        menu.addItem(.separator())

        // 13. Skin pack management
        let importItem = NSMenuItem(
            title: L10n.importPetPack(lang),
            action: #selector(handleImportPetPack),
            keyEquivalent: "i"
        )
        importItem.target = self
        menu.addItem(importItem)

        let openFolderItem = NSMenuItem(
            title: L10n.openSkinsFolder(lang),
            action: #selector(handleOpenSkinsFolder),
            keyEquivalent: ""
        )
        openFolderItem.target = self
        menu.addItem(openFolderItem)

        let reloadItem = NSMenuItem(
            title: L10n.reloadSkins(lang),
            action: #selector(handleReloadSkins),
            keyEquivalent: "r"
        )
        reloadItem.target = self
        menu.addItem(reloadItem)

        menu.addItem(.separator())

        // 14. Quit
        let quitItem = NSMenuItem(
            title: L10n.quitApp(lang),
            action: #selector(handleQuit),
            keyEquivalent: "q"
        )
        quitItem.target = self
        menu.addItem(quitItem)
    }

    // MARK: - Unified Brand Status Bar Icon (Active & Dimmed Paused State)

    private func configureStatusButton(enabled: Bool, tooltip: String) {
        guard let button = statusItem.button else { return }
        let key = StatusIconKey(enabled: enabled)
        let icon: NSImage
        if cachedIconKey == key, let cached = cachedStatusImage {
            icon = cached
        } else {
            if let sourceImage = brandSourceCGImage {
                icon = makeBrandMenuBarIcon(from: sourceImage, enabled: enabled)
            } else {
                icon = makeFallbackBrandIcon(enabled: enabled)
            }
            cachedIconKey = key
            cachedStatusImage = icon
        }
        button.image = icon
        button.imagePosition = .imageOnly
        button.toolTip = tooltip
        button.appearsDisabled = false
    }

    private func loadUnifiedBrandCGImage() -> CGImage? {
        var candidates: [URL] = []

        if let url = Bundle.main.url(forResource: "brand-icon", withExtension: "png") {
            candidates.append(url)
        }
        if let url = Bundle.main.url(forResource: "brand-icon-20", withExtension: "png") {
            candidates.append(url)
        }
        if let url = Bundle.main.url(forResource: "AppIcon", withExtension: "icns") {
            candidates.append(url)
        }

        // Dev-run fallback when launched directly via `swift run` outside a packaged .app bundle
        let execURL = URL(fileURLWithPath: CommandLine.arguments[0]).standardizedFileURL
        var cursorDir = execURL.deletingLastPathComponent()
        for _ in 0..<6 {
            candidates.append(cursorDir.appendingPathComponent("Resources/brand-icon.png"))
            candidates.append(cursorDir.appendingPathComponent("Resources/AppIcon.icns"))
            cursorDir = cursorDir.deletingLastPathComponent()
        }

        let fm = FileManager.default
        for url in candidates where fm.fileExists(atPath: url.path) {
            if let nsImage = NSImage(contentsOf: url) {
                var proposed = NSRect(x: 0, y: 0, width: 64, height: 64)
                if let cg = nsImage.cgImage(forProposedRect: &proposed, context: nil, hints: nil) {
                    return cg
                }
            }
        }
        return nil
    }

    private func makeBrandMenuBarIcon(from sourceImage: CGImage, enabled: Bool) -> NSImage {
        let iconSide: CGFloat = 20.0
        let size = NSSize(width: iconSide, height: iconSide)
        let renderedCG = enabled ? sourceImage : (makeDimmedCGImage(from: sourceImage) ?? sourceImage)
        let fallbackAlpha: CGFloat = (!enabled && renderedCG === sourceImage) ? 0.45 : 1.0

        let image = NSImage(size: size, flipped: false) { dstRect in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            let srcW = CGFloat(renderedCG.width)
            let srcH = CGFloat(renderedCG.height)
            guard srcW > 0, srcH > 0 else { return false }

            let insetRect = dstRect.insetBy(dx: 0.5, dy: 0.5)
            let scale = min(insetRect.width / srcW, insetRect.height / srcH)
            let drawW = srcW * scale
            let drawH = srcH * scale
            let drawRect = CGRect(
                x: insetRect.midX - drawW * 0.5,
                y: insetRect.midY - drawH * 0.5,
                width: drawW,
                height: drawH
            )

            ctx.saveGState()
            ctx.interpolationQuality = .high
            ctx.setShouldAntialias(true)
            ctx.setAlpha(fallbackAlpha)
            ctx.draw(renderedCG, in: drawRect)
            ctx.restoreGState()
            return true
        }
        image.isTemplate = false
        return image
    }

    private func makeDimmedCGImage(from source: CGImage) -> CGImage? {
        let w = source.width
        let h = source.height
        guard w > 0, h > 0 else { return nil }
        let bytesPerRow = w * 4
        let colorSpace = CGColorSpaceCreateDeviceRGB()
        let bitmapInfo = CGBitmapInfo.byteOrder32Big.rawValue | CGImageAlphaInfo.premultipliedLast.rawValue
        guard let ctx = CGContext(
            data: nil,
            width: w,
            height: h,
            bitsPerComponent: 8,
            bytesPerRow: bytesPerRow,
            space: colorSpace,
            bitmapInfo: bitmapInfo
        ), let rawData = ctx.data else {
            return nil
        }

        ctx.draw(source, in: CGRect(x: 0, y: 0, width: w, height: h))
        let totalBytes = h * bytesPerRow
        let ptr = rawData.bindMemory(to: UInt8.self, capacity: totalBytes)
        var i = 0
        while i < totalBytes {
            let a = Double(ptr[i + 3])
            if a > 0 {
                let r = Double(ptr[i])
                let g = Double(ptr[i + 1])
                let b = Double(ptr[i + 2])
                let lum = 0.299 * r + 0.587 * g + 0.114 * b
                let na = min(255.0, max(0.0, (a * 0.52).rounded()))
                let nr = min(na, max(0.0, ((r * 0.42 + lum * 0.58) * 0.52).rounded()))
                let ng = min(na, max(0.0, ((g * 0.42 + lum * 0.58) * 0.52).rounded()))
                let nb = min(na, max(0.0, ((b * 0.42 + lum * 0.58) * 0.52).rounded()))
                ptr[i] = UInt8(nr)
                ptr[i + 1] = UInt8(ng)
                ptr[i + 2] = UInt8(nb)
                ptr[i + 3] = UInt8(na)
            }
            i += 4
        }
        return ctx.makeImage()
    }

    private func makeFallbackBrandIcon(enabled: Bool) -> NSImage {
        let size = NSSize(width: 20, height: 20)
        let alpha: CGFloat = enabled ? 1.0 : 0.48
        let image = NSImage(size: size, flipped: false) { _ in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            ctx.saveGState()
            ctx.setAlpha(alpha)

            // Warm Honey-Gold squircle badge (desaturated when paused)
            let bgColor = enabled
                ? NSColor(calibratedRed: 0.96, green: 0.69, blue: 0.16, alpha: 1.0)
                : NSColor(calibratedRed: 0.62, green: 0.58, blue: 0.50, alpha: 1.0)
            let badge = NSBezierPath(roundedRect: NSRect(x: 1.0, y: 1.0, width: 18.0, height: 18.0), xRadius: 4.5, yRadius: 4.5)
            bgColor.setFill()
            badge.fill()

            // Unified Cursor + Pet Ears emblem
            let leftEar = NSBezierPath(ovalIn: NSRect(x: 8.2, y: 11.4, width: 3.2, height: 5.4))
            let rightEar = NSBezierPath(ovalIn: NSRect(x: 11.4, y: 10.0, width: 3.4, height: 5.0))
            let arrow = NSBezierPath()
            arrow.move(to: NSPoint(x: 4.4, y: 15.6))
            arrow.line(to: NSPoint(x: 15.2, y: 10.4))
            arrow.line(to: NSPoint(x: 11.2, y: 9.0))
            arrow.line(to: NSPoint(x: 13.0, y: 4.8))
            arrow.line(to: NSPoint(x: 10.6, y: 3.8))
            arrow.line(to: NSPoint(x: 8.8, y: 8.0))
            arrow.line(to: NSPoint(x: 6.0, y: 5.2))
            arrow.close()

            NSColor(calibratedRed: 0.13, green: 0.14, blue: 0.19, alpha: 1.0).setStroke()
            NSColor.white.setFill()
            leftEar.lineWidth = 1.2
            rightEar.lineWidth = 1.2
            arrow.lineWidth = 1.2
            arrow.lineJoinStyle = .round
            leftEar.stroke(); rightEar.stroke(); arrow.stroke()
            leftEar.fill(); rightEar.fill(); arrow.fill()

            ctx.restoreGState()
            return true
        }
        image.isTemplate = false
        return image
    }

    // MARK: - NSMenuDelegate

    public func menuWillOpen(_ menu: NSMenu) {
        delegate?.menuBarWillOpenMenu()
        rebuildMenu()
    }

    public func menuDidClose(_ menu: NSMenu) {
        delegate?.menuBarDidCloseMenu()
    }

    // MARK: - Menu Actions

    @objc private func handleToggleEnabled() {
        delegate?.menuBarDidToggleEnabled()
    }

    @objc private func handleSelectSkin(_ sender: NSMenuItem) {
        guard let skinId = sender.representedObject as? String else { return }
        delegate?.menuBarDidSelectSkin(id: skinId)
    }

    @objc private func handleSelectCompanionMode() {
        delegate?.menuBarDidSelectMode(.companion)
    }

    @objc private func handleSelectReplaceMode() {
        delegate?.menuBarDidSelectMode(.replace)
    }

    @objc private func handleSelectSize(_ sender: NSMenuItem) {
        delegate?.menuBarDidSelectDisplaySize(sender.tag)
    }

    @objc private func handleSelectOpacity(_ sender: NSMenuItem) {
        delegate?.menuBarDidSelectOpacity(Double(sender.tag) / 100.0)
    }

    @objc private func handleSelectPointer(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String, let pointer = PointerToy(rawValue: id) else { return }
        delegate?.menuBarDidSelectPointer(pointer)
    }

    @objc private func handlePlayAct(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String, let act = PetAct(rawValue: id) else { return }
        delegate?.menuBarDidPlayAct(act)
    }

    @objc private func handleToggleToy() {
        delegate?.menuBarDidToggleToy()
    }

    @objc private func handleToggleSetting(_ sender: NSMenuItem) {
        guard let setting = sender.representedObject as? WritableKeyPath<AppSettings, Bool> else { return }
        delegate?.menuBarDidToggleSetting(setting)
    }

    @objc private func handleToggleOpenAtLogin() {
        delegate?.menuBarDidToggleOpenAtLogin()
    }

    @objc private func handleToggleSound() {
        delegate?.menuBarDidToggleSound()
    }

    @objc private func handleSelectVolume(_ sender: NSMenuItem) {
        delegate?.menuBarDidSelectVolume(Double(sender.tag) / 100.0)
    }

    @objc private func handleTestVoice() {
        delegate?.menuBarDidTriggerTestVoice()
    }

    @objc private func handleSelectVietnamese() {
        delegate?.menuBarDidSelectLanguage(.vi)
    }

    @objc private func handleSelectEnglish() {
        delegate?.menuBarDidSelectLanguage(.en)
    }

    @objc private func handleImportPetPack() {
        delegate?.menuBarDidRequestImportPetPack()
    }

    @objc private func handleOpenSkinsFolder() {
        delegate?.menuBarDidRequestOpenSkinsFolder()
    }

    @objc private func handleReloadSkins() {
        delegate?.menuBarDidRequestReloadSkins()
    }

    @objc private func handleQuit() {
        delegate?.menuBarDidRequestQuit()
    }
}
