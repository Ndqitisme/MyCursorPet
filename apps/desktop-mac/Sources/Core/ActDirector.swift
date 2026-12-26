import Foundation

/// Optional extra movements a skin can carry on top of the 17 states.
public enum PetAct: String, CaseIterable, Sendable {
    case pet
    case wash
    case knead
    case ear_scratch
    case peek_bug
    case pounce
    case startle
}

/// Distances in logical points, Y-down. `pet` and `target` are the middle of the pet, now and where it is heading.
public struct ActInput {
    public var dtMs: Double
    public var state: PetState
    public var stateElapsedMs: Double
    /// Beside-the-arrow mode. In replace mode the pet is the pointer, so nothing here applies.
    public var companion: Bool
    public var size: Double
    public var pointerX: Double
    public var pointerY: Double
    public var petX: Double
    public var petY: Double
    public var petVx: Double
    public var petVy: Double
    public var targetX: Double
    public var targetY: Double

    public init(
        dtMs: Double, state: PetState, stateElapsedMs: Double, companion: Bool, size: Double,
        pointerX: Double, pointerY: Double, petX: Double, petY: Double, petVx: Double, petVy: Double,
        targetX: Double, targetY: Double
    ) {
        self.dtMs = dtMs
        self.state = state
        self.stateElapsedMs = stateElapsedMs
        self.companion = companion
        self.size = size
        self.pointerX = pointerX
        self.pointerY = pointerY
        self.petX = petX
        self.petY = petY
        self.petVx = petVx
        self.petVy = petVy
        self.targetX = targetX
        self.targetY = targetY
    }
}

/// Position during a pounce (middle of the pet), and its height above the ground.
public struct ActLeap: Sendable {
    public var x: Double
    public var y: Double
    public var lift: Double
    public var dx: Double
    public var dy: Double
}

public struct ActOutput: Sendable {
    public var act: PetAct?
    public var actMs: Double = 0
    /// True on the frame an act begins.
    public var started: Bool = false
    /// Smoothed pointer speed, points per second.
    public var speed: Double = 0
    /// The pet stays put: the pointer is only reaching over to it.
    public var hold: Bool = false
    public var leap: ActLeap?

    public init() {}
}

/// Decides when the extra movements play: petting, idle rituals, a pounce after a long dash, and a startle.
/// The state machine never sees them. Same rules and numbers as "acts" in state-machine.spec.json, TypeScript and C#.
public final class ActDirector {
    private static let reachSpeed: Double = 350
    private static let petEnterSize: Double = 0.42
    private static let petExitSize: Double = 0.6
    private static let pounceMaxSize: Double = 5
    private static let rituals: [(act: PetAct, weight: Double)] = [(.wash, 0.3), (.knead, 0.25), (.ear_scratch, 0.23), (.peek_bug, 0.22)]

    private let random: () -> Double
    private var act: PetAct?
    private var actMs: Double = 0
    private var speed: Double = 0
    private var last: (x: Double, y: Double)?
    private var charge: Double = 0
    private var ritualAtMs: Double = -1
    private var ritualWaitMs: Double = 6000
    private var pounceWaitMs: Double = 0
    private var startleWaitMs: Double = 0
    private var pending: PetAct?
    /// Petting asked for by code has no hand to keep it going, so it runs for this long.
    private var pinnedMs: Double = 0
    private var armed = false
    private var from: (x: Double, y: Double) = (x: 0, y: 0)
    private var to: (x: Double, y: Double) = (x: 0, y: 0)
    private var slide: (x: Double, y: Double) = (x: 0, y: 0)

    public init(random: @escaping () -> Double = { Double.random(in: 0..<1) }) {
        self.random = random
    }

    /// Play an act on request. A pounce with nowhere to go is a hop on the spot.
    public func play(_ id: PetAct) {
        pending = id
    }

    /// `durations`: length in ms of each act the skin really has.
    public func update(_ i: ActInput, durations: [PetAct: Double]) -> ActOutput {
        let previousAct = act
        let resting = Self.isResting(i.state)
        let stepX = i.pointerX - (last?.x ?? i.pointerX)
        let stepY = i.pointerY - (last?.y ?? i.pointerY)
        let step = hypot(stepX, stepY)
        last = (x: i.pointerX, y: i.pointerY)
        if i.dtMs > 0 {
            speed += (step / i.dtMs * 1000 - speed) * (1 - exp(-i.dtMs / 40))
        }

        pinnedMs = max(0, pinnedMs - i.dtMs)
        let dist = hypot(i.pointerX - i.petX, i.pointerY - i.petY) / i.size
        ritualWaitMs = max(0, ritualWaitMs - i.dtMs)
        pounceWaitMs = max(0, pounceWaitMs - i.dtMs)
        startleWaitMs = max(0, startleWaitMs - i.dtMs)

        // Petting builds up while the pointer strokes the pet and fades once it leaves.
        let canPet = i.companion && durations[.pet] != nil && resting && i.state != .sleep
        let petting = act == .pet
        let fastest = Self.reachSpeed * (petting ? 1.4 : 1)
        let reach = petting ? Self.petExitSize : Self.petEnterSize
        if canPet && speed >= 10 && speed <= fastest && dist <= reach {
            charge = min(1.5, charge + i.dtMs / 1000 * 3.4)
        } else {
            let fade: Double = petting && dist <= Self.petExitSize ? 0.75 : 2.8
            charge = max(0, charge - i.dtMs / 1000 * fade)
        }

        if let current = act {
            actMs += i.dtMs
            let over = current == .pet
                ? (durations[.pet] == nil || !resting || (pinnedMs <= 0 && charge <= 0.1))
                : actMs >= (durations[current] ?? 0)
            let allowed: Bool
            switch current {
            case .pounce: allowed = i.companion && Self.isMoving(i.state)
            case .startle: allowed = i.companion && (resting || Self.isMoving(i.state))
            default: allowed = i.companion && resting
            }
            if over || !allowed {
                if current == .pounce { pounceWaitMs = 3500 + random() * 2000 }
                act = nil
            }
        }

        let wantsPet = canPet && charge >= 0.65
        let canInterrupt = act != .pet && act != .pounce && act != .startle
        if i.companion, let asked = pending, let askedMs = durations[asked] {
            act = asked
            actMs = 0
            if asked == .pet { pinnedMs = 2 * askedMs }
            aim(i)
        } else if act == nil || (canInterrupt && wantsPet) {
            let next = wantsPet
                ? PetAct.pet
                : choose(i, durations: durations, resting: resting, dist: dist, stepX: stepX, stepY: stepY, step: step)
            if let next {
                act = next
                actMs = 0
            }
        }
        pending = nil
        if i.state != .sit { ritualAtMs = -1 }

        let reaching = dist < 1.0 && speed < Self.reachSpeed
        var out = ActOutput()
        out.act = act
        out.actMs = actMs
        out.started = act != nil && (act != previousAct || actMs == 0)
        out.speed = speed
        out.hold = i.companion && ((durations[.pet] != nil && resting && (act == .pet || reaching)) || act == .startle)
        if i.companion, act == .pounce { out.leap = leap(i, durationMs: durations[.pounce] ?? 1) }
        return out
    }

    private static func isResting(_ state: PetState) -> Bool {
        state == .idle || state == .sit || state == .lie_down || state == .sleep
    }

    private static func isMoving(_ state: PetState) -> Bool {
        state == .idle || state == .walk || state == .run
    }

    private func choose(
        _ i: ActInput, durations: [PetAct: Double], resting: Bool, dist: Double, stepX: Double, stepY: Double, step: Double
    ) -> PetAct? {
        guard i.companion else { return nil }
        if durations[.startle] != nil && resting && i.state != .sleep && startleWaitMs <= 0 && speed > 3000 {
            // Nearest point of this frame's pointer path, so a very fast pass is not missed between two frames.
            var u: Double = 1
            if step > 0 {
                let along = (i.petX - i.pointerX + stepX) * stepX + (i.petY - i.pointerY + stepY) * stepY
                u = min(1, max(0, along / (step * step)))
            }
            let nearX = i.pointerX - stepX * (1 - u) - i.petX
            let nearY = i.pointerY - stepY * (1 - u) - i.petY
            if hypot(nearX, nearY) / i.size < 0.35 {
                startleWaitMs = 12000
                return .startle
            }
        }

        let gap = hypot(i.targetX - i.petX, i.targetY - i.petY) / i.size
        if durations[.pounce] != nil && Self.isMoving(i.state) {
            if gap > 2.8 && !armed && pounceWaitMs <= 0 {
                armed = random() < 0.5
                // One draw per dash: a lost draw waits for the next one.
                if !armed { pounceWaitMs = 1500 }
            }
            if armed && gap < 1.2 { armed = false }
            // The pointer has stopped with the pet still far behind: jump the rest.
            if armed && speed < Self.reachSpeed * 2 && gap <= Self.pounceMaxSize {
                armed = false
                aim(i)
                return .pounce
            }
        } else {
            armed = false
        }

        if i.state == .sit && dist < 4 {
            if ritualAtMs < 0 { ritualAtMs = ritualWaitMs > 0 ? Double.infinity : 600 + random() * 1600 }
            if i.stateElapsedMs >= ritualAtMs {
                ritualAtMs = Double.infinity
                let own = Self.rituals.filter { durations[$0.act] != nil }
                if let lastRitual = own.last, random() < 0.65 {
                    ritualWaitMs = 20000 + random() * 10000
                    var r = random() * own.reduce(0.0) { $0 + $1.weight }
                    for ritual in own {
                        r -= ritual.weight
                        if r < 0 { return ritual.act }
                    }
                    return lastRitual.act
                }
            }
        }
        return nil
    }

    /// Take off from here; part of the running speed carries into the crouch.
    private func aim(_ i: ActInput) {
        let v = hypot(i.petVx, i.petVy)
        let k = v > 0 ? min(0.45, 1.5 * i.size / v) : 0
        from = (x: i.petX, y: i.petY)
        slide = (x: i.petVx * k, y: i.petVy * k)
    }

    /// Crouch and slide to a stop, fly on a parabola, land.
    private func leap(_ i: ActInput, durationMs: Double) -> ActLeap {
        let u = min(1, max(0, actMs / durationMs))
        if u < 0.26 {
            let k = (1 - u / 0.26) * (i.dtMs / 1000)
            from.x += slide.x * k
            from.y += slide.y * k
        }
        if u < 0.52 {
            to = (x: i.targetX, y: i.targetY)
            let far = hypot(to.x - from.x, to.y - from.y)
            let longest = Self.pounceMaxSize * i.size
            if far > longest {
                to.x = from.x + (to.x - from.x) * longest / far
                to.y = from.y + (to.y - from.y) * longest / far
            }
        }
        let s = min(1, max(0, (u - 0.26) / 0.52))
        let flight = 1 - pow(1 - s, 1.32)
        let dx = to.x - from.x
        let dy = to.y - from.y
        return ActLeap(x: from.x + dx * flight, y: from.y + dy * flight, lift: 0.28 * i.size * pow(4 * s * (1 - s), 0.92), dx: dx, dy: dy)
    }
}
