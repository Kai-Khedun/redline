import { describe, expect, it } from "vitest";
import { along, swarm } from "./swarm";

describe("swarm", () => {
  it("puts a ratio in its true place, and one off the scale at the edge", () => {
    expect(along(0.55)).toBe(0);
    expect(along(1.05)).toBeCloseTo(0.5, 10); // halfway between 0.55 and 1.55
    expect(along(9)).toBe(1);
  });

  it("never overlaps two dots, and never moves one sideways to avoid it", () => {
    const dots = Array.from({ length: 24 }, (_, i) => ({ id: i, ratio: 1 + (i % 4) * 0.01 }));
    const placed = swarm(dots, 600, 30);
    for (const a of placed) {
      expect(a.x).toBeCloseTo(15 + along(dots[a.id]!.ratio) * 570, 10);
      for (const b of placed) {
        if (a.id !== b.id && a.row === b.row) expect(Math.abs(a.x - b.x)).toBeGreaterThanOrEqual(30);
      }
    }
  });

  it("fills the middle row first, then the rows beside it", () => {
    expect(swarm([1, 2, 3, 4, 5].map((id) => ({ id, ratio: 1 })), 600, 30).map((p) => p.row)).toEqual([0, -1, 1, -2, 2]);
  });
});
