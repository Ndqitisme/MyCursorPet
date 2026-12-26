/**
 * Golden scenarios of packages/core-spec/toy.tests.json (the thrown toy).
 * `node tests/toy.test.mjs --write` records what the engine does, for a deliberate rule change.
 */
import assert from "node:assert/strict";
import fs from "node:fs";
import { ThrowToy } from "../dist/index.js";

const file = new URL("../../core-spec/toy.tests.json", import.meta.url);
const doc = JSON.parse(fs.readFileSync(file, "utf8"));
const r2 = (v) => Math.round(v * 100) / 100 + 0;

function play(sc) {
  let draws = 0;
  const toy = new ThrowToy(() => sc.random[draws++ % sc.random.length]);
  const unit = sc.unit ?? 1;
  const [offsetX, offsetY] = doc.offset.map((v) => v * unit);
  let petX = sc.legs[0].from[0] + offsetX;
  let petY = sc.legs[0].from[1] + offsetY;
  const events = [];
  const path = [];
  let last = JSON.stringify([false, false, null]);
  let frame = 0;
  for (const leg of sc.legs) {
    if (leg.do === "toss") toy.toss(...leg.from, unit);
    else if (leg.do) toy[leg.do]();
    const n = leg.ms / doc.frameMs;
    for (let k = 1; k <= n; k++, frame++) {
      const pointerX = leg.from[0] + ((leg.to[0] - leg.from[0]) * k) / n;
      const pointerY = leg.from[1] + ((leg.to[1] - leg.from[1]) * k) / n;
      const out = toy.update({
        dtMs: doc.frameMs, unit, size: doc.size * unit, radius: doc.radius * unit, pointerX, pointerY, down: leg.down === true,
        petX, petY, offsetX, offsetY, canChase: sc.canChase !== false, bounds: doc.bounds,
      });
      petX += ((out.look?.x ?? pointerX) + offsetX - petX) * doc.petFollow;
      petY += ((out.look?.y ?? pointerY) + offsetY - petY) * doc.petFollow;
      const now = [out.held, out.look !== null, out.paw];
      if (JSON.stringify(now) !== last) events.push([frame, ...now]);
      last = JSON.stringify(now);
      if (frame % 16 === 0) path.push([out.x, out.y, out.spin, ...(out.look ? [out.look.x, out.look.y] : [])].map(r2));
    }
  }
  return { events, path };
}

if (process.argv.includes("--write")) {
  for (const sc of doc.scenarios) sc.expect = play(sc);
  const text = JSON.stringify(doc, null, 1).replace(/\[[^[\]{}]*\]/g, (m) => m.replace(/\s+/g, " ").replace("[ ", "[").replace(" ]", "]"));
  fs.writeFileSync(file, text + "\n");
} else {
  for (const sc of doc.scenarios) {
    const got = play(sc);
    assert.deepEqual(got.events, sc.expect.events, sc.id);
    assert.equal(got.path.length, sc.expect.path.length, sc.id);
    got.path.forEach((p, k) => p.forEach((v, j) => assert.ok(Math.abs(v - sc.expect.path[k][j]) <= 0.02, `${sc.id} path ${k}: ${p} / ${sc.expect.path[k]}`)));
  }
  console.log(`[@mycursorpet/web] TOY PASS: ${doc.scenarios.length} scenarios`);
}
