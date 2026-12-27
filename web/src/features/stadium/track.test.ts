import { describe, expect, it } from "vitest";
import type { Run } from "../../api/types";
import { LiveStage } from "../live/useLive";
import { Playback } from "../runs/playback";
import { Track, fitToPitch, place, sizeNote } from "./track";

function track(points: [t: number, x: number, y: number][]) {
  const t = new Track(1, "Kai", "#fff");
  points.forEach(([time, x, y]) => t.points.push({ t: time, x, y, kmh: 10 }));
  return t;
}

describe("a dot between its points", () => {
  it("is halfway along at half the time", () => {
    expect(track([[0, 0, 0], [2, 10, 4]]).at(1)).toMatchObject({ x: 5, y: 2 });
  });

  it("waits where it stopped during a pause, and the pause adds no distance", () => {
    const t = track([[0, 0, 0], [1, 3, 0], [60, 100, 0], [61, 103, 0]]);
    t.breaks.add(2);
    expect(t.at(30)).toMatchObject({ x: 3 });
    expect(t.distanceAt(61)).toBe(6); // 3 m before the pause, 3 m after it
  });

  it("isn't anywhere before its first point", () => {
    expect(track([[5, 0, 0]]).at(4)).toBeNull();
  });
});

describe("fitting a run on the pitch", () => {
  it("keeps a small run at true size, in the middle", () => {
    const fit = fitToPitch([{ x: 100, y: 0 }, { x: 140, y: 10 }]);
    expect(sizeNote(fit)).toBe("True size");
    expect(place(fit, 120, 5)).toEqual([0, 0]);
  });

  it("turns a long run along the pitch and says how much it shrank", () => {
    // 940 m north to south: half is 470 m, ten times the 47 m of room.
    const fit = fitToPitch([{ x: 0, y: 0 }, { x: 0, y: 940 }]);
    expect(fit.turned).toBe(true);
    expect(sizeNote(fit)).toBe("Shrunk to fit: 1 m here is 10 m in real life");
    expect(place(fit, 0, 940)[0]).toBeCloseTo(47);
  });
});

const RUN: Run = {
  id: null, name: "Test", source: "Gpx", recordedOn: null, durationS: 40, movingS: 40, distanceM: 120, fastestKmh: 20, fastestStartS: 20, sampleRateHz: 1, accuracyM: null,
  sprintsReliable: false, hsrM: null, sprints: null, droppedFixes: 0, note: "",
  path: { t: Array.from({ length: 41 }, (_, i) => i), x: Array.from({ length: 41 }, (_, i) => i * 3), y: Array.from({ length: 41 }, () => 0), kmh: Array.from({ length: 41 }, () => 10.8), breaks: [0] },
};

describe("playing a run", () => {
  it("plays at the chosen speed and stops at the end", () => {
    const p = new Playback(RUN);
    p.setRate(8);
    p.advance(1);
    expect(p.view()).toMatchObject({ t: 8, metres: 24, playing: true });
    p.advance(100);
    expect(p.view()).toMatchObject({ t: 40, playing: false });
  });

  it("shows the fastest five seconds in real time, with a run-up, then stops", () => {
    const p = new Playback(RUN);
    p.showFastest();
    expect(p.view()).toMatchObject({ t: 15, rate: 1, following: true, playing: true });
    p.advance(13);
    expect(p.view().playing).toBe(false);
  });
});

describe("live runners", () => {
  const runner = { id: 1, name: "Kai", colour: 0, x: 0, y: 0, accuracyM: 5, kmh: 9, distanceM: 0, fastestKmh: null, elapsedS: 0, isTest: false, signalLost: false, number: null };

  it("zooms out for someone who leaves the pitch, and forgets a runner who leaves", () => {
    const stage = new LiveStage();
    stage.receive(runner);
    for (let i = 1; i <= 40; i++) stage.receive({ ...runner, x: 94, elapsedS: i });
    expect(stage.model.fit.scale).toBeCloseTo(0.5, 2); // 94 m out, 47 m of room
    stage.follow(1);
    stage.remove(1);
    expect(stage.model.tracks.size).toBe(0);
    expect(stage.model.followId).toBeNull();
  });

  it("keeps positions in order when two arrive in the same second", () => {
    const stage = new LiveStage();
    [0, 1, 1, 1, 2].forEach((elapsedS) => stage.receive({ ...runner, elapsedS }));
    const times = stage.model.tracks.get(1)!.points.map((p) => p.t);
    expect(times).toEqual([...times].sort((a, b) => a - b));
    expect(new Set(times).size).toBe(5);
  });
});
