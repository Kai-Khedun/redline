import { TEAM_COLOUR, ZONE_COLOUR, pitchMarkings } from "../pulse/geometry";

// The moving picture behind the sign-in page: 22 dots that start as the players of a real match and, as the visitor
// scrolls, become three other pictures made of the same dots:
//   0 the match        positions from open tracking data, seen from the stand
//   1 the metres       one column per player: how far he ran in the clip
//   2 the load         22 days of one player's acute load against his chronic load
//   3 the conversation the squad in formation, only the two players to talk to lit
// Everything here is plain maths and canvas drawing; Opening.tsx owns React, scrolling and the animation frame.

/** The clip written by scripts/make-opening-clip.mjs. Positions are whole decimetres: [x0, y0, x1, y1, …]. */
export interface OpeningClip {
  fps: number;
  lengthM: number;
  widthM: number;
  players: { home: number; path: number[] }[];
  ball: number[];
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

const COLOUR = { volt: "#d4ff3a", flag: "#ff4d4f", line: "#e8edf2", dim: "#3a4653", ready: "#3ddc97" };
const TRAIL_S = 2.4;
const LOOP_FADE_S = 0.7;
const STRIPE_M = 10.5;

export interface Mover { home: boolean; xy: [number, number][]; speed: number[]; metres: number; fastMetres: number }
export interface Movement { fps: number; frames: number; lengthM: number; widthM: number; movers: Mover[]; ball: [number, number][]; totalM: number; fastM: number }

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
    fps: clip.fps, frames: movers[0]?.xy.length ?? 0, lengthM: clip.lengthM, widthM: clip.widthM, movers, ball: pairs(clip.ball),
    totalM: movers.reduce((s, m) => s + m.metres, 0), fastM: movers.reduce((s, m) => s + m.fastMetres, 0),
  };
}

// ---------------------------------------------------------------- camera

export type Projector = (x: number, y: number, z: number) => { x: number; y: number; scale: number } | null;

/** A simple look-at perspective camera: world metres (z up) to screen pixels. `scale` is pixels per metre at that point. */
export function camera(eye: [number, number, number], target: [number, number, number], focalPx: number, centreX: number, centreY: number): Projector {
  const norm = (v: number[]) => { const l = Math.hypot(...v) || 1; return v.map((c) => c / l) as [number, number, number]; };
  const cross = (a: number[], b: number[]) => [a[1]! * b[2]! - a[2]! * b[1]!, a[2]! * b[0]! - a[0]! * b[2]!, a[0]! * b[1]! - a[1]! * b[0]!];
  const dot = (a: number[], b: number[]) => a[0]! * b[0]! + a[1]! * b[1]! + a[2]! * b[2]!;
  const forward = norm([target[0] - eye[0], target[1] - eye[1], target[2] - eye[2]]);
  const right = norm(cross(forward, [0, 0, 1]));
  const up = cross(right, forward);
  return (x, y, z) => {
    const d = [x - eye[0], y - eye[1], z - eye[2]];
    const depth = dot(d, forward);
    if (depth < 1) return null;
    const scale = focalPx / depth;
    return { x: centreX + dot(d, right) * scale, y: centreY - dot(d, up) * scale, scale };
  };
}

// ---------------------------------------------------------------- the four pictures

interface Dot { x: number; y: number; r: number; colour: string; alpha: number }

const clamp = (v: number, lo = 0, hi = 1) => Math.min(hi, Math.max(lo, v));
const ease = (k: number) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2);
const mix = (a: number, b: number, k: number) => a + (b - a) * k;

function mixColour(a: string, b: string, k: number): string {
  const part = (hex: string, i: number) => parseInt(hex.slice(1 + i * 2, 3 + i * 2), 16);
  return `rgb(${[0, 1, 2].map((i) => Math.round(mix(part(a, i), part(b, i), k))).join(",")})`;
}

/** Where the drawing may go: beside the words on a wide screen, below them on a phone. */
/** `light` is for slow machines: a third of the crowd is drawn. */
export interface Stage { width: number; height: number; wide: boolean; light?: boolean }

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

const LOAD_MAX_AU = 430;
const loadY = (au: number, box: ReturnType<typeof chartBox>) => box.bottom - (au / LOAD_MAX_AU) * (box.bottom - box.top);
const loadX = (day: number, box: ReturnType<typeof chartBox>) => box.left + (day / (LOAD_STORY.length - 1)) * (box.right - box.left);

function loadDots(stage: Stage): Dot[] {
  const box = chartBox(stage);
  return LOAD_STORY.map(([acute], day) => {
    const last = day === LOAD_STORY.length - 1;
    return { x: loadX(day, box), y: loadY(acute, box), r: last ? 10 : stage.wide ? 5.5 : 4, colour: last ? COLOUR.flag : TEAM_COLOUR.Home, alpha: 1 };
  });
}

/** Rows from attack to defence, as on the Command Centre. The two lit dots are the two flagged players there. */
const FORMATION = [7, 6, 8, 1];
const LIT = [2, 9];

function squadDots(stage: Stage): Dot[] {
  const box = chartBox(stage);
  return FORMATION.flatMap((count, row) => Array.from({ length: count }, (_, i) => ({ row, x: count === 1 ? 0.5 : i / (count - 1) })))
    .map(({ row, x }, i) => {
      const lit = LIT.includes(i);
      return {
        x: mix(box.left, box.right, x), y: mix(box.top, box.bottom, row / (FORMATION.length - 1)),
        r: lit ? 15 : stage.wide ? 9 : 6, colour: lit ? COLOUR.flag : COLOUR.dim, alpha: lit ? 1 : 0.75,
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

/** Turf stripes, light pools and markings. `fade` is 1 for the match and falls to 0 as the dots leave the pitch. */
function drawPitch(ctx: CanvasRenderingContext2D, m: Movement, project: Projector, fade: number) {
  const L = m.lengthM / 2;
  const W = m.widthM / 2;
  const quad = (x0: number, x1: number, w: number) => {
    const corners = [project(x0, -w, 0), project(x1, -w, 0), project(x1, w, 0), project(x0, w, 0)];
    if (corners.some((c) => !c)) return false;
    ctx.beginPath();
    corners.forEach((c, i) => (i ? ctx.lineTo(c!.x, c!.y) : ctx.moveTo(c!.x, c!.y)));
    ctx.closePath();
    return true;
  };
  ctx.globalAlpha = fade;
  // The grass outside the lines fades into the dark towards the camera.
  const near = project(0, -W, 0);
  const edge = project(0, -W - 13, 0);
  if (near && edge && quad(-L - 14, L + 14, W + 13)) {
    const apron = ctx.createLinearGradient(0, near.y, 0, edge.y);
    apron.addColorStop(0, "#0b1a14");
    apron.addColorStop(1, "rgba(11,26,20,0)");
    ctx.fillStyle = apron;
    ctx.fill();
  }
  for (let i = 0; i < m.lengthM / STRIPE_M; i++) {
    ctx.fillStyle = i % 2 ? "#0d2019" : "#0f271e";
    if (quad(-L + i * STRIPE_M, Math.min(L, -L + (i + 1) * STRIPE_M), W)) ctx.fill();
  }
  // Light pools: the pitch is brightest where the floodlights cross.
  const centre = project(0, 0, 0);
  if (centre) {
    ctx.save();
    ctx.translate(centre.x, centre.y);
    ctx.scale(1, 0.42);
    glow(ctx, 0, 0, centre.scale * 58, "rgba(160,225,200,0.5)", 0.34 * fade);
    ctx.restore();
  }
  ctx.strokeStyle = COLOUR.line;
  ctx.lineWidth = 1.4;
  ctx.globalAlpha = 0.4 * fade;
  for (const line of pitchMarkings(m.lengthM, m.widthM)) {
    ctx.beginPath();
    line.forEach(([x, y], i) => {
      const p = project(x, y, 0);
      if (p) { if (i) ctx.lineTo(p.x, p.y); else ctx.moveTo(p.x, p.y); }
    });
    ctx.stroke();
  }
  ctx.globalAlpha = 1;
}

/** The crowd: points of light on the stands around the pitch, a few of them twinkling. Fixed seats (no randomness). */
function drawStands(ctx: CanvasRenderingContext2D, project: Projector, timeS: number, fade: number, every: number) {
  ctx.fillStyle = "#b9cbe0";
  for (let row = 0; row < 15; row++) {
    const seats = 300 + row * 12;
    for (let i = row % every; i < seats; i += every) {
      const hash = Math.abs(Math.sin(i * 127.1 + row * 311.7) * 43758.5453) % 1;
      if (hash < 0.45) continue;
      const angle = (i / seats) * Math.PI * 2;
      const p = project(Math.cos(angle) * (74 + row * 2.8), Math.sin(angle) * (54 + row * 2.8), 4 + row * 1.9);
      if (!p) continue;
      const twinkle = hash > 0.98 ? 0.4 + 0.6 * Math.abs(Math.sin(timeS * 1.6 + hash * 900)) : 0.16 + (hash - 0.45) * 0.8;
      ctx.globalAlpha = twinkle * fade;
      const size = hash > 0.98 ? 2.2 : 1.4;
      ctx.fillRect(p.x, p.y, size, size);
    }
  }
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
function drawTrails(ctx: CanvasRenderingContext2D, m: Movement, project: Projector, frame: number, fade: number) {
  const length = Math.round(TRAIL_S * m.fps);
  const end = Math.floor(frame);
  ctx.lineCap = "round";
  for (const mover of m.movers) {
    for (let f = Math.max(1, end - length); f <= end; f++) {
      const a = project(...mover.xy[f - 1]!, 0.1);
      const b = project(...mover.xy[f]!, 0.1);
      if (!a || !b) continue;
      const age = 1 - (end - f) / length;
      const v = mover.speed[f]!;
      const fast = v > HSR_MS;
      ctx.strokeStyle = v > SPRINT_MS ? ZONE_COLOUR.sprint : fast ? ZONE_COLOUR.hsr : mover.home ? TEAM_COLOUR.Home : TEAM_COLOUR.Away;
      const passes: [number, number][] = fast ? [[9, 0.14], [2.6, 0.95]] : [[1.8, 0.5]];
      for (const [width, alpha] of passes) {
        ctx.lineWidth = width;
        ctx.globalAlpha = alpha * age * age * fade;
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

function drawLoad(ctx: CanvasRenderingContext2D, stage: Stage, alpha: number) {
  const box = chartBox(stage);
  ctx.lineWidth = 2;
  ctx.strokeStyle = "#8a96a3";
  ctx.globalAlpha = 0.9 * alpha;
  ctx.beginPath();
  LOAD_STORY.forEach(([, chronic], day) => (day ? ctx.lineTo(loadX(day, box), loadY(chronic, box)) : ctx.moveTo(loadX(day, box), loadY(chronic, box))));
  ctx.stroke();
  // Stems from what he is used to, up or down to the day's acute load.
  LOAD_STORY.forEach(([acute, chronic], day) => {
    const last = day === LOAD_STORY.length - 1;
    ctx.strokeStyle = last ? COLOUR.flag : TEAM_COLOUR.Home;
    ctx.globalAlpha = (last ? 0.9 : 0.28) * alpha;
    ctx.lineWidth = last ? 2.5 : 1.5;
    ctx.beginPath(); ctx.moveTo(loadX(day, box), loadY(chronic, box)); ctx.lineTo(loadX(day, box), loadY(acute, box)); ctx.stroke();
  });
  const [lastAcute] = LOAD_STORY[LOAD_STORY.length - 1]!;
  text(ctx, `${lastAcute} AU a day, 7-day weighted average`, box.right - 48, loadY(lastAcute, box) + 4, "#e8edf2", alpha, "right");
  text(ctx, "what he is used to, 28-day weighted average", box.left, loadY(LOAD_STORY[0]![1], box) - 34, "#8a96a3", alpha);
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
  ["wellness and HRV down", "load up, jump down"].forEach((why, i) => {
    const d = dots[LIT[i]!]!;
    text(ctx, why, d.x, d.y + d.r + 26, "#e8edf2", alpha, "center");
  });
}

/**
 * Draws one frame.
 * @param chapter 0 to 3, fractional while scrolling between two pictures.
 * @param timeS seconds since the page opened (moves the match, the camera and the crowd); pass a fixed value to freeze it.
 * @param pointer −1…1 from the pointer, for a slight parallax.
 */
export function drawOpening(ctx: CanvasRenderingContext2D, m: Movement, stage: Stage, chapter: number, timeS: number, pointer: number) {
  const { width, height, wide } = stage;
  ctx.clearRect(0, 0, width, height);

  // The camera stands high behind one touchline and drifts slowly. It pulls back as the dots leave the pitch.
  const away = ease(clamp(chapter));
  const yaw = Math.sin(timeS * 0.07) * 0.16 + pointer * 0.05 - 0.12;
  const distance = (wide ? 128 : 126) + away * 40;
  const eye: [number, number, number] = [Math.sin(yaw) * distance, -Math.cos(yaw) * distance, (wide ? 52 : 60) + away * 24];
  const focal = wide ? Math.min(width * 1.02, height * 1.55) : width * 1.05;
  const project = camera(eye, [0, wide ? 2 : 0, 0], focal, wide ? width * 0.42 : width * 0.5, wide ? height * 0.62 : height * 0.54);
  const matchFade = 1 - ease(clamp(chapter * 1.3));

  if (matchFade > 0.01) {
    drawStands(ctx, project, timeS, matchFade, stage.light ? 3 : 1);
    drawPitch(ctx, m, project, matchFade);
    drawFloodlights(ctx, stage, project, matchFade);
  }

  // The clip loops. Players fade out at the end and in again at the start, so the jump back never shows.
  const span = m.frames - 1;
  const frame = (timeS * m.fps) % span;
  const loopFade = clamp(Math.min(frame, span - frame) / (LOOP_FADE_S * m.fps));
  if (matchFade > 0.01) drawTrails(ctx, m, project, frame, matchFade * loopFade);

  const from = Math.floor(clamp(frame, 0, span));
  const to = Math.min(span, from + 1);
  const k = frame - from;
  const onPitch: Dot[] = m.movers.map((mover) => {
    const x = mix(mover.xy[from]![0], mover.xy[to]![0], k);
    const y = mix(mover.xy[from]![1], mover.xy[to]![1], k);
    const p = project(x, y, 0.9) ?? { x: -99, y: -99, scale: 0 };
    return { x: p.x, y: p.y, r: Math.max(2.5, p.scale * 0.78), colour: mover.home ? TEAM_COLOUR.Home : TEAM_COLOUR.Away, alpha: loopFade };
  });

  const pictures = [() => onPitch, () => metresDots(m, stage), () => loadDots(stage), () => squadDots(stage)];
  const step = Math.min(2, Math.floor(clamp(chapter, 0, 3)));
  const part = clamp(chapter, 0, 3) - step;
  const a = pictures[step]!();
  const b = pictures[step + 1]!();

  // The still parts of each chart appear once most dots have arrived, and leave first.
  const presence = (index: number) => ease(clamp(1 - Math.abs(chapter - index) * 2.6));
  if (presence(1) > 0.01) drawMetres(ctx, m, stage, metresDots(m, stage), presence(1));
  if (presence(2) > 0.01) drawLoad(ctx, stage, presence(2));
  if (presence(3) > 0.01) drawSquad(ctx, stage, squadDots(stage), presence(3));

  a.forEach((dotA, i) => {
    const dotB = b[i]!;
    const t = ease(clamp(part * 1.35 - (i / a.length) * 0.35)); // the dots leave one after another
    const x = mix(dotA.x, dotB.x, t);
    const y = mix(dotA.y, dotB.y, t) - Math.sin(t * Math.PI) * height * 0.05;
    const r = mix(dotA.r, dotB.r, t);
    const colour = t < 0.001 ? dotA.colour : mixColour(dotA.colour, dotB.colour, t);
    const lit = (dotA.colour === COLOUR.flag ? 1 - t : 0) + (dotB.colour === COLOUR.flag ? t : 0); // 0 to 1
    glow(ctx, x, y, r * mix(3.2, 5, lit), colour, mix(dotA.alpha, dotB.alpha, t) * mix(0.3, 0.6, lit));
    ctx.globalAlpha = mix(dotA.alpha, dotB.alpha, t);
    ctx.fillStyle = colour;
    ctx.beginPath();
    ctx.arc(x, y, r, 0, Math.PI * 2);
    ctx.fill();
    ctx.globalAlpha = 1;
  });

  if (matchFade > 0.01) {
    const [bx, by] = m.ball[from]!;
    const ball = project(bx, by, 0.4);
    if (ball) {
      ctx.globalAlpha = matchFade * loopFade;
      ctx.fillStyle = "#ffffff";
      ctx.beginPath();
      ctx.arc(ball.x, ball.y, Math.max(1.8, ball.scale * 0.34), 0, Math.PI * 2);
      ctx.fill();
      ctx.globalAlpha = 1;
    }
  }
}
