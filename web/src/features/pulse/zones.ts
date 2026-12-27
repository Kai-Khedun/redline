import type { PulseThresholds } from "../../api/types";
import { KMH_PER_MS } from "./geometry";
import type { PulseMeter } from "./types";

/** The five speed zones, slow to fast. Blue gets lighter up to running; amber and volt mark the two that wear players out. */
export const ZONES = [
  { key: "walk", label: "Walking", colour: "#3c6d87" },
  { key: "jog", label: "Jogging", colour: "#3596cf" },
  { key: "run", label: "Running", colour: "#3dd9ff" },
  { key: "fast", label: "High speed", colour: "#ffb020" },
  { key: "sprint", label: "Sprinting", colour: "#d4ff3a" },
] as const;

type Limits = Pick<PulseThresholds, "walkMaxSpeedMs" | "jogMaxSpeedMs" | "hsrThresholdMs" | "sprintThresholdMs">;

/** The speeds between the zones (m/s), slow to fast. They come from the API, never from here. */
const limits = (t: Limits) => [t.walkMaxSpeedMs, t.jogMaxSpeedMs, t.hsrThresholdMs, t.sprintThresholdMs];

/** Which zone a speed belongs to (0–4). A speed exactly on a limit still belongs to the slower zone. */
export function zoneOf(speedMs: number, t: Limits): number {
  const above = limits(t).findIndex((limit) => speedMs <= limit);
  return above === -1 ? ZONES.length - 1 : above;
}

/** "up to 7", "7–14", … in km/h. Whole numbers: the exact limits are in the science view. */
export function zoneRanges(kmhLimits: number[]): string[] {
  const whole = kmhLimits.map((v) => String(Math.round(v)));
  return [`up to ${whole[0]}`, ...whole.slice(1).map((to, i) => `${whole[i]}–${to}`), `over ${whole.at(-1)}`];
}

export const pulseRanges = (t: Limits) => zoneRanges(limits(t).map((ms) => ms * KMH_PER_MS));

/**
 * A player's metres in each zone. The engine counts walking, jogging, high-speed running and sprinting; running is what is
 * left, so the five always add up to the distance (and a run too short to count as an effort isn't lost).
 */
export function zoneMetres(m: PulseMeter): number[] {
  const run = Math.max(0, m.distanceM - m.walkDistanceM - m.jogDistanceM - m.hsrDistanceM - m.sprintDistanceM);
  return [m.walkDistanceM, m.jogDistanceM, run, m.hsrDistanceM, m.sprintDistanceM];
}
