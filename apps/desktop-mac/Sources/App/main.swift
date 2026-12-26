import AppKit
import Darwin
import Foundation
import MyCursorPetCore
import MyCursorPetSkin

// MARK: - Headless CLI Modes (run before initializing NSApplication for CI compatibility)

let cliArgs = CommandLine.arguments

if cliArgs.contains("--help") || cliArgs.contains("-h") {
    print("""
    MyCursorPet macOS (v1.0.0)
    Usage:
      MyCursorPet                                     Launch menu bar cursor pet overlay
      MyCursorPet --logictest [path/to/tests.json]    Run Golden Test Vectors headlessly
      MyCursorPet --validate-skins                    Discover and validate local skin packs headlessly
      MyCursorPet --version                           Print version and exit
    """)
    exit(0)
}

if cliArgs.contains("--version") {
    print("MyCursorPet macOS 1.0.0 (core-spec 1.0.0)")
    exit(0)
}

if let flagIndex = cliArgs.firstIndex(of: "--logictest") {
    let explicitPath: String? = (flagIndex + 1 < cliArgs.count && !cliArgs[flagIndex + 1].hasPrefix("-"))
        ? cliArgs[flagIndex + 1]
        : nil
    var exitCode = LogicTestRunner.run(testsPath: explicitPath)
    if !AppSettings.oldFileStillLoads() {
        fputs("[MyCursorPet macOS --logictest] SETTINGS FAILED: a settings.json without the newer keys lost its values\n", stderr)
        exitCode = 1
    }
    if !AppSettings.corruptFieldPreservesOtherSettings() {
        fputs("[MyCursorPet macOS --logictest] SETTINGS FAILED: corrupt/unknown field wiped valid values\n", stderr)
        exitCode = 1
    }
    exit(exitCode)
}

if cliArgs.contains("--validate-skins") {
    let loader = SkinLoader()
    let skins = loader.discoverSkins()
    if skins.isEmpty {
        fputs("[MyCursorPet macOS --validate-skins] ERROR: No skin packs discovered in search paths.\n", stderr)
        exit(1)
    }
    var ok = 0
    for summary in skins {
        do {
            let loaded = try loader.loadSkin(at: summary.rootURL)
            guard loaded.atlasImage != nil else {
                fputs("  x \(summary.id) FAILED: atlas image could not be loaded\n", stderr)
                exit(1)
            }
            guard loaded.manifest.acts?.clips.count ?? 0 == loaded.actDurations.count else {
                fputs("  x \(summary.id) FAILED: extra movements could not be loaded\n", stderr)
                exit(1)
            }
            print("  • \(loaded.id) (\(loaded.manifest.name.en)): atlas OK, \(loaded.soundURLs.count) sound(s)")
            ok += 1
        } catch {
            fputs("  x \(summary.id) FAILED: \(error.localizedDescription)\n", stderr)
            exit(1)
        }
    }
    print("[MyCursorPet macOS --validate-skins] Validated \(ok)/\(skins.count) skin pack(s).")
    exit(0)
}

// MARK: - Single-Instance Guard (GUI mode only)

let instanceLock = SingleInstanceLock()
guard instanceLock.acquire() else {
    fputs("[MyCursorPet] Another instance is already running.\n", stderr)
    exit(0)
}

// MARK: - AppKit Menu Bar Application Entry

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let controller = PetAppController()
    private let lock: SingleInstanceLock

    init(lock: SingleInstanceLock) {
        self.lock = lock
        super.init()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        controller.start()
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        controller.handleOpenURLs(urls)
    }

    func applicationWillTerminate(_ notification: Notification) {
        controller.shutdown()
        lock.release()
    }
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    app.setActivationPolicy(.accessory)
    let appDelegate = AppDelegate(lock: instanceLock)
    app.delegate = appDelegate
    // NSApplication keeps only a weak reference to its delegate.
    withExtendedLifetime(appDelegate) { app.run() }
}
