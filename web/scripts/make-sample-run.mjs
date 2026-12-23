// Writes public/sample-run.gpx: a made-up six-minute training run, so visitors without a file can still try "Your run".
// Usage: node scripts/make-sample-run.mjs
//
// It copies what a phone would record: one position a second with a metre or two of wander. The route is invented and
// starts in the sea (0.5° S, 0.5° E), so it can't be mistaken for anyone's real run.

import { writeFileSync } from "node:fs";

const LEGS = [ // to (x, y) in metres at a speed in m/s
  [0, -26, 1.6], [-44, -26, 2.8], [-44, 26, 2.8], [44, 26, 3.0], [44, -26, 3.1], [0, -26, 3.0],
  [-40, 0, 3.2], [40, 0, 6.6], [44, 14, 1.4], [40, 22, 1.4], [-40, 22, 6.9], [-44, 6, 1.3], [-40, -6, 1.5], [40, -10, 7.3],
  [30, -24, 1.4], [0, 0, 2.6], [-20, 18, 3.4], [-34, 0, 3.6], [-20, -18, 3.6], [0, 0, 3.8], [20, 18, 3.8], [34, 0, 4.0], [20, -18, 4.0], [0, 0, 3.6], [0, -4, 1.2],
];
const LAT = -0.5;
const LON = 0.5;
const M_PER_DEG = 111195.08;
let seed = 7;
const random = () => ((seed = (seed * 16807) % 2147483647) / 2147483647) - 0.5;

const points = [];
let [x, y, speed] = [0, 0, 0];
let [wx, wy] = [0, 0];
for (const [tx, ty, target] of LEGS) {
  for (;;) {
    const left = Math.hypot(tx - x, ty - y);
    speed += Math.max(-2.2, Math.min(1.9, target - speed));
    if (left <= speed) break;
    x += ((tx - x) / left) * speed;
    y += ((ty - y) / left) * speed;
    wx = wx * 0.9 + random() * 0.5; // slow drift, like real GPS error
    wy = wy * 0.9 + random() * 0.5;
    points.push([x + wx, y + wy]);
  }
}
const start = Date.UTC(2026, 11, 20, 6, 0, 0);
const body = points.map(([px, py], i) =>
  `<trkpt lat="${(LAT + py / M_PER_DEG).toFixed(7)}" lon="${(LON + px / (M_PER_DEG * Math.cos((LAT * Math.PI) / 180))).toFixed(7)}"><time>${new Date(start + i * 1000).toISOString().replace(".000", "")}</time></trkpt>`).join("\n");
writeFileSync("public/sample-run.gpx", `<?xml version="1.0" encoding="UTF-8"?>\n<gpx version="1.1" creator="Redline sample" xmlns="http://www.topografix.com/GPX/1/1"><trk><name>Sample run</name><trkseg>\n${body}\n</trkseg></trk></gpx>\n`);
console.log(`${points.length} s`);
