import type { Run } from "../../api/types";

// Where a runner is at any moment, and how a run is laid out on the pitch. Plain maths, shared by replays and live phones.

export interface TrackPoint { t: number; x: number; y: number; kmh: number }

/** One dot on the stage and everything it has done so far. */
export class Track {
  readonly points: TrackPoint[] = [];
  /** Indexes that start again after a pause: no line is drawn to them. */
  readonly breaks = new Set<number>();
  accuracyM: number | null = null;

  constructor(
    readonly id: number,
    readonly name: string,
    readonly colour: string,
  ) {}

  /** Position and speed at a time, between the two nearest points. Null before the first point. */
  at(t: number): (TrackPoint & { index: number }) | null {
    const p = this.points;
    if (p.length === 0 || t < p[0]!.t) return null;
    let lo = 0;
    let hi = p.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (p[mid]!.t <= t) lo = mid;
      else hi = mid - 1;
    }
    const a = p[lo]!;
    const b = p[lo + 1];
    if (!b || this.breaks.has(lo + 1)) return { ...a, index: lo };
    const k = (t - a.t) / (b.t - a.t || 1);
    return { t, x: a.x + (b.x - a.x) * k, y: a.y + (b.y - a.y) * k, kmh: a.kmh + (b.kmh - a.kmh) * k, index: lo };
  }

  /** Distance covered by a time, in metres (pauses not bridged). */
  distanceAt(t: number): number {
    let sum = 0;
    for (let i = 1; i < this.points.length && this.points[i]!.t <= t; i++) {
      if (!this.breaks.has(i)) sum += Math.hypot(this.points[i]!.x - this.points[i - 1]!.x, this.points[i]!.y - this.points[i - 1]!.y);
    }
    return sum;
  }
}

/** Real metres to pitch metres: moved to the middle, turned so the long side runs along the pitch, shrunk if it's bigger. */
export interface Fit { cx: number; cy: number; turned: boolean; scale: number }

/** The room a run gets: just inside the touchlines. */
const ROOM_X_M = 47;
const ROOM_Y_M = 29;

export function fitToPitch(points: { x: number; y: number }[]): Fit {
  if (points.length === 0) return { cx: 0, cy: 0, turned: false, scale: 1 };
  let [x0, x1, y0, y1] = [Infinity, -Infinity, Infinity, -Infinity];
  for (const p of points) {
    x0 = Math.min(x0, p.x); x1 = Math.max(x1, p.x); y0 = Math.min(y0, p.y); y1 = Math.max(y1, p.y);
  }
  const turned = y1 - y0 > x1 - x0;
  const long = Math.max(turned ? y1 - y0 : x1 - x0, 1) / 2;
  const short = Math.max(turned ? x1 - x0 : y1 - y0, 1) / 2;
  return { cx: (x0 + x1) / 2, cy: (y0 + y1) / 2, turned, scale: Math.min(1, ROOM_X_M / long, ROOM_Y_M / short) };
}

export function place(fit: Fit, x: number, y: number): [number, number] {
  const dx = (x - fit.cx) * fit.scale;
  const dy = (y - fit.cy) * fit.scale;
  return fit.turned ? [dy, -dx] : [dx, dy];
}

/** "True size", or how much smaller than life the run is drawn. */
export function sizeNote(fit: Fit): string {
  return fit.scale > 0.99 ? "True size" : `Shrunk to fit: 1 m here is ${Math.round(1 / fit.scale)} m in real life`;
}

/** Colours for live runners. No red or amber: those mean something in Redline. */
export const RUNNER_COLOURS = ["#3dd9ff", "#d4ff3a", "#b388ff", "#ff8fc7", "#7dffb2", "#9fb7ff", "#ffe08a", "#e8edf2"] as const;

export function trackFromRun(run: Run): Track {
  const track = new Track(1, run.name, RUNNER_COLOURS[0]);
  run.path.t.forEach((t, i) => track.points.push({ t, x: run.path.x[i]!, y: run.path.y[i]!, kmh: run.path.kmh[i]! }));
  run.path.breaks.forEach((b) => b > 0 && track.breaks.add(b));
  track.accuracyM = run.accuracyM;
  return track;
}
