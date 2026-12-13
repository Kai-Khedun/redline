import { polygonArea, polygonHull } from "d3-polygon";
import type { PulseThresholds } from "../../api/types";

/** km/h from m/s. */
export const KMH_PER_MS = 3.6;

export type SpeedZone = "low" | "hsr" | "sprint";

/** Speed zone from the squad's thresholds (sent by the API, never hard-coded). */
export function speedZone(speedMs: number | null, t: Pick<PulseThresholds, "hsrThresholdMs" | "sprintThresholdMs">): SpeedZone {
  if (speedMs === null || speedMs <= t.hsrThresholdMs) return "low";
  return speedMs > t.sprintThresholdMs ? "sprint" : "hsr";
}

/** Trail colours, cool → hot: team colour below HSR, amber in HSR, electric volt when sprinting (brief §4.3). */
export const ZONE_COLOUR: Record<SpeedZone, string> = { low: "", hsr: "#ffb020", sprint: "#d4ff3a" };

export const TEAM_COLOUR = { Home: "#3dd9ff", Away: "#e8edf2" } as const;

/**
 * Sprint lightning follows the same rule as the sprint meter (an effort counts once it has lasted the sprint dwell) and
 * only fires on what the camera saw: the last `dwell` seconds of the trail must all be above the sprint threshold and
 * detected. Returns that stretch of trail to draw the bolt along, or null.
 */
export function sprintBolt<T extends { speed: number | null; detected: boolean }>(
  trail: T[],
  frameRateHz: number,
  t: Pick<PulseThresholds, "sprintThresholdMs" | "sprintMinDwellS">,
): T[] | null {
  const needed = Math.ceil(t.sprintMinDwellS * frameRateHz - 1e-9) + 1; // points spanning the dwell
  if (trail.length < needed) return null;
  const recent = trail.slice(-needed);
  return recent.every((p) => p.detected && p.speed !== null && p.speed > t.sprintThresholdMs) ? recent : null;
}

/** Team shape: the convex hull of the outfield players and its area in m² (null with fewer than 3 players). */
export function teamShape(points: [number, number][]): { hull: [number, number][]; areaM2: number } | null {
  if (points.length < 3) return null;
  const hull = polygonHull(points);
  if (!hull) return null;
  return { hull, areaM2: Math.abs(polygonArea(hull)) };
}

/** The closest of `others` to `from` (straight line, metres). */
export function nearest<T extends { x: number; y: number }>(from: { x: number; y: number }, others: T[]): { item: T; distanceM: number } | null {
  let best: { item: T; distanceM: number } | null = null;
  for (const item of others) {
    const d = Math.hypot(item.x - from.x, item.y - from.y);
    if (!best || d < best.distanceM) best = { item, distanceM: d };
  }
  return best;
}

/** Match clock "mm:ss" (minutes keep counting past 45/90, as on a broadcast). */
export function formatClock(clockS: number): string {
  const total = Math.max(0, Math.floor(clockS));
  return `${String(Math.floor(total / 60)).padStart(2, "0")}:${String(total % 60).padStart(2, "0")}`;
}

/** Replay time "m:ss" from a frame index. */
export function formatReplayTime(index: number, frameRateHz: number): string {
  const total = Math.max(0, Math.floor(index / frameRateHz));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

/**
 * A jagged copy of a path for sprint "lightning": each interior point is pushed sideways by up to `amplitude` metres.
 * `seed` changes every few frames so the bolt flickers; with reduced motion the caller keeps the seed fixed.
 */
export function lightning(points: { x: number; y: number }[], amplitude: number, seed: number): { x: number; y: number }[] {
  return points.map((p, i) => {
    const prev = points[i - 1];
    const next = points[i + 1];
    if (!prev || !next) return p; // the ends stay put
    const dx = next.x - prev.x;
    const dy = next.y - prev.y;
    const length = Math.hypot(dx, dy) || 1;
    const jitter = Math.sin((i + 1) * 12.9898 + seed * 78.233) * amplitude;
    return { x: p.x - (dy / length) * jitter, y: p.y + (dx / length) * jitter };
  });
}

/** Pitch markings as polylines in pitch metres (Laws of the Game dimensions; origin on the centre spot). */
export function pitchMarkings(lengthM: number, widthM: number): [number, number][][] {
  const L = lengthM / 2;
  const W = widthM / 2;
  const arc = (cx: number, cy: number, r: number, from: number, to: number, steps = 48): [number, number][] =>
    Array.from({ length: steps + 1 }, (_, i) => {
      const a = from + ((to - from) * i) / steps;
      return [cx + r * Math.cos(a), cy + r * Math.sin(a)];
    });
  const lines: [number, number][][] = [
    [[-L, -W], [L, -W], [L, W], [-L, W], [-L, -W]],
    [[0, -W], [0, W]],
    arc(0, 0, 9.15, 0, Math.PI * 2, 64),
    arc(0, 0, 0.25, 0, Math.PI * 2, 12),
  ];
  for (const s of [-1, 1]) {
    const goal = s * L;
    const box = s * (L - 16.5);
    const six = s * (L - 5.5);
    const spot = s * (L - 11);
    lines.push([[goal, -20.16], [box, -20.16], [box, 20.16], [goal, 20.16]]);
    lines.push([[goal, -9.16], [six, -9.16], [six, 9.16], [goal, 9.16]]);
    lines.push([[goal, -3.66], [goal + s * 2, -3.66], [goal + s * 2, 3.66], [goal, 3.66]]);
    lines.push(arc(spot, 0, 0.2, 0, Math.PI * 2, 10));
    // Penalty arc: the part of the 9.15 m circle round the spot that lies outside the box.
    const half = Math.acos(5.5 / 9.15);
    lines.push(s > 0 ? arc(spot, 0, 9.15, Math.PI - half, Math.PI + half, 24) : arc(spot, 0, 9.15, -half, half, 24));
    lines.push(arc(goal, -W, 1, s > 0 ? Math.PI / 2 : 0, s > 0 ? Math.PI : Math.PI / 2, 8));
    lines.push(arc(goal, W, 1, s > 0 ? Math.PI : -Math.PI / 2, s > 0 ? Math.PI * 1.5 : 0, 8));
  }
  return lines;
}
