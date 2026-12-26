import AppKit
import CoreGraphics

/// One picture in its own small overlay panel: the toy thrown on the screen, or the toy shown beside the pointer.
/// Click-through until `ignoresMouseEvents` is turned off.
public final class SpritePanel: NSPanel {
    private var spriteView: SpriteView!

    public override var canBecomeKey: Bool { false }
    public override var canBecomeMain: Bool { false }

    public convenience init() {
        self.init(
            contentRect: NSRect(x: 0, y: 0, width: 32, height: 32),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        let view = SpriteView(frame: NSRect(x: 0, y: 0, width: 32, height: 32))
        spriteView = view
        contentView = view
        applyOverlayAttributes()
        // The toy also stays usable while one of our own dialogs is open.
        worksWhenModal = true
    }

    public var onPress: (() -> Void)? {
        get { spriteView.onPress }
        set { spriteView.onPress = newValue }
    }

    public var onRightPress: (() -> Void)? {
        get { spriteView.onRightPress }
        set { spriteView.onRightPress = newValue }
    }

    /// The panel leaves room for the picture's corners when it turns. `hitRadius` is the circle that takes the mouse.
    public func setPicture(_ image: CGImage, side: Double, hitRadius: Double = 0) {
        if spriteView.image === image &&
            spriteView.imageSide == CGFloat(side) &&
            spriteView.hitRadius == CGFloat(hitRadius) {
            return
        }
        spriteView.image = image
        spriteView.imageSide = CGFloat(side)
        spriteView.hitRadius = CGFloat(hitRadius)
        let panelSide: CGFloat = CGFloat(max(side * 1.42, hitRadius * 2).rounded(.up))
        setContentSize(NSSize(width: panelSide, height: panelSide))
        spriteView.needsDisplay = true
    }

    /// Puts the middle of the picture at a Y-down point, turned clockwise by `spin` radians.
    public func place(centerX: Double, centerY: Double, spin: Double = 0) {
        let center: NSPoint = ScreenCoordinates.yDownToCocoa(x: centerX, y: centerY)
        let originX: CGFloat = (center.x - frame.width / 2).rounded()
        let originY: CGFloat = (center.y - frame.height / 2).rounded()
        if originX != frame.origin.x || originY != frame.origin.y {
            setFrameOrigin(NSPoint(x: originX, y: originY))
        }
        let turn = CGFloat(spin)
        if turn != spriteView.spin {
            spriteView.spin = turn
            spriteView.needsDisplay = true
        }
    }

    /// Shows or hides without repeating the window server call every frame.
    public func setShown(_ shown: Bool) {
        if shown == isVisible { return }
        if shown {
            orderFrontRegardless()
        } else {
            orderOut(nil)
        }
    }
}

private final class SpriteView: NSView {
    var image: CGImage?
    var imageSide: CGFloat = 0
    var hitRadius: CGFloat = 0
    var spin: CGFloat = 0
    var onPress: (() -> Void)?
    var onRightPress: (() -> Void)?

    override var isOpaque: Bool { false }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func hitTest(_ point: NSPoint) -> NSView? {
        let dx: CGFloat = point.x - frame.midX
        let dy: CGFloat = point.y - frame.midY
        return hypot(dx, dy) <= hitRadius ? self : nil
    }

    override func mouseDown(with event: NSEvent) {
        if event.modifierFlags.contains(.control) {
            onRightPress?()
        } else {
            onPress?()
        }
    }

    override func rightMouseDown(with event: NSEvent) {
        onRightPress?()
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let image, let ctx = NSGraphicsContext.current?.cgContext else { return }
        ctx.saveGState()
        ctx.clear(bounds)
        // Paint the interactive hit disk with minimal non-zero alpha so macOS WindowServer
        // never clicks through transparent gaps of thin sprites (e.g. carrot.png) inside hitRadius.
        if hitRadius > 0 {
            ctx.setFillColor(NSColor(srgbRed: 0, green: 0, blue: 0, alpha: 0.005).cgColor)
            ctx.fillEllipse(in: CGRect(
                x: bounds.midX - hitRadius,
                y: bounds.midY - hitRadius,
                width: hitRadius * 2,
                height: hitRadius * 2
            ))
        }
        ctx.interpolationQuality = .high
        ctx.translateBy(x: bounds.midX, y: bounds.midY)
        // This view is Y-up, where a positive angle turns counter-clockwise.
        ctx.rotate(by: -spin)
        let half: CGFloat = imageSide / 2
        ctx.draw(image, in: CGRect(x: -half, y: -half, width: imageSide, height: imageSide))
        ctx.restoreGState()
    }
}
