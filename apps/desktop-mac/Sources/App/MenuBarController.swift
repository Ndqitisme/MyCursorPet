import AppKit
import Foundation
import MyCursorPetCore
import MyCursorPetSkin

// MARK: - Bilingual UI Strings (Vietnamese default / English)

enum L10n {
    static func statusHeader(skinName: String, mode: CursorMode, enabled: Bool, lang: AppLanguage) -> String {
        switch lang {
        case .vi:
            let stateText = enabled ? (mode == .companion ? "Đồng hành" : "Thay con trỏ") : "Đang tạm dừng"
            return "\(skinName) — \(stateText)"
        case .en:
            let stateText = enabled ? (mode == .companion ? "Companion" : "Replace") : "Paused"
            return "\(skinName) — \(stateText)"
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

    func menuBarDidToggleEnabled()
    func menuBarDidSelectSkin(id: String)
    func menuBarDidSelectMode(_ mode: CursorMode)
    func menuBarDidSelectDisplaySize(_ sizePx: Int)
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
    private let statusItem: NSStatusItem
    private let menu: NSMenu
    public weak var delegate: MenuBarControllerDelegate?

    public override init() {
        self.statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        self.menu = NSMenu()
        super.init()

        self.menu.delegate = self
        self.statusItem.menu = menu
        configureStatusButton(enabled: true)
    }

    public func rebuildMenu() {
        guard let delegate else { return }
        let settings = delegate.currentSettings
        let lang = settings.language
        let activeSkin = delegate.currentSkin
        let skins = delegate.availableSkins

        configureStatusButton(enabled: settings.enabled)
        menu.removeAllItems()

        // 1. Header status item
        let headerItem = NSMenuItem(
            title: L10n.statusHeader(
                skinName: activeSkin.manifest.name.text(for: lang),
                mode: settings.mode,
                enabled: settings.enabled,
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

        // 5. Display size submenu (48px / 64px / 96px)
        let sizeParent = NSMenuItem(title: L10n.sizeMenu(lang), action: nil, keyEquivalent: "")
        let sizeSubmenu = NSMenu()
        for px in [48, 64, 96] {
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

        // 6. Sound & Volume submenu
        let soundParent = NSMenuItem(title: L10n.soundMenu(lang), action: nil, keyEquivalent: "")
        let soundSubmenu = NSMenu()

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
        soundSubmenu.addItem(testVoiceItem)

        soundParent.submenu = soundSubmenu
        menu.addItem(soundParent)

        // 7. Language submenu (VI / EN)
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

        // 8. Skin pack management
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

        // 9. Quit
        let quitItem = NSMenuItem(
            title: L10n.quitApp(lang),
            action: #selector(handleQuit),
            keyEquivalent: "q"
        )
        quitItem.target = self
        menu.addItem(quitItem)
    }

    // MARK: - Status Bar Template Icon (Vector Silhouette, Auto Light/Dark)

    private func configureStatusButton(enabled: Bool) {
        guard let button = statusItem.button else { return }
        let icon = makeBunnyTemplateIcon(enabled: enabled)
        button.image = icon
        button.imagePosition = .imageOnly
        button.toolTip = "MyCursorPet"
        button.appearsDisabled = !enabled
    }

    private func makeBunnyTemplateIcon(enabled: Bool) -> NSImage {
        let size = NSSize(width: 18, height: 18)
        let image = NSImage(size: size, flipped: false) { _ in
            NSColor.black.setFill()
            NSColor.black.setStroke()

            // Cute silhouette: two upright bunny ears + round head
            let leftEar = NSBezierPath(ovalIn: NSRect(x: 4.0, y: 9.0, width: 4.0, height: 8.0))
            let rightEar = NSBezierPath(ovalIn: NSRect(x: 10.0, y: 9.0, width: 4.0, height: 8.0))
            let head = NSBezierPath(ovalIn: NSRect(x: 3.0, y: 1.5, width: 12.0, height: 10.0))

            if enabled {
                leftEar.fill()
                rightEar.fill()
                head.fill()
            } else {
                leftEar.lineWidth = 1.4
                rightEar.lineWidth = 1.4
                head.lineWidth = 1.4
                leftEar.stroke()
                rightEar.stroke()
                head.stroke()
            }
            return true
        }
        image.isTemplate = true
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
