import Foundation

public struct ToyBounds: Sendable {
    public var left: Double
    public var top: Double
    public var right: Double
    public var bottom: Double

    public init(left: Double, top: Double, right: Double, bottom: Double) {
        self.left = left
        self.top = top
        self.right = right
        self.bottom = bottom
    }
}

/// Everything in one Y-down space; `unit` is its length of one logical point (1 on macOS).
public struct ToyInput: Sendable {
    public var dtMs: Double
    public var unit: Double
    /// Pet display size and toy radius.
    public var size: Double
    public var radius: Double
    public var pointerX: Double
    public var pointerY: Double
    /// Left button is down.
    public var down: Bool
    /// Middle of the pet, and where that middle rests relative to the pointer.
    public var petX: Double
    public var petY: Double
    public var offsetX: Double
    public var offsetY: Double
    /// The pet may leave the pointer: beside-the-arrow mode, motion allowed.
    public var canChase: Bool
    /// Screen the toy is on.
    public var bounds: ToyBounds

    public init(
        dtMs: Double, unit: Double, size: Double, radius: Double, pointerX: Double, pointerY: Double, down: Bool,
        petX: Double, petY: Double, offsetX: Double, offsetY: Double, canChase: Bool, bounds: ToyBounds
    ) {
        self.dtMs = dtMs
        self.unit = unit
        self.size = size
        self.radius = radius
        self.pointerX = pointerX
        self.pointerY = pointerY
        self.down = down
        self.petX = petX
        self.petY = petY
        self.offsetX = offsetX
        self.offsetY = offsetY
        self.canChase = canChase
        self.bounds = bounds
    }
}

public struct ToyOutput: Sendable {
    public var x: Double
    public var y: Double
    /// Radians, clockwise.
    public var spin: Double
    public var held: Bool
    /// Where the pet should think the pointer is; nil = the real pointer.
    public var look: (x: Double, y: Double)?
    /// Set on the frame the pet bats the toy.
    public var paw: MouseButton?
}

/// The skin's own toy loose on the screen: drag it, throw it, knock it with a fast pointer. After a throw the pet
/// runs after it and bats it about, then comes back to the pointer. The pet's side of it is only a stand-in
/// pointer (`look`): state machine, follower and acts work unchanged.
/// Same rules and numbers as "toy" in state-machine.spec.json, TypeScript and C#.
public final class ThrowToy {
    private static let friction: Double = 1.5
    private static let bounce: Double = 0.7
    private static let stopSpeed: Double = 3
    private static let maxThrow: Double = 1600
    private static let knockSpeed: Double = 420
    private static let chaseSpeed: Double = 120
    /// Below the startle speed, or the pet would jump at its own toy.
    private static let lookSpeed: Double = 2500
    private static let batCount: Int = 3
    private static let batPauseMs: Double = 450
    private static let chaseMaxMs: Double = 9000

    public private(set) var present: Bool = false
    public private(set) var x: Double = 0
    public private(set) var y: Double = 0

    private let random: () -> Double
    private var vx: Double = 0
    private var vy: Double = 0
    private var spin: Double = 0
    private var held: Bool = false
    private var last: (x: Double, y: Double)?
    private var look: (x: Double, y: Double)?
    private var chasing: Bool = false
    private var chaseMs: Double = 0
    private var bats: Int = 0
    private var batWaitMs: Double = 0

    public init(random: @escaping () -> Double = { Double.random(in: 0..<1) }) {
        self.random = random
    }

    /// Throw a new one from here, sideways.
    public func toss(x: Double, y: Double, unit: Double = 1) {
        present = true
        held = false
        self.x = x
        self.y = y
        let speed: Double = 380 + random() * 240
        vx = (random() < 0.5 ? -speed : speed) * unit
        vy = (random() * 600 - 300) * unit
        chase()
    }

    /// The user has pressed on the toy; it is let go when `down` ends.
    public func grab() {
        held = present
        chasing = false
        vx = 0
        vy = 0
    }

    public func putAway() {
        present = false
        held = false
        chasing = false
    }

    public func update(_ i: ToyInput) -> ToyOutput {
        let dt: Double = i.dtMs / 1000
        let stepX: Double = i.pointerX - (last?.x ?? i.pointerX)
        let stepY: Double = i.pointerY - (last?.y ?? i.pointerY)
        last = (x: i.pointerX, y: i.pointerY)

        var paw: MouseButton?
        if present && dt > 0 {
            if held {
                carry(i, pointerVx: stepX / dt, pointerVy: stepY / dt)
            } else {
                roll(i, dt: dt, pointerVx: stepX / dt, pointerVy: stepY / dt)
            }
            paw = bat(i)
        }
        if chasing || look != nil { moveLook(i, dt: dt) }
        return ToyOutput(x: x, y: y, spin: spin, held: held, look: look, paw: paw)
    }

    private func chase() {
        chasing = true
        chaseMs = 0
        bats = Self.batCount
        batWaitMs = 0
    }

    private func carry(_ i: ToyInput, pointerVx: Double, pointerVy: Double) {
        if i.down {
            let k: Double = 1 - exp(-i.dtMs / 39)
            vx += (pointerVx - vx) * k
            vy += (pointerVy - vy) * k
            spin += (i.pointerX - x) / i.radius
            x = i.pointerX
            y = i.pointerY
            return
        }
        held = false
        let speed: Double = hypot(vx, vy)
        let k: Double = min(1, Self.maxThrow * i.unit / max(speed, 1))
        vx *= k
        vy *= k
        if speed > Self.chaseSpeed * i.unit { chase() }
    }

    private func roll(_ i: ToyInput, dt: Double, pointerVx: Double, pointerVy: Double) {
        let ox: Double = x - i.pointerX
        let oy: Double = y - i.pointerY
        let gap: Double = hypot(ox, oy)
        let speed: Double = hypot(pointerVx, pointerVy)
        if !i.down && gap < i.radius + 4 * i.unit && speed > Self.knockSpeed * i.unit {
            let push: Double = min(700 * i.unit, speed * 0.45)
            let n: Double = max(gap, 1)
            vx = push * (ox / n * 0.4 + pointerVx / speed)
            vy = push * (oy / n * 0.4 + pointerVy / speed)
        }

        x += vx * dt
        y += vy * dt
        spin += vx * dt / i.radius
        let f: Double = exp(-Self.friction * dt)
        vx *= f
        vy *= f
        if hypot(vx, vy) < Self.stopSpeed * i.unit {
            vx = 0
            vy = 0
        }

        let insideX: Double = max(i.bounds.left + i.radius, min(i.bounds.right - i.radius, x))
        let insideY: Double = max(i.bounds.top + i.radius, min(i.bounds.bottom - i.radius, y))
        if insideX != x { vx = abs(vx) * Self.bounce * (insideX > x ? 1 : -1) }
        if insideY != y { vy = abs(vy) * Self.bounce * (insideY > y ? 1 : -1) }
        x = insideX
        y = insideY
    }

    private func bat(_ i: ToyInput) -> MouseButton? {
        guard chasing else { return nil }
        chaseMs += i.dtMs
        batWaitMs = max(0, batWaitMs - i.dtMs)
        let slow: Bool = hypot(vx, vy) < 140 * i.unit
        if !i.canChase || chaseMs > Self.chaseMaxMs || (bats == 0 && slow && batWaitMs <= 0) {
            chasing = false
            return nil
        }
        let ox: Double = x - i.petX
        let oy: Double = y - i.petY
        let gap: Double = hypot(ox, oy)
        if bats == 0 || batWaitMs > 0 || !slow || gap > i.size * 0.8 + i.radius { return nil }
        bats -= 1
        batWaitMs = Self.batPauseMs
        let angle: Double = atan2(oy, ox) + (random() - 0.5) * 1.2
        let push: Double = (260 + random() * 200) * i.unit
        vx = cos(angle) * push
        vy = sin(angle) * push
        return ox < 0 ? .left : .right
    }

    /// The stand-in pointer walks to the toy, or home to the real pointer.
    private func moveLook(_ i: ToyInput, dt: Double) {
        let at: (x: Double, y: Double) = look ?? (x: i.pointerX, y: i.pointerY)
        var toX: Double = i.pointerX
        var toY: Double = i.pointerY
        if chasing {
            // The pet stops beside the toy, on the side it comes from.
            let side: Double = i.petX < x ? -1 : 1
            toX = x + side * (i.size * 0.35 + i.radius) - i.offsetX
            toY = y - i.offsetY
        }
        let gap: Double = hypot(toX - at.x, toY - at.y)
        let step: Double = Self.lookSpeed * i.unit * dt
        if gap > step {
            look = (x: at.x + (toX - at.x) * step / gap, y: at.y + (toY - at.y) * step / gap)
        } else if chasing {
            look = (x: toX, y: toY)
        } else {
            look = nil
        }
    }
}
