import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type { PulseManifest, PulsePlayer } from "../../api/types";
import { MetersPanel } from "./MetersPanel";
import { Scrubber } from "./Scrubber";
import type { PulseMeter } from "./types";

const player = (objectId: number, displayName: string, team: string, shirtNumber: number): PulsePlayer => ({
  objectId, displayName, team, shirtNumber, role: "CM", firstIndex: 0, lastIndex: 100, detectedShare: 0.5,
});
const meter = (objectId: number, distanceM: number, extra: Partial<PulseMeter> = {}): PulseMeter => ({
  objectId, onPitch: true, estimated: false, distanceM, hsrDistanceM: 10, sprintDistanceM: 2, hsrEfforts: 1, sprintEfforts: 0,
  accels: 1, decels: 2, speedMs: 5, peakSpeedMs: 8, estimatedDistanceM: 0, ...extra,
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
    events: [{ index: 0, kind: "kick-off", label: "Kick-off", objectId: null }, { index: 320, kind: "sprint", label: "Sprint: Sipho Ndlovu, 31.0 km/h", objectId: 1 }],
  } as unknown as PulseManifest;
  const hud = { index: 120, clockS: 12, period: 1, playing: false, speed: 1, ended: false };

  it("jumps to an event and selects the sprinter", async () => {
    const onSeek = vi.fn();
    const onEvent = vi.fn();
    render(<Scrubber manifest={manifest} hud={hud} onPlay={() => {}} onPause={() => {}} onSeek={onSeek} onSpeed={() => {}} onEvent={onEvent} />);
    await userEvent.click(screen.getByRole("button", { name: /Sprint: Sipho Ndlovu/ }));
    expect(onSeek).toHaveBeenCalledWith(32);
    expect(onEvent).toHaveBeenCalledWith(1);
    expect(screen.getByText("00:12")).toBeInTheDocument();
  });

  it("offers 1×, 4× and 16×", async () => {
    const onSpeed = vi.fn();
    render(<Scrubber manifest={manifest} hud={hud} onPlay={() => {}} onPause={() => {}} onSeek={() => {}} onSpeed={onSpeed} onEvent={() => {}} />);
    await userEvent.click(screen.getByRole("button", { name: "16×" }));
    expect(onSpeed).toHaveBeenCalledWith(16);
    expect(screen.getByRole("slider", { name: "Replay position" })).toHaveAttribute("aria-valuetext", "0:12 of 1:39 playing time");
  });
});
