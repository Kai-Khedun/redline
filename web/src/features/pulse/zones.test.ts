import { describe, expect, it } from "vitest";
import type { PulseMoment } from "../../api/types";
import { momentAt } from "./momentLight";
import { best, stepAt } from "./reel";
import type { PulseMeter } from "./types";
import { pulseRanges, zoneMetres, zoneOf } from "./zones";

const limits = { walkMaxSpeedMs: 2, jogMaxSpeedMs: 4, hsrThresholdMs: 5.5, sprintThresholdMs: 7 };

describe("speed zones", () => {
  it("puts a speed in its zone; a speed on the limit stays in the slower one", () => {
    expect([0, 2, 2.1, 4.5, 5.5, 5.6, 7, 9].map((v) => zoneOf(v, limits))).toEqual([0, 0, 1, 2, 2, 3, 3, 4]);
  });

  it("writes the ranges in km/h", () => {
    expect(pulseRanges(limits)).toEqual(["up to 7", "7–14", "14–20", "20–25", "over 25"]);
  });

  it("splits the distance so the five zones add up to it", () => {
    const meter = { distanceM: 1000, walkDistanceM: 300, jogDistanceM: 400, hsrDistanceM: 80, sprintDistanceM: 20 } as PulseMeter;
    expect(zoneMetres(meter)).toEqual([300, 400, 200, 80, 20]);
  });
});

describe("the reel", () => {
  const m = (kind: string, peakIndex: number, fromMs: number, toMs: number) => ({ kind, peakIndex, fromMs, toMs }) as PulseMoment;

  it("slows down around the hardest point and moves on after it", () => {
    expect([-3, -0.5, 0, 0.5, 2.2].map(stepAt)).toEqual([
      { slow: false, hit: false, over: false }, { slow: true, hit: false, over: false }, { slow: true, hit: true, over: false },
      { slow: false, hit: true, over: false }, { slow: false, hit: true, over: true },
    ]);
  });

  it("picks the biggest of each kind, in match order", () => {
    const all = [m("Stop", 10, 7, 2), m("Stop", 20, 7, 1), m("Sprint", 5, 7, 8), m("Sprint", 30, 7, 9), m("Burst", 15, 1, 6)];
    expect(best(all, 1).map((x) => x.peakIndex)).toEqual([15, 20, 30]);
  });

  it("lights the grass only just after a moment", () => {
    const all = [m("Stop", 100, 7, 2), m("Burst", 110, 1, 6)];
    expect(momentAt(all, 99.9, 10)).toBeNull();
    expect(momentAt(all, 105, 10)?.peakIndex).toBe(100);
    expect(momentAt(all, 112, 10)?.peakIndex).toBe(110);
    expect(momentAt(all, 130, 10)).toBeNull();
  });
});
