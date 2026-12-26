import type { UsualPoint } from "../../api/types";

/** Every line is drawn from this many equally spaced samples, whatever it measures. So one line can flow into another. */
export const SAMPLES = 256;

/** Room above and below the highest and lowest thing on the line, as a share of its height. */
const MARGIN = 0.2;
const DAY_MS = 86_400_000;
/** Half the space between two samples: the line ends on the sample nearest to its last dot. */
const HALF_STEP = 0.5 / (SAMPLES - 1);
/** The colour turns over this share of the height once the line has left the range, never before. */
const TURNS_OVER = 0.03;

/** A line ready to draw. Heights and places go from 0 (bottom, left) to 1 (top, right). */
export interface Shape {
  value: Float32Array;
  low: Float32Array;
  high: Float32Array;
  /** How visible the line and the range are at each sample: 0 where nothing was measured or the range isn't known yet. */
  line: Float32Array;
  band: Float32Array;
  /** From 0 to 1 where the line has left the range on the side that needs a look. */
  out: Float32Array;
  /** The newest measurement: where the line glows. */
  end: { x: number; y: number; out: number };
  /** What was really measured, or is planned. */
  dots: { x: number; y: number; out: boolean; planned: boolean; point: UsualPoint }[];
  /** Where the plan begins, from 0 to 1. After it nothing is measured yet, so the line is dashed. Past 1 when nothing is planned. */
  plan: number;
}

/** Whether there is a line to draw: at least two readings with a usual range to compare them with. */
export const drawable = (points: UsualPoint[]) => points.filter((p) => p.value !== null && p.low !== null).length > 1;

export type BadSide = "Below" | "Above" | null;

/** A line that runs on into a plan. */
export interface Plan {
  /** The last day that really happened. */
  today: string;
  /** The day the light sits on. */
  at: string;
}
const NOTHING_PLANNED = 2;

const time = (date: string) => Date.parse(`${date}T00:00:00Z`);

/**
 * A smooth curve that goes exactly through every point and never swings past them (monotone cubic, Fritsch and
 * Carlson 1980), so the drawing can't show a peak that wasn't measured.
 */
export function smooth(xs: number[], ys: number[]): (x: number) => number {
  const n = xs.length;
  if (n === 0) return () => 0;
  if (n === 1) return () => ys[0]!;
  const slope = Array.from({ length: n - 1 }, (_, i) => (ys[i + 1]! - ys[i]!) / (xs[i + 1]! - xs[i]!));
  const tangent = xs.map((_, i) => {
    const before = slope[i - 1] ?? slope[i]!;
    const after = slope[i] ?? before;
    return before * after <= 0 ? 0 : (2 * before * after) / (before + after);
  });
  return (x) => {
    if (x <= xs[0]!) return ys[0]!;
    if (x >= xs[n - 1]!) return ys[n - 1]!;
    let i = 0;
    while (x > xs[i + 1]!) i++;
    const width = xs[i + 1]! - xs[i]!;
    const t = (x - xs[i]!) / width;
    return ys[i]! * (1 + 2 * t) * (1 - t) ** 2 + tangent[i]! * width * t * (1 - t) ** 2
      + ys[i + 1]! * t * t * (3 - 2 * t) + tangent[i + 1]! * width * t * t * (t - 1);
  };
}

/**
 * Turns measurements into a shape. `badSide` is the side of the range that needs a look: below for how a player feels
 * and jumps, above for how much they train, and neither for a player on the way back. A day without a measurement leaves a gap in the line: nothing is made up.
 * Returns null when there is no range to draw yet. With a `plan`, the days after today are planned and the light sits on
 * the day being looked at, instead of on the newest measurement.
 */
export function shapeOf(points: UsualPoint[], badSide: BadSide, plan?: Plan): Shape | null {
  const ranged = points.filter((p) => p.low !== null && p.high !== null);
  const measured = points.filter((p) => p.value !== null);
  if (ranged.length < 2 || measured.length === 0) return null;

  const start = time(points[0]!.date);
  const span = Math.max(DAY_MS, time(points[points.length - 1]!.date) - start);
  const place = (p: UsualPoint) => (time(p.date) - start) / span;

  const heights = [...ranged.flatMap((p) => [p.low!, p.high!]), ...measured.map((p) => p.value!)];
  const bottom = Math.min(...heights);
  const size = Math.max(...heights) - bottom || 1;
  const height = (v: number) => MARGIN / 2 + ((v - bottom) / size) * (1 - MARGIN);

  const curve = (from: UsualPoint[], of: (p: UsualPoint) => number) => smooth(from.map(place), from.map((p) => height(of(p))));
  const value = curve(measured, (p) => p.value!);
  const low = curve(ranged, (p) => p.low!);
  const high = curve(ranged, (p) => p.high!);

  // Two measurements join up when nothing is missing between them.
  const joined = measured.slice(1).flatMap((p, i) => (points.indexOf(p) - points.indexOf(measured[i]!) === 1 ? [[place(measured[i]!), place(p)] as const] : []));
  const [firstRanged, lastRanged] = [place(ranged[0]!), place(ranged[ranged.length - 1]!)];

  const dots = measured.map((p) => ({ x: place(p), y: height(p.value!), out: p.side === badSide, planned: plan !== undefined && p.date > plan.today, point: p }));
  const newest = dots.find((d) => d.point.date === plan?.at) ?? dots[dots.length - 1]!;
  const shape: Shape = {
    value: new Float32Array(SAMPLES), low: new Float32Array(SAMPLES), high: new Float32Array(SAMPLES),
    line: new Float32Array(SAMPLES), band: new Float32Array(SAMPLES), out: new Float32Array(SAMPLES),
    end: { x: newest.x, y: newest.y, out: newest.out ? 1 : 0 },
    dots,
    plan: plan ? (time(plan.today) - start) / span : NOTHING_PLANNED,
  };
  for (let i = 0; i < SAMPLES; i++) {
    const x = i / (SAMPLES - 1);
    shape.value[i] = value(x);
    shape.low[i] = low(x);
    shape.high[i] = high(x);
    shape.line[i] = joined.some(([from, to]) => x >= from - HALF_STEP && x <= to + HALF_STEP) ? 1 : 0;
    shape.band[i] = x >= firstRanged && x <= lastRanged ? 1 : 0;
    const outside = badSide === "Below" ? shape.low[i]! - shape.value[i]! : shape.value[i]! - shape.high[i]!;
    shape.out[i] = shape.band[i] && badSide ? Math.min(1, Math.max(0, outside / TURNS_OVER)) : 0;
  }
  return shape;
}

/** `share` of the way from one shape to another. The dots belong to the new one. */
export function between(from: Shape, to: Shape, share: number): Shape {
  const step = (a: number, b: number) => a + (b - a) * share;
  const mix = (a: Float32Array, b: Float32Array) => a.map((v, i) => step(v, b[i]!));
  return {
    value: mix(from.value, to.value), low: mix(from.low, to.low), high: mix(from.high, to.high),
    line: mix(from.line, to.line), band: mix(from.band, to.band), out: mix(from.out, to.out),
    end: { x: step(from.end.x, to.end.x), y: step(from.end.y, to.end.y), out: step(from.end.out, to.end.out) }, dots: to.dots, plan: to.plan,
  };
}

/** The line as SVG paths, split where it leaves the range, and the range as one closed path. For print and for browsers without WebGL. */
export function paths(shape: Shape, width: number, height: number): { inside: string; outside: string; band: string } {
  const at = (i: number, v: number) => `${((i / (SAMPLES - 1)) * width).toFixed(1)} ${((1 - v) * height).toFixed(1)}`;
  const lines = { inside: "", outside: "" };
  let drawing: "inside" | "outside" | null = null;
  for (let i = 0; i < SAMPLES; i++) {
    const now = shape.line[i]! < 0.5 ? null : shape.out[i]! > 0.5 ? "outside" : "inside";
    if (now !== null) {
      // A new piece starts from the sample before it, so the two colours touch.
      lines[now] += now === drawing ? `L${at(i, shape.value[i]!)}` : `M${drawing === null ? "" : `${at(i - 1, shape.value[i - 1]!)}L`}${at(i, shape.value[i]!)}`;
    }
    drawing = now;
  }
  const known = [...shape.band.keys()].filter((i) => shape.band[i]! > 0.5);
  const band = known.length === 0 ? "" : `M${known.map((i) => at(i, shape.high[i]!)).join("L")}L${[...known].reverse().map((i) => at(i, shape.low[i]!)).join("L")}Z`;
  return { ...lines, band };
}
