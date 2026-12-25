import Carbon
import Foundation

/// Registers the global emergency/toggle shortcut (`Ctrl+Opt+Cmd+P`) via Carbon `RegisterEventHotKey`
/// without requiring Accessibility or Input Monitoring permissions.
public final class HotkeyManager {
    private static let hotKeySignature: OSType = 0x4D435050 // 'MCPP'
    private static let hotKeyIdentifier: UInt32 = 1

    private var hotKeyRef: EventHotKeyRef?
    private var eventHandlerRef: EventHandlerRef?
    private var handlerUPP: EventHandlerUPP?
    private let onTrigger: @MainActor @Sendable () -> Void

    public init(onTrigger: @escaping @MainActor @Sendable () -> Void) {
        self.onTrigger = onTrigger
    }

    /// Registers `Ctrl + Option + Command + P` globally.
    @discardableResult
    public func registerToggleShortcut() -> Bool {
        unregister()

        var eventSpec = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard),
            eventKind: UInt32(kEventHotKeyPressed)
        )

        let callback: EventHandlerUPP = { _, eventRef, userData -> OSStatus in
            guard let userData, let eventRef else {
                return OSStatus(eventNotHandledErr)
            }

            var incomingId = EventHotKeyID()
            let paramStatus = GetEventParameter(
                eventRef,
                EventParamName(kEventParamDirectObject),
                EventParamType(typeEventHotKeyID),
                nil,
                MemoryLayout<EventHotKeyID>.size,
                nil,
                &incomingId
            )
            guard paramStatus == noErr,
                  incomingId.signature == HotkeyManager.hotKeySignature,
                  incomingId.id == HotkeyManager.hotKeyIdentifier else {
                return OSStatus(eventNotHandledErr)
            }

            let manager = Unmanaged<HotkeyManager>.fromOpaque(userData).takeUnretainedValue()
            let action = manager.onTrigger
            Task { @MainActor in
                action()
            }
            return noErr
        }

        self.handlerUPP = callback
        let userData = Unmanaged.passUnretained(self).toOpaque()

        let installStatus = InstallEventHandler(
            GetApplicationEventTarget(),
            callback,
            1,
            &eventSpec,
            userData,
            &eventHandlerRef
        )
        guard installStatus == noErr else {
            return false
        }

        let hotKeyID = EventHotKeyID(
            signature: Self.hotKeySignature,
            id: Self.hotKeyIdentifier
        )
        let keyCode = UInt32(kVK_ANSI_P)
        let modifiers = UInt32(controlKey | optionKey | cmdKey)

        let regStatus = RegisterEventHotKey(
            keyCode,
            modifiers,
            hotKeyID,
            GetApplicationEventTarget(),
            0,
            &hotKeyRef
        )
        if regStatus != noErr {
            unregister()
            return false
        }
        return true
    }

    public func unregister() {
        if let ref = hotKeyRef {
            UnregisterEventHotKey(ref)
            hotKeyRef = nil
        }
        if let handler = eventHandlerRef {
            RemoveEventHandler(handler)
            eventHandlerRef = nil
        }
        handlerUPP = nil
    }

    deinit {
        unregister()
    }
}
