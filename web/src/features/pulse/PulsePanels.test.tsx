import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type { PulseManifest, PulseMoment, PulsePlayer } from "../../api/types";
import { MetersPanel } from "./MetersPanel";
import { Moments } from "./Moments";
import type { Reel } from "./reel";
import { Scrubber } from "./Scrubber";
import type { PulseMeter } from "./types";

const player = (objectId: number, displayName: string, team: string, shirtNumber: number): PulsePlayer => ({
  objectId, displayName, team, shirtNumber, role: "CM", firstIndex: 0, lastIndex: 100, detectedShare: 0.5,
});
const meter = (objectId: number, distanceM: number, extra: Partial<PulseMeter> = {}): PulseMeter => ({
  objectId, onPitch: true, estimated: false, distanceM, hsrDistanceM: 10, sprintDistanceM: 2, hsrEfforts: 1, sprintEfforts: 0,
  accels: 1, decels: 2, speedMs: 5, peakSpeedMs: 8, estimatedDistanceM: 0, walkDistanceM: 0, jogDistanceM: 0, ...extra,
});
const players = [player(1, "Sipho Ndlovu", "Home", 8), player(2, "Thabo Mkhize", "Home", 9), player(3, "Kestrels #10", "Away", 10)];

describe("MetersPanel", () => {
  const rows = () => screen.getAllByRole("row").slice(1).map((r) => within(r).getAllByRole("cell")[0]?.textContent ?? "");

  it("sorts by distance (most first), shows the home side, and re-sorts on click", async () => {
    render(<MetersPanel players={players} meters={[meter(1, 500), meter(2, 900), meter(3, 700)]} selectedId={null} onSelect={() => {}}
      homeTeam="Durban Breakers FC" awayTeam="Karoo Kestrels" />);
    expect(rows()).toEqual(["9Thabo Mkhize", "8Sipho Ndlovu"]);
    await userEvent.click(screen.getByRole("button", { name: /Dist m/ }));
    expect(rows()).toEqual(["8Sipho Ndlovu", "9Thabo Mkhize"]);
    await userEvent.click(screen.getByRole("button", { name: "Both" }));
    expect(rows()).toHaveLength(3);
  });

  it("marks extrapolated values as estimates and substituted players as off", () => {
    render(<MetersPanel players={players}
      meters={[meter(1, 500, { estimated: true, estimatedDistanceM: 155 }), meter(2, 900, { onPitch: false, speedMs: null, peakSpeedMs: null })]}
      selectedId={null} onSelect={() => {}} homeTeam="Home" awayTeam="Away" />);
    expect(screen.getByText("~500")).toBeInTheDocument();      // off camera right now
    expect(screen.getByText("off camera")).toBeInTheDocument();
    expect(screen.getByText("31% est.")).toBeInTheDocument();  // 155 of 500 m from extrapolated positions
    expect(screen.getByText("off the pitch")).toBeInTheDocument(); // substituted
    expect(screen.getAllByText("–")).toHaveLength(2);           // no speed now, no camera-seen peak
  });

  it("selects a player on click", async () => {
    const onSelect = vi.fn();
    render(<MetersPanel players={players} meters={[meter(1, 500)]} selectedId={null} onSelect={onSelect} homeTeam="Home" awayTeam="Away" />);
    await userEvent.click(screen.getByRole("button", { name: /Sipho Ndlovu/ }));
    expect(onSelect).toHaveBeenCalledWith(1);
  });
});

describe("Scrubber", () => {
  const manifest = {
    frameRateHz: 10, frameCount: 1000,
    coverage: [{ startIndex: 0, endIndex: 400 }, { startIndex: 600, endIndex: 999 }],
    periods: [{ period: 1, startIndex: 0, endIndex: 499, startClockS: 0 }, { period: 2, startIndex: 500, endIndex: 999, startClockS: 2700 }],
    events: [{ index: 0, kind: "kick-off", label: "Kick-off" }, { index: 500, kind: "second-half", label: "Second half" }],
    moments: [],
  } as unknown as PulseManifest;
  const hud = { index: 120, clockS: 12, period: 1, playing: false, speed: 1, ended: false };

  it("jumps to the second half", async () => {
    const onSeek = vi.fn();
    render(<Scrubber manifest={manifest} hud={hud} onPlay={() => {}} onPause={() => {}} onSeek={onSeek} onSpeed={() => {}} />);
    await userEvent.click(screen.getByRole("button", { name: "Second half" }));
    expect(onSeek).toHaveBeenCalledWith(50);
    expect(screen.getByText("00:12")).toBeInTheDocument();
  });

  it("offers slow motion, 1×, 4× and 16×", async () => {
    const onSpeed = vi.fn();
    render(<Scrubber manifest={manifest} hud={hud} onPlay={() => {}} onPause={() => {}} onSeek={() => {}} onSpeed={onSpeed} />);
    await userEvent.click(screen.getByRole("button", { name: "16×" }));
    expect(onSpeed).toHaveBeenCalledWith(16);
    await userEvent.click(screen.getByRole("button", { name: "¼× slow motion" }));
    expect(onSpeed).toHaveBeenLastCalledWith(0.25);
    expect(screen.getByRole("slider", { name: "Replay position" })).toHaveAttribute("aria-valuetext", "0:12 of 1:39 playing time");
  });
});

describe("Moments", () => {
  const moment = (kind: string, objectId: number, peakIndex: number, fromMs: number, toMs: number): PulseMoment => ({
    kind, objectId, peakIndex, startIndex: peakIndex - 5, endIndex: peakIndex + 8, clockS: peakIndex / 10, fromMs, toMs, durationS: 1.3, distanceM: 42, x: 0, y: 0, curveReachS: 4,
    speedCurveMs: [fromMs, null, toMs],
  });
  const manifest = { players, moments: [moment("Stop", 1, 700, 7, 1), moment("Sprint", 2, 1500, 7, 8.7), moment("Burst", 3, 27000, 1, 6)] } as unknown as PulseManifest;
  const reel = (): Reel => ({ moment: null, hit: false, left: 0, start: vi.fn(), stop: vi.fn() });

  it("says what happened in words and plays the one you press", async () => {
    const r = reel();
    render(<Moments manifest={manifest} reel={r} />);
    await userEvent.click(screen.getByRole("button", { name: /^Hard stop minute\s*2'\s*25 to 4 km\/h\s*in 1\.3 seconds\s*\d+ Sipho Ndlovu$/ }));
    expect(r.start).toHaveBeenCalledWith([manifest.moments[0]]);
    expect(screen.getByRole("button", { name: /^Sprint minute\s*3'\s*31\.3 km\/h\s*top speed in a 42 metre sprint\s*\d+ Thabo Mkhize$/ })).toBeInTheDocument();
  });

  it("shows one kind at a time and plays them all", async () => {
    const r = reel();
    render(<Moments manifest={manifest} reel={r} />);
    await userEvent.click(screen.getByRole("button", { name: "Bursts" }));
    expect(within(screen.getByRole("list", { name: "Moments" })).getAllByRole("listitem")).toHaveLength(1);
    await userEvent.click(screen.getByRole("button", { name: "Play all 1" }));
    expect(r.start).toHaveBeenCalledWith([manifest.moments[2]]);
  });
});
