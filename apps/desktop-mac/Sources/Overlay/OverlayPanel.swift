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

    /// Usable part (without menu bar and Dock) of the screen nearest to a Y-down point, in Y-down coordinates.
    public static func usableBounds(nearestToX x: Double, y: Double) -> ToyBounds {
        let point: NSPoint = yDownToCocoa(x: x, y: y)
        var usable = NSRect(x: 0, y: 0, width: 1920, height: primaryScreenHeight())
        var nearest = CGFloat.greatestFiniteMagnitude
        for screen in NSScreen.screens {
            let area: NSRect = screen.frame
            let dx: CGFloat = max(area.minX - point.x, 0, point.x - area.maxX)
            let dy: CGFloat = max(area.minY - point.y, 0, point.y - area.maxY)
            let gap: CGFloat = hypot(dx, dy)
            if gap < nearest {
                nearest = gap
                usable = screen.visibleFrame
            }
        }
        let h0: Double = primaryScreenHeight()
        return ToyBounds(
            left: Double(usable.minX),
            top: h0 - Double(usable.maxY),
            right: Double(usable.maxX),
            bottom: h0 - Double(usable.minY)
        )
    }
}

extension NSPanel {
    /// Floats over all Spaces and full-screen apps, lets clicks through and never takes focus.
    func applyOverlayAttributes() {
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
        let initialSize = OverlayPanel.panelSize(forDisplaySizePx: displaySizePx)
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

        applyOverlayAttributes()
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

    /// Moves the overlay so the pet's ground-contact hotspot sits precisely at `(petYDownX, petYDownY)`.
    public func updatePosition(petYDownX: Double, petYDownY: Double) {
        let cocoaTarget = ScreenCoordinates.yDownToCocoa(x: petYDownX, y: petYDownY)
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
