using System.Globalization;
using System.Text.Json;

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
            return code != 0 ? code : RunActs(Path.Combine(Path.GetDirectoryName(testsPath)!, "acts.tests.json"));
        }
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

    private static bool AssertField(StateSnapshot snap, string field, JsonElement expected, out string actualStr, out string expectedStr)
    {
        expectedStr = expected.GetRawText();

        switch (field)
        {
            case "state":
                actualStr = JsonSerializer.Serialize(snap.State);
                return expected.ValueKind == JsonValueKind.String && snap.State == expected.GetString();

            case "direction":
                actualStr = JsonSerializer.Serialize(snap.Direction);
                return expected.ValueKind == JsonValueKind.String && snap.Direction == expected.GetString();

            case "canonicalView":
                actualStr = JsonSerializer.Serialize(snap.CanonicalView);
                return expected.ValueKind == JsonValueKind.String && snap.CanonicalView == expected.GetString();

            case "flipX":
                actualStr = snap.FlipX ? "true" : "false";
                return expected.ValueKind is JsonValueKind.True or JsonValueKind.False && snap.FlipX == expected.GetBoolean();

            case "expression":
                actualStr = JsonSerializer.Serialize(snap.Expression);
                return expected.ValueKind == JsonValueKind.String && snap.Expression == expected.GetString();

            case "effect":
                actualStr = JsonSerializer.Serialize(snap.Effect);
                return expected.ValueKind == JsonValueKind.String && snap.Effect == expected.GetString();

            case "sound":
                actualStr = snap.Sound is null ? "null" : JsonSerializer.Serialize(snap.Sound);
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
