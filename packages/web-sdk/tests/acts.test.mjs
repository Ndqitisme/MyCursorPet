/**
 * Golden scenarios of packages/core-spec/acts.tests.json (petting, rituals, pounce, startle).
 * `node tests/acts.test.mjs --print` shows what the engine does, for reviewing a deliberate rule change.
 */
import assert from "node:assert/strict";
import fs from "node:fs";
import { ActDirector } from "../dist/index.js";

const doc = JSON.parse(fs.readFileSync(new URL("../../core-spec/acts.tests.json", import.meta.url), "utf8"));

function play(sc) {
  let draws = 0;
  const director = new ActDirector(() => sc.random[draws++ % sc.random.length]);
  const events = [];
  let last = "null/false";
  let frame = 0;
  let leap = null;
  for (const leg of sc.legs) {
    const n = leg.ms / doc.frameMs;
    for (let k = 1; k <= n; k++, frame++) {
      const out = director.update(
        {
          dtMs: doc.frameMs, state: leg.state, stateElapsedMs: leg.stateElapsedMs + k * doc.frameMs, companion: sc.companion !== false, size: doc.size,
          pointerX: leg.from[0] + ((leg.to[0] - leg.from[0]) * k) / n, pointerY: leg.from[1] + ((leg.to[1] - leg.from[1]) * k) / n,
          petX: leg.pet[0], petY: leg.pet[1], petVx: leg.petVelocity[0], petVy: leg.petVelocity[1], targetX: leg.target[0], targetY: leg.target[1],
        },
        doc.durations
      );
      const now = `${out.act}/${out.hold}`;
      if (now !== last) events.push({ frame, act: out.act, hold: out.hold });
      last = now;
      if (out.leap) leap = { x: +out.leap.x.toFixed(2), y: +out.leap.y.toFixed(2) };
    }
  }
  return { events, leap };
}

if (process.argv.includes("--print")) {
  for (const sc of doc.scenarios) console.log(sc.id, JSON.stringify(play(sc)));
} else {
  for (const sc of doc.scenarios) assert.deepEqual(play(sc), sc.expect, sc.id);
  console.log(`[@mycursorpet/web] ACTS PASS: ${doc.scenarios.length} scenarios`);
}
