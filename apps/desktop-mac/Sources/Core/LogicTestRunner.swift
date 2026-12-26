import CoreFoundation
import Darwin
import Foundation

/// Headless CLI Golden Test Runner validating 100% parity with `packages/core-spec/state-machine.tests.json`.
public enum LogicTestRunner {
    public static func resolveTestsFile(explicitPath: String?) -> URL? {
        let fm = FileManager.default
        if let explicitPath, !explicitPath.isEmpty {
            let url = URL(fileURLWithPath: explicitPath).standardizedFileURL
            if fm.fileExists(atPath: url.path) {
                return url
            }
            return nil
        }

        let candidates: [URL] = [
            URL(fileURLWithPath: fm.currentDirectoryPath),
            URL(fileURLWithPath: CommandLine.arguments[0]).deletingLastPathComponent(),
        ]

        for base in candidates {
            var current = base.standardizedFileURL
            for _ in 0..<8 {
                let candidate = current
                    .appendingPathComponent("packages", isDirectory: true)
                    .appendingPathComponent("core-spec", isDirectory: true)
                    .appendingPathComponent("state-machine.tests.json")
                if fm.fileExists(atPath: candidate.path) {
                    return candidate
                }
                let parent = current.deletingLastPathComponent()
                if parent.path == current.path { break }
                current = parent
            }
        }
        return nil
    }

    public static func run(testsPath: String?) -> Int32 {
        guard let fileURL = resolveTestsFile(explicitPath: testsPath) else {
            let display = testsPath ?? "packages/core-spec/state-machine.tests.json"
            fputs("[MyCursorPet macOS --logictest] ERROR: Could not locate test vectors at '\(display)'\n", stderr)
            return 1
        }

        let data: Data
        do {
            data = try Data(contentsOf: fileURL)
        } catch {
            fputs("[MyCursorPet macOS --logictest] ERROR: Failed to read \(fileURL.path): \(error)\n", stderr)
            return 1
        }

        guard let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let vectors = root["vectors"] as? [[String: Any]] else {
            fputs("[MyCursorPet macOS --logictest] ERROR: Invalid JSON structure in \(fileURL.path)\n", stderr)
            return 1
        }

        var failures: [String] = []
        var totalAssertions = 0
        var passedVectors = 0
        var coveredStates = Set<PetState>()
        var coveredDirections = Set<PetDirection>()

        for vector in vectors {
            let vectorId = (vector["id"] as? String) ?? "<unnamed>"
            guard let steps = vector["steps"] as? [[String: Any]] else {
                failures.append("Vector \(vectorId): missing 'steps' array")
                continue
            }

            let machine = CursorStateMachine()
            var vectorFailed = false

            for (stepIndex, stepDict) in steps.enumerated() {
                guard let eventDict = stepDict["event"] as? [String: Any] else {
                    failures.append("Vector \(vectorId) step[\(stepIndex)]: missing 'event'")
                    vectorFailed = true
                    continue
                }

                let event: StateEvent
                do {
                    event = try parseEvent(eventDict)
                } catch {
                    failures.append("Vector \(vectorId) step[\(stepIndex)]: \(error)")
                    vectorFailed = true
                    continue
                }

                let actual = machine.step(event)
                coveredStates.insert(actual.state)
                coveredDirections.insert(actual.direction)

                if let expectDict = stepDict["expect"] as? [String: Any] {
                    let stepErrors = checkExpectations(
                        vectorId: vectorId,
                        stepIndex: stepIndex,
                        eventType: (eventDict["type"] as? String) ?? "unknown",
                        actual: actual,
                        expect: expectDict,
                        assertionCounter: &totalAssertions
                    )
                    if !stepErrors.isEmpty {
                        failures.append(contentsOf: stepErrors)
                        vectorFailed = true
                    }
                }
            }

            if !vectorFailed {
                passedVectors += 1
            }
        }

        // Verify 100% coverage of canonical 17 states & 8 directions
        let missingStates = Set(PetState.allCases).subtracting(coveredStates)
        if !missingStates.isEmpty {
            let names = missingStates.map(\.rawValue).sorted().joined(separator: ", ")
            failures.append("Incomplete state coverage; missing: [\(names)]")
        }

        let missingDirections = Set(PetDirection.allCases).subtracting(coveredDirections)
        if !missingDirections.isEmpty {
            let names = missingDirections.map(\.rawValue).sorted().joined(separator: ", ")
            failures.append("Incomplete direction coverage; missing: [\(names)]")
        }

        // Deliberate negative self-check proving assertion logic catches mismatches
        do {
            let probe = CursorStateMachine()
            let snap = probe.step(.mouseDown(button: .left, dtMs: 16))
            var probeAssertions = 0
            let probeErrors = checkExpectations(
                vectorId: "SELF_CHECK",
                stepIndex: 0,
                eventType: "mouse_down",
                actual: snap,
                expect: ["state": "right_paw"],
                assertionCounter: &probeAssertions
            )
            if probeErrors.isEmpty {
                failures.append("Negative self-check FAILED: runner did not catch deliberate state mismatch")
            }
        }

        // R9 parity self-check: force_state(durationMs: nil) uses defaultDurationMs; durationMs < 0 holds indefinitely
        do {
            let r9 = CursorStateMachine()
            _ = r9.step(.forceState(state: .spin_fall, direction: nil, durationMs: nil, dtMs: 0))
            let mid = r9.step(.tick(dtMs: 1399))
            let end = r9.step(.tick(dtMs: 1))
            if mid.state != .spin_fall || end.state != .idle {
                failures.append("R9 self-check FAILED: forceState(durationMs: nil) expected default 1400ms expiry")
            }

            _ = r9.step(.forceState(state: .spin_fall, direction: nil, durationMs: -1, dtMs: 0))
            let held = r9.step(.tick(dtMs: 5000))
            if held.state != .spin_fall {
                failures.append("R9 self-check FAILED: forceState(durationMs: -1) did not hold indefinitely")
            }
        }

        // FollowerPhysics sanity check
        do {
            let physics = FollowerPhysics(config: FollowerConfig(companionOffsetX: 28, companionOffsetY: 24), mode: .companion)
            let s0 = physics.update(cursorX: 100, cursorY: 100, dtMs: 16)
            if abs(s0.x - 128) > 1e-6 || abs(s0.y - 124) > 1e-6 {
                failures.append("FollowerPhysics initial snap failed: got (\(s0.x), \(s0.y)), expected (128, 124)")
            }
            let s1 = physics.update(cursorX: 200, cursorY: 100, dtMs: 16)
            if !(s1.x > 128 && s1.x <= 228) {
                failures.append("FollowerPhysics smooth step out of range: x=\(s1.x)")
            }
            physics.mode = .replace
            let s2 = physics.update(cursorX: 200, cursorY: 100, dtMs: 16, reducedMotion: true)
            if abs(s2.x - 200) > 1e-6 || abs(s2.y - 100) > 1e-6 {
                failures.append("FollowerPhysics replace reducedMotion snap failed: got (\(s2.x), \(s2.y))")
            }
        }

        if !failures.isEmpty {
            fputs("[MyCursorPet macOS --logictest] FAILED (\(failures.count) error(s)):\n", stderr)
            for failure in failures {
                fputs("  x \(failure)\n", stderr)
            }
            return 1
        }

        print("[MyCursorPet macOS --logictest] PASSED 100%")
        print("  • Vectors file:        \(fileURL.path)")
        print("  • Golden Test Vectors: \(passedVectors)/\(vectors.count) passed")
        print("  • Assertions verified: \(totalAssertions)/\(totalAssertions) passed")
        print("  • States covered:      \(coveredStates.count)/\(PetState.allCases.count)")
        print("  • Directions covered:  \(coveredDirections.count)/\(PetDirection.allCases.count)")
        print("  • Negative trap check: 1/1 caught")
        print("  • FollowerPhysics:     OK")
        let specFolder = fileURL.deletingLastPathComponent()
        let actsCode = runActs(specFolder.appendingPathComponent("acts.tests.json"))
        let toyCode = runToy(specFolder.appendingPathComponent("toy.tests.json"))
        return max(actsCode, toyCode)
    }

    /// Scenarios for petting, rituals, pounce and startle, shared with the web and Windows engines.
    private static func runActs(_ url: URL) -> Int32 {
        guard let data = try? Data(contentsOf: url),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let frameMs = numberValue(root["frameMs"]),
              let size = numberValue(root["size"]),
              let rawDurations = root["durations"] as? [String: Any],
              let scenarios = root["scenarios"] as? [[String: Any]], !scenarios.isEmpty else {
            fputs("[MyCursorPet macOS --logictest] ERROR: Cannot read \(url.path)\n", stderr)
            return 1
        }
        var durations: [PetAct: Double] = [:]
        for (name, value) in rawDurations {
            if let act = PetAct(rawValue: name) { durations[act] = numberValue(value) }
        }

        var failed = 0
        for scenario in scenarios {
            let draws = scenario["random"] as? [Double] ?? [0]
            var drawn = 0
            let director = ActDirector(random: {
                defer { drawn += 1 }
                return draws[drawn % draws.count]
            })
            let companion = boolValue(scenario["companion"]) ?? true
            var frame = 0
            var events: [String] = []
            var lastSeen = "none:false"
            var leap: ActLeap?
            for leg in scenario["legs"] as? [[String: Any]] ?? [] {
                func at(_ name: String, _ axis: Int) -> Double { (leg[name] as? [Double])?[axis] ?? 0 }
                let state = PetState(rawValue: leg["state"] as? String ?? "") ?? .idle
                let startMs = numberValue(leg["stateElapsedMs"]) ?? 0
                let n = (numberValue(leg["ms"]) ?? 0) / frameMs
                var k: Double = 1
                while k <= n {
                    let part = k / n
                    let out = director.update(
                        ActInput(
                            dtMs: frameMs, state: state, stateElapsedMs: startMs + k * frameMs, companion: companion, size: size,
                            pointerX: at("from", 0) + (at("to", 0) - at("from", 0)) * part,
                            pointerY: at("from", 1) + (at("to", 1) - at("from", 1)) * part,
                            petX: at("pet", 0), petY: at("pet", 1),
                            petVx: at("petVelocity", 0), petVy: at("petVelocity", 1),
                            targetX: at("target", 0), targetY: at("target", 1)
                        ),
                        durations: durations
                    )
                    let seen = "\(out.act?.rawValue ?? "none"):\(out.hold)"
                    if seen != lastSeen { events.append("\(frame):\(seen)") }
                    lastSeen = seen
                    leap = out.leap ?? leap
                    k += 1
                    frame += 1
                }
            }

            let expect = scenario["expect"] as? [String: Any] ?? [:]
            let wanted = (expect["events"] as? [[String: Any]] ?? []).map { event -> String in
                let at = Int(numberValue(event["frame"]) ?? -1)
                return "\(at):\(event["act"] as? String ?? "none"):\(boolValue(event["hold"]) ?? false)"
            }
            var leapMatches = leap == nil
            if let point = expect["leap"] as? [String: Any] {
                leapMatches = false
                if let leap, let x = numberValue(point["x"]), let y = numberValue(point["y"]) {
                    leapMatches = abs(leap.x - x) < 0.011 && abs(leap.y - y) < 0.011
                }
            }
            if events != wanted || !leapMatches {
                failed += 1
                fputs("  x \(scenario["id"] as? String ?? "?"): expected \(wanted), got \(events), leap match \(leapMatches)\n", stderr)
            }
        }
        print("[MyCursorPet macOS --logictest] ACTS \(failed == 0 ? "PASS" : "FAILED"): \(scenarios.count - failed)/\(scenarios.count) scenarios")
        return failed == 0 ? 0 : 1
    }

    /// Scenarios for the thrown toy, shared with the web and Windows engines.
    private static func runToy(_ url: URL) -> Int32 {
        guard let data = try? Data(contentsOf: url),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let frameMs = numberValue(root["frameMs"]),
              let size = numberValue(root["size"]),
              let radius = numberValue(root["radius"]),
              let offset = root["offset"] as? [Double], offset.count == 2,
              let petFollow = numberValue(root["petFollow"]),
              let box = root["bounds"] as? [String: Any],
              let left = numberValue(box["left"]), let top = numberValue(box["top"]),
              let right = numberValue(box["right"]), let bottom = numberValue(box["bottom"]),
              let scenarios = root["scenarios"] as? [[String: Any]], !scenarios.isEmpty else {
            fputs("[MyCursorPet macOS --logictest] ERROR: Cannot read \(url.path)\n", stderr)
            return 1
        }
        let bounds = ToyBounds(left: left, top: top, right: right, bottom: bottom)

        var failed = 0
        for scenario in scenarios {
            let draws: [Double] = scenario["random"] as? [Double] ?? [0]
            var drawn = 0
            let toy = ThrowToy(random: {
                defer { drawn += 1 }
                return draws[drawn % draws.count]
            })
            let unit: Double = numberValue(scenario["unit"]) ?? 1
            let canChase: Bool = boolValue(scenario["canChase"]) ?? true
            let offsetX: Double = offset[0] * unit
            let offsetY: Double = offset[1] * unit
            var pet: (x: Double, y: Double)?
            var frame = 0
            var events: [String] = []
            var lastSeen = "false,false,null"
            var path: [[Double]] = []
            for leg in scenario["legs"] as? [[String: Any]] ?? [] {
                let from: [Double] = leg["from"] as? [Double] ?? [0, 0]
                let to: [Double] = leg["to"] as? [Double] ?? [0, 0]
                switch leg["do"] as? String ?? "" {
                case "toss": toy.toss(x: from[0], y: from[1], unit: unit)
                case "grab": toy.grab()
                case "putAway": toy.putAway()
                default: break
                }
                let n: Double = (numberValue(leg["ms"]) ?? 0) / frameMs
                var k: Double = 1
                while k <= n {
                    let pointerX: Double = from[0] + (to[0] - from[0]) * k / n
                    let pointerY: Double = from[1] + (to[1] - from[1]) * k / n
                    let at: (x: Double, y: Double) = pet ?? (x: from[0] + offsetX, y: from[1] + offsetY)
                    let out: ToyOutput = toy.update(
                        ToyInput(
                            dtMs: frameMs, unit: unit, size: size * unit, radius: radius * unit,
                            pointerX: pointerX, pointerY: pointerY, down: boolValue(leg["down"]) ?? false,
                            petX: at.x, petY: at.y, offsetX: offsetX, offsetY: offsetY, canChase: canChase, bounds: bounds
                        )
                    )
                    let goalX: Double = (out.look?.x ?? pointerX) + offsetX
                    let goalY: Double = (out.look?.y ?? pointerY) + offsetY
                    pet = (x: at.x + (goalX - at.x) * petFollow, y: at.y + (goalY - at.y) * petFollow)
                    let seen = "\(out.held),\(out.look != nil),\(out.paw?.rawValue ?? "null")"
                    if seen != lastSeen { events.append("\(frame),\(seen)") }
                    lastSeen = seen
                    if frame % 16 == 0 {
                        var point: [Double] = [out.x, out.y, out.spin]
                        if let look = out.look { point += [look.x, look.y] }
                        path.append(point)
                    }
                    k += 1
                    frame += 1
                }
            }

            let expect: [String: Any] = scenario["expect"] as? [String: Any] ?? [:]
            let wanted: [String] = (expect["events"] as? [[Any]] ?? []).map { event -> String in
                guard event.count == 4 else { return "?" }
                let at = Int(numberValue(event[0]) ?? -1)
                return "\(at),\(boolValue(event[1]) ?? false),\(boolValue(event[2]) ?? false),\(event[3] as? String ?? "null")"
            }
            let wantedPath: [[Double]] = expect["path"] as? [[Double]] ?? []
            var badPoint: Int? = path.count == wantedPath.count ? nil : min(path.count, wantedPath.count)
            for (index, pair) in zip(path, wantedPath).enumerated() where badPoint == nil {
                if pair.0.count != pair.1.count { badPoint = index }
                for (got, want) in zip(pair.0, pair.1) where abs(got - want) > 0.02 { badPoint = index }
            }
            if events != wanted || badPoint != nil {
                failed += 1
                let place: String = badPoint.map { "differs at point \($0)" } ?? "matches"
                fputs("  x \(scenario["id"] as? String ?? "?"): expected \(wanted), got \(events), path \(place)\n", stderr)
            }
        }
        print("[MyCursorPet macOS --logictest] TOY \(failed == 0 ? "PASS" : "FAILED"): \(scenarios.count - failed)/\(scenarios.count) scenarios")
        return failed == 0 ? 0 : 1
    }

    // MARK: - JSON Parsing Helpers

    private enum RunnerError: Error, CustomStringConvertible {
        case message(String)
        var description: String {
            switch self {
            case .message(let text): return text
            }
        }
    }

    private static func numberValue(_ raw: Any?) -> Double? {
        if let num = raw as? NSNumber {
            if CFGetTypeID(num) == CFBooleanGetTypeID() {
                return nil
            }
            return num.doubleValue
        }
        return nil
    }

    private static func boolValue(_ raw: Any?) -> Bool? {
        if let num = raw as? NSNumber {
            if CFGetTypeID(num) == CFBooleanGetTypeID() {
                return num.boolValue
            }
            return nil
        }
        return raw as? Bool
    }

    private static func parseEvent(_ dict: [String: Any]) throws -> StateEvent {
        guard let type = dict["type"] as? String else {
            throw RunnerError.message("Event missing 'type'")
        }
        let dtMs = numberValue(dict["dtMs"]) ?? 0

        switch type {
        case "tick":
            return .tick(dtMs: dtMs)

        case "pointer_move":
            guard let x = numberValue(dict["x"]), let y = numberValue(dict["y"]) else {
                throw RunnerError.message("pointer_move missing x/y")
            }
            return .pointerMove(x: x, y: y, dtMs: dtMs)

        case "mouse_down":
            guard let btnRaw = dict["button"] as? String, let button = MouseButton(rawValue: btnRaw) else {
                throw RunnerError.message("mouse_down invalid button: \(String(describing: dict["button"]))")
            }
            return .mouseDown(button: button, dtMs: dtMs)

        case "wheel":
            guard let deltaY = numberValue(dict["deltaY"]) else {
                throw RunnerError.message("wheel missing deltaY")
            }
            let deltaX = numberValue(dict["deltaX"]) ?? 0
            return .wheel(deltaY: deltaY, deltaX: deltaX, dtMs: dtMs)

        case "drag_start":
            let propId = dict["propId"] as? String
            return .dragStart(propId: propId, dtMs: dtMs)

        case "drag_end":
            return .dragEnd(dtMs: dtMs)

        case "voice_trigger":
            let volume = numberValue(dict["volume"])
            return .voiceTrigger(volume: volume, dtMs: dtMs)

        case "loading_start":
            let durationMs = numberValue(dict["durationMs"])
            return .loadingStart(durationMs: durationMs, dtMs: dtMs)

        case "loading_end":
            return .loadingEnd(dtMs: dtMs)

        case "force_state":
            guard let stateRaw = dict["state"] as? String, let state = PetState(rawValue: stateRaw) else {
                throw RunnerError.message("force_state invalid state: \(String(describing: dict["state"]))")
            }
            var direction: PetDirection? = nil
            if let dirRaw = dict["direction"] as? String {
                guard let parsed = PetDirection(rawValue: dirRaw) else {
                    throw RunnerError.message("force_state invalid direction: \(dirRaw)")
                }
                direction = parsed
            }
            let durationMs = numberValue(dict["durationMs"])
            return .forceState(state: state, direction: direction, durationMs: durationMs, dtMs: dtMs)

        case "set_reduced_motion":
            guard let enabled = boolValue(dict["enabled"]) else {
                throw RunnerError.message("set_reduced_motion missing boolean 'enabled'")
            }
            return .setReducedMotion(enabled: enabled, dtMs: dtMs)

        case "reset":
            return .reset(dtMs: dtMs)

        default:
            throw RunnerError.message("Unknown event type '\(type)'")
        }
    }

    private static func checkExpectations(
        vectorId: String,
        stepIndex: Int,
        eventType: String,
        actual: StateSnapshot,
        expect: [String: Any],
        assertionCounter: inout Int
    ) -> [String] {
        var errors: [String] = []
        let eps = 1e-6

        for (field, expectedRaw) in expect.sorted(by: { $0.key < $1.key }) {
            assertionCounter += 1
            let prefix = "Vector \(vectorId) step[\(stepIndex)] (\(eventType)) field '\(field)'"

            switch field {
            case "state":
                let exp = expectedRaw as? String
                if actual.state.rawValue != exp {
                    errors.append("\(prefix): expected \(String(describing: exp)), got \(actual.state.rawValue)")
                }

            case "direction":
                let exp = expectedRaw as? String
                if actual.direction.rawValue != exp {
                    errors.append("\(prefix): expected \(String(describing: exp)), got \(actual.direction.rawValue)")
                }

            case "canonicalView":
                let exp = expectedRaw as? String
                if actual.canonicalView.rawValue != exp {
                    errors.append("\(prefix): expected \(String(describing: exp)), got \(actual.canonicalView.rawValue)")
                }

            case "flipX":
                guard let exp = boolValue(expectedRaw) else {
                    errors.append("\(prefix): expected bool, got \(expectedRaw)")
                    continue
                }
                if actual.flipX != exp {
                    errors.append("\(prefix): expected \(exp), got \(actual.flipX)")
                }

            case "expression":
                let exp = expectedRaw as? String
                if actual.expression.rawValue != exp {
                    errors.append("\(prefix): expected \(String(describing: exp)), got \(actual.expression.rawValue)")
                }

            case "effect":
                let exp = expectedRaw as? String
                if actual.effect.rawValue != exp {
                    errors.append("\(prefix): expected \(String(describing: exp)), got \(actual.effect.rawValue)")
                }

            case "sound":
                if expectedRaw is NSNull {
                    if actual.sound != nil {
                        errors.append("\(prefix): expected null, got '\(actual.sound!)'")
                    }
                } else if let exp = expectedRaw as? String {
                    if actual.sound != exp {
                        errors.append("\(prefix): expected '\(exp)', got \(String(describing: actual.sound))")
                    }
                } else {
                    errors.append("\(prefix): unsupported expected sound value \(expectedRaw)")
                }

            case "rollAngleDeg":
                guard let exp = numberValue(expectedRaw) else {
                    errors.append("\(prefix): expected number, got \(expectedRaw)")
                    continue
                }
                if abs(actual.rollAngleDeg - exp) >= eps {
                    errors.append("\(prefix): expected \(exp), got \(actual.rollAngleDeg)")
                }

            case "rollDirection":
                guard let exp = numberValue(expectedRaw) else {
                    errors.append("\(prefix): expected number, got \(expectedRaw)")
                    continue
                }
                if abs(Double(actual.rollDirection) - exp) >= eps {
                    errors.append("\(prefix): expected \(exp), got \(actual.rollDirection)")
                }

            case "rollSpeedDegPerSec":
                guard let exp = numberValue(expectedRaw) else {
                    errors.append("\(prefix): expected number, got \(expectedRaw)")
                    continue
                }
                if abs(actual.rollSpeedDegPerSec - exp) >= eps {
                    errors.append("\(prefix): expected \(exp), got \(actual.rollSpeedDegPerSec)")
                }

            case "stateElapsedMs":
                guard let exp = numberValue(expectedRaw) else {
                    errors.append("\(prefix): expected number, got \(expectedRaw)")
                    continue
                }
                if abs(actual.stateElapsedMs - exp) >= eps {
                    errors.append("\(prefix): expected \(exp), got \(actual.stateElapsedMs)")
                }

            case "stillMs":
                guard let exp = numberValue(expectedRaw) else {
                    errors.append("\(prefix): expected number, got \(expectedRaw)")
                    continue
                }
                if abs(actual.stillMs - exp) >= eps {
                    errors.append("\(prefix): expected \(exp), got \(actual.stillMs)")
                }

            case "loadingActive":
                guard let exp = boolValue(expectedRaw) else {
                    errors.append("\(prefix): expected bool, got \(expectedRaw)")
                    continue
                }
                if actual.loadingActive != exp {
                    errors.append("\(prefix): expected \(exp), got \(actual.loadingActive)")
                }

            case "dragging":
                guard let exp = boolValue(expectedRaw) else {
                    errors.append("\(prefix): expected bool, got \(expectedRaw)")
                    continue
                }
                if actual.dragging != exp {
                    errors.append("\(prefix): expected \(exp), got \(actual.dragging)")
                }

            case "reducedMotion":
                guard let exp = boolValue(expectedRaw) else {
                    errors.append("\(prefix): expected bool, got \(expectedRaw)")
                    continue
                }
                if actual.reducedMotion != exp {
                    errors.append("\(prefix): expected \(exp), got \(actual.reducedMotion)")
                }

            default:
                errors.append("\(prefix): unknown expectation field '\(field)'")
            }
        }

        return errors
    }
}
