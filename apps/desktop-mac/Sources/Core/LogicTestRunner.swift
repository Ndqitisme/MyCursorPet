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

        // Regression self-check: forgetShake() prevents false shake during synthetic trajectories
        do {
            let m = CursorStateMachine()
            _ = m.step(.pointerMove(x: 100, y: 100, dtMs: 16))
            for i in 0..<10 {
                m.forgetShake()
                let targetX = (i % 2 == 0) ? 260.0 : 100.0
                let snap = m.step(.pointerMove(x: targetX, y: 100, dtMs: 40))
                if snap.state == .purr_turn || snap.state == .spin_fall {
                    failures.append("forgetShake() self-check FAILED: unexpected \(snap.state.rawValue) at step \(i)")
                    break
                }
            }
        }

        // Regression self-check: allowSleep = false caps stillness at lie_down without entering sleep
        do {
            let m = CursorStateMachine()
            m.allowSleep = false
            _ = m.step(.tick(dtMs: 3000))
            let sitSnap = m.snapshot()
            _ = m.step(.tick(dtMs: 5000))
            let lieSnap = m.snapshot()
            let stayLieSnap = m.step(.tick(dtMs: 20000))
            if sitSnap.state != .sit || lieSnap.state != .lie_down || stayLieSnap.state != .lie_down {
                failures.append("allowSleep self-check FAILED: expected sit->lie_down->lie_down, got \(sitSnap.state)->\(lieSnap.state)->\(stayLieSnap.state)")
            }
        }

        // Regression self-check: ActDirector Replace Mode gating & .pet expiry when skin lacks .pet
        do {
            let d = ActDirector(random: { 0.5 })
            let allDur: [PetAct: Double] = [.pet: 1800, .startle: 580, .pounce: 620]
            let replaceInput = ActInput(
                dtMs: 16, state: .idle, stateElapsedMs: 0, companion: false, size: 64,
                pointerX: 100, pointerY: 100, petX: 100, petY: 100, petVx: 0, petVy: 0, targetX: 100, targetY: 100
            )
            d.play(.startle)
            let startleOut = d.update(replaceInput, durations: allDur)
            d.play(.pounce)
            let pounceOut = d.update(replaceInput, durations: allDur)
            if startleOut.act != nil || startleOut.hold || pounceOut.act != nil || pounceOut.leap != nil {
                failures.append("ActDirector Replace Mode self-check FAILED: acts leaked with companion=false")
            }

            let companionInput = ActInput(
                dtMs: 16, state: .idle, stateElapsedMs: 0, companion: true, size: 64,
                pointerX: 100, pointerY: 100, petX: 100, petY: 100, petVx: 0, petVy: 0, targetX: 100, targetY: 100
            )
            d.play(.pet)
            let petStarted = d.update(companionInput, durations: allDur)
            let petAfterSwap = d.update(companionInput, durations: [:])
            if petStarted.act != .pet || petAfterSwap.act != nil {
                failures.append("ActDirector .pet skin-swap expiry self-check FAILED: started=\(String(describing: petStarted.act)), afterSwap=\(String(describing: petAfterSwap.act))")
            }
        }

        // Regression self-check: Track D — Upright scroll-roll finish-out past StateMachine's 450ms exit
        do {
            let sm = CursorStateMachine()
            var roll = VisualRollMotion()
            var snap = sm.step(.wheel(deltaY: 80, deltaX: 0, dtMs: 0))
            var out = roll.step(snapshot: snap, dtMs: 16, scrollDeltaY: 80, speedPxPerSec: 0, actActive: false)
            if !out.isRolling || !out.justEntered || !(out.entryTuckScaleY < 1.0 && out.entryTuckScaleX > 1.0) {
                failures.append("VisualRollMotion entry tuck self-check FAILED: isRolling=\(out.isRolling), tuck=(\(out.entryTuckScaleX), \(out.entryTuckScaleY))")
            }
            var landedUpright = false
            var landedTurns = 0.0
            var maxFinishVel = 0.0
            var retriggeredDuringHold = false
            var elapsed = 16.0
            while elapsed < 1600.0 {
                snap = sm.step(.tick(dtMs: 16))
                out = roll.step(snapshot: snap, dtMs: 16, scrollDeltaY: 0, speedPxPerSec: 0, actActive: false)
                if out.isFinishing {
                    maxFinishVel = max(maxFinishVel, abs(roll.velDegPerSec))
                }
                if landedUpright && out.isRolling {
                    retriggeredDuringHold = true
                    break
                }
                if out.justLandedUpright {
                    landedUpright = true
                    landedTurns = out.completedTurns
                }
                elapsed += 16.0
            }
            if !landedUpright || landedTurns < 0.60 - 1e-6 || maxFinishVel < 1100.0 || retriggeredDuringHold {
                failures.append("VisualRollMotion upright finish-out FAILED: landed=\(landedUpright), turns=\(landedTurns), maxFinishVel=\(maxFinishVel), retriggered=\(retriggeredDuringHold)")
            }

            // Verify roll continues PAST StateMachine exit to .idle when still upside-down, then lands upright
            var rollPast = VisualRollMotion()
            let smPast = CursorStateMachine()
            var snapPast = smPast.step(.wheel(deltaY: -60, deltaX: 0, dtMs: 0))
            _ = rollPast.step(snapshot: snapPast, dtMs: 16, scrollDeltaY: -60, speedPxPerSec: 0, actActive: false)
            var keptRollingInIdle = false
            var finishedPast = false
            var tPast = 16.0
            while tPast < 1600.0 {
                snapPast = smPast.step(.tick(dtMs: 16))
                let stepOut = rollPast.step(snapshot: snapPast, dtMs: 16, scrollDeltaY: 0, speedPxPerSec: 0, actActive: false)
                if snapPast.state == .idle && stepOut.isRolling && stepOut.effectiveState == .roll {
                    keptRollingInIdle = true
                }
                if stepOut.justLandedUpright {
                    finishedPast = stepOut.completedTurns >= 0.60 - 1e-6
                    break
                }
                tPast += 16.0
            }

            // Click and reducedMotion must cancel active roll immediately
            var rollCancel = VisualRollMotion()
            let smCancel = CursorStateMachine()
            let rSnap = smCancel.step(.wheel(deltaY: 120, deltaX: 0, dtMs: 0))
            _ = rollCancel.step(snapshot: rSnap, dtMs: 16, scrollDeltaY: 120, speedPxPerSec: 0, actActive: false)
            let cSnap = smCancel.step(.mouseDown(button: .left, dtMs: 16))
            let cOut = rollCancel.step(snapshot: cSnap, dtMs: 16, scrollDeltaY: 0, speedPxPerSec: 0, actActive: false)
            let rmSnap = smCancel.step(.setReducedMotion(enabled: true, dtMs: 16))
            let rmOut = rollCancel.step(snapshot: rmSnap, dtMs: 16, scrollDeltaY: 0, speedPxPerSec: 0, actActive: false)
            if !keptRollingInIdle || !finishedPast || cOut.isRolling || rmOut.isRolling {
                failures.append("VisualRollMotion past-450ms/cancel self-check FAILED: keptRollingInIdle=\(keptRollingInIdle), finishedPast=\(finishedPast), clickRolling=\(cOut.isRolling), rmRolling=\(rmOut.isRolling)")
            }
        }

        // Regression self-check: Track D — Continuous distance-coupled stride phase (no 0.6 floor, walk<->run preserved)
        do {
            var gait = ContinuousGaitMotion()
            let size = 64.0
            let pZero = gait.step(state: .walk, speedPxPerSec: 0.0, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            if abs(pZero) > 1e-9 {
                failures.append("ContinuousGaitMotion zero-speed floor check FAILED: expected 0.0, got \(pZero)")
            }
            // 1.40 * 64 = 89.6 px/s -> 1.0 cyc/s -> 250ms advances phase by 0.25
            let pWalk = gait.step(state: .walk, speedPxPerSec: 1.40 * size, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            let pWalk2 = gait.step(state: .walk, speedPxPerSec: 1.40 * size, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            let pWalk3 = gait.step(state: .walk, speedPxPerSec: 1.40 * size, displaySizePx: size, dtMs: 50.0, reducedMotion: false)
            // Switch walk -> run: phase must continue smoothly from 0.25 (NO reset!)
            // 2.55 * 64 * 2.0 = 326.4 px/s -> 2.0 cyc/s -> 100ms advances phase by 0.20 -> 0.45
            let pRun = gait.step(state: .run, speedPxPerSec: 2.55 * size * 2.0, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            // Switch run -> walk at speed 0: phase must hold at 0.45
            let pBackWalk = gait.step(state: .walk, speedPxPerSec: 0.0, displaySizePx: size, dtMs: 50.0, reducedMotion: false)
            // Clamp checks: walk max 3.5 cyc/s, run min 1.5 cyc/s, run max 4.6 cyc/s
            var gaitClamp = ContinuousGaitMotion()
            let pWalkMax = gaitClamp.step(state: .walk, speedPxPerSec: 10000.0, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            gaitClamp.reset()
            let pRunMin = gaitClamp.step(state: .run, speedPxPerSec: 0.0, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            gaitClamp.reset()
            let pRunMax = gaitClamp.step(state: .run, speedPxPerSec: 20000.0, displaySizePx: size, dtMs: 100.0, reducedMotion: false)
            let pRm = gait.step(state: .walk, speedPxPerSec: 200.0, displaySizePx: size, dtMs: 50.0, reducedMotion: true)
            if abs(pWalk - 0.10) > 1e-6 || abs(pWalk2 - 0.20) > 1e-6 || abs(pWalk3 - 0.25) > 1e-6 ||
                abs(pRun - 0.45) > 1e-6 || abs(pBackWalk - 0.45) > 1e-6 ||
                abs(pWalkMax - 0.35) > 1e-6 || abs(pRunMin - 0.15) > 1e-6 || abs(pRunMax - 0.46) > 1e-6 ||
                abs(pRm) > 1e-9 {
                failures.append("ContinuousGaitMotion self-check FAILED: pWalk3=\(pWalk3), pRun=\(pRun), pBackWalk=\(pBackWalk), clamps=(\(pWalkMax), \(pRunMin), \(pRunMax)), rm=\(pRm)")
            }
        }

        // Regression self-check: Track D — Pointer-targeted LMB/RMB & MMB parabolic leap-pounce
        do {
            let size = 64.0
            // Mirror check: dx <= 4 -> flipX=false; dx > 4 -> flipX=true
            if PointerClickMotion.shouldMirrorClick(gapX: -30.0) ||
                PointerClickMotion.shouldMirrorClick(gapX: 4.0) ||
                !PointerClickMotion.shouldMirrorClick(gapX: 4.1) {
                failures.append("PointerClickMotion mirror threshold (dx > 4) self-check FAILED")
            }

            // LMB/RMB exact vector & 0.45*size clamp at contact t=0.40 (140ms)
            let lmbDirect = PointerClickMotion.evaluate(
                state: .left_paw, elapsedMs: 140.0, gapX: -20.0, gapY: -10.0, displaySizePx: size, reducedMotion: false
            )
            let lmbClamped = PointerClickMotion.evaluate(
                state: .right_paw, elapsedMs: 140.0, gapX: 100.0, gapY: 0.0, displaySizePx: size, reducedMotion: false
            )
            let maxLmb = 0.45 * size
            if abs(lmbDirect.offsetX - (-20.0)) > 1e-6 || abs(lmbDirect.offsetY - (-10.0)) > 1e-6 ||
                lmbDirect.flipX || !lmbDirect.impactActive ||
                abs(lmbClamped.offsetX - maxLmb) > 1e-6 || !lmbClamped.flipX {
                failures.append("PointerClickMotion LMB/RMB targeting self-check FAILED: direct=\(lmbDirect), clamped=\(lmbClamped)")
            }

            // MMB (both_paws, 550ms): coil (0..14%) -> parabolic leap (14..40%, apex 0.24*size) -> slam touchdown (t=0.40) -> mini hop return (56..100%, apex 0.09*size)
            let mmbCoil = PointerClickMotion.evaluate(
                state: .both_paws, elapsedMs: 0.07 * 550.0, gapX: -48.0, gapY: -16.0, displaySizePx: size, reducedMotion: false
            )
            let mmbApex = PointerClickMotion.evaluate(
                state: .both_paws, elapsedMs: 0.27 * 550.0, gapX: -48.0, gapY: -16.0, displaySizePx: size, reducedMotion: false
            )
            let mmbTouchdown = PointerClickMotion.evaluate(
                state: .both_paws, elapsedMs: 0.40 * 550.0, gapX: -48.0, gapY: -16.0, displaySizePx: size, reducedMotion: false
            )
            let mmbReturnHop = PointerClickMotion.evaluate(
                state: .both_paws, elapsedMs: 0.78 * 550.0, gapX: -48.0, gapY: -16.0, displaySizePx: size, reducedMotion: false
            )
            let mmbClamped = PointerClickMotion.evaluate(
                state: .both_paws, elapsedMs: 0.40 * 550.0, gapX: -200.0, gapY: 0.0, displaySizePx: size, reducedMotion: false
            )
            let mmbReduced = PointerClickMotion.evaluate(
                state: .both_paws, elapsedMs: 0.27 * 550.0, gapX: -48.0, gapY: -16.0, displaySizePx: size, reducedMotion: true
            )
            let expectedApexLift = 0.24 * size
            let expectedReturnLift = 0.09 * size
            let expectedMaxLeap = 0.95 * size
            if !(mmbCoil.offsetX > 0.0 && mmbCoil.coilScaleY < 1.0 && mmbCoil.coilScaleX > 1.0 && abs(mmbCoil.lift) < 1e-9) ||
                !(abs(mmbApex.lift - expectedApexLift) < 1e-5 && mmbApex.isAirborne) ||
                !(abs(mmbTouchdown.offsetX - (-48.0)) < 1e-5 && abs(mmbTouchdown.offsetY - (-16.0)) < 1e-5 && abs(mmbTouchdown.lift) < 1e-5 && mmbTouchdown.impactActive) ||
                !(abs(mmbReturnHop.lift - expectedReturnLift) < 1e-5 && mmbReturnHop.isAirborne) ||
                !(abs(abs(mmbClamped.offsetX) - expectedMaxLeap) < 1e-5) ||
                !(abs(mmbReduced.offsetX) < 1e-9 && abs(mmbReduced.lift) < 1e-9 && abs(mmbReduced.coilScaleY - 1.0) < 1e-9) {
                failures.append("PointerClickMotion MMB parabolic arc self-check FAILED: coil=\(mmbCoil), apex=\(mmbApex), touchdown=\(mmbTouchdown), return=\(mmbReturnHop), clamped=\(mmbClamped), rm=\(mmbReduced)")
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
        print("  • Track D Motion:      OK")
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

// MARK: - Track D Visual Motion Math (Shared Pure Sendable Core for Renderer, App & LogicTestRunner)

@inline(__always)
private func clampDouble(_ value: Double, _ lo: Double, _ hi: Double) -> Double {
    min(hi, max(lo, value))
}

@inline(__always)
private func smoothstepDouble(_ edge0: Double, _ edge1: Double, _ x: Double) -> Double {
    guard edge1 > edge0 else { return x >= edge1 ? 1.0 : 0.0 }
    let t = clampDouble((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)
}

@inline(__always)
private func wrapUnitPhase(_ phase: Double) -> Double {
    var wrapped = phase.truncatingRemainder(dividingBy: 1.0)
    if wrapped < 0 { wrapped += 1.0 }
    if wrapped >= 1.0 { wrapped = 0.0 }
    return wrapped
}

/// Output snapshot produced each frame by `VisualRollMotion`.
public struct VisualRollOutput: Equatable, Sendable {
    public let isRolling: Bool
    public let isFinishing: Bool
    public let effectiveState: PetState
    public let angleDeg: Double
    public let rollElapsedMs: Double
    public let entryTuckScaleX: Double
    public let entryTuckScaleY: Double
    public let justEntered: Bool
    public let justLandedUpright: Bool
    public let completedTurns: Double

    public init(
        isRolling: Bool,
        isFinishing: Bool,
        effectiveState: PetState,
        angleDeg: Double,
        rollElapsedMs: Double,
        entryTuckScaleX: Double,
        entryTuckScaleY: Double,
        justEntered: Bool,
        justLandedUpright: Bool,
        completedTurns: Double
    ) {
        self.isRolling = isRolling
        self.isFinishing = isFinishing
        self.effectiveState = effectiveState
        self.angleDeg = angleDeg
        self.rollElapsedMs = rollElapsedMs
        self.entryTuckScaleX = entryTuckScaleX
        self.entryTuckScaleY = entryTuckScaleY
        self.justEntered = justEntered
        self.justLandedUpright = justLandedUpright
        self.completedTurns = completedTurns
    }
}

/// Velocity-driven elastic scroll-roll controller with guaranteed upright finish-out (`324°`, `>= 0.6` turns).
/// Operates strictly in the visual layer without altering `CursorStateMachine`'s 450ms hold contract.
public struct VisualRollMotion: Equatable, Sendable {
    public static let minActiveDegPerSec: Double = 414.0     // 1.15 rev/s
    public static let maxActiveDegPerSec: Double = 1080.0    // 3.00 rev/s
    public static let finishMinDegPerSec: Double = 1188.0    // 3.30 rev/s
    public static let quietThresholdMs: Double = 160.0
    public static let entryTuckDurationMs: Double = 110.0
    public static let velocityTauSec: Double = 0.07
    public static let rateTauSec: Double = 0.14
    public static let uprightPhase: Double = 0.90            // 324 deg
    public static let minFinishTurns: Double = 0.60
    public static let cancelMoveSpeedPxPerSec: Double = 180.0

    public private(set) var isActive: Bool = false
    public private(set) var isFinishing: Bool = false
    public private(set) var angleDeg: Double = 0.0
    public private(set) var velDegPerSec: Double = 0.0
    public private(set) var totalTurns: Double = 0.0

    private var direction: Double = 1.0
    private var scrollRatePxPerSec: Double = 0.0
    private var activeRemainingMs: Double = 0.0
    private var entryElapsedMs: Double = 0.0
    private var rollElapsedMs: Double = 0.0
    private var lastSnapshotRollDeg: Double = 0.0
    private var lastSnapshotRollElapsedMs: Double = 0.0
    private var completedRollHold: Bool = false

    public init() {}

    public mutating func reset() {
        isActive = false
        isFinishing = false
        angleDeg = 0.0
        velDegPerSec = 0.0
        totalTurns = 0.0
        direction = 1.0
        scrollRatePxPerSec = 0.0
        activeRemainingMs = 0.0
        entryElapsedMs = 0.0
        rollElapsedMs = 0.0
        lastSnapshotRollDeg = 0.0
        lastSnapshotRollElapsedMs = 0.0
        completedRollHold = false
    }

    public mutating func step(
        snapshot: StateSnapshot,
        dtMs rawDtMs: Double,
        scrollDeltaY: Double = 0.0,
        speedPxPerSec: Double = 0.0,
        actActive: Bool = false
    ) -> VisualRollOutput {
        let dtMs = clampDouble(rawDtMs, 0.0, 100.0)
        let dtSec = dtMs / 1000.0

        // Disabled under reducedMotion or interrupted by acts / higher-priority non-idle states / fast motion
        if snapshot.reducedMotion || actActive ||
            (snapshot.state != .roll && snapshot.state != .idle) ||
            (snapshot.state == .idle && speedPxPerSec > Self.cancelMoveSpeedPxPerSec) {
            reset()
            lastSnapshotRollDeg = snapshot.rollAngleDeg
            lastSnapshotRollElapsedMs = snapshot.stateElapsedMs
            return VisualRollOutput(
                isRolling: false,
                isFinishing: false,
                effectiveState: snapshot.state,
                angleDeg: snapshot.rollAngleDeg,
                rollElapsedMs: 0.0,
                entryTuckScaleX: 1.0,
                entryTuckScaleY: 1.0,
                justEntered: false,
                justLandedUpright: false,
                completedTurns: 0.0
            )
        }

        if snapshot.state != .roll {
            completedRollHold = false
        }

        // Detect new wheel impulse from raw scrollDeltaY, unwrapped StateMachine angle, or stateElapsedMs reset
        var turnedDeg = (snapshot.rollAngleDeg - lastSnapshotRollDeg).truncatingRemainder(dividingBy: 360.0)
        if turnedDeg < 0 { turnedDeg += 360.0 }
        if snapshot.rollDirection < 0 && turnedDeg > 0 { turnedDeg -= 360.0 }

        let smResetRoll = snapshot.state == .roll && snapshot.stateElapsedMs < lastSnapshotRollElapsedMs
        let hasWheelInput = snapshot.state == .roll && (
            abs(scrollDeltaY) > 0.01 ||
            (snapshot.rollDirection != 0 && abs(turnedDeg) > 0.01) ||
            smResetRoll
        )
        let isForcedRoll = snapshot.state == .roll && snapshot.rollDirection == 0

        lastSnapshotRollDeg = snapshot.rollAngleDeg
        lastSnapshotRollElapsedMs = snapshot.stateElapsedMs

        if hasWheelInput {
            completedRollHold = false
        }

        var justEntered = false
        if !isActive {
            guard snapshot.state == .roll && !completedRollHold else {
                let effective: PetState = (snapshot.state == .roll && completedRollHold) ? .idle : snapshot.state
                return VisualRollOutput(
                    isRolling: false,
                    isFinishing: false,
                    effectiveState: effective,
                    angleDeg: effective == .idle ? 0.0 : snapshot.rollAngleDeg,
                    rollElapsedMs: 0.0,
                    entryTuckScaleX: 1.0,
                    entryTuckScaleY: 1.0,
                    justEntered: false,
                    justLandedUpright: false,
                    completedTurns: 0.0
                )
            }
            isActive = true
            isFinishing = false
            justEntered = true
            angleDeg = 0.0
            velDegPerSec = 0.0
            totalTurns = 0.0
            entryElapsedMs = 0.0
            rollElapsedMs = 0.0
            scrollRatePxPerSec = 0.0
            activeRemainingMs = Self.quietThresholdMs
            if snapshot.rollDirection != 0 {
                direction = Double(snapshot.rollDirection)
            } else if abs(scrollDeltaY) > 0.01 {
                direction = scrollDeltaY > 0 ? 1.0 : -1.0
            } else {
                direction = 1.0
            }
        }

        // Update scroll rate estimator & 160ms quiet countdown
        if hasWheelInput {
            if snapshot.rollDirection != 0 {
                direction = Double(snapshot.rollDirection)
            } else if abs(scrollDeltaY) > 0.01 {
                direction = scrollDeltaY > 0 ? 1.0 : -1.0
            }
            let effectiveDeltaPx: Double
            if abs(scrollDeltaY) > 0.01 {
                effectiveDeltaPx = abs(scrollDeltaY)
            } else if abs(turnedDeg) > 0.01 {
                effectiveDeltaPx = abs(turnedDeg) / StateMachineConstants.rollDegPerWheelUnit
            } else {
                effectiveDeltaPx = 60.0
            }
            let rateDt = max(0.016, dtSec > 0 ? dtSec : 0.016)
            let instantRate = effectiveDeltaPx / rateDt
            let alphaRate = 1.0 - exp(-rateDt / Self.rateTauSec)
            scrollRatePxPerSec += (instantRate - scrollRatePxPerSec) * alphaRate
            activeRemainingMs = Self.quietThresholdMs
            isFinishing = false
        } else if isForcedRoll {
            direction = 1.0
            scrollRatePxPerSec = 1000.0
            activeRemainingMs = Self.quietThresholdMs
            isFinishing = false
        } else {
            if dtSec > 0 {
                scrollRatePxPerSec *= exp(-dtSec / Self.rateTauSec)
            }
            activeRemainingMs = max(0.0, activeRemainingMs - dtMs)
        }

        // Compute target angular velocity (active 414..1080 deg/s vs finishing >= 1188 deg/s)
        let targetVelDegPerSec: Double
        if activeRemainingMs > 0.0 {
            isFinishing = false
            let factor = smoothstepDouble(250.0, 4500.0, scrollRatePxPerSec)
            let targetMag = Self.minActiveDegPerSec + (Self.maxActiveDegPerSec - Self.minActiveDegPerSec) * factor
            targetVelDegPerSec = direction * targetMag
        } else {
            isFinishing = true
            let signDir: Double = abs(velDegPerSec) > 1.0
                ? (velDegPerSec >= 0.0 ? 1.0 : -1.0)
                : (direction >= 0.0 ? 1.0 : -1.0)
            let targetMag = max(abs(velDegPerSec), Self.finishMinDegPerSec)
            targetVelDegPerSec = signDir * targetMag
        }

        if dtSec > 0 {
            let alphaV = 1.0 - exp(-dtSec / Self.velocityTauSec)
            velDegPerSec += (targetVelDegPerSec - velDegPerSec) * alphaV
        }

        // Integrate phase & check guaranteed upright crossing (324 deg = 0.90 rev after >= 0.60 turns)
        let prevPhase = angleDeg / 360.0
        let dDeg = velDegPerSec * dtSec
        angleDeg += dDeg
        totalTurns += abs(dDeg) / 360.0
        entryElapsedMs += dtMs
        rollElapsedMs += dtMs
        let curPhase = angleDeg / 360.0

        let crossedUpright = isFinishing &&
            totalTurns >= Self.minFinishTurns &&
            floor(prevPhase - Self.uprightPhase) != floor(curPhase - Self.uprightPhase)

        if crossedUpright {
            let turns = totalTurns
            let exitElapsed = rollElapsedMs
            isActive = false
            isFinishing = false
            velDegPerSec = 0.0
            scrollRatePxPerSec = 0.0
            activeRemainingMs = 0.0
            angleDeg = Self.uprightPhase * 360.0
            completedRollHold = (snapshot.state == .roll)
            return VisualRollOutput(
                isRolling: false,
                isFinishing: false,
                effectiveState: .idle,
                angleDeg: Self.uprightPhase * 360.0,
                rollElapsedMs: exitElapsed,
                entryTuckScaleX: 1.0,
                entryTuckScaleY: 1.0,
                justEntered: false,
                justLandedUpright: true,
                completedTurns: turns
            )
        }

        // Entry tuck squash over first 110ms (scaleX: 1 -> 1.12 -> 1, scaleY: 1 -> 0.86 -> 1)
        let tuckScaleX: Double
        let tuckScaleY: Double
        if entryElapsedMs < Self.entryTuckDurationMs {
            let u = clampDouble(entryElapsedMs / Self.entryTuckDurationMs, 0.0, 1.0)
            let wave = sin(Double.pi * u)
            tuckScaleX = 1.0 + 0.12 * wave
            tuckScaleY = 1.0 - 0.14 * wave
        } else {
            tuckScaleX = 1.0
            tuckScaleY = 1.0
        }

        return VisualRollOutput(
            isRolling: true,
            isFinishing: isFinishing,
            effectiveState: .roll,
            angleDeg: angleDeg,
            rollElapsedMs: rollElapsedMs,
            entryTuckScaleX: tuckScaleX,
            entryTuckScaleY: tuckScaleY,
            justEntered: justEntered,
            justLandedUpright: false,
            completedTurns: totalTurns
        )
    }
}

/// Distance-coupled continuous stride phase (`gaitPhase ∈ [0, 1)`) without the old `0.6` treadmill floor.
/// Preserves stride phase seamlessly across `walk <-> run` and settles gently onto a grounded stance on stop.
public struct ContinuousGaitMotion: Equatable, Sendable {
    public static let walkStrideFactor: Double = 1.40
    public static let runStrideFactor: Double = 2.55
    public static let walkMaxCycPerSec: Double = 3.5
    public static let runMinCycPerSec: Double = 1.5
    public static let runMaxCycPerSec: Double = 4.6

    public private(set) var phase: Double = 0.0
    private var wasGait: Bool = false

    public init() {}

    public static func isGaitState(_ state: PetState) -> Bool {
        state == .walk || state == .run || state == .drag_toy
    }

    public mutating func reset() {
        phase = 0.0
        wasGait = false
    }

    @discardableResult
    public mutating func step(
        state: PetState,
        speedPxPerSec: Double,
        displaySizePx: Double,
        dtMs rawDtMs: Double,
        reducedMotion: Bool
    ) -> Double {
        if reducedMotion {
            reset()
            return 0.0
        }

        let dtMs = clampDouble(rawDtMs, 0.0, 100.0)
        let dtSec = dtMs / 1000.0
        let safeSize = max(24.0, displaySizePx)
        let safeSpeed = max(0.0, speedPxPerSec)

        switch state {
        case .walk, .drag_toy:
            let stridePx = Self.walkStrideFactor * safeSize
            let cycPerSec = clampDouble(safeSpeed / stridePx, 0.0, Self.walkMaxCycPerSec)
            phase = wrapUnitPhase(phase + cycPerSec * dtSec)
            wasGait = true
            return phase

        case .run:
            let stridePx = Self.runStrideFactor * safeSize
            let cycPerSec = clampDouble(safeSpeed / stridePx, Self.runMinCycPerSec, Self.runMaxCycPerSec)
            phase = wrapUnitPhase(phase + cycPerSec * dtSec)
            wasGait = true
            return phase

        case .idle:
            if wasGait && dtMs > 0 {
                // Coast gently toward nearest grounded stance frame (0.0 or 0.5) during the 70ms idle crossfade
                let target: Double
                if phase < 0.25 {
                    target = 0.0
                } else if phase < 0.75 {
                    target = 0.5
                } else {
                    target = 1.0
                }
                let delta = target - phase
                let alpha = 1.0 - exp(-dtMs / 35.0)
                phase = wrapUnitPhase(phase + delta * alpha)
                if abs(delta) < 0.005 {
                    phase = (target == 0.5) ? 0.5 : 0.0
                    wasGait = false
                }
            }
            return phase

        default:
            wasGait = false
            phase = 0.0
            return 0.0
        }
    }
}

/// Evaluated ground offset, parabolic airborne lift, anticipation coil scale, mirroring, and impact timing for clicks.
public struct PointerClickSample: Equatable, Sendable {
    public let offsetX: Double
    public let offsetY: Double
    public let lift: Double
    public let coilScaleX: Double
    public let coilScaleY: Double
    public let flipX: Bool
    public let isAirborne: Bool
    public let impactActive: Bool
    public let impactProgress: Double

    public init(
        offsetX: Double = 0.0,
        offsetY: Double = 0.0,
        lift: Double = 0.0,
        coilScaleX: Double = 1.0,
        coilScaleY: Double = 1.0,
        flipX: Bool = false,
        isAirborne: Bool = false,
        impactActive: Bool = false,
        impactProgress: Double = 0.0
    ) {
        self.offsetX = offsetX
        self.offsetY = offsetY
        self.lift = lift
        self.coilScaleX = coilScaleX
        self.coilScaleY = coilScaleY
        self.flipX = flipX
        self.isAirborne = isAirborne
        self.impactActive = impactActive
        self.impactProgress = impactProgress
    }
}

/// Pure pointer-targeted LMB/RMB lunge (`<= 0.45*size`) and parabolic MMB leap-pounce (`550ms`, `<= 0.95*size`).
public enum PointerClickMotion {
    public static let mirrorThresholdPx: Double = 4.0
    public static let pawMaxLungeFactor: Double = 0.45
    public static let mmbMaxLeapFactor: Double = 0.95
    public static let mmbLeapLiftFactor: Double = 0.24
    public static let mmbReturnLiftFactor: Double = 0.09
    public static let pawContactT: Double = 0.38
    public static let mmbTouchdownT: Double = 0.40
    public static let pawContactMs: Double = StateMachineConstants.durationLeftPawMs * pawContactT
    public static let mmbTouchdownMs: Double = StateMachineConstants.durationBothPawsMs * mmbTouchdownT
    public static let pawImpactDurationMs: Double = 217.0
    public static let mmbImpactDurationMs: Double = 260.0

    public static func isClickState(_ state: PetState) -> Bool {
        state == .left_paw || state == .right_paw || state == .both_paws
    }

    public static func shouldMirrorClick(gapX: Double) -> Bool {
        gapX > mirrorThresholdPx
    }

    public static func evaluate(
        state: PetState,
        elapsedMs: Double,
        gapX: Double,
        gapY: Double,
        displaySizePx: Double,
        reducedMotion: Bool,
        flipXOverride: Bool? = nil
    ) -> PointerClickSample {
        guard isClickState(state) else {
            return PointerClickSample()
        }

        let mirror = flipXOverride ?? shouldMirrorClick(gapX: gapX)
        let safeSize = max(24.0, displaySizePx)
        let dist = hypot(gapX, gapY)

        if state == .both_paws {
            let durationMs = StateMachineConstants.durationBothPawsMs
            let t = clampDouble(elapsedMs / durationMs, 0.0, 1.0)
            let impactElapsed = elapsedMs - mmbTouchdownMs
            let impactActive = impactElapsed >= 0.0 && impactElapsed <= mmbImpactDurationMs
            let impactProgress = impactActive ? clampDouble(impactElapsed / mmbImpactDurationMs, 0.0, 1.0) : 0.0

            if reducedMotion {
                return PointerClickSample(
                    flipX: mirror,
                    impactActive: impactActive,
                    impactProgress: impactActive ? 0.35 : 0.0
                )
            }

            let maxLeap = mmbMaxLeapFactor * safeSize
            let vecScale = dist > 1e-6 ? min(dist, maxLeap) / dist : 0.0
            let leapX = gapX * vecScale
            let leapY = gapY * vecScale

            if t < 0.14 {
                // 0..14%: anticipation coil back & compress (scaleX -> 1.12, scaleY -> 0.88)
                let u = t / 0.14
                let wave = sin(u * Double.pi * 0.5)
                return PointerClickSample(
                    offsetX: -0.14 * leapX * wave,
                    offsetY: -0.14 * leapY * wave,
                    lift: 0.0,
                    coilScaleX: 1.0 + 0.12 * wave,
                    coilScaleY: 1.0 - 0.12 * wave,
                    flipX: mirror,
                    isAirborne: false,
                    impactActive: false,
                    impactProgress: 0.0
                )
            } else if t < 0.40 {
                // 14..40%: parabolic leap onto exact (pointerX, pointerY) with easeOutQuad horizontal advance
                let u = (t - 0.14) / 0.26
                let easeOut = 1.0 - (1.0 - u) * (1.0 - u)
                let horiz = -0.14 + 1.14 * easeOut
                let lift = mmbLeapLiftFactor * safeSize * sin(Double.pi * u)
                let coilDecay = (1.0 - u) * (1.0 - u)
                return PointerClickSample(
                    offsetX: leapX * horiz,
                    offsetY: leapY * horiz,
                    lift: lift,
                    coilScaleX: 1.0 + 0.12 * coilDecay,
                    coilScaleY: 1.0 - 0.12 * coilDecay,
                    flipX: mirror,
                    isAirborne: lift > 0.5,
                    impactActive: false,
                    impactProgress: 0.0
                )
            } else if t <= 0.56 {
                // 40..56%: double-paw slam touchdown & contact hold at exact (pointerX, pointerY)
                return PointerClickSample(
                    offsetX: leapX,
                    offsetY: leapY,
                    lift: 0.0,
                    coilScaleX: 1.0,
                    coilScaleY: 1.0,
                    flipX: mirror,
                    isAirborne: false,
                    impactActive: impactActive,
                    impactProgress: impactProgress
                )
            } else {
                // 56..100%: mini spring hop back to resting offset
                let v = (t - 0.56) / 0.44
                let back = (1.0 - v) * (1.0 - v)
                let lift = mmbReturnLiftFactor * safeSize * sin(Double.pi * v)
                return PointerClickSample(
                    offsetX: leapX * back,
                    offsetY: leapY * back,
                    lift: lift,
                    coilScaleX: 1.0,
                    coilScaleY: 1.0,
                    flipX: mirror,
                    isAirborne: lift > 0.5,
                    impactActive: impactActive,
                    impactProgress: impactProgress
                )
            }
        } else {
            // LMB / RMB (350ms): direct vector lunge along (pointerX - petX, pointerY - petY) (<= 0.45*size)
            let durationMs = state == .right_paw
                ? StateMachineConstants.durationRightPawMs
                : StateMachineConstants.durationLeftPawMs
            let t = clampDouble(elapsedMs / durationMs, 0.0, 1.0)
            let impactElapsed = elapsedMs - pawContactMs
            let impactActive = impactElapsed >= 0.0 && impactElapsed <= pawImpactDurationMs
            let impactProgress = impactActive ? clampDouble(impactElapsed / pawImpactDurationMs, 0.0, 1.0) : 0.0

            if reducedMotion {
                return PointerClickSample(
                    flipX: mirror,
                    impactActive: impactActive,
                    impactProgress: impactActive ? 0.35 : 0.0
                )
            }

            let maxLunge = pawMaxLungeFactor * safeSize
            let vecScale = dist > 1e-6 ? min(dist, maxLunge) / dist : 0.0
            let lungeX = gapX * vecScale
            let lungeY = gapY * vecScale

            let env: Double
            if t < 0.18 {
                let u = t / 0.18
                env = -0.12 * sin(u * Double.pi * 0.5)
            } else if t < 0.38 {
                let u = (t - 0.18) / 0.20
                let s = u * u * (3.0 - 2.0 * u)
                env = -0.12 + 1.12 * s
            } else if t <= 0.48 {
                env = 1.0
            } else {
                let u = (t - 0.48) / 0.52
                env = (1.0 - u) * (1.0 - u)
            }

            return PointerClickSample(
                offsetX: lungeX * env,
                offsetY: lungeY * env,
                lift: 0.0,
                coilScaleX: 1.0,
                coilScaleY: 1.0,
                flipX: mirror,
                isAirborne: false,
                impactActive: impactActive,
                impactProgress: impactProgress
            )
        }
    }
}
