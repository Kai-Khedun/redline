import { describe, expect, it } from "vitest";
import { chapterAt } from "./Film";
import { ClipClock, LOAD_LINE, LOAD_STORY, camera, lookAt, readClip } from "./filmScene";
import { cameraMatrix } from "./filmStadium";

describe("landing film", () => {
  it("measures distance and fast distance from the clip's positions", () => {
    // 11 frames at 5 fps = 2.2 s. One player at a steady 6 m/s (12 dm a frame), one standing still.
    // Every frame's speed is 6 m/s, so distance = 11 × 6 ÷ 5 = 13.2 m, all of it above 5.5 m/s.
    const run = Array.from({ length: 11 }, (_, i) => [i * 12, 0]).flat();
    const still = Array.from({ length: 11 }, () => [50, 50]).flat();
    const m = readClip({ fps: 5, lengthM: 105, widthM: 68, players: [{ home: 1, path: run }, { home: 0, path: still }], ball: run, star: { player: 0, atS: 1 } });
    expect(m.movers[0]!.metres).toBeCloseTo(13.2, 6);
    expect(m.movers[0]!.fastMetres).toBeCloseTo(13.2, 6);
    expect(m.movers[1]!.metres).toBe(0);
    expect(m.totalM).toBeCloseTo(13.2, 6);
    expect(m.star.peakKmh).toBeCloseTo(21.6, 6); // 6 m/s × 3.6
  });

  it("puts the point the camera looks at in the centre, and nearer things bigger", () => {
    const project = camera(lookAt([0, -100, 50], [0, 0, 0], 800, 500, 400));
    const centre = project(0, 0, 0)!;
    expect(centre.x).toBeCloseTo(500, 6);
    expect(centre.y).toBeCloseTo(400, 6);
    expect(project(0, -30, 0)!.scale).toBeGreaterThan(project(0, 30, 0)!.scale);
    expect(project(0, -200, 100)).toBeNull(); // behind the camera
  });

  it("puts the graphics chip's grass under the same pixels as the dots", () => {
    const view = lookAt([20, -90, 40], [5, 3, 0], 900, 640, 380);
    const matrix = cameraMatrix(view, 1200, 800);
    for (const [x, y, z] of [[0, 0, 0], [52.5, 34, 0], [-52.5, -34, 0], [10, 5, 20]] as const) {
      const clip = [0, 1, 2, 3].map((row) => matrix[row]! * x + matrix[4 + row]! * y + matrix[8 + row]! * z + matrix[12 + row]!);
      const expected = camera(view)(x, y, z)!;
      expect(((clip[0]! / clip[3]! + 1) / 2) * 1200).toBeCloseTo(expected.x, 2);
      expect(((1 - clip[1]! / clip[3]!) / 2) * 800).toBeCloseTo(expected.y, 2);
      expect(clip[2]!).toBeGreaterThan(-clip[3]!); // in front of the camera
    }
  });

  it("follows the scroll from one chapter's middle to the next", () => {
    const centres = [400, 1200, 2000];
    expect(chapterAt(centres, 100)).toBe(0);
    expect(chapterAt(centres, 800)).toBeCloseTo(0.5, 6);
    expect(chapterAt(centres, 1200)).toBeCloseTo(1, 6);
    expect(chapterAt(centres, 9000)).toBe(2);
    expect(chapterAt([], 500)).toBe(0); // a page without chapters
  });

  it("tells the load story with one value per dot, ending well above what he is used to", () => {
    expect(LOAD_STORY).toHaveLength(22);
    const [acute, chronic] = LOAD_STORY[21]!;
    expect(acute / chronic).toBeCloseTo(1.59, 2);
    // The same rule as in the app: more than 1.3 times what he is used to. 308 ÷ 208 = 1.48, 288 ÷ 213 = 1.35, 403 ÷ 253 = 1.59.
    expect(LOAD_LINE.dots.flatMap((dot, day) => (dot.out ? [day] : []))).toEqual([17, 19, 21]);
  });

  it("plays only the seconds around the sprint while the camera follows the star, and cuts there behind a fade", () => {
    const clock = new ClipClock(30, 36, 18);
    clock.advance(0.1, true); // 30 s is past the sprint: start fading out
    expect(clock.veil).toBeLessThan(1);
    for (let i = 0; i < 10; i++) clock.advance(0.1, true);
    expect(clock.clipS).toBeGreaterThanOrEqual(11); // 7 s before the sprint
    expect(clock.clipS).toBeLessThan(13);
    let latest = 0;
    for (let i = 0; i < 600; i++) { clock.advance(0.1, true); latest = Math.max(latest, clock.clipS); }
    expect(latest).toBeLessThanOrEqual(22.05); // 4 s after it
    expect(clock.veil).toBeGreaterThanOrEqual(0);
  });

  it("never shows a moment outside the clip", () => {
    const clock = new ClipClock(9, 36, 18);
    for (let i = 0; i < 1000; i++) {
      clock.advance(0.1, i % 200 > 100);
      expect(clock.clipS).toBeGreaterThanOrEqual(0);
      expect(clock.clipS).toBeLessThanOrEqual(36);
    }
  });
});
