import Foundation
import ServiceManagement

/// "Open at login" through `SMAppService`: macOS owns the setting, nothing is stored here.
enum LoginItem {
    /// `swift run` has no app bundle to register.
    static var isAvailable: Bool {
        Bundle.main.bundleURL.pathExtension == "app"
    }

    static var status: SMAppService.Status {
        isAvailable ? SMAppService.mainApp.status : SMAppService.Status.notRegistered
    }

    static func toggle() throws {
        let service = SMAppService.mainApp
        if service.status == .enabled {
            try service.unregister()
            return
        }
        if service.status != .requiresApproval {
            try service.register()
        }
        // The user switched it off in System Settings: only they can switch it on again.
        if service.status == .requiresApproval {
            SMAppService.openSystemSettingsLoginItems()
        }
    }
}
