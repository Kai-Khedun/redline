import { describe, expect, it } from "vitest";
import { formatClock, formatReplayTime, lightning, nearest, speedZone, sprintBolt, teamShape } from "./geometry";
import { PlaybackClock, ReplayBuffer, unpackFrame } from "./replayBuffer";
import type { PulseBatch, PulseFrame } from "./types";

const frame = (i: number, x: number, speed = 6): PulseFrame => ({ i, b: [x, 0, 0.1, 1], p: [7, x, 2, 1, speed, 9, -x, -2, 0, -1] });
const batch = (frames: PulseFrame[], reset = false): PulseBatch => ({
  index: frames.at(-1)?.i ?? 0, clockS: 0, period: 1, playing: true, speed: 1, ended: false, reset, frames, meters: [], cutaway: null,
});

describe("unpackFrame", () => {
  it("reads five numbers per player and the ball", () => {
    const f = unpackFrame(frame(3, 10));
    expect(f.players.get(7)).toEqual({ x: 10, y: 2, detected: true, speed: 6 });
    expect(f.players.get(9)).toEqual({ x: -10, y: -2, detected: false, speed: null }); // −1 = unknown speed
    expect(f.ball).toEqual({ x: 10, y: 0, z: 0.1, detected: true });
  });
});

describe("ReplayBuffer", () => {
  it("interpolates between consecutive frames", () => {
    const buffer = new ReplayBuffer();
    buffer.push(batch([frame(10, 0), frame(11, 1)]));
    expect(buffer.sample(10.25)!.players.get(7)!.x).toBeCloseTo(0.25);
    expect(buffer.sample(10.5)!.ball!.x).toBeCloseTo(0.5);
  });

  it("holds the last frame across a gap instead of drawing a line through it", () => {
    const buffer = new ReplayBuffer();
    buffer.push(batch([frame(10, 0), frame(50, 40)])); // 4 s cut-away between them
    expect(buffer.sample(30)!.players.get(7)!.x).toBe(0);
  });

  it("builds a trail that stops at a gap", () => {
    const buffer = new ReplayBuffer();
    buffer.push(batch([frame(1, 0), frame(5, 4), frame(6, 5), frame(7, 6)]));
    const trail = buffer.trail(7, 7, 30);
    expect(trail.map((p) => p.x)).toEqual([4, 5, 6, 6]); // frames 5–7 + the head; frame 1 is before the gap
  });

  it("starts again after a reset (seek)", () => {
    const buffer = new ReplayBuffer();
    buffer.push(batch([frame(10, 0), frame(11, 1)]));
    buffer.push(batch([frame(500, 3)], true));
    expect(buffer.size).toBe(1);
    expect(buffer.latestIndex).toBe(500);
  });

  it("keeps only the newest frames", () => {
    const buffer = new ReplayBuffer(5);
    buffer.push(batch(Array.from({ length: 12 }, (_, i) => frame(i, i))));
    expect(buffer.size).toBe(5);
  });
});

describe("PlaybackClock", () => {
  it("eases into slow motion without jumping, then runs evenly at a quarter of the speed", () => {
    const clock = new PlaybackClock(10);
    clock.snap(97.5); // where it sits at normal speed: a quarter of a second behind frame 100
    clock.tick(0, 100, true, 0.25);
    const at: number[] = [];
    for (let ms = 10; ms <= 6000; ms += 10) at.push(clock.tick(ms, 100 + Math.floor(ms / 400), true, 0.25)); // 2.5 frames a second arrive
    const steps = at.slice(1).map((v, i) => (v - at[i]!) * 100); // frames a second
    expect(Math.max(...steps)).toBeLessThan(4);
    expect(Math.min(...steps)).toBeGreaterThan(1.9);
    expect(at.at(-1)! - at[299]!).toBeCloseTo(7.5, -0.5); // the last three seconds: 7.5 frames, give or take a frame
  });

  it("runs at speed × frame rate, a little behind the newest frame", () => {
    const clock = new PlaybackClock(10);
    clock.snap(100);
    clock.tick(0, 110, true, 1);
    const index = clock.tick(100, 110, true, 1); // 0.1 s at 10 fps = 1 frame, plus easing toward 110 − 2.5
    expect(index).toBeGreaterThan(100.9);
    expect(index).toBeLessThan(110);
  });

  it("snaps after a jump and when paused", () => {
    const clock = new PlaybackClock(10);
    clock.tick(0, 100, true, 1);
    expect(clock.tick(100, 900, true, 1)).toBeCloseTo(900 - 2.5); // cut-away skip: more than 1 s out → snap
    expect(clock.tick(200, 950, false, 1)).toBe(950);
  });
});

describe("geometry", () => {
  it("speed zones come from the thresholds", () => {
    const t = { hsrThresholdMs: 5.5, sprintThresholdMs: 7 };
    expect(speedZone(5.5, t)).toBe("low");
    expect(speedZone(6, t)).toBe("hsr");
    expect(speedZone(7.1, t)).toBe("sprint");
    expect(speedZone(null, t)).toBe("low");
  });

  it("lightning needs a camera-seen sprint lasting the sprint dwell, like the sprint meter", () => {
    const t = { sprintThresholdMs: 7, sprintMinDwellS: 1 };
    const run = (n: number, speed: number, detected = true) => Array.from({ length: n }, () => ({ speed, detected }));
    expect(sprintBolt(run(11, 8), 10, t)).toHaveLength(11);              // 1 s at 10 Hz = 11 points spanning it
    expect(sprintBolt(run(10, 8), 10, t)).toBeNull();                    // 0.9 s: not a sprint yet
    expect(sprintBolt([...run(10, 8), { speed: 8, detected: false }], 10, t)).toBeNull(); // off camera: no bolt
    expect(sprintBolt([...run(5, 8), ...run(6, 6.9)], 10, t)).toBeNull();
  });

  it("team shape is the hull area", () => {
    // A 10 × 20 m rectangle with one player inside: area 200 m².
    const shape = teamShape([[0, 0], [10, 0], [10, 20], [0, 20], [5, 5]]);
    expect(shape!.areaM2).toBeCloseTo(200);
    expect(shape!.hull).toHaveLength(4);
    expect(teamShape([[0, 0], [1, 1]])).toBeNull();
  });

  it("finds the nearest opponent", () => {
    const result = nearest({ x: 0, y: 0 }, [{ x: 3, y: 4, id: 1 }, { x: 10, y: 0, id: 2 }]);
    expect(result!.item.id).toBe(1);
    expect(result!.distanceM).toBe(5);
    expect(nearest({ x: 0, y: 0 }, [])).toBeNull();
  });

  it("formats clocks", () => {
    expect(formatClock(2700)).toBe("45:00");
    expect(formatClock(5775.4)).toBe("96:15");
    expect(formatReplayTime(605, 10)).toBe("1:00");
  });

  it("lightning keeps the ends and jitters the middle", () => {
    const path = [{ x: 0, y: 0 }, { x: 1, y: 0 }, { x: 2, y: 0 }];
    const bolt = lightning(path, 0.5, 1);
    expect(bolt[0]).toEqual(path[0]);
    expect(bolt[2]).toEqual(path[2]);
    expect(Math.abs(bolt[1]?.y ?? 99)).toBeLessThanOrEqual(0.5);
  });
});
