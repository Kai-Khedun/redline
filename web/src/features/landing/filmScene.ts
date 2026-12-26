import { paths, shapeOf } from "../../ui/line/shape";
import { TEAM_COLOUR, ZONE_COLOUR } from "../pulse/geometry";

// The landing page's film: 22 dots that start as the players of a real match and, as the visitor scrolls, become other
// pictures made of the same dots:
//   0 the match        positions from open tracking data, seen from the stand
//   1 the star         the camera dives in behind one player and shows their speed
//   2 the metres       one column per player: how far each ran in the clip
//   3 the load         22 days of one player's recent training, as the line of light he has inside the app
//   4 the conversation the squad in formation, only the two players to talk to lit
//   5 who sees what    the same squad, quieter: the words are the picture
//   6 you              everyone gone but one dot, waiting to be the visitor
// Everything here is plain maths and canvas drawing; Film.tsx owns React, scrolling and the animation frame, and
// filmStadium.ts draws the grass and the crowd underneath.

/** The clip written by scripts/make-opening-clip.mjs. Positions are whole decimetres: [x0, y0, x1, y1, …]. */
export interface OpeningClip {
  fps: number;
  lengthM: number;
  widthM: number;
  players: { home: number; path: number[] }[];
  ball: number[];
  /** The fastest player over one second the camera really saw, and when. */
  star: { player: number; atS: number };
}

/** Same speed zones as the rest of the app (19.8 and 25.2 km/h). */
export const HSR_MS = 5.5;
export const SPRINT_MS = 7;

/**
 * Acute and chronic load (exponentially weighted averages over 7 and 28 days, AU per day) of one midfielder of the synthetic demo season, 18 Nov to 9 Dec. He came
 * back into the team with two full matches in five days, on day 18 and day 22.
 */
export const LOAD_STORY: readonly (readonly [acute: number, chronic: number])[] = [
  [208, 201], [183, 195], [149, 185], [112, 172], [121, 170], [91, 159], [159, 173], [218, 188], [191, 183], [163, 176], [122, 163],
  [129, 162], [97, 151], [159, 165], [212, 179], [184, 174], [160, 168], [308, 208], [258, 201], [288, 213], [253, 209], [403, 253],
];

const COLOUR = { volt: "#d4ff3a", flag: "#ff4d4f", caution: "#ffb020", line: "#e8edf2", dim: "#3a4653", ready: "#3ddc97" };
const KMH_PER_MS = 3.6;
const TRAIL_S = 2.4;
/** The followed player's trail is longer: it is the story of the sprint. */
const STAR_TRAIL_S = 6;
const CUT_S = 0.6;
/** How far the camera slides after the ball, as a share of the ball's own distance from halfway. */
const PAN_SHARE = 0.55;
/** How visible everyone else stays while the camera follows one player. */
const OTHERS_ALPHA = 0.4;

export interface Mover { home: boolean; xy: [number, number][]; speed: number[]; metres: number; fastMetres: number }
export interface Movement { fps: number; frames: number; lengthM: number; widthM: number; movers: Mover[]; ball: [number, number][]; action: number[]; totalM: number; fastM: number; star: { player: number; atS: number; peakKmh: number } }

/**
 * Where along the pitch the play is, smoothed over a few seconds like a TV camera panning after the ball. It starts and
 * ends at the halfway line, so the picture doesn't jump when the clip loops.
 */
function smoothAction(ball: [number, number][], fps: number): number[] {
  const reach = Math.round(PAN_S * fps);
  return ball.map((_, i) => {
    const near = ball.slice(Math.max(0, i - reach), i + reach + 1);
    const mean = near.reduce((sum, [x]) => sum + x, 0) / near.length;
    return mean * ease(clamp(Math.min(i, ball.length - 1 - i) / (reach * 1.5)));
  });
}
const PAN_S = 3;

/** Turns the clip into metres, speeds (over 0.8 s, so jitter doesn't read as running) and distance totals. */
export function readClip(clip: OpeningClip): Movement {
  const pairs = (flat: number[]) => Array.from({ length: flat.length / 2 }, (_, i): [number, number] => [flat[i * 2]! / 10, flat[i * 2 + 1]! / 10]);
  const half = 2; // frames either side
  const movers = clip.players.map((p) => {
    const xy = pairs(p.path);
    const speed = xy.map((_, i) => {
      const a = Math.max(0, i - half);
      const b = Math.min(xy.length - 1, i + half);
      return (Math.hypot(xy[b]![0] - xy[a]![0], xy[b]![1] - xy[a]![1]) * clip.fps) / (b - a);
    });
    const metres = speed.reduce((sum, v) => sum + v / clip.fps, 0);
    const fastMetres = speed.reduce((sum, v) => sum + (v > HSR_MS ? v / clip.fps : 0), 0);
    return { home: p.home === 1, xy, speed, metres, fastMetres };
  });
  return {
    fps: clip.fps, frames: movers[0]?.xy.length ?? 0, lengthM: clip.lengthM, widthM: clip.widthM, movers, ball: pairs(clip.ball), action: smoothAction(pairs(clip.ball), clip.fps),
    totalM: movers.reduce((s, m) => s + m.metres, 0), fastM: movers.reduce((s, m) => s + m.fastMetres, 0),
    star: { ...clip.star, peakKmh: (movers[clip.star.player]?.speed[Math.round(clip.star.atS * clip.fps)] ?? 0) * KMH_PER_MS },
  };
}

/**
 * Which moment of the clip is showing. The match loops; while the camera follows the star, only the seconds around the
 * sprint play. Every jump in time is hidden by a short fade (`veil`, 0 to 1), like a cut in a film.
 */
export class ClipClock {
  veil = 1;
  private cutTo: number | null = null;

  constructor(public clipS: number, private readonly lengthS: number, private readonly starAtS: number) {}

  advance(dtS: number, onStar: boolean) {
    const from = onStar ? Math.max(0, this.starAtS - STAR_LEAD_S) : 0;
    const to = onStar ? Math.min(this.lengthS, this.starAtS + STAR_AFTER_S) : this.lengthS;
    if (this.cutTo === null && (this.clipS > to - CUT_S || this.clipS < from)) this.cutTo = from;
    this.clipS = Math.min(this.lengthS, this.clipS + dtS);
    if (this.cutTo === null) {
      this.veil = Math.min(1, this.veil + dtS / CUT_S);
      return;
    }
    this.veil -= dtS / CUT_S;
    if (this.veil <= 0) {
      this.veil = 0;
      this.clipS = this.cutTo;
      this.cutTo = null;
    }
  }
}
const STAR_LEAD_S = 7;
const STAR_AFTER_S = 4;

// ---------------------------------------------------------------- camera

export type Projector = (x: number, y: number, z: number) => { x: number; y: number; scale: number } | null;

type Vector = [number, number, number];

/** Where the camera is, the three directions it sees by, and where the middle of its picture falls on the screen. */
export interface View { eye: Vector; right: Vector; up: Vector; forward: Vector; focalPx: number; centreX: number; centreY: number }

const dot = (a: Vector, b: Vector) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a: Vector, b: Vector): Vector => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const unit = (v: Vector): Vector => { const l = Math.hypot(...v) || 1; return [v[0] / l, v[1] / l, v[2] / l]; };

/** A camera at `eye` looking at `target`, in world metres (z up). */
export function lookAt(eye: Vector, target: Vector, focalPx: number, centreX: number, centreY: number): View {
  const forward = unit([target[0] - eye[0], target[1] - eye[1], target[2] - eye[2]]);
  const right = unit(cross(forward, [0, 0, 1]));
  return { eye, right, up: cross(right, forward), forward, focalPx, centreX, centreY };
}

/** World metres to screen pixels. `scale` is pixels per metre at that point; null for points behind the camera. */
export function camera({ eye, right, up, forward, focalPx, centreX, centreY }: View): Projector {
  return (x, y, z) => {
    const d: Vector = [x - eye[0], y - eye[1], z - eye[2]];
    const depth = dot(d, forward);
    if (depth < 1) return null;
    const scale = focalPx / depth;
    return { x: centreX + dot(d, right) * scale, y: centreY - dot(d, up) * scale, scale };
  };
}

// ---------------------------------------------------------------- the pictures

interface Dot { x: number; y: number; r: number; colour: string; alpha: number }
/** Dots that ask for a look shine further. */
const isLit = (dot: Dot) => dot.colour === COLOUR.flag || dot.colour === COLOUR.caution;

const clamp = (v: number, lo = 0, hi = 1) => Math.min(hi, Math.max(lo, v));
const ease = (k: number) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2);
const mix = (a: number, b: number, k: number) => a + (b - a) * k;

function mixColour(a: string, b: string, k: number): string {
  const part = (hex: string, i: number) => parseInt(hex.slice(1 + i * 2, 3 + i * 2), 16);
  return `rgb(${[0, 1, 2].map((i) => Math.round(mix(part(a, i), part(b, i), k))).join(",")})`;
}

export interface Stage { width: number; height: number; wide: boolean }

/** Where the drawing may go: beside the words on a wide screen, below them on a phone. */
function chartBox({ width, height, wide }: Stage) {
  return wide
    ? { left: width * 0.46, right: width * 0.94, top: height * 0.2, bottom: height * 0.8 }
    : { left: width * 0.07, right: width * 0.93, top: height * 0.5, bottom: height * 0.88 };
}

function metresDots(m: Movement, stage: Stage): Dot[] {
  const box = chartBox(stage);
  const order = m.movers.map((_, i) => i).sort((a, b) => m.movers[b]!.metres - m.movers[a]!.metres);
  const max = m.movers[order[0]!]!.metres;
  const step = (box.right - box.left) / (m.movers.length - 1);
  return m.movers.map((mover, i) => ({
    x: box.left + order.indexOf(i) * step,
    y: box.bottom - (mover.metres / max) * (box.bottom - box.top),
    r: stage.wide ? 6 : 4, colour: mover.home ? TEAM_COLOUR.Home : TEAM_COLOUR.Away, alpha: 1,
  }));
}

/** The app's usual range for training: from 0.8 to 1.3 times what a player is used to. */
const USUAL_LOW = 0.8;
const USUAL_HIGH = 1.3;
const STORY_START = Date.UTC(2026, 10, 18);
const DAY_MS = 86_400_000;

/** The load story in the same shape as "your line" inside the app: the ribbon, the line, and where it leaves the ribbon. */
export const LOAD_LINE = shapeOf(LOAD_STORY.map(([acute, chronic], day) => {
  const low = chronic * USUAL_LOW;
  const high = chronic * USUAL_HIGH;
  return { date: new Date(STORY_START + day * DAY_MS).toISOString().slice(0, 10), value: acute, low, high, side: acute > high ? "Above" : acute < low ? "Below" : "Inside" };
}), "Above")!;

function loadDots(stage: Stage): Dot[] {
  const box = chartBox(stage);
  return LOAD_LINE.dots.map((dot, day) => ({
    x: mix(box.left, box.right, dot.x), y: mix(box.bottom, box.top, dot.y),
    r: day === LOAD_LINE.dots.length - 1 ? 9 : stage.wide ? 3.5 : 2.5, colour: dot.out ? COLOUR.caution : COLOUR.line, alpha: 1,
  }));
}

/** Rows from attack to defence, as on the Command Centre. The two lit dots are the two flagged players there. */
const FORMATION = [7, 6, 8, 1];
const LIT = [2, 9];

/** One player's shirt number on each lit dot, and why they are lit. */
const LIT_NUMBER = ["9", "8"];
const LIT_HALF_WIDTH_PX = 145;
const LIT_WHY = ["jumps and mornings down, training normal", "mornings and jumps down, training up"];

function squadDots(stage: Stage, quiet = false): Dot[] {
  const box = chartBox(stage);
  return FORMATION.flatMap((count, row) => Array.from({ length: count }, (_, i) => ({ row, x: count === 1 ? 0.5 : i / (count - 1) })))
    .map(({ row, x }, i) => {
      const lit = LIT.includes(i);
      return {
        x: mix(box.left, box.right, x), y: mix(box.top, box.bottom, row / (FORMATION.length - 1)),
        r: lit ? (stage.wide ? 24 : 16) : stage.wide ? 9 : 6, colour: lit ? COLOUR.flag : COLOUR.dim, alpha: (lit ? 1 : 0.75) * (quiet ? 0 : 1),
      };
    });
}

// ---------------------------------------------------------------- drawing

function glow(ctx: CanvasRenderingContext2D, x: number, y: number, r: number, colour: string, alpha: number) {
  const g = ctx.createRadialGradient(x, y, 0, x, y, r);
  g.addColorStop(0, colour);
  g.addColorStop(1, "transparent");
  ctx.globalAlpha = alpha;
  ctx.fillStyle = g;
  ctx.fillRect(x - r, y - r, r * 2, r * 2);
  ctx.globalAlpha = 1;
}

function drawFloodlights(ctx: CanvasRenderingContext2D, stage: Stage, project: Projector, fade: number) {
  ctx.save();
  ctx.globalCompositeOperation = "lighter";
  for (const [x, y] of [[-72, 62], [68, 62]] as const) {
    const lamp = project(x, y, 37);
    const pool = project(x * 0.25, -6, 0);
    if (!lamp || !pool) continue;
    const beam = ctx.createLinearGradient(lamp.x, lamp.y, pool.x, pool.y);
    beam.addColorStop(0, "rgba(205,228,255,0.17)");
    beam.addColorStop(1, "rgba(205,228,255,0)");
    ctx.globalAlpha = fade;
    ctx.fillStyle = beam;
    // The far end is square to the beam, where the gradient has reached nothing, so no edge shows.
    const reach = Math.hypot(pool.x - lamp.x, pool.y - lamp.y) || 1;
    const nx = -(pool.y - lamp.y) / reach;
    const ny = (pool.x - lamp.x) / reach;
    const spread = stage.height * 0.36;
    ctx.beginPath();
    ctx.moveTo(lamp.x - nx * 5, lamp.y - ny * 5);
    ctx.lineTo(lamp.x + nx * 5, lamp.y + ny * 5);
    ctx.lineTo(pool.x + nx * spread, pool.y + ny * spread);
    ctx.lineTo(pool.x - nx * spread, pool.y - ny * spread);
    ctx.fill();
    glow(ctx, lamp.x, lamp.y, 52, "rgba(225,238,255,0.95)", 0.65 * fade);
    glow(ctx, lamp.x, lamp.y, 11, "#ffffff", fade);
  }
  ctx.restore();
}

/** Speed-coloured trails of the last few seconds, wide and faint under thin and bright so they glow without blur. */
function drawTrails(ctx: CanvasRenderingContext2D, m: Movement, project: Projector, frame: number, fade: number, dive: number, where: (i: number) => [number, number]) {
  const end = Math.floor(frame);
  ctx.lineCap = "butt"; // round ends would overlap and show as beads
  for (const [i, mover] of m.movers.entries()) {
    const star = i === m.star.player;
    const length = Math.round((star ? mix(TRAIL_S, STAR_TRAIL_S, dive) : TRAIL_S) * m.fps);
    const wide = star ? mix(1, 3.4, dive) : 1;
    const seen = star ? 1 : mix(1, OTHERS_ALPHA, dive);
    for (let f = Math.max(1, end - length); f <= end + 1; f++) {
      const a = project(...mover.xy[f - 1]!, 0.1);
      const b = project(...(f > end ? where(i) : mover.xy[f]!), 0.1); // the last piece reaches the dot itself
      if (!a || !b) continue;
      const age = Math.min(1, 1 - (end - f) / length);
      const v = mover.speed[Math.min(f, end)]!;
      const fast = v > HSR_MS;
      ctx.strokeStyle = v > SPRINT_MS ? ZONE_COLOUR.sprint : fast ? ZONE_COLOUR.hsr : mover.home ? TEAM_COLOUR.Home : TEAM_COLOUR.Away;
      const passes: [number, number][] = fast ? [[9, 0.14], [2.6, 0.95]] : [[1.8, 0.5]];
      for (const [width, alpha] of passes) {
        ctx.lineWidth = width * wide;
        ctx.globalAlpha = alpha * age * age * fade * seen;
        ctx.beginPath();
        ctx.moveTo(a.x, a.y);
        ctx.lineTo(b.x, b.y);
        ctx.stroke();
      }
    }
  }
  ctx.globalAlpha = 1;
}

function text(ctx: CanvasRenderingContext2D, words: string, x: number, y: number, colour: string, alpha: number, align: CanvasTextAlign = "left") {
  ctx.globalAlpha = alpha;
  ctx.fillStyle = colour;
  ctx.textAlign = align;
  ctx.font = "500 13px 'Geist Sans', system-ui, sans-serif";
  ctx.fillText(words, x, y);
  ctx.globalAlpha = 1;
}

function bigNumber(ctx: CanvasRenderingContext2D, words: string, x: number, y: number, sizePx: number, colour: string, alpha: number, align: CanvasTextAlign = "left") {
  ctx.globalAlpha = clamp(alpha);
  ctx.fillStyle = colour;
  ctx.textAlign = align;
  ctx.font = `800 ${sizePx}px 'Big Shoulders Display', 'Arial Narrow', sans-serif`;
  ctx.fillText(words, x, y);
  ctx.globalAlpha = 1;
}

function drawMetres(ctx: CanvasRenderingContext2D, m: Movement, stage: Stage, dots: Dot[], alpha: number) {
  const box = chartBox(stage);
  const max = Math.max(...m.movers.map((p) => p.metres));
  dots.forEach((d, i) => {
    const mover = m.movers[i]!;
    const fastTop = box.bottom - (mover.fastMetres / max) * (box.bottom - box.top);
    ctx.lineWidth = stage.wide ? 4 : 3;
    ctx.globalAlpha = 0.4 * alpha;
    ctx.strokeStyle = d.colour;
    ctx.beginPath(); ctx.moveTo(d.x, box.bottom); ctx.lineTo(d.x, d.y); ctx.stroke();
    if (mover.fastMetres > 0.5) {
      ctx.globalAlpha = alpha;
      ctx.strokeStyle = ZONE_COLOUR.hsr;
      ctx.beginPath(); ctx.moveTo(d.x, box.bottom); ctx.lineTo(d.x, fastTop); ctx.stroke();
    }
  });
  const longest = dots.reduce((a, b) => (b.y < a.y ? b : a));
  text(ctx, `${Math.round(max)} m`, longest.x - 4, longest.y - 16, "#e8edf2", alpha);
  text(ctx, "above 19.8 km/h", box.left, box.bottom + 24, ZONE_COLOUR.hsr, alpha);
  text(ctx, "one line per player", box.right, box.bottom + 24, "#8a96a3", alpha, "right");
}

/** The line's paths for one screen size. They only change with the window, not with the frame. */
let loadPaths: { width: number; height: number; band: Path2D; inside: Path2D; outside: Path2D } | null = null;
function loadPathsFor(width: number, height: number) {
  if (loadPaths?.width !== width || loadPaths.height !== height) {
    const { band, inside, outside } = paths(LOAD_LINE, width, height);
    loadPaths = { width, height, band: new Path2D(band), inside: new Path2D(inside), outside: new Path2D(outside) };
  }
  return loadPaths;
}

/** Threads of light in the ribbon: how often each one waves, how fast it drifts, and where it starts. */
const THREADS: readonly (readonly [waves: number, drift: number, start: number])[] = [[1.3, 0.24, 0], [1.9, -0.17, 1.7], [2.6, 0.2, 3.1], [1.6, -0.28, 4.4], [3.2, 0.13, 5.5]];
const THREAD_POINTS = 64;
/** Wide and faint under thin and bright, so the line glows without a blur. */
const LINE_GLOW: readonly (readonly [widthPx: number, alpha: number])[] = [[18, 0.07], [9, 0.16], [2.6, 1]];

/** "Your line", as inside the app: the ribbon is his usual range, the line is his recent training, amber where it's more than usual. */
function drawLoad(ctx: CanvasRenderingContext2D, stage: Stage, alpha: number, timeS: number) {
  const box = chartBox(stage);
  const width = box.right - box.left;
  const height = box.bottom - box.top;
  const { band, inside, outside } = loadPathsFor(width, height);
  ctx.save();
  ctx.translate(box.left, box.top);
  ctx.globalCompositeOperation = "lighter";
  ctx.lineCap = "round";
  ctx.lineJoin = "round";
  ctx.strokeStyle = TEAM_COLOUR.Home;
  ctx.fillStyle = TEAM_COLOUR.Home;
  ctx.globalAlpha = 0.11 * alpha;
  ctx.fill(band);
  ctx.globalAlpha = 0.45 * alpha;
  ctx.lineWidth = 1;
  ctx.stroke(band);
  ctx.lineWidth = stage.wide ? 5 : 3;
  ctx.globalAlpha = 0.13 * alpha;
  for (const [waves, drift, start] of THREADS) {
    ctx.beginPath();
    for (let k = 0; k <= THREAD_POINTS; k++) {
      const x = k / THREAD_POINTS;
      const i = Math.round(x * (LOAD_LINE.low.length - 1));
      const y = mix(LOAD_LINE.low[i]!, LOAD_LINE.high[i]!, 0.5 + 0.44 * Math.sin(x * waves * Math.PI * 2 + timeS * drift * 2 + start));
      ctx.lineTo(x * width, (1 - y) * height);
    }
    ctx.stroke();
  }
  // The line is drawn from the left as the picture arrives.
  ctx.beginPath();
  ctx.rect(-20, -20, (width + 40) * alpha, height + 40);
  ctx.clip();
  for (const [path, colour] of [[inside, COLOUR.line], [outside, COLOUR.caution]] as const) {
    ctx.strokeStyle = colour;
    for (const [lineWidth, strength] of LINE_GLOW) {
      ctx.lineWidth = lineWidth;
      ctx.globalAlpha = strength * alpha;
      ctx.stroke(path);
    }
  }
  ctx.restore();
  const first = LOAD_LINE.high[0]!;
  text(ctx, "recent training, where the past week counts most", box.right - 36, mix(box.bottom, box.top, LOAD_LINE.end.y) + 4, "#e8edf2", alpha, "right");
  text(ctx, "about what he's used to over a month", box.left, mix(box.bottom, box.top, first) - 14, "#8fdcf2", alpha);
  text(ctx, "18 Nov", box.left, box.bottom + 24, "#8a96a3", alpha);
  text(ctx, "9 Dec", box.right, box.bottom + 24, "#8a96a3", alpha, "right");
}

/** A faint pitch from above behind the squad, and one word on why each lit player is lit. */
function drawSquad(ctx: CanvasRenderingContext2D, stage: Stage, dots: Dot[], alpha: number) {
  const box = chartBox(stage);
  const pad = stage.wide ? 44 : 20;
  const left = box.left - pad;
  const top = box.top - pad;
  const w = box.right - box.left + pad * 2;
  const h = box.bottom - box.top + pad * 2;
  ctx.strokeStyle = COLOUR.line;
  ctx.lineWidth = 1.2;
  ctx.globalAlpha = 0.13 * alpha;
  ctx.strokeRect(left, top, w, h);
  ctx.strokeRect(left + w * 0.27, top, w * 0.46, h * 0.16);
  ctx.strokeRect(left + w * 0.27, top + h * 0.84, w * 0.46, h * 0.16);
  ctx.beginPath(); ctx.moveTo(left, top + h / 2); ctx.lineTo(left + w, top + h / 2); ctx.stroke();
  ctx.beginPath(); ctx.arc(left + w / 2, top + h / 2, h * 0.11, 0, Math.PI * 2); ctx.stroke();
  LIT_WHY.forEach((why, i) => {
    const d = dots[LIT[i]!]!;
    // Beside a chart edge the words would run off the screen, so they stay inside it.
    text(ctx, why, clamp(d.x, left + LIT_HALF_WIDTH_PX, left + w - LIT_HALF_WIDTH_PX), d.y + d.r + 26, "#e8edf2", alpha, "center");
  });
}

/** One dot running a figure of eight, waiting to be someone. Time in seconds to metres on the pitch. */
function yourRun(timeS: number): [number, number] {
  return [34 * Math.sin(timeS * 0.42), 19 * Math.sin(timeS * 0.84)];
}

const YOUR_TRAIL_S = 6;

function drawYourTrail(ctx: CanvasRenderingContext2D, project: Projector, timeS: number, alpha: number) {
  ctx.strokeStyle = COLOUR.volt;
  ctx.lineCap = "round";
  for (let age = YOUR_TRAIL_S; age > 0; age -= 0.08) {
    const a = project(...yourRun(timeS - age), 0.1);
    const b = project(...yourRun(timeS - age + 0.08), 0.1);
    if (!a || !b) continue;
    const near = 1 - age / YOUR_TRAIL_S;
    ctx.lineWidth = 1.5 + near * 4;
    ctx.globalAlpha = alpha * near * near;
    ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
  }
  ctx.globalAlpha = 1;
}

/** What to draw: `ambientS` moves the camera and the crowd, `clipS` and `veil` come from the ClipClock. */
export interface Moment { ambientS: number; clipS: number; veil: number; pointer: number }

/** What the stadium underneath needs to match this frame: the same camera, and how visible the pitch is (0 to 1). */
export interface Underneath { view: View; fade: number }

/** 1 around chapters `from` to `to`, falling to 0 before the next picture's still parts arrive. */
const presence = (chapter: number, from: number, to = from) => ease(clamp(1 - Math.max(from - chapter, chapter - to, 0) * 2.6));

/**
 * Draws one frame, and says where the stadium goes underneath it.
 * @param chapter 0 to 6, fractional while scrolling between two pictures.
 */
export function drawFilm(ctx: CanvasRenderingContext2D, m: Movement, stage: Stage, chapter: number, { ambientS, clipS, veil, pointer }: Moment): Underneath {
  const { width, height, wide } = stage;
  ctx.clearRect(0, 0, width, height);

  const span = m.frames - 1;
  const frame = clamp(clipS * m.fps, 0, span);
  const from = Math.floor(frame);
  const to = Math.min(span, from + 1);
  const k = frame - from;
  const where = (i: number): [number, number] => {
    const { xy } = m.movers[i]!;
    return [mix(xy[from]![0], xy[to]![0], k), mix(xy[from]![1], xy[to]![1], k)];
  };

  // The camera stands high behind one touchline and drifts slowly. It dives in behind the star, then pulls back as the
  // dots leave the pitch; for the last picture it is back in the stand.
  const you = ease(clamp((chapter - 5.1) * 1.2));
  const dive = chapter <= 1 ? ease(clamp(chapter)) : 1 - ease(clamp(chapter - 1));
  const away = chapter > 5 ? 0 : ease(clamp(chapter - 1));
  const yaw = Math.sin(ambientS * 0.07) * 0.16 + pointer * 0.05 - 0.12;
  const distance = (wide ? 128 : 126) + away * 40;
  const height0 = (wide ? 52 : 60) + away * 24;
  const [starX, starY] = where(m.star.player);
  const close = wide ? 34 : 46;
  const spin = yaw * 2.2;
  const eye: [number, number, number] = [
    mix(Math.sin(yaw) * distance, starX + Math.sin(spin) * close, dive),
    mix(-Math.cos(yaw) * distance, starY - Math.cos(spin) * close, dive),
    mix(height0, close * 0.46, dive),
  ];
  const target: [number, number, number] = [mix(0, starX, dive), mix(wide ? 2 : 0, starY, dive), 0];
  const pan = mix(m.action[from]!, m.action[to]!, k) * PAN_SHARE * (1 - dive) * (1 - you) * (1 - away);
  target[0] += pan;
  eye[0] += pan;
  const focal = wide ? Math.min(width * 1.02, height * 1.55) : width * 1.05;
  const aside = Math.max(dive, you);
  const view = lookAt(eye, target, focal, width * (wide ? mix(0.56, 0.66, aside) : 0.5), height * (wide ? mix(0.47, 0.55, aside) : mix(0.4, 0.68, aside)));
  const project = camera(view);
  const pitchFade = Math.max(1 - ease(clamp((chapter - 1) * 1.3)), you) * mix(1, veil, dive);
  const matchFade = chapter > 5 ? 0 : pitchFade;

  if (pitchFade * (1 - dive) > 0.01) drawFloodlights(ctx, stage, project, pitchFade * (1 - dive));
  if (matchFade > 0.01) drawTrails(ctx, m, project, frame, matchFade * veil, dive, where);
  if (you > 0.01) drawYourTrail(ctx, project, ambientS, you);

  const onPitch = (): Dot[] => m.movers.map((mover, i) => {
    const p = project(...where(i), 0.9) ?? { x: -999, y: -999, scale: 0 };
    const star = i === m.star.player;
    return { x: p.x, y: p.y, r: Math.max(2.5, p.scale * mix(0.78, star ? 0.5 : 0.36, dive)), colour: mover.home ? TEAM_COLOUR.Home : TEAM_COLOUR.Away, alpha: veil * (star ? 1 : mix(1, OTHERS_ALPHA, dive)) };
  });
  const oneDot = (): Dot[] => {
    const p = project(...yourRun(ambientS), 0.9) ?? { x: -999, y: -999, scale: 0 };
    return m.movers.map((_, i) => ({ x: p.x, y: p.y, r: Math.max(6, p.scale * 1.1), colour: COLOUR.volt, alpha: i === 0 ? 1 : 0 }));
  };

  const pictures = [onPitch, onPitch, () => metresDots(m, stage), () => loadDots(stage), () => squadDots(stage), () => squadDots(stage, true), oneDot];
  const last = pictures.length - 1;
  const step = Math.min(last - 1, Math.floor(clamp(chapter, 0, last)));
  const part = clamp(chapter, 0, last) - step;
  const a = pictures[step]!();
  const b = pictures[step + 1]!();
  const leap = step === 0 || step === 4 ? 0 : height * 0.05; // the same picture twice: nobody has to leap

  // The still parts of each chart appear once most dots have arrived, and leave first.
  const metres = presence(chapter, 2);
  const load = presence(chapter, 3);
  const squad = presence(chapter, 4);
  if (metres > 0.01) drawMetres(ctx, m, stage, metresDots(m, stage), metres);
  if (load > 0.01) drawLoad(ctx, stage, load, ambientS);
  if (squad > 0.01) drawSquad(ctx, stage, squadDots(stage), squad);

  a.forEach((dotA, i) => {
    const dotB = b[i]!;
    const t = ease(clamp(part * 1.35 - (i / a.length) * 0.35)); // the dots leave one after another
    const x = mix(dotA.x, dotB.x, t);
    const y = mix(dotA.y, dotB.y, t) - Math.sin(t * Math.PI) * leap;
    const r = mix(dotA.r, dotB.r, t);
    const alpha = mix(dotA.alpha, dotB.alpha, t);
    if (alpha < 0.004) return;
    const colour = t < 0.001 ? dotA.colour : mixColour(dotA.colour, dotB.colour, t);
    const star = step < 2 && i === m.star.player ? dive : 0;
    const lit = Math.max(star, (isLit(dotA) ? 1 - t : 0) + (isLit(dotB) ? t : 0)); // 0 to 1
    glow(ctx, x, y, r * mix(3.2, 5, lit), colour, alpha * mix(0.3, 0.6, lit));
    ctx.globalAlpha = alpha;
    ctx.fillStyle = colour;
    ctx.beginPath();
    ctx.arc(x, y, r, 0, Math.PI * 2);
    ctx.fill();
    ctx.globalAlpha = 1;
    if (star > 0.5) {
      const kmh = mix(m.movers[i]!.speed[from]!, m.movers[i]!.speed[to]!, k) * KMH_PER_MS;
      bigNumber(ctx, kmh.toFixed(0), x + r + 22, y + (wide ? 26 : 16), wide ? 96 : 60, "#e8edf2", (star - 0.5) * 2 * veil);
      text(ctx, "km/h", x + r + 24, y + (wide ? 48 : 34), "#e8edf2", (star - 0.5) * 2 * veil * 0.8);
    }
  });
  if (squad > 0.01) {
    LIT.forEach((index, i) => { const d = squadDots(stage)[index]!; bigNumber(ctx, LIT_NUMBER[i]!, d.x, d.y + d.r * 0.42, d.r * 1.25, "#07090b", squad, "center"); });
  }
  if (you > 0.5) {
    const d = oneDot()[0]!;
    text(ctx, "you", d.x, d.y - d.r - 14, "#e8edf2", (you - 0.5) * 2, "center");
  }

  if (matchFade > 0.01) {
    const [bx, by] = m.ball[from]!;
    const ball = project(bx, by, 0.4);
    if (ball) {
      ctx.globalAlpha = matchFade * veil * mix(1, 0.7, dive);
      ctx.fillStyle = "#ffffff";
      ctx.beginPath();
      ctx.arc(ball.x, ball.y, Math.max(1.8, ball.scale * mix(0.34, 0.2, dive)), 0, Math.PI * 2);
      ctx.fill();
      ctx.globalAlpha = 1;
    }
  }
  return { view, fade: pitchFade };
}
