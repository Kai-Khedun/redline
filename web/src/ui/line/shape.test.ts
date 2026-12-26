import { describe, expect, it } from "vitest";
import type { UsualPoint } from "../../api/types";
import { SAMPLES, between, paths, shapeOf, smooth } from "./shape";
import { describe as inWords } from "./YourLine";

const day = (n: number) => `2026-12-${String(n).padStart(2, "0")}`;
const point = (n: number, value: number | null, low: number | null = 0, high: number | null = 10): UsualPoint => ({
  date: day(n), value, low, high,
  side: value === null || low === null || high === null ? null : value < low ? "Below" : value > high ? "Above" : "Inside",
});

describe("your line", () => {
  it("goes exactly through what was measured and never swings past it", () => {
    const xs = [0, 1, 2, 3, 4];
    const ys = [5, 5, 1, 1, 9];
    const curve = smooth(xs, ys);
    xs.forEach((x, i) => expect(curve(x)).toBeCloseTo(ys[i]!, 9));
    for (let x = 0; x <= 4; x += 0.01) {
      const i = Math.min(3, Math.floor(x));
      expect(curve(x)).toBeGreaterThanOrEqual(Math.min(ys[i]!, ys[i + 1]!) - 1e-9);
      expect(curve(x)).toBeLessThanOrEqual(Math.max(ys[i]!, ys[i + 1]!) + 1e-9);
    }
  });

  it("leaves a gap where a day is missing, and glows at the newest measurement, not at today", () => {
    const shape = shapeOf([point(1, 5), point(2, 6), point(3, null), point(4, 7), point(5, null)], "Below")!;
    const at = (n: number) => shape.line[Math.round(((n - 1) / 4) * (SAMPLES - 1))];
    expect(at(1.5)).toBe(1);
    expect(at(3)).toBe(0);   // nothing was measured on the 3rd…
    expect(at(4.5)).toBe(0); // …and nothing after the 4th
    expect(shape.end.x).toBeCloseTo(0.75, 9);
    expect(shape.dots.map((d) => d.point.date)).toEqual([day(1), day(2), day(4)]);
  });

  it("marks only the side that needs a look", () => {
    const points = [point(1, 5), point(2, -5), point(3, 5), point(4, 15)];
    expect(shapeOf(points, "Below")!.dots.map((d) => d.out)).toEqual([false, true, false, false]);
    expect(shapeOf(points, "Above")!.dots.map((d) => d.out)).toEqual([false, false, false, true]);
    expect(shapeOf(points, "Above")!.end.out).toBe(1);
  });

  it("draws nothing until there is a usual range", () => {
    expect(shapeOf([point(1, 5, null, null), point(2, 6, null, null)], "Below")).toBeNull();
    expect(shapeOf([], "Below")).toBeNull();
    // A range that starts later is only drawn from there.
    const shape = shapeOf([point(1, 5, null, null), point(2, 5, null, null), point(3, 6), point(4, 7), point(5, 7)], "Below")!;
    expect(shape.band[0]).toBe(0);
    expect(shape.band[SAMPLES - 1]).toBe(1);
  });

  it("flows from one line into another", () => {
    const a = shapeOf([point(1, 2), point(2, 2)], "Below")!;
    const b = shapeOf([point(1, 8), point(2, -8)], "Below")!;
    expect([...between(a, b, 0).value]).toEqual([...a.value]);
    expect([...between(a, b, 1).value]).toEqual([...b.value]);
    expect(between(a, b, 0.5).end.y).toBeCloseTo((a.end.y + b.end.y) / 2, 6);
  });

  it("has the same drawing without WebGL, in two colours that touch", () => {
    const { inside, outside, band } = paths(shapeOf([point(1, 5), point(2, 5), point(3, -5), point(4, -5)], "Below")!, 300, 100);
    expect(inside.startsWith("M0.0 ")).toBe(true);
    expect(outside.endsWith(`L300.0 ${outside.split(" ").at(-1)}`)).toBe(true);
    expect(inside.split("L").at(-1)).toBe(outside.slice(1).split("L")[0]); // the end of one is the start of the other
    expect(band.endsWith("Z")).toBe(true);
  });

  it("says in words what it shows", () => {
    const line = { key: "mornings", level: "Red", availability: "Available", text: "Morning answers much lower than usual", reason: "", numbers: true, have: 28, need: 14, unit: "SD" };
    expect(inWords({ ...line, points: [point(1, 5), point(2, -5), point(3, null)] })).toBe("Morning answers much lower than usual. 1 of the 2 days shown was below the usual range.");
    expect(inWords({ ...line, key: "training", text: "Training about as much as usual", points: [point(1, 5), point(2, 5)] })).toBe("Training about as much as usual. 0 of the 2 days shown were above the usual range.");
  });
});

describe("a line that runs into a plan", () => {
  const points = [point(1, 5), point(2, 6), point(3, 12), point(4, 7)];

  it("knows which days are planned, and puts the light on the day being looked at", () => {
    const shape = shapeOf(points, "Above", { today: day(2), at: day(3) })!;
    expect(shape.plan).toBeCloseTo(1 / 3, 9);
    expect(shape.dots.map((d) => d.planned)).toEqual([false, false, true, true]);
    expect(shape.end.x).toBeCloseTo(2 / 3, 9);
    expect(shape.end.out).toBe(1); // 12 is above that day's range
  });

  it("has nothing planned otherwise", () => {
    const shape = shapeOf(points, "Above")!;
    expect(shape.plan).toBeGreaterThan(1);
    expect(shape.dots.every((d) => !d.planned)).toBe(true);
    expect(shape.end.x).toBe(1);
  });
});
