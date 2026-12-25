import AppKit
import CoreGraphics
import Foundation
import MyCursorPetCore
import MyCursorPetSkin

// MARK: - Multi-Monitor Coordinate Conversion (Cocoa Y-up <-> CoreSpec Y-down)

@MainActor
public enum ScreenCoordinates {
    /// Height of the primary display (the screen owning Cocoa origin `(0, 0)`).
    public static func primaryScreenHeight() -> Double {
        if let primary = NSScreen.screens.first {
            return Double(primary.frame.height)
        }
        return Double(NSScreen.main?.frame.height ?? 1080.0)
    }

    /// Converts Cocoa global screen coordinates (bottom-left origin, Y-up)
    /// into continuous virtual-screen Y-down coordinates matching `state-machine.spec.json`.
    public static func cocoaToYDown(_ point: NSPoint) -> (x: Double, y: Double) {
        let h0 = primaryScreenHeight()
        return (Double(point.x), h0 - Double(point.y))
    }

    /// Inverse conversion from continuous Y-down logical coordinates back to Cocoa global Y-up `NSPoint`.
    public static func yDownToCocoa(x: Double, y: Double) -> NSPoint {
        let h0 = primaryScreenHeight()
        return NSPoint(x: x, y: h0 - y)
    }

    /// Finds the screen currently containing a Cocoa global point (works across negative/stacked monitors).
    public static func screenContaining(cocoaPoint: NSPoint) -> NSScreen? {
        if let match = NSScreen.screens.first(where: { $0.frame.contains(cocoaPoint) }) {
            return match
        }
        return NSScreen.main ?? NSScreen.screens.first
    }
}

// MARK: - Non-Activating Click-Through Overlay NSPanel

/// Borderless, click-through, non-activating `NSPanel` floating over all Spaces and Full-Screen apps
/// without stealing keyboard focus or requiring macOS Accessibility permissions.
public final class OverlayPanel: NSPanel {
    public private(set) var petView: PetRendererView!
    private var lastBackingScale: CGFloat = 0

    public override var canBecomeKey: Bool { false }
    public override var canBecomeMain: Bool { false }

    public convenience init(skin: LoadedSkin, displaySizePx: Int, language: AppLanguage) {
        let initialSize = Self.panelSize(forDisplaySizePx: displaySizePx)
        let initialRect = NSRect(origin: .zero, size: initialSize)

        self.init(
            contentRect: initialRect,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )

        let renderer = PetRendererView(
            frame: NSRect(origin: .zero, size: initialSize),
            skin: skin,
            displaySizePx: displaySizePx,
            language: language
        )
        renderer.anchorPoint = Self.anchorPoint(forPanelSize: initialSize)
        self.petView = renderer
        self.contentView = renderer

        configureOverlayAttributes()
    }

    private func configureOverlayAttributes() {
        level = .screenSaver
        collectionBehavior = [
            .canJoinAllSpaces,
            .fullScreenAuxiliary,
            .stationary,
            .ignoresCycle,
        ]
        ignoresMouseEvents = true
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        hidesOnDeactivate = false
        isMovable = false
        isMovableByWindowBackground = false
        animationBehavior = .none
        isReleasedWhenClosed = false
    }

    public static func panelSize(forDisplaySizePx sizePx: Int) -> NSSize {
        let size = CGFloat(max(24, min(256, sizePx)))
        let width = max(240.0, ceil(size * 3.0))
        let height = max(220.0, ceil(size * 2.8))
        return NSSize(width: width, height: height)
    }

    public static func anchorPoint(forPanelSize size: NSSize) -> CGPoint {
        CGPoint(x: size.width * 0.5, y: size.height * 0.72)
    }

    public func resize(forDisplaySizePx sizePx: Int) {
        let newSize = Self.panelSize(forDisplaySizePx: sizePx)
        setContentSize(newSize)
        petView.frame = NSRect(origin: .zero, size: newSize)
        petView.anchorPoint = Self.anchorPoint(forPanelSize: newSize)
        petView.displaySizePx = sizePx
        petView.needsDisplay = true
    }

    /// Moves the overlay so the pet's ground-contact hotspot sits precisely at `(petYDownX, petYDownY + bobOffsetY)`.
    public func updatePosition(petYDownX: Double, petYDownY: Double, bobOffsetY: Double = 0) {
        let cocoaTarget = ScreenCoordinates.yDownToCocoa(x: petYDownX, y: petYDownY + bobOffsetY)
        let anchor = petView.anchorPoint
        let panelHeight = frame.height

        // PetRendererView is flipped (Y-down), so view Y maps to Cocoa distance from bottom = panelHeight - anchor.y
        let originX = round(cocoaTarget.x - anchor.x)
        let originY = round(cocoaTarget.y - (panelHeight - anchor.y))
        setFrameOrigin(NSPoint(x: originX, y: originY))

        if let screen = ScreenCoordinates.screenContaining(cocoaPoint: cocoaTarget) {
            let scale = screen.backingScaleFactor
            if abs(scale - lastBackingScale) > 0.01 {
                lastBackingScale = scale
                petView.updateBackingScale(scale)
            }
        }
    }

    public func showOverlay() {
        orderFrontRegardless()
    }

    public func hideOverlay() {
        orderOut(nil)
    }
}
