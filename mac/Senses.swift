import AppKit
import Carbon.HIToolbox
import CoreAudio
import CoreMedia
import IOKit.ps
import ScreenCaptureKit

// What the pet notices about the Mac around it: the pointer, typing, volume, menus, full screen, battery, music.
// Only the names of keys, the picture of the screen and the text cursor need a permission.
final class Senses {
    let pointer = CursorClassifier()
    private(set) var pointerKind = Int32(0)
    private(set) var fullscreen = false, menuOpen = false, developing = false, strained = false, volumeChange = Int32(0)
    private var pointerAt = 0.0, looksAt = 0.0, contextAt = 0.0, caretAt = 0.0, lastVolume: Float?, busyStreak = 0, ticks: (busy: Double, all: Double)?
    private var strokes: [(code: Int32, text: String?)] = [], heldKey: CGKeyCode?, sinceKey = 0.0
    private var tap: KeyTap?
    let ears = Ears()

    func step(_ now: Double, buttonsChanged: Bool) {
        let s = Settings.shared
        if buttonsChanged || now - pointerAt >= 0.033 {
            pointerAt = now
            pointerKind = CGCursorIsVisibleSafe() ? pointer.classify(NSCursor.currentSystem).map { Int32($0.rawValue) } ?? 0 : -1
        }
        if now - looksAt >= 0.18 {
            looksAt = now
            lookAtWindows()
            let v = Self.outputVolume()
            if let v, let old = lastVolume, abs(v - old) > 0.006 { volumeChange = v > old ? 1 : v <= 0.001 ? -2 : -1 }
            lastVolume = v
        }
        if now - contextAt >= 2 {
            contextAt = now
            Permission.canSeeScreen = Permission.screen.granted
            developing = Self.developerApps.contains { NSWorkspace.shared.frontmostApplication?.bundleIdentifier?.hasPrefix($0) == true }
            strained = Self.batteryLow() || busyForLong()
            listen(s.typeAlong && !s.hidePet)
            ears.listen(s.musicDance && !s.hidePet && Permission.canSeeScreen)
        }
        if now - caretAt >= 0.25 {
            caretAt = now
            if (s.avoidText || s.findSpace) && Permission.control.granted { readCaret() } else { pet_text_cursor(0, 0, 0, 0) }
        }
    }

    func takeVolumeChange() -> Int32 { defer { volumeChange = 0 }; return volumeChange }

    // MARK: Windows on screen. Their frames and levels are public; their titles and contents are not read.

    private func lookAtWindows() {
        let s = Settings.shared
        fullscreen = false; menuOpen = false
        guard s.hideInFullscreen || s.shrinkForMenus,
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return }
        let own = ProcessInfo.processInfo.processIdentifier, front = NSWorkspace.shared.frontmostApplication?.processIdentifier
        let mouse = CGEvent(source: nil)?.location ?? .zero
        var display = CGDirectDisplayID(), found: UInt32 = 0
        CGGetDisplaysWithPoint(mouse, 1, &display, &found)
        let screen = found > 0 ? CGDisplayBounds(display) : .null
        for w in list {
            guard let pid = w[kCGWindowOwnerPID as String] as? pid_t, pid != own, let level = w[kCGWindowLayer as String] as? Int,
                  let box = w[kCGWindowBounds as String] as? NSDictionary, let frame = CGRect(dictionaryRepresentation: box) else { continue }
            if s.shrinkForMenus, level == Int(CGWindowLevelForKey(.popUpMenuWindow)), frame.height > 30 { menuOpen = true }
            if s.hideInFullscreen, pid == front, level == 0, frame == screen { fullscreen = true }
        }
    }

    // MARK: Typing

    // Without a permission the pet knows that a key was pressed; with Input Monitoring also which one, for its own keyboard.
    // Nothing is stored or sent, and password boxes switch it off (macOS calls that secure input).
    func nextKey(_ now: Double) -> (typed: Bool, code: Int32, text: String?, held: Bool) {
        if tap != nil {
            let held = heldKey.map { CGEventSource.keyState(.combinedSessionState, key: $0) } ?? false
            if !held { heldKey = nil }
            guard !strokes.isEmpty else { return (false, 0, nil, held) }
            let s = strokes.removeFirst()
            return (true, s.code, s.text, held)
        }
        let ago = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: .keyDown), at = now - ago
        let typed = at > sinceKey + 0.004 && ago < 0.2
        if at > sinceKey { sinceKey = at }
        return (typed, 0, nil, false)
    }

    func forgetKeys() { strokes.removeAll(); heldKey = nil }

    private func listen(_ on: Bool) {
        if on, tap == nil, Permission.keyboard.granted { tap = KeyTap { [unowned self] e in heard(e) } }
        else if !on, tap != nil { tap = nil; forgetKeys() }
    }

    private func heard(_ event: CGEvent) {
        guard event.getIntegerValueField(.keyboardEventAutorepeat) == 0, !event.flags.contains(.maskCommand), strokes.count < 12 else { return }
        let code = CGKeyCode(event.getIntegerValueField(.keyboardEventKeycode))
        heldKey = code
        if IsSecureEventInputEnabled() { strokes.append((0, nil)); return }
        var text = Self.keyNames[Int(code)]
        if text == nil, !event.flags.contains(.maskControl) {
            var units = [UniChar](repeating: 0, count: 4), length = 0
            event.keyboardGetUnicodeString(maxStringLength: 4, actualStringLength: &length, unicodeString: &units)
            let s = String(decoding: units.prefix(length), as: UTF16.self)
            if let c = s.unicodeScalars.first, c.value > 32, c.value != 127, c.value < 0xF700 { text = String(s.prefix(1)) }
        }
        strokes.append((Self.scanCodes[Int(code)] ?? 0, text))
    }

    static let keyNames = [51: "Bksp", 48: "Tab", 36: "Enter", 76: "Enter", 57: "Caps", 53: "Esc", 49: "Space", 116: "PgUp", 121: "PgDn", 119: "End", 115: "Home",
                           123: "\u{2190}", 126: "\u{2191}", 124: "\u{2192}", 125: "\u{2193}", 117: "Del",
                           122: "F1", 120: "F2", 99: "F3", 118: "F4", 96: "F5", 97: "F6", 98: "F7", 100: "F8", 101: "F9", 109: "F10", 103: "F11", 111: "F12"]
    // Mac key codes to the PC scan codes that Keyboard.cs places on the pet's board.
    static let scanCodes: [Int: Int32] = [
        50: 0x29, 18: 2, 19: 3, 20: 4, 21: 5, 23: 6, 22: 7, 26: 8, 28: 9, 25: 10, 29: 11, 27: 12, 24: 13, 51: 14,
        48: 15, 12: 16, 13: 17, 14: 18, 15: 19, 17: 20, 16: 21, 32: 22, 34: 23, 31: 24, 35: 25, 33: 26, 30: 27, 42: 0x2B,
        57: 0x3A, 0: 30, 1: 31, 2: 32, 3: 33, 5: 34, 4: 35, 38: 36, 40: 37, 37: 38, 41: 39, 39: 40, 36: 28,
        6: 44, 7: 45, 8: 46, 9: 47, 11: 48, 45: 49, 46: 50, 43: 51, 47: 52, 44: 53, 49: 57,
        82: 0x52, 83: 0x4F, 84: 0x50, 85: 0x51, 86: 0x4B, 87: 0x4C, 88: 0x4D, 89: 0x47, 91: 0x48, 92: 0x49, 65: 0x53, 76: 0x11C, 75: 0x135, 78: 0x4A
    ]

    // MARK: The text cursor, so that the pet stays off the line being written

    private func readCaret() {
        var focused: CFTypeRef?, range: CFTypeRef?, bounds: CFTypeRef?
        var frame = CGRect.zero
        let system = AXUIElementCreateSystemWide()
        AXUIElementSetMessagingTimeout(system, 0.05)
        if AXUIElementCopyAttributeValue(system, kAXFocusedUIElementAttribute as CFString, &focused) == .success, let element = focused as! AXUIElement?,
           AXUIElementCopyAttributeValue(element, kAXSelectedTextRangeAttribute as CFString, &range) == .success, let range,
           AXUIElementCopyParameterizedAttributeValue(element, kAXBoundsForRangeParameterizedAttribute as CFString, range, &bounds) == .success, let bounds {
            AXValueGetValue(bounds as! AXValue, .cgRect, &frame)
        }
        guard frame.height > 4, frame.height < 200, let d = Desktop.current else { pet_text_cursor(0, 0, 0, 0); return }
        let top = NSScreen.screens[0].frame.maxY // Accessibility measures down from the first display's top left corner
        let p = d.pixels(CGPoint(x: frame.minX, y: top - frame.minY))
        pet_text_cursor(Int32(p.x), Int32(p.y), Int32(max(1, frame.width * d.density)), Int32(frame.height * d.density))
    }

    // MARK: The machine

    static let developerApps = ["com.apple.dt.Xcode", "com.apple.Terminal", "com.microsoft.VSCode", "com.googlecode.iterm2", "com.jetbrains.", "com.todesktop.",
                                "com.sublimetext.", "dev.zed.", "dev.warp.", "com.google.android.studio", "org.vim.", "com.mitchellh.ghostty", "net.kovidgoyal.kitty", "com.panic.Nova"]

    static func batteryLow() -> Bool {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(), let list = IOPSCopyPowerSourcesList(info)?.takeRetainedValue() as? [CFTypeRef] else { return false }
        for source in list {
            guard let d = IOPSGetPowerSourceDescription(info, source)?.takeUnretainedValue() as? [String: Any], d[kIOPSTypeKey] as? String == kIOPSInternalBatteryType,
                  let now = d[kIOPSCurrentCapacityKey] as? Int, let full = d[kIOPSMaxCapacityKey] as? Int, full > 0 else { continue }
            return now * 100 / full <= 20 && d[kIOPSPowerSourceStateKey] as? String == kIOPSBatteryPowerValue
        }
        return false
    }

    // The processor at 85 % or more in three looks in a row.
    private func busyForLong() -> Bool {
        var load = host_cpu_load_info(), size = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info>.stride / MemoryLayout<integer_t>.stride)
        let ok = withUnsafeMutablePointer(to: &load) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(size)) { host_statistics(mach_host_self(), HOST_CPU_LOAD_INFO, $0, &size) }
        }
        guard ok == KERN_SUCCESS else { return false }
        let t = load.cpu_ticks, idle = Double(t.2), all = Double(t.0) + Double(t.1) + idle + Double(t.3)
        defer { ticks = (all - idle, all) }
        guard let old = ticks, all > old.all else { return false }
        busyStreak = (all - idle - old.busy) / (all - old.all) >= 0.85 ? busyStreak + 1 : 0
        return busyStreak >= 3
    }

    static func outputVolume() -> Float? {
        var device = AudioDeviceID(0), size = UInt32(MemoryLayout<AudioDeviceID>.size)
        var where_ = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultOutputDevice, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &where_, 0, nil, &size, &device) == noErr else { return nil }
        var mute = UInt32(0); size = 4
        where_ = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyMute, mScope: kAudioDevicePropertyScopeOutput, mElement: kAudioObjectPropertyElementMain)
        if AudioObjectGetPropertyData(device, &where_, 0, nil, &size, &mute) == noErr, mute != 0 { return 0 }
        var level = Float(0); size = 4
        where_.mSelector = kAudioHardwareServiceDeviceProperty_VirtualMainVolume
        return AudioObjectGetPropertyData(device, &where_, 0, nil, &size, &level) == noErr ? level : nil
    }
}

// The pointer is hidden while watching videos or typing in some editors. The call has no Swift name any more.
private let cursorIsVisible: (@convention(c) () -> Int32)? = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "CGCursorIsVisible").map { unsafeBitCast($0, to: (@convention(c) () -> Int32).self) }
func CGCursorIsVisibleSafe() -> Bool { cursorIsVisible.map { $0() != 0 } ?? true }

// The loudness of whatever the Mac is playing, for dancing along. Needs the Screen Recording permission, which covers sound.
final class Ears: NSObject, SCStreamOutput, SCStreamDelegate {
    private(set) var level = 0.0
    private var stream: SCStream?, wanted = false
    private let queue = DispatchQueue(label: "ears")

    func listen(_ on: Bool) {
        guard on != wanted else { return }
        wanted = on
        if !on { stream?.stopCapture { _ in }; stream = nil; level = 0; return }
        SCShareableContent.getExcludingDesktopWindows(false, onScreenWindowsOnly: true) { content, _ in
            DispatchQueue.main.async {
                guard self.wanted, let display = content?.displays.first else { return }
                let c = SCStreamConfiguration()
                c.capturesAudio = true
                c.excludesCurrentProcessAudio = true
                c.width = 2; c.height = 2
                c.minimumFrameInterval = CMTime(value: 10, timescale: 1)
                let s = SCStream(filter: SCContentFilter(display: display, excludingWindows: []), configuration: c, delegate: self)
                try? s.addStreamOutput(self, type: .audio, sampleHandlerQueue: self.queue)
                s.startCapture { error in if error != nil { DispatchQueue.main.async { self.stream = nil } } }
                self.stream = s
            }
        }
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer buffer: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .audio else { return }
        var peak: Float = 0
        try? buffer.withAudioBufferList { list, _ in
            for b in list {
                let samples = UnsafeBufferPointer(start: b.mData?.assumingMemoryBound(to: Float.self), count: Int(b.mDataByteSize) / 4)
                for v in samples { peak = max(peak, abs(v)) }
            }
        }
        DispatchQueue.main.async { self.level = Double(min(peak, 1)) }
    }
    func stream(_ stream: SCStream, didStopWithError error: Error) { DispatchQueue.main.async { self.stream = nil; self.level = 0; self.wanted = false } }
}
