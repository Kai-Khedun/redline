// Cuts the short piece of open tracking data that plays on the landing page into public/opening-clip.json.
//
// Usage: node scripts/make-opening-clip.mjs      (reads ../data/tracking/skillcorner-2017461, SkillCorner open data, MIT)
//
// It looks for the 36 s window where all 22 players are tracked throughout, scored by how many positions the camera
// really saw plus how much sprinting there is, and keeps every second frame (10 fps to 5 fps). Positions are whole
// decimetres from the centre spot. No names or ids are written: only team and position on the pitch.
//
// It also picks the player the camera follows: the fastest over one second, counting only seconds the camera saw throughout.

import { readFileSync, writeFileSync } from "node:fs";
import { gunzipSync } from "node:zlib";

const DIR = "../data/tracking/skillcorner-2017461";
const SOURCE_FPS = 10;
const STEP = 2;
const WINDOW_S = 36;
const SPRINT_MS = 7; // the app's sprint threshold (25.2 km/h)

const manifest = JSON.parse(readFileSync(`${DIR}/manifest.json`, "utf8"));
const teamOf = new Map(manifest.players.map((p) => [String(p.objectId ?? p.id ?? p.object), p.team]));

const frames = new Map(); // frame -> { period, objects: Map(object -> [x, y, detected]) }
for (const line of gunzipSync(readFileSync(`${DIR}/frames.csv.gz`)).toString("utf8").split("\n").slice(1)) {
  if (!line) continue;
  const [frame, period, object, x, y, , detected] = line.split(",");
  let entry = frames.get(+frame);
  if (!entry) frames.set(+frame, (entry = { period, objects: new Map() }));
  entry.objects.set(object, [+x, +y, detected.trim() === "1" ? 1 : 0]);
}

const length = WINDOW_S * SOURCE_FPS;
const numbers = [...frames.keys()].sort((a, b) => a - b);
let best = null;
for (let i = 0; i + length < numbers.length; i += 20) {
  const start = numbers[i];
  if (numbers[i + length] - start !== length) continue; // a gap (broadcast cut-away) inside the window
  const first = frames.get(start);
  const ids = [...first.objects.keys()].filter((o) => o !== "0" && teamOf.has(o));
  if (ids.length !== 22) continue;
  let complete = true;
  let detected = 0;
  let sprinting = 0;
  for (let f = start; f < start + length && complete; f += 5) {
    const now = frames.get(f).objects;
    const later = frames.get(f + 5).objects;
    for (const id of ids) {
      const a = now.get(id);
      const b = later.get(id);
      if (!a || !b) { complete = false; break; }
      detected += a[2];
      if (a[2] && b[2] && Math.hypot(b[0] - a[0], b[1] - a[1]) * 2 > SPRINT_MS) sprinting++;
    }
  }
  if (!complete) continue;
  const share = detected / ((length / 5) * 22);
  const score = share + Math.min(sprinting, 60) / 60;
  if (!best || score > best.score) best = { start, ids, share, sprinting, score };
}
if (!best) throw new Error("no complete window found");

const players = best.ids.map((id) => {
  const path = [];
  for (let f = best.start; f < best.start + length; f += STEP) {
    const [x, y] = frames.get(f).objects.get(id);
    path.push(Math.round(x * 10), Math.round(y * 10));
  }
  return { home: teamOf.get(id) === "Home" ? 1 : 0, path };
});
const ball = [];
let last = [0, 0];
for (let f = best.start; f < best.start + length; f += STEP) {
  last = frames.get(f).objects.get("0") ?? last;
  ball.push(Math.round(last[0] * 10), Math.round(last[1] * 10));
}

let star = null;
best.ids.forEach((id, player) => {
  for (let f = best.start; f + SOURCE_FPS < best.start + length; f++) {
    const second = Array.from({ length: SOURCE_FPS + 1 }, (_, k) => frames.get(f + k).objects.get(id));
    if (!second.every((p) => p[2])) continue;
    const speedMs = Math.hypot(second[SOURCE_FPS][0] - second[0][0], second[SOURCE_FPS][1] - second[0][1]);
    if (!star || speedMs > star.speedMs) star = { player, atS: (f - best.start) / SOURCE_FPS + 0.5, speedMs };
  }
});
const clip = { fps: SOURCE_FPS / STEP, lengthM: manifest.pitchLengthM ?? 105, widthM: manifest.pitchWidthM ?? 68, source: "SkillCorner open data (MIT licence)", star: { player: star.player, atS: star.atS }, players, ball };
const json = JSON.stringify(clip);
writeFileSync("public/opening-clip.json", json);
console.log({ start: best.start, detectedShare: best.share.toFixed(2), sprintSamples: best.sprinting, star: `${(star.speedMs * 3.6).toFixed(1)} km/h at ${star.atS} s`, homePlayers: players.filter((p) => p.home).length, kB: Math.round(json.length / 1024) });
