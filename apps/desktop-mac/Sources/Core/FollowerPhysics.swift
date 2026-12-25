import Foundation

public enum CursorMode: String, Codable, Sendable {
    case companion
    case replace
}

public struct FollowerConfig: Sendable {
    /// Logical offset from OS cursor tip when running in companion mode (Y-down coordinates).
    public var companionOffsetX: Double
    public var companionOffsetY: Double
    /// Exponential smoothing stiffness in companion mode (higher = snappier).
    public var companionStiffness: Double
    /// Exponential smoothing stiffness in replace mode (very tight tracking).
    public var replaceStiffness: Double
    /// Snap immediately when cursor jumps farther than this distance (e.g. display switch).
    public var teleportDistancePx: Double
    /// Minimum delta below which follower locks onto target to avoid micro-jitter.
    public var stopEpsilonPx: Double

    public init(
        companionOffsetX: Double = 28.0,
        companionOffsetY: Double = 24.0,
        companionStiffness: Double = 16.0,
        replaceStiffness: Double = 42.0,
        teleportDistancePx: Double = 900.0,
        stopEpsilonPx: Double = 0.25
    ) {
        self.companionOffsetX = companionOffsetX
        self.companionOffsetY = companionOffsetY
        self.companionStiffness = companionStiffness
        self.replaceStiffness = replaceStiffness
        self.teleportDistancePx = teleportDistancePx
        self.stopEpsilonPx = stopEpsilonPx
    }
}

public struct FollowerState: Equatable, Sendable {
    public var x: Double
    public var y: Double
    public var vx: Double
    public var vy: Double
    public var speedPxPerSec: Double
    public var bobOffsetY: Double

    public init(
        x: Double = 0,
        y: Double = 0,
        vx: Double = 0,
        vy: Double = 0,
        speedPxPerSec: Double = 0,
        bobOffsetY: Double = 0
    ) {
        self.x = x
        self.y = y
        self.vx = vx
        self.vy = vy
        self.speedPxPerSec = speedPxPerSec
        self.bobOffsetY = bobOffsetY
    }
}

/// Smooth frame-rate-independent follower operating in top-left Y-down logical coordinates.
public final class FollowerPhysics {
    public var config: FollowerConfig
    public var mode: CursorMode

    private var initialized: Bool = false
    private var currentX: Double = 0
    private var currentY: Double = 0
    private var velocityX: Double = 0
    private var velocityY: Double = 0
    private var phaseRad: Double = 0

    public init(config: FollowerConfig = FollowerConfig(), mode: CursorMode = .companion) {
        self.config = config
        self.mode = mode
    }

    public func reset() {
        initialized = false
        currentX = 0
        currentY = 0
        velocityX = 0
        velocityY = 0
        phaseRad = 0
    }

    @discardableResult
    public func snap(toCursorX cursorX: Double, cursorY: Double) -> FollowerState {
        let target = targetPosition(cursorX: cursorX, cursorY: cursorY)
        currentX = target.x
        currentY = target.y
        velocityX = 0
        velocityY = 0
        initialized = true
        return FollowerState(x: currentX, y: currentY)
    }

    private func targetPosition(cursorX: Double, cursorY: Double) -> (x: Double, y: Double) {
        switch mode {
        case .companion:
            return (cursorX + config.companionOffsetX, cursorY + config.companionOffsetY)
        case .replace:
            return (cursorX, cursorY)
        }
    }

    public func update(
        cursorX: Double,
        cursorY: Double,
        dtMs: Double,
        reducedMotion: Bool = false
    ) -> FollowerState {
        let target = targetPosition(cursorX: cursorX, cursorY: cursorY)
        let clampedDtSec = max(0.001, min(0.05, dtMs / 1000.0))

        if !initialized {
            currentX = target.x
            currentY = target.y
            velocityX = 0
            velocityY = 0
            initialized = true
            return FollowerState(x: currentX, y: currentY)
        }

        let dx = target.x - currentX
        let dy = target.y - currentY
        let dist = hypot(dx, dy)

        if reducedMotion || dist >= config.teleportDistancePx || dist <= config.stopEpsilonPx {
            let prevX = currentX
            let prevY = currentY
            currentX = target.x
            currentY = target.y
            velocityX = dist <= config.stopEpsilonPx ? 0 : (currentX - prevX) / clampedDtSec
            velocityY = dist <= config.stopEpsilonPx ? 0 : (currentY - prevY) / clampedDtSec
            let speed = hypot(velocityX, velocityY)
            return FollowerState(
                x: currentX,
                y: currentY,
                vx: velocityX,
                vy: velocityY,
                speedPxPerSec: speed,
                bobOffsetY: 0
            )
        }

        let stiffness = (mode == .replace) ? config.replaceStiffness : config.companionStiffness
        // Exact frame-rate-independent exponential smoothing factor
        let alpha = 1.0 - exp(-stiffness * clampedDtSec)
        let stepX = dx * alpha
        let stepY = dy * alpha

        currentX += stepX
        currentY += stepY
        velocityX = stepX / clampedDtSec
        velocityY = stepY / clampedDtSec

        let speed = hypot(velocityX, velocityY)
        var bobOffsetY: Double = 0
        if speed >= StateMachineConstants.walkSpeedPxPerSec {
            let hopFreq = speed >= StateMachineConstants.runSpeedPxPerSec ? 18.0 : 12.0
            phaseRad += hopFreq * clampedDtSec
            bobOffsetY = -abs(sin(phaseRad)) * (speed >= StateMachineConstants.runSpeedPxPerSec ? 5.0 : 3.0)
        } else {
            phaseRad = 0
        }

        return FollowerState(
            x: currentX,
            y: currentY,
            vx: velocityX,
            vy: velocityY,
            speedPxPerSec: speed,
            bobOffsetY: bobOffsetY
        )
    }
}
