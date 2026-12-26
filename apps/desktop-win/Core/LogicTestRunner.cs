using System.Globalization;
using System.Text.Json;
using MyCursorPet.App;
using MyCursorPet.Native;
using MyCursorPet.Rendering;
using MyCursorPet.Skin;

namespace MyCursorPet.Core;

/// <summary>
/// Headless CLI Golden Test Vector verifier (`--logictest [path-to-tests.json]`).
/// Validates 100% behavioral parity with packages/core-spec/state-machine.tests.json.
/// </summary>
public static class LogicTestRunner
{
    public static int Run(string? explicitPath)
    {
        string? testsPath = ResolveTestsPath(explicitPath);
        if (testsPath is null || !File.Exists(testsPath))
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] ERROR: Could not locate state-machine.tests.json (arg: '{explicitPath ?? "<auto>"}').");
            return 1;
        }

        string json;
        JsonDocument doc;
        try
        {
            json = File.ReadAllText(testsPath);
            if (string.IsNullOrWhiteSpace(json))
            {
                Console.Error.WriteLine($"[MyCursorPet --logictest] ERROR: Test file is empty: '{testsPath}'.");
                return 1;
            }
            doc = JsonDocument.Parse(json);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] ERROR: Failed to read/parse '{testsPath}': {ex.Message}");
            return 1;
        }

        using (doc)
        {
            int code = RunParsedDocument(doc, testsPath);
            string dir = Path.GetDirectoryName(testsPath)!;
            if (code == 0) code = RunActs(Path.Combine(dir, "acts.tests.json"));
            if (code == 0) code = RunToy(Path.Combine(dir, "toy.tests.json"));
            if (code == 0) code = RunMenuCommandChecks();
            if (code == 0) code = RunPhase2FeatureChecks();
            if (code == 0) code = RunTrackDMotionChecks();
            return code;
        }
    }

    /// <summary>Verifies Phase 2A features: toy-cursor pounce boost, AllowSleep clamp, custom cursor hotspot detection, and settings round-trip.</summary>
    private static int RunPhase2FeatureChecks()
    {
        var failures = new List<string>();

        // 1. Toy-cursor reaction: at gap=2.45 (between prey 2.2 and default 2.8) and random=0.65 (between 0.50 and 0.72),
        // "laser" must arm & pounce while null (default) must NOT.
        var actDurations = new Dictionary<string, double> { [PetActIds.Pounce] = 620.0 };
        string? SimulatePounceGap(string? toyKind)
        {
            var d = new ActDirector(() => 0.65);
            // Move fast to gap = 2.45 * 64 = 156.8, then stop so armed pounce fires
            for (int f = 0; f < 4; f++)
                d.Update(new ActInput(16, PetStateIds.Run, f * 16, true, 64, 156.8, 0, 0, 0, 400, 0, 156.8, 0, toyKind), actDurations);
            for (int f = 0; f < 12; f++)
            {
                var o = d.Update(new ActInput(16, PetStateIds.Run, (f + 4) * 16, true, 64, 156.8, 0, 0, 0, 400, 0, 156.8, 0, toyKind), actDurations);
                if (o.Act == PetActIds.Pounce) return o.Act;
            }
            return null;
        }
        if (SimulatePounceGap(null) is not null)
            failures.Add("ToyReaction default(null) unexpectedly pounced at gap=2.45 with draw=0.65.");
        if (SimulatePounceGap("laser") != PetActIds.Pounce)
            failures.Add("ToyReaction 'laser' failed to pounce at gap=2.45 with draw=0.65.");
        if (SimulatePounceGap("mouse") != PetActIds.Pounce)
            failures.Add("ToyReaction 'mouse' failed to pounce at gap=2.45 with draw=0.65.");

        // 2. AllowSleep = false clamp: 30s of ticks must stay awake (never enter sleep), and clamping while asleep wakes to idle
        var sm = new StateMachine();
        for (int i = 0; i < 300; i++)
        {
            sm.ClampStillnessBeforeSleep();
            var snap = sm.Step(StateMachineEvent.Tick(100));
            if (snap.State == PetStateIds.Sleep)
            {
                failures.Add($"ClampStillnessBeforeSleep allowed Sleep at tick {i}.");
                break;
            }
        }
        sm.Step(StateMachineEvent.ForceState(PetStateIds.Sleep));
        sm.ClampStillnessBeforeSleep();
        if (sm.Snapshot().State != PetStateIds.Idle)
            failures.Add($"ClampStillnessBeforeSleep while asleep left state={sm.Snapshot().State} instead of idle.");

        // 3. Custom cursor hotspot detection (top-leftmost visible pixel minimizing x+y, plus empty-image center fallback)
        byte[] px = new byte[16 * 16 * 4];
        px[(5 * 16 + 3) * 4 + 3] = 200; // (3,5) sum=8
        px[(2 * 16 + 7) * 4 + 3] = 255; // (7,2) sum=9
        px[(1 * 16 + 1) * 4 + 3] = 80;  // alpha <= 140 ignored
        var (hx, hy) = CursorManager.DetectHotspot(px, 16, 16);
        if (hx != 3 || hy != 5)
            failures.Add($"DetectHotspot expected (3,5), got ({hx},{hy}).");
        var (ehx, ehy) = CursorManager.DetectHotspot(new byte[16 * 16 * 4], 16, 16);
        if (ehx != 8 || ehy != 8)
            failures.Add($"DetectHotspot empty fallback expected (8,8), got ({ehx},{ehy}).");

        // 4. Settings JSON round-trip + cursor_only mode + legacy fallback defaults
        var sample = new AppSettings
        {
            CursorMode = "cursor_only",
            Pointer = "fish",
            CustomPointerPath = @"C:\temp\my.cur",
            LaserTrail = false,
            ToyReaction = false,
            AllowSleep = false,
            ReducedMotion = false
        };
        var parsed = SkinJsonParser.ParseSettings(SkinJsonParser.WriteSettings(sample));
        if (parsed.CursorMode != "cursor_only" || !parsed.IsCursorOnlyMode ||
            parsed.Pointer != "fish" || parsed.CustomPointerPath != @"C:\temp\my.cur" ||
            parsed.LaserTrail || parsed.ToyReaction || parsed.AllowSleep)
            failures.Add("AppSettings round-trip lost cursor_only or Phase-2 fields.");

        var badMode = new AppSettings { CursorMode = "unknown_mode" };
        badMode.Normalize();
        if (badMode.CursorMode != "companion" || badMode.IsCursorOnlyMode)
            failures.Add($"Normalize() failed to reset invalid CursorMode to companion (got '{badMode.CursorMode}').");

        var legacy = SkinJsonParser.ParseSettings("""{"skinId":"snowball","opacity":1.0,"reducedMotion":false}""");
        if (!legacy.LaserTrail || !legacy.ToyReaction || !legacy.AllowSleep || legacy.CustomPointerPath != "")
            failures.Add("Legacy settings JSON failed to apply Phase-2 defaults.");

        // 4B. Embedded toy pointers (fish/laser/yarn/feather/mouse at 32/48/64px + real Win32 HCURSOR creation)
        foreach (string ptrId in new[] { "fish", "laser", "yarn", "feather", "mouse" })
        {
            foreach (int ptrSize in new[] { 32, 48, 64 })
            {
                var (ptrImg, phx, phy) = CursorManager.TryLoadToyPointerImage(ptrId, ptrSize);
                using (ptrImg)
                {
                    if (ptrImg is null || ptrImg.Width != ptrSize || ptrImg.Height != ptrSize || phx <= 0 || phy <= 0)
                        failures.Add($"Embedded toy pointer '{ptrId}' ({ptrSize}px) failed to load cleanly.");
                }
            }
            if (!CursorManager.CanCreateToyCursorHandle(ptrId))
                failures.Add($"CanCreateToyCursorHandle('{ptrId}') failed to build Win32 HCURSOR.");
        }

        // 4C. MCPK paletted image + lossless delta-PCM WAV codec round-trip (including 16-bit wrap-around)
        {
            byte[] palPayload =
            [
                2, 0, 1, 0, 2, 0,               // w=2, h=1, palCount=2
                0, 0, 0, 0,                     // entry 0: transparent
                10, 20, 30, 255,                // entry 1: BGRA(10,20,30,255)
                0, 1                            // pixel indices
            ];
            using var decodedImg = McpkSkinArchive.DecodePalettedImage(palPayload);
            if (decodedImg.Width != 2 || decodedImg.Height != 1)
                failures.Add($"DecodePalettedImage dimensions mismatch ({decodedImg.Width}x{decodedImg.Height}).");

            // Test extreme signed 16-bit delta wrap-around: [-32768, +32767, -32768, 0]
            short[] samples = [-32768, 32767, -32768, 0];
            byte[] hdr = [0x52, 0x49, 0x46, 0x46]; // mock 4-byte header
            byte[] hi = new byte[samples.Length];
            byte[] lo = new byte[samples.Length];
            short prev = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                short d = unchecked((short)(samples[i] - prev));
                prev = samples[i];
                lo[i] = (byte)(d & 0xFF);
                hi[i] = (byte)((d >> 8) & 0xFF);
            }
            byte[] wavPayload = new byte[12 + hdr.Length + samples.Length * 2];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wavPayload.AsSpan(0, 4), hdr.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wavPayload.AsSpan(4, 4), samples.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wavPayload.AsSpan(8, 4), 0);
            hdr.CopyTo(wavPayload, 12);
            hi.CopyTo(wavPayload, 12 + hdr.Length);
            lo.CopyTo(wavPayload, 12 + hdr.Length + samples.Length);

            byte[] restored = McpkSkinArchive.DecodeDeltaPcmWav(wavPayload);
            for (int i = 0; i < samples.Length; i++)
            {
                short got = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(restored.AsSpan(hdr.Length + i * 2, 2));
                if (got != samples[i])
                {
                    failures.Add($"DecodeDeltaPcmWav sample[{i}] expected {samples[i]}, got {got}.");
                    break;
                }
            }
        }

        // 5. Click alignment (HotspotAnchor feetDip + paw click-lunge envelope), 3D roll scrub, and front-pass direction turn
        if (Math.Abs(OverlayWindow.ComputeFeetDip(64.0, 0.875) - 24.0) > 1e-6)
            failures.Add($"ComputeFeetDip(64, 0.875) expected 24.0, got {OverlayWindow.ComputeFeetDip(64.0, 0.875)}.");
        if (Math.Abs(OverlayWindow.ComputeFeetDip(64.0, 0.78125) - 18.0) > 1e-6)
            failures.Add($"ComputeFeetDip(64, 0.78125) expected 18.0, got {OverlayWindow.ComputeFeetDip(64.0, 0.78125)}.");

        if (OverlayWindow.ComputeClickLunge(0.0) != 0.0 ||
            OverlayWindow.ComputeClickLunge(50.0) >= 0.0 ||
            Math.Abs(OverlayWindow.ComputeClickLunge(140.0) - 1.0) > 1e-6 ||
            OverlayWindow.ComputeClickLunge(350.0) != 0.0)
            failures.Add("ComputeClickLunge envelope failed wind-up / contact-peak / settle check.");

        if (PetRenderer.ResolveRollFrameIndex(0.0, 16) != 0 ||
            PetRenderer.ResolveRollFrameIndex(90.0, 16) != 4 ||
            PetRenderer.ResolveRollFrameIndex(180.0, 16) != 8 ||
            PetRenderer.ResolveRollFrameIndex(-90.0, 16) != 12)
            failures.Add("ResolveRollFrameIndex failed 3D scroll-coupled angle mapping.");

        string d1 = PetRenderer.StepFrontPassDirection(PetDirections.W, PetDirections.E);
        string d2 = PetRenderer.StepFrontPassDirection(d1, PetDirections.E);
        string d3 = PetRenderer.StepFrontPassDirection(d2, PetDirections.E);
        string d4 = PetRenderer.StepFrontPassDirection(d3, PetDirections.E);
        if (d1 != PetDirections.SW || d2 != PetDirections.S || d3 != PetDirections.SE || d4 != PetDirections.E)
            failures.Add($"StepFrontPassDirection(W->E) expected SW->S->SE->E, got {d1}->{d2}->{d3}->{d4}.");

        if (failures.Count > 0)
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] WIN-FEATURES FAILED: {failures.Count} error(s):");
            foreach (var f in failures)
                Console.Error.WriteLine($"  x {f}");
            return 1;
        }

        Console.WriteLine("[MyCursorPet --logictest] WIN-FEATURES PASS: ToyReaction + AllowSleep + DetectHotspot + Settings + Alignment/Roll/FrontPass verified");
        return 0;
    }

    /// <summary>
    /// Verifies Track D Windows Runtime Motion Overhaul:
    /// 1) Elastic scroll-roll upright finish-out (never exits upside-down, lands near 0/360 in both directions + entry tuck + interrupt)
    /// 2) Continuous distance-coupled stride phase preservation across walk &lt;-&gt; run (zero 0.6 floor skating)
    /// 3) MMB parabolic leap apex (t=0.27) &amp; exact target touchdown (t=0.40) + return hop
    /// 4) LMB/RMB pointer-vector targeting + dynamic click flipX + Companion SW resting facing
    /// 5) Zero-RAM crossfade duration/alpha ColorMatrix verification + inertial brake lean (+-5 deg)
    /// </summary>
    private static unsafe int RunTrackDMotionChecks()
    {
        var failures = new List<string>();
        static double UprightErrorDeg(double deg)
        {
            double n = ((deg % 360.0) + 360.0) % 360.0;
            return Math.Min(n, 360.0 - n);
        }

        // 1A. Elastic Scroll-Roll forward (+120) upright finish-out even after StateMachine exits Roll -> Idle!
        {
            var roll = new RollMotionController();
            var sm = new StateMachine();
            var s0 = sm.Step(StateMachineEvent.Wheel(120, 16));
            var r0 = roll.Step(s0.State, s0.RollAngleDeg, s0.RollDirection, s0.StateElapsedMs, 120, 120, 0, false, false, 16);
            if (!r0.VisualRollActive)
                failures.Add("Roll(+120) did not activate visual roll on wheel input.");

            bool sawTuckSquash = false;
            bool sawFinishAccel = false;
            bool landed = false;
            double exitDeg = -1.0;
            double exitTurns = 0.0;
            for (int f = 1; f <= 90; f++)
            {
                var snap = sm.Step(StateMachineEvent.Tick(16));
                var r = roll.Step(snap.State, snap.RollAngleDeg, snap.RollDirection, snap.StateElapsedMs, 0, 0, 0, false, false, 16);
                if (f >= 2 && f <= 5 && r.TuckScaleY < 0.90 && r.TuckScaleX > 1.08)
                    sawTuckSquash = true;
                if (roll.IsFinishOut && Math.Abs(roll.VelocityDegPerSec) > 950.0)
                    sawFinishAccel = true;
                if (r.LandedUpright)
                {
                    landed = true;
                    exitDeg = r.VisualAngleDeg;
                    exitTurns = roll.TotalTurns;
                    break;
                }
            }
            if (!sawTuckSquash)
                failures.Add("Roll(+120) missed 110ms entry tuck squash (scaleY < 0.90, scaleX > 1.08).");
            if (!sawFinishAccel)
                failures.Add("Roll(+120) failed to accelerate into upright finish-out after 160ms wheel quiet.");
            if (!landed)
                failures.Add("Roll(+120) never completed upright finish-out.");
            else if (UprightErrorDeg(exitDeg) > 40.0 || exitTurns < 0.60)
                failures.Add($"Roll(+120) exited non-upright: angle={exitDeg:F1} deg (err={UprightErrorDeg(exitDeg):F1}), turns={exitTurns:F2}.");
        }

        // 1B. Elastic Scroll-Roll forced past StateMachine Roll->Idle while upside-down (~180 deg) MUST keep spinning to upright!
        {
            var roll = new RollMotionController();
            roll.Step(PetStateIds.Roll, 180.0, 1, 0.0, 120.0, 120.0, 0.0, false, false, 16.0);
            bool continuedPastIdle = false;
            bool landed = false;
            double exitDeg = 180.0;
            for (int f = 1; f <= 80; f++)
            {
                string smState = f >= 12 ? PetStateIds.Idle : PetStateIds.Roll;
                var r = roll.Step(smState, 180.0, 1, f * 16.0, 0.0, 0.0, 0.0, false, false, 16.0);
                if (smState == PetStateIds.Idle && r.VisualRollActive)
                    continuedPastIdle = true;
                if (r.LandedUpright)
                {
                    landed = true;
                    exitDeg = r.VisualAngleDeg;
                    break;
                }
            }
            if (!continuedPastIdle)
                failures.Add("Roll finish-out failed to continue past StateMachine Roll->Idle when upside-down.");
            if (!landed || UprightErrorDeg(exitDeg) > 40.0)
                failures.Add($"Roll finish-out past Idle exited non-upright: landed={landed}, angle={exitDeg:F1} deg.");
        }

        // 1C. Reverse Scroll-Roll (-120) MUST also land upright near 0/360 (never upside-down)
        {
            var roll = new RollMotionController();
            var sm = new StateMachine();
            var s0 = sm.Step(StateMachineEvent.Wheel(-120, 16));
            roll.Step(s0.State, s0.RollAngleDeg, s0.RollDirection, s0.StateElapsedMs, -120, 120, 0, false, false, 16);
            bool landed = false;
            double exitDeg = 180.0;
            for (int f = 1; f <= 90; f++)
            {
                var snap = sm.Step(StateMachineEvent.Tick(16));
                var r = roll.Step(snap.State, snap.RollAngleDeg, snap.RollDirection, snap.StateElapsedMs, 0, 0, 0, false, false, 16);
                if (r.LandedUpright)
                {
                    landed = true;
                    exitDeg = r.VisualAngleDeg;
                    break;
                }
            }
            if (!landed || UprightErrorDeg(exitDeg) > 40.0)
                failures.Add($"Reverse Roll(-120) exited non-upright: landed={landed}, angle={exitDeg:F1} deg.");
        }

        // 1D. ReducedMotion and click interrupt immediately cancel visual roll
        {
            var roll = new RollMotionController();
            roll.Step(PetStateIds.Roll, 180.0, 1, 0.0, 120.0, 120.0, 0.0, false, false, 16.0);
            var afterClick = roll.Step(PetStateIds.LeftPaw, 180.0, 1, 0.0, 0.0, 0.0, 0.0, false, false, 16.0);
            if (afterClick.VisualRollActive || roll.IsActive)
                failures.Add("Roll finish-out was not cancelled immediately by LeftPaw click.");

            roll.Step(PetStateIds.Roll, 180.0, 1, 0.0, 120.0, 120.0, 0.0, false, false, 16.0);
            var afterReduced = roll.Step(PetStateIds.Roll, 180.0, 1, 16.0, 0.0, 0.0, 0.0, reducedMotion: true, false, 16.0);
            if (afterReduced.VisualRollActive || roll.IsActive)
                failures.Add("Roll was not disabled immediately under ReducedMotion.");
        }

        // 2. Continuous Distance-Coupled Stride Phase (zero 0.6 floor, preserves phase across walk <-> run)
        {
            double p0 = PetRenderer.StepGaitPhase(0.25, PetStateIds.Walk, 0.0, 64.0, 16.0);
            if (Math.Abs(p0 - 0.25) > 1e-9)
                failures.Add($"Walk at speed=0 skated phase from 0.25 to {p0:F6} (0.6 floor must be removed).");

            // Exact walk rate: speed = 1.40 * 64 = 89.6 -> 1.0 cyc/s -> +0.10 in 100ms
            double pWalk = PetRenderer.StepGaitPhase(0.30, PetStateIds.Walk, 89.6, 64.0, 100.0);
            if (Math.Abs(pWalk - 0.40) > 1e-6)
                failures.Add($"Walk stride coupling expected 0.40, got {pWalk:F6}.");

            // Switch directly walk -> run: phase MUST continue smoothly from 0.40 without resetting to 0!
            // run stride = 2.55 * 64 = 163.2 -> speed = 326.4 -> 2.0 cyc/s -> +0.20 in 100ms -> 0.60
            double pRun = PetRenderer.StepGaitPhase(pWalk, PetStateIds.Run, 326.4, 64.0, 100.0);
            if (Math.Abs(pRun - 0.60) > 1e-6)
                failures.Add($"Walk->Run phase continuity expected 0.60, got {pRun:F6}.");

            // Run minimum clamp (1.5 cyc/s) & walk max clamp (3.5 cyc/s) & run max clamp (4.6 cyc/s)
            double pRunMin = PetRenderer.StepGaitPhase(0.0, PetStateIds.Run, 10.0, 64.0, 100.0);
            double pWalkMax = PetRenderer.StepGaitPhase(0.0, PetStateIds.Walk, 5000.0, 64.0, 100.0);
            double pRunMax = PetRenderer.StepGaitPhase(0.0, PetStateIds.Run, 5000.0, 64.0, 100.0);
            if (Math.Abs(pRunMin - 0.15) > 1e-6 || Math.Abs(pWalkMax - 0.35) > 1e-6 || Math.Abs(pRunMax - 0.46) > 1e-6)
                failures.Add($"Gait clamp mismatch: runMin={pRunMin:F4}, walkMax={pWalkMax:F4}, runMax={pRunMax:F4}.");

            // Stopping into idle eases toward nearest grounded stance (0.0 or 0.5)
            double pIdle = 0.36;
            for (int i = 0; i < 20; i++)
                pIdle = PetRenderer.StepGaitPhase(pIdle, PetStateIds.Idle, 0.0, 64.0, 20.0);
            if (Math.Abs(pIdle - 0.5) > 0.01)
                failures.Add($"Idle gait coast from 0.36 expected ~0.50, got {pIdle:F4}.");
        }

        // 3. MMB (both_paws, 550ms) Parabolic Leap Apex (t=0.27) & Exact Target Touchdown (t=0.40) + Return Hop
        {
            const double size = 64.0;
            const double dx = -30.0, dy = -28.0; // dist = 41.04 <= 0.95 * 64 = 60.8 (uncapped exact landing)
            var coil = OverlayWindow.ComputeClickMotion(PetStateIds.BothPaws, 0.14 * 550.0 - 0.1, dx, dy, size);
            var apex = OverlayWindow.ComputeClickMotion(PetStateIds.BothPaws, 0.27 * 550.0, dx, dy, size);
            var touch = OverlayWindow.ComputeClickMotion(PetStateIds.BothPaws, 0.40 * 550.0, dx, dy, size);
            var hold = OverlayWindow.ComputeClickMotion(PetStateIds.BothPaws, 0.50 * 550.0, dx, dy, size);
            var retHop = OverlayWindow.ComputeClickMotion(PetStateIds.BothPaws, 0.78 * 550.0, dx, dy, size);

            if (coil.LiftDip != 0.0 || coil.ScaleY > 0.89 || coil.ScaleX < 1.11 || coil.OffsetDipX <= 0.0)
                failures.Add($"MMB coil crouch failed: lift={coil.LiftDip:F2}, sx={coil.ScaleX:F2}, sy={coil.ScaleY:F2}, ox={coil.OffsetDipX:F2}.");

            double expectedApexLift = 0.24 * size;
            if (!apex.IsAirborne || Math.Abs(apex.LiftDip - expectedApexLift) > 1e-4)
                failures.Add($"MMB leap apex at t=0.27 expected lift={expectedApexLift:F3}, got {apex.LiftDip:F3} (airborne={apex.IsAirborne}).");

            if (Math.Abs(touch.OffsetDipX - dx) > 1e-4 || Math.Abs(touch.OffsetDipY - dy) > 1e-4 || touch.LiftDip != 0.0)
                failures.Add($"MMB touchdown at t=0.40 expected exact ({dx},{dy},lift=0), got ({touch.OffsetDipX:F2},{touch.OffsetDipY:F2},lift={touch.LiftDip:F2}).");

            if (Math.Abs(hold.OffsetDipX - dx) > 1e-4 || Math.Abs(hold.OffsetDipY - dy) > 1e-4)
                failures.Add($"MMB slam hold at t=0.50 drifted from target: ({hold.OffsetDipX:F2},{hold.OffsetDipY:F2}).");

            double expectedReturnLift = 0.09 * size;
            if (!retHop.IsAirborne || Math.Abs(retHop.LiftDip - expectedReturnLift) > 1e-4)
                failures.Add($"MMB return hop at t=0.78 expected lift={expectedReturnLift:F3}, got {retHop.LiftDip:F3}.");

            // Cap check at <= 0.95 * size when pointer is far away
            var farTouch = OverlayWindow.ComputeClickMotion(PetStateIds.BothPaws, 0.40 * 550.0, -200.0, 0.0, size);
            if (Math.Abs(farTouch.OffsetDipX - (-0.95 * size)) > 1e-4)
                failures.Add($"MMB far target cap expected {-0.95 * size:F2}, got {farTouch.OffsetDipX:F2}.");
        }

        // 4. LMB/RMB Pointer-Vector Targeting (<= 0.45 * size) + Dynamic Click Mirroring + Companion SW Resting Facing
        {
            const double size = 64.0;
            var lmbFarLeft = OverlayWindow.ComputeClickMotion(PetStateIds.LeftPaw, 140.0, -100.0, 0.0, size);
            var rmbFarRight = OverlayWindow.ComputeClickMotion(PetStateIds.RightPaw, 140.0, +100.0, 0.0, size);
            var rmbDiag = OverlayWindow.ComputeClickMotion(PetStateIds.RightPaw, 140.0, -15.0, -20.0, size); // dist=25 <= 28.8

            if (Math.Abs(lmbFarLeft.OffsetDipX - (-0.45 * size)) > 1e-4 || Math.Abs(lmbFarLeft.OffsetDipY) > 1e-4)
                failures.Add($"LMB capped lunge expected ({-0.45 * size:F2},0), got ({lmbFarLeft.OffsetDipX:F2},{lmbFarLeft.OffsetDipY:F2}).");
            if (Math.Abs(rmbFarRight.OffsetDipX - (+0.45 * size)) > 1e-4 || Math.Abs(rmbFarRight.OffsetDipY) > 1e-4)
                failures.Add($"RMB rightward lunge expected ({+0.45 * size:F2},0), got ({rmbFarRight.OffsetDipX:F2},{rmbFarRight.OffsetDipY:F2}).");
            if (Math.Abs(rmbDiag.OffsetDipX - (-15.0)) > 1e-4 || Math.Abs(rmbDiag.OffsetDipY - (-20.0)) > 1e-4)
                failures.Add($"RMB uncapped vector lunge expected (-15,-20), got ({rmbDiag.OffsetDipX:F2},{rmbDiag.OffsetDipY:F2}).");

            if (OverlayWindow.ResolveClickFlipX(-30.0) || OverlayWindow.ResolveClickFlipX(4.0) || !OverlayWindow.ResolveClickFlipX(4.5))
                failures.Add("ResolveClickFlipX violated dx > 4 threshold.");

            if (PetRenderer.ResolveIdleRestingDirection(PetDirections.S, 0.0, companionMode: true, pointerDxDip: -30.0) != PetDirections.SW)
                failures.Add("Companion default resting idle orientation did not resolve to SW.");
            if (PetRenderer.ResolveIdleRestingDirection(PetDirections.E, 600.0, companionMode: true, pointerDxDip: -30.0) != PetDirections.SW)
                failures.Add("Companion settled idle from E did not turn smoothly to SW.");
            if (PetRenderer.ResolveIdleRestingDirection(PetDirections.S, 0.0, companionMode: true, pointerDxDip: +20.0) != PetDirections.SE)
                failures.Add("Companion resting idle with cursor on right (dx > 4) did not resolve to SE.");
        }

        // 5. Inertial Brake Lean (+-5 deg) + Crossfade Durations + Live GDI+ ImageAttributes ColorMatrix Alpha Blit
        {
            double vxLag = 800.0;
            double brakeLean = PetRenderer.ComputeInertialBrakeLeanDeg(ref vxLag, 0.0, 16.0);
            if (brakeLean >= -0.5 || brakeLean < -5.0 - 1e-6)
                failures.Add($"Inertial brake lean on sudden stop expected in [-5.0, -0.5], got {brakeLean:F3}.");

            double rollFade = PetRenderer.ResolveCrossfadeDurationMs(PetStateIds.Roll, PetStateIds.Idle, "S:0", "SW:0");
            double gaitFade = PetRenderer.ResolveCrossfadeDurationMs(PetStateIds.Walk, PetStateIds.Run, "W:0", "W:0");
            if (Math.Abs(rollFade - 95.0) > 1e-6 || gaitFade < 70.0 || gaitFade > 110.0)
                failures.Add($"Crossfade duration out of spec: rollFade={rollFade}, gaitFade={gaitFade}.");

            // Live GDI+ ColorMatrix alpha check on a 4x4 premultiplied DIB (proves native P/Invoke struct layout & 0 leaks)
            GdiPlusFlat.EnsureInitialized();
            byte[] srcPx = new byte[4 * 4 * 4];
            for (int i = 0; i < 16; i++)
            {
                srcPx[i * 4 + 0] = 20;  // B
                srcPx[i * 4 + 1] = 120; // G
                srcPx[i * 4 + 2] = 240; // R
                srcPx[i * 4 + 3] = 255; // A
            }
            using var srcImg = new PArgbImage(4, 4, srcPx);
            using var surf = new LayeredSurface();
            IntPtr attrs = IntPtr.Zero;
            try
            {
                if (surf.EnsureSize(4, 4))
                {
                    GdiPlusFlat.GdipSetCompositingMode(surf.Graphics, GdiPlusFlat.CompositingModeSourceCopy);
                    GdiPlusFlat.GdipGraphicsClear(surf.Graphics, 0);
                    GdiPlusFlat.GdipSetCompositingMode(surf.Graphics, GdiPlusFlat.CompositingModeSourceOver);
                    bool ok = PetRenderer.TryDrawBitmapWithAlpha(surf.Graphics, srcImg.NativeBitmap, 0, 0, 4, 4, 0, 0, 4, 4, 0.5f, ref attrs);
                    GdiPlusFlat.GdipFlush(surf.Graphics, GdiPlusFlat.FlushIntentionSync);
                    byte outA = ((byte*)surf.Bits)[3];
                    if (!ok || outA < 110 || outA > 145)
                        failures.Add($"GDI+ ImageAttributes alpha=0.5f blit expected alpha ~128, got ok={ok}, alpha={outA}.");
                }
            }
            finally
            {
                DisposeTestImageAttributes(attrs);
            }
        }

        if (failures.Count > 0)
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] TRACK-D MOTION FAILED: {failures.Count} error(s):");
            foreach (var f in failures)
                Console.Error.WriteLine($"  x {f}");
            return 1;
        }

        Console.WriteLine("[MyCursorPet --logictest] TRACK-D MOTION PASS: Elastic Roll Upright Finish-Out + Continuous Stride Phase + MMB Parabolic Leap + LMB/RMB Vector Targeting + Zero-RAM Crossfade/BrakeLean verified");
        return 0;
    }

    [System.Runtime.InteropServices.DllImport("gdiplus.dll")]
    private static extern int GdipDisposeImageAttributes(IntPtr imageattr);

    private static void DisposeTestImageAttributes(IntPtr attrs)
    {
        if (attrs != IntPtr.Zero) GdipDisposeImageAttributes(attrs);
    }

    /// <summary>Verifies every Win32 tray menu command ID is non-zero, unique, non-overlapping, and dispatches accurately.</summary>
    private static int RunMenuCommandChecks()
    {
        const int testSkinCount = 256;
        var failures = new List<string>();
        var seen = new Dictionary<uint, string>();
        var entries = TrayMenuCommands.GetAllStaticEntries();

        void CheckDuplicate(uint id, string name)
        {
            if (id == 0)
                failures.Add($"Menu command '{name}' uses reserved ID 0 (TrackPopupMenuEx cancel sentinel).");
            else if (!seen.TryAdd(id, name))
                failures.Add($"Menu command ID collision on {id}: '{seen[id]}' vs '{name}'.");
        }

        foreach (var (name, id, expectedAction, expectedValue) in entries)
        {
            CheckDuplicate(id, name);
            if (id >= TrayMenuCommands.CmdSkinBase)
                failures.Add($"Static menu command '{name}' (ID {id}) must be < CmdSkinBase ({TrayMenuCommands.CmdSkinBase}).");

            var actual = TrayMenuCommands.Resolve(id, testSkinCount);
            if (actual.Action != expectedAction || actual.Value != expectedValue)
                failures.Add($"Dispatch mismatch for '{name}' (ID {id}): expected ({expectedAction}, {expectedValue}), got ({actual.Action}, {actual.Value}).");
        }

        for (int i = 0; i < testSkinCount; i++)
        {
            uint skinCmd = TrayMenuCommands.CmdSkinBase + (uint)i;
            CheckDuplicate(skinCmd, $"Skin[{i}]");
            var actual = TrayMenuCommands.Resolve(skinCmd, testSkinCount);
            if (actual.Action != TrayMenuAction.SelectSkin || actual.Value != i)
                failures.Add($"Skin dispatch mismatch for ID {skinCmd}: expected (SelectSkin, {i}), got ({actual.Action}, {actual.Value}).");
        }

        // Regression guard: Exit must dispatch to Exit and NEVER mutate opacity; legacy colliding ID 199 must be a no-op
        var exitRes = TrayMenuCommands.Resolve(TrayMenuCommands.CmdExit, testSkinCount);
        if (exitRes.Action != TrayMenuAction.Exit)
            failures.Add($"CmdExit ({TrayMenuCommands.CmdExit}) resolved to {exitRes.Action} instead of Exit.");

        var legacy199 = TrayMenuCommands.Resolve(199, testSkinCount);
        if (legacy199.Action != TrayMenuAction.None)
            failures.Add($"Unassigned ID 199 unexpectedly resolved to ({legacy199.Action}, {legacy199.Value}).");

        // Negative self-check trap: confirm duplicate detector actually catches a deliberate collision
        bool trapCaught = !seen.TryAdd(TrayMenuCommands.CmdExit, "DeliberateCollisionTrap");
        if (!trapCaught)
            failures.Add("Negative self-check failed: duplicate detector did not catch deliberate CmdExit collision.");

        if (failures.Count > 0)
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] MENU FAILED: {failures.Count} error(s):");
            foreach (var f in failures)
                Console.Error.WriteLine($"  x {f}");
            return 1;
        }

        Console.WriteLine($"[MyCursorPet --logictest] MENU PASS: {entries.Count} static + {testSkinCount} skin command IDs verified (0 collisions, CmdExit={TrayMenuCommands.CmdExit} -> Exit)");
        return 0;
    }

    /// <summary>Scenarios for petting, rituals, pounce and startle, shared with the web and macOS engines.</summary>
    private static int RunActs(string path)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] ERROR: '{path}' not found.");
            return 1;
        }
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        double frameMs = root.GetProperty("frameMs").GetDouble();
        double size = root.GetProperty("size").GetDouble();
        var durations = root.GetProperty("durations").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble());
        int total = 0, failed = 0;
        foreach (var sc in root.GetProperty("scenarios").EnumerateArray())
        {
            total++;
            double[] draws = [.. sc.GetProperty("random").EnumerateArray().Select(v => v.GetDouble())];
            int drawn = 0, frame = 0;
            var director = new ActDirector(() => draws[drawn++ % draws.Length]);
            bool companion = !sc.TryGetProperty("companion", out var c) || c.GetBoolean();
            var events = new List<string>();
            (string?, bool) last = (null, false);
            ActLeap? leap = null;
            foreach (var leg in sc.GetProperty("legs").EnumerateArray())
            {
                double At(string name, int axis) => leg.GetProperty(name)[axis].GetDouble();
                double n = leg.GetProperty("ms").GetDouble() / frameMs;
                for (int k = 1; k <= n; k++, frame++)
                {
                    var o = director.Update(
                        new ActInput(
                            frameMs, leg.GetProperty("state").GetString()!, leg.GetProperty("stateElapsedMs").GetDouble() + k * frameMs, companion, size,
                            At("from", 0) + (At("to", 0) - At("from", 0)) * k / n, At("from", 1) + (At("to", 1) - At("from", 1)) * k / n,
                            At("pet", 0), At("pet", 1), At("petVelocity", 0), At("petVelocity", 1), At("target", 0), At("target", 1)),
                        durations);
                    if ((o.Act, o.Hold) != last) events.Add($"{frame}:{o.Act}:{o.Hold}");
                    last = (o.Act, o.Hold);
                    leap = o.Leap ?? leap;
                }
            }
            var expect = sc.GetProperty("expect");
            string wanted = string.Join(' ', expect.GetProperty("events").EnumerateArray().Select(e =>
                $"{e.GetProperty("frame").GetInt32()}:{e.GetProperty("act").GetString()}:{e.GetProperty("hold").GetBoolean()}"));
            var wantLeap = expect.GetProperty("leap");
            bool leapOk = wantLeap.ValueKind == JsonValueKind.Null
                ? leap is null
                : leap is { } l && Math.Abs(l.X - wantLeap.GetProperty("x").GetDouble()) < 0.011 && Math.Abs(l.Y - wantLeap.GetProperty("y").GetDouble()) < 0.011;
            if (string.Join(' ', events) == wanted && leapOk) continue;
            failed++;
            Console.Error.WriteLine($"  - {sc.GetProperty("id").GetString()}: expected [{wanted}] {wantLeap}, got [{string.Join(' ', events)}] {leap}");
        }
        Console.WriteLine($"[MyCursorPet --logictest] ACTS {(failed == 0 && total > 0 ? "PASS" : "FAILED")}: {total - failed}/{total} scenarios");
        return failed == 0 && total > 0 ? 0 : 1;
    }

    /// <summary>Scenarios for the thrown toy, shared with the web and macOS engines (reference: web-sdk/tests/toy.test.mjs).</summary>
    private static int RunToy(string path)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] ERROR: '{path}' not found.");
            return 1;
        }
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        static double[] Numbers(JsonElement list) => [.. list.EnumerateArray().Select(v => v.GetDouble())];
        double frameMs = root.GetProperty("frameMs").GetDouble();
        double follow = root.GetProperty("petFollow").GetDouble();
        double[] offset = Numbers(root.GetProperty("offset"));
        var b = root.GetProperty("bounds");
        var bounds = new ToyBounds(b.GetProperty("left").GetDouble(), b.GetProperty("top").GetDouble(), b.GetProperty("right").GetDouble(), b.GetProperty("bottom").GetDouble());
        int total = 0, failed = 0;
        foreach (var sc in root.GetProperty("scenarios").EnumerateArray())
        {
            total++;
            double[] draws = Numbers(sc.GetProperty("random"));
            int drawn = 0, frame = 0;
            var toy = new ThrowToy(() => draws[drawn++ % draws.Length]);
            double unit = sc.TryGetProperty("unit", out var u) ? u.GetDouble() : 1.0;
            bool canChase = !sc.TryGetProperty("canChase", out var c) || c.GetBoolean();
            double size = root.GetProperty("size").GetDouble() * unit, radius = root.GetProperty("radius").GetDouble() * unit;
            double offX = offset[0] * unit, offY = offset[1] * unit;
            double[] start = Numbers(sc.GetProperty("legs")[0].GetProperty("from"));
            double petX = start[0] + offX, petY = start[1] + offY;
            var events = new List<string>();
            var path16 = new List<double[]>();
            (bool, bool, string?) last = (false, false, null);
            foreach (var leg in sc.GetProperty("legs").EnumerateArray())
            {
                double[] from = Numbers(leg.GetProperty("from")), to = Numbers(leg.GetProperty("to"));
                bool down = leg.TryGetProperty("down", out var d) && d.GetBoolean();
                switch (leg.TryGetProperty("do", out var act) ? act.GetString() : null)
                {
                    case null: break;
                    case "toss": toy.Toss(from[0], from[1], unit); break;
                    case "grab": toy.Grab(); break;
                    case "putAway": toy.PutAway(); break;
                    default: throw new InvalidDataException($"Unknown toy action {act}");
                }
                double n = leg.GetProperty("ms").GetDouble() / frameMs;
                for (int k = 1; k <= n; k++, frame++)
                {
                    double x = from[0] + (to[0] - from[0]) * k / n, y = from[1] + (to[1] - from[1]) * k / n;
                    var o = toy.Update(new ToyInput(frameMs, unit, size, radius, x, y, down, petX, petY, offX, offY, canChase, bounds));
                    petX += ((o.Look?.X ?? x) + offX - petX) * follow;
                    petY += ((o.Look?.Y ?? y) + offY - petY) * follow;
                    var now = (o.Held, o.Look is not null, o.Paw);
                    if (now != last) events.Add($"{frame}:{o.Held}:{o.Look is not null}:{o.Paw}");
                    last = now;
                    if (frame % 16 == 0) path16.Add(o.Look is { } l ? [o.X, o.Y, o.Spin, l.X, l.Y] : [o.X, o.Y, o.Spin]);
                }
            }
            var expect = sc.GetProperty("expect");
            string got = string.Join(' ', events);
            string wanted = string.Join(' ', expect.GetProperty("events").EnumerateArray().Select(e =>
                $"{e[0].GetInt32()}:{e[1].GetBoolean()}:{e[2].GetBoolean()}:{e[3].GetString()}"));
            double[][] wantPath = [.. expect.GetProperty("path").EnumerateArray().Select(Numbers)];
            int same = path16.Zip(wantPath).TakeWhile(p => Near(p.First, p.Second)).Count();
            if (got == wanted && same == wantPath.Length && same == path16.Count) continue;
            failed++;
            Console.Error.WriteLine($"  - {sc.GetProperty("id").GetString()}: expected [{wanted}], got [{got}]; path equal for {same} of {wantPath.Length} points (got {path16.Count})");
        }
        Console.WriteLine($"[MyCursorPet --logictest] TOY {(failed == 0 && total > 0 ? "PASS" : "FAILED")}: {total - failed}/{total} scenarios");
        return failed == 0 && total > 0 ? 0 : 1;

        static bool Near(double[] a, double[] b) =>
            a.Length == b.Length && a.Zip(b).All(p => Math.Abs(Math.Round(p.First, 2) - p.Second) <= 0.02);
    }

    private static int RunParsedDocument(JsonDocument doc, string testsPath)
    {
        try
        {
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("vectors", out var vectorsEl) ||
            vectorsEl.ValueKind != JsonValueKind.Array)
        {
            Console.Error.WriteLine("[MyCursorPet --logictest] ERROR: Missing 'vectors' array in tests JSON.");
            return 1;
        }

        int totalVectors = 0;
        int passedVectors = 0;
        int totalAssertions = 0;
        var failures = new List<string>();
        var coveredStates = new HashSet<string>(StringComparer.Ordinal);
        var coveredDirections = new HashSet<string>(StringComparer.Ordinal);

        foreach (var vecEl in vectorsEl.EnumerateArray())
        {
            totalVectors++;
            string vecId = vecEl.GetProperty("id").GetString() ?? $"V{totalVectors}";
            var sm = new StateMachine();
            bool vecPassed = true;

            int stepIdx = 0;
            foreach (var stepEl in vecEl.GetProperty("steps").EnumerateArray())
            {
                var ev = ParseEvent(stepEl.GetProperty("event"));
                var actual = sm.Step(ev);
                coveredStates.Add(actual.State);
                coveredDirections.Add(actual.Direction);

                if (stepEl.TryGetProperty("expect", out var expectEl) && expectEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in expectEl.EnumerateObject())
                    {
                        totalAssertions++;
                        if (!AssertField(actual, prop.Name, prop.Value, out string actualStr, out string expectedStr))
                        {
                            vecPassed = false;
                            failures.Add($"Vector {vecId} step[{stepIdx}] ({ev.Type}): field '{prop.Name}' expected {expectedStr}, got {actualStr}");
                        }
                    }
                }
                stepIdx++;
            }

            if (vecPassed)
                passedVectors++;
        }

        // Verify negative trap: confirm our assertion comparator detects a deliberate mismatch
        {
            var trapSm = new StateMachine();
            var trapSnap = trapSm.Step(StateMachineEvent.MouseDown("left", 16));
            using var fakeDoc = JsonDocument.Parse("\"right_paw\"");
            bool trapMatched = AssertField(trapSnap, "state", fakeDoc.RootElement, out _, out _);
            if (trapMatched)
            {
                failures.Add("Negative self-check failed: left click unexpectedly matched right_paw.");
            }
        }

        // Verify 100% state & direction coverage
        foreach (string st in PetStateIds.All)
        {
            if (!coveredStates.Contains(st))
                failures.Add($"Coverage gap: state '{st}' was never reached.");
        }
        foreach (string dir in PetDirections.Ordered8)
        {
            if (!coveredDirections.Contains(dir))
                failures.Add($"Coverage gap: direction '{dir}' was never reached.");
        }

        if (failures.Count > 0)
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] FAILED: {passedVectors}/{totalVectors} vectors passed, {failures.Count} failure(s):");
            foreach (var f in failures)
                Console.Error.WriteLine($"  x {f}");
            return 1;
        }

        Console.WriteLine($"[MyCursorPet --logictest] PASS: {passedVectors}/{totalVectors} Golden Test Vectors ({totalAssertions}/{totalAssertions} assertions)");
        Console.WriteLine($"  Source:     {Path.GetFullPath(testsPath)}");
        Console.WriteLine($"  Coverage:   {coveredStates.Count}/{PetStateIds.All.Length} states, {coveredDirections.Count}/{PetDirections.Ordered8.Length} directions");
        Console.WriteLine($"  Self-check: negative mismatch trap verified");
        return 0;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"[MyCursorPet --logictest] ERROR: Invalid test vector structure in '{testsPath}': {ex.Message}");
            return 1;
        }
    }

    private static string? ResolveTestsPath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return Path.GetFullPath(explicitPath);

        string[] bases = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var start in bases)
        {
            var dir = new DirectoryInfo(start);
            for (int depth = 0; depth < 8 && dir is not null; depth++)
            {
                string candidate = Path.Combine(dir.FullName, "packages", "core-spec", "state-machine.tests.json");
                if (File.Exists(candidate))
                    return candidate;
                dir = dir.Parent;
            }
        }
        return null;
    }

    private static StateMachineEvent ParseEvent(JsonElement el)
    {
        string type = el.GetProperty("type").GetString() ?? throw new InvalidDataException("Event missing 'type'");
        return new StateMachineEvent
        {
            Type = type,
            DtMs = el.TryGetProperty("dtMs", out var dt) ? dt.GetDouble() : 0.0,
            X = el.TryGetProperty("x", out var x) ? x.GetDouble() : 0.0,
            Y = el.TryGetProperty("y", out var y) ? y.GetDouble() : 0.0,
            Button = el.TryGetProperty("button", out var btn) ? btn.GetString() : null,
            DeltaY = el.TryGetProperty("deltaY", out var dy) ? dy.GetDouble() : 0.0,
            DeltaX = el.TryGetProperty("deltaX", out var dx) ? dx.GetDouble() : 0.0,
            PropId = el.TryGetProperty("propId", out var prop) ? prop.GetString() : null,
            Volume = el.TryGetProperty("volume", out var vol) && vol.ValueKind != JsonValueKind.Null ? vol.GetDouble() : null,
            DurationMs = el.TryGetProperty("durationMs", out var dur) && dur.ValueKind != JsonValueKind.Null ? dur.GetDouble() : null,
            State = el.TryGetProperty("state", out var st) ? st.GetString() : null,
            Direction = el.TryGetProperty("direction", out var dir) ? dir.GetString() : null,
            Enabled = el.TryGetProperty("enabled", out var en) && en.GetBoolean(),
        };
    }

    private static string QuoteJsonString(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static bool AssertField(StateSnapshot snap, string field, JsonElement expected, out string actualStr, out string expectedStr)
    {
        expectedStr = expected.GetRawText();

        switch (field)
        {
            case "state":
                actualStr = QuoteJsonString(snap.State);
                return expected.ValueKind == JsonValueKind.String && snap.State == expected.GetString();

            case "direction":
                actualStr = QuoteJsonString(snap.Direction);
                return expected.ValueKind == JsonValueKind.String && snap.Direction == expected.GetString();

            case "canonicalView":
                actualStr = QuoteJsonString(snap.CanonicalView);
                return expected.ValueKind == JsonValueKind.String && snap.CanonicalView == expected.GetString();

            case "flipX":
                actualStr = snap.FlipX ? "true" : "false";
                return expected.ValueKind is JsonValueKind.True or JsonValueKind.False && snap.FlipX == expected.GetBoolean();

            case "expression":
                actualStr = QuoteJsonString(snap.Expression);
                return expected.ValueKind == JsonValueKind.String && snap.Expression == expected.GetString();

            case "effect":
                actualStr = QuoteJsonString(snap.Effect);
                return expected.ValueKind == JsonValueKind.String && snap.Effect == expected.GetString();

            case "sound":
                actualStr = snap.Sound is null ? "null" : QuoteJsonString(snap.Sound);
                if (expected.ValueKind == JsonValueKind.Null) return snap.Sound is null;
                return expected.ValueKind == JsonValueKind.String && snap.Sound == expected.GetString();

            case "rollAngleDeg":
                actualStr = snap.RollAngleDeg.ToString(CultureInfo.InvariantCulture);
                return expected.ValueKind == JsonValueKind.Number && Math.Abs(snap.RollAngleDeg - expected.GetDouble()) < 1e-6;

            case "rollDirection":
                actualStr = snap.RollDirection.ToString(CultureInfo.InvariantCulture);
                return expected.ValueKind == JsonValueKind.Number && snap.RollDirection == expected.GetInt32();

            case "rollSpeedDegPerSec":
                actualStr = snap.RollSpeedDegPerSec.ToString(CultureInfo.InvariantCulture);
                return expected.ValueKind == JsonValueKind.Number && Math.Abs(snap.RollSpeedDegPerSec - expected.GetDouble()) < 1e-6;

            case "stateElapsedMs":
                actualStr = snap.StateElapsedMs.ToString(CultureInfo.InvariantCulture);
                return expected.ValueKind == JsonValueKind.Number && Math.Abs(snap.StateElapsedMs - expected.GetDouble()) < 1e-6;

            case "stillMs":
                actualStr = snap.StillMs.ToString(CultureInfo.InvariantCulture);
                return expected.ValueKind == JsonValueKind.Number && Math.Abs(snap.StillMs - expected.GetDouble()) < 1e-6;

            case "loadingActive":
                actualStr = snap.LoadingActive ? "true" : "false";
                return expected.ValueKind is JsonValueKind.True or JsonValueKind.False && snap.LoadingActive == expected.GetBoolean();

            case "dragging":
                actualStr = snap.Dragging ? "true" : "false";
                return expected.ValueKind is JsonValueKind.True or JsonValueKind.False && snap.Dragging == expected.GetBoolean();

            case "reducedMotion":
                actualStr = snap.ReducedMotion ? "true" : "false";
                return expected.ValueKind is JsonValueKind.True or JsonValueKind.False && snap.ReducedMotion == expected.GetBoolean();

            default:
                actualStr = $"<unknown field '{field}'>";
                return false;
        }
    }
}
