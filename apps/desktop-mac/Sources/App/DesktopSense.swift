import AppKit
import AudioToolbox
import CoreAudio
import CoreGraphics
import Foundation
import MyCursorPetOverlay

/// What the desktop is doing, read by polling only and without any permission: no key content, no window titles.
@MainActor
final class DesktopSense {
    /// The app in front covers the whole screen the pointer is on.
    private(set) var isFullScreen: Bool = false

    private var nextScreenCheck: TimeInterval = 0
    private var nextVolumeCheck: TimeInterval = 0
    private var nextTypingCheck: TimeInterval = 0
    private var cachedTyping: Bool = false
    private var lastVolume: (device: AudioDeviceID, level: Float32)?
    private var lastKeyAt: TimeInterval?
    private var typedAt: TimeInterval?

    /// Two keys close together count as typing, one shortcut does not.
    /// Polls `CGEventSource` at most every 50 ms to avoid unnecessary 60 Hz event-source queries.
    func isTyping(now: TimeInterval = ProcessInfo.processInfo.systemUptime) -> Bool {
        if now < nextTypingCheck {
            return cachedTyping
        }
        nextTypingCheck = now + 0.05
        let ago: TimeInterval = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: .keyDown)
        let keyAt: TimeInterval = now - ago
        // The two clocks are read a moment apart: a smaller step is the same key.
        if let previous = lastKeyAt {
            if keyAt - previous > 0.03 {
                if keyAt - previous < 1.0 { typedAt = keyAt }
                lastKeyAt = keyAt
            }
        } else {
            lastKeyAt = keyAt
        }
        if let typedAt {
            cachedTyping = (now - typedAt) < 1.5
        } else {
            cachedTyping = false
        }
        return cachedTyping
    }

    func checkFullScreen(now: TimeInterval, pointer: (x: Double, y: Double)) {
        guard now >= nextScreenCheck else { return }
        nextScreenCheck = now + 1.0
        isFullScreen = Self.frontAppCoversScreen(at: pointer)
    }

    /// True when the output volume has changed since the last check, at most once per 0.9 s.
    func volumeChanged(now: TimeInterval) -> Bool {
        guard now >= nextVolumeCheck else { return false }
        nextVolumeCheck = now + 0.2
        let previous = lastVolume
        let current = Self.outputVolume()
        lastVolume = current
        guard let previous, let current, previous.device == current.device else { return false }
        guard abs(previous.level - current.level) > 0.001 else { return false }
        nextVolumeCheck = now + 0.9
        return true
    }

    private static func frontAppCoversScreen(at pointer: (x: Double, y: Double)) -> Bool {
        let point: NSPoint = ScreenCoordinates.yDownToCocoa(x: pointer.x, y: pointer.y)
        guard let front = NSWorkspace.shared.frontmostApplication,
              let screen = ScreenCoordinates.screenContaining(cocoaPoint: point),
              let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID)
                as? [[String: Any]] else { return false }

        // Window bounds are Y-down from the top left of the primary screen, as everywhere in this app.
        let area: NSRect = screen.frame
        let left: Double = Double(area.minX)
        let right: Double = Double(area.maxX)
        let top: Double = ScreenCoordinates.primaryScreenHeight() - Double(area.maxY)
        let bottom: Double = top + Double(area.height)
        let notch: Double = Double(screen.safeAreaInsets.top)
        let menuBarLayer = Int(CGWindowLevelForKey(.mainMenuWindow))
        let frontPid = Int(front.processIdentifier)

        var hasMenuBar = false
        var coversAll = false
        var coversBelowNotch = false
        for window in windows {
            guard let layer = window[kCGWindowLayer as String] as? Int,
                  let pid = window[kCGWindowOwnerPID as String] as? Int,
                  let rawBounds = window[kCGWindowBounds as String] as? NSDictionary,
                  let box = CGRect(dictionaryRepresentation: rawBounds as CFDictionary) else { continue }
            let boxTop = Double(box.minY)
            let fillsWidth: Bool = Double(box.minX) <= left && Double(box.maxX) >= right
            if layer == menuBarLayer && fillsWidth && boxTop == top { hasMenuBar = true }
            guard pid == frontPid, layer >= 0, fillsWidth, Double(box.maxY) >= bottom else { continue }
            if boxTop <= top { coversAll = true }
            if boxTop <= top + notch { coversBelowNotch = true }
        }
        // Beside a camera notch a full-screen window starts below the strip, like a zoomed one: the menu bar tells them apart.
        return coversAll || (coversBelowNotch && !hasMenuBar)
    }

    private static func outputVolume() -> (device: AudioDeviceID, level: Float32)? {
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyDefaultOutputDevice,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var device = AudioDeviceID(0)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        let deviceStatus: OSStatus = AudioObjectGetPropertyData(
            AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device
        )
        guard deviceStatus == noErr else { return nil }

        address.mSelector = kAudioHardwareServiceDeviceProperty_VirtualMainVolume
        address.mScope = kAudioDevicePropertyScopeOutput
        var level = Float32(0)
        size = UInt32(MemoryLayout<Float32>.size)
        let levelStatus: OSStatus = AudioObjectGetPropertyData(device, &address, 0, nil, &size, &level)
        guard levelStatus == noErr else { return nil }
        return (device: device, level: level)
    }
}
