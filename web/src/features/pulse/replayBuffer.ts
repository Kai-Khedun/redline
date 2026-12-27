import { PLAYER_STRIDE, type PulseBatch, type PulseFrame } from "./types";

export interface PlayerPoint {
  x: number;
  y: number;
  detected: boolean;
  /** The engine's smoothed speed (m/s), or null when unknown. */
  speed: number | null;
}

export interface BallPoint {
  x: number;
  y: number;
  z: number;
  detected: boolean;
}

export interface FrameState {
  index: number;
  players: Map<number, PlayerPoint>;
  ball: BallPoint | null;
}

/** Unpacks the server's flat arrays into named points. */
export function unpackFrame(frame: PulseFrame): FrameState {
  const players = new Map<number, PlayerPoint>();
  for (let k = 0; k + PLAYER_STRIDE <= frame.p.length; k += PLAYER_STRIDE) {
    const [id, x, y, detected, speed] = frame.p.slice(k, k + PLAYER_STRIDE) as [number, number, number, number, number];
    players.set(id, { x, y, detected: detected === 1, speed: speed < 0 ? null : speed });
  }
  const [bx, by, bz, bd] = (frame.b ?? []) as (number | undefined)[];
  const ball = bx !== undefined && by !== undefined ? { x: bx, y: by, z: bz ?? 0, detected: bd === 1 } : null;
  return { index: frame.i, players, ball };
}

const lerp = (a: number, b: number, t: number) => a + (b - a) * t;

/**
 * The frames received so far, for drawing. The server streams 10 frames per second of match time; the browser draws at
 * 60 fps by interpolating between two consecutive frames. Across a gap (a broadcast cut-away) it never draws a
 * straight line: it holds the last tracked frame instead.
 */
export class ReplayBuffer {
  private frames: FrameState[] = [];
  /** The last answer of `sample`: the players, the camera and the panels all ask for the same moment. */
  private sampled: { index: number; state: FrameState | null } | null = null;

  constructor(private readonly capacity = 600) {}

  push(batch: PulseBatch) {
    this.sampled = null;
    if (batch.reset) {
      this.frames = [];
    }
    for (const frame of batch.frames) {
      const state = unpackFrame(frame);
      const last = this.frames.at(-1);
      if (last && state.index <= last.index) {
        this.frames = this.frames.filter((f) => f.index < state.index); // out of order (after a seek): drop what's newer
      }
      this.frames.push(state);
    }
    if (this.frames.length > this.capacity) {
      this.frames.splice(0, this.frames.length - this.capacity);
    }
  }

  get latestIndex(): number | null {
    return this.frames.at(-1)?.index ?? null;
  }

  get size() {
    return this.frames.length;
  }

  /** Index into `frames` of the last frame at or before `index` (binary search), or −1. */
  private floor(index: number): number {
    let lo = 0;
    let hi = this.frames.length - 1;
    let found = -1;
    while (lo <= hi) {
      const mid = (lo + hi) >> 1;
      if ((this.frames[mid]?.index ?? Infinity) <= index) {
        found = mid;
        lo = mid + 1;
      } else {
        hi = mid - 1;
      }
    }
    return found;
  }

  /** Positions at a fractional frame index: interpolated between consecutive frames, held across gaps. */
  sample(index: number): FrameState | null {
    if (this.sampled?.index !== index) {
      this.sampled = { index, state: this.interpolate(index) };
    }
    return this.sampled.state;
  }

  private interpolate(index: number): FrameState | null {
    const at = this.floor(index);
    const a = this.frames[at];
    if (!a) {
      return this.frames[0] ?? null;
    }
    const b = this.frames[at + 1];
    if (!b || b.index - a.index !== 1) {
      return a;
    }
    const t = Math.min(1, Math.max(0, index - a.index));
    const players = new Map<number, PlayerPoint>();
    for (const [id, p] of a.players) {
      const q = b.players.get(id);
      players.set(id, q
        ? { x: lerp(p.x, q.x, t), y: lerp(p.y, q.y, t), detected: t < 0.5 ? p.detected : q.detected, speed: q.speed ?? p.speed }
        : p);
    }
    const ball = a.ball && b.ball
      ? { x: lerp(a.ball.x, b.ball.x, t), y: lerp(a.ball.y, b.ball.y, t), z: lerp(a.ball.z, b.ball.z, t), detected: b.ball.detected }
      : a.ball;
    return { index, players, ball };
  }

  /**
   * One player's recent path, oldest first: the data frames within `lengthFrames` before `index`, stopping at a gap,
   * then the interpolated head. Used for the speed-coloured trails. Pass `into` to reuse a list instead of making a new
   * one: this runs for every player on every frame.
   */
  trail(objectId: number, index: number, lengthFrames: number, into: PlayerPoint[] = []): PlayerPoint[] {
    const at = this.floor(index);
    const points = into;
    points.length = 0;
    for (let k = at; k >= 0; k--) {
      const f = this.frames[k];
      const newer = this.frames[k + 1];
      if (!f || index - f.index > lengthFrames || (k < at && newer && newer.index - f.index !== 1)) {
        break;
      }
      const p = f.players.get(objectId);
      if (!p) break;
      points.push(p);
    }
    points.reverse();
    const head = this.sample(index)?.players.get(objectId);
    if (head && points.length > 0) {
      points.push(head);
    }
    return points;
  }
}

/** How far behind the newest frame to draw, in seconds of wall time: room to interpolate without running dry. */
export const RENDER_LAG_S = 0.25;

/**
 * The drawing clock, in frame indices. It runs at speed × frame rate, stays a little behind the newest received frame,
 * eases back if it drifts, and snaps after a jump (seek, cut-away) or when paused.
 */
export class PlaybackClock {
  index = 0;
  private lastMs: number | null = null;

  constructor(private readonly frameRateHz: number) {}

  snap(index: number) {
    this.index = index;
  }

  tick(nowMs: number, latest: number | null, playing: boolean, speed: number): number {
    const dt = this.lastMs === null ? 0 : Math.min(0.25, (nowMs - this.lastMs) / 1000);
    this.lastMs = nowMs;
    if (latest === null) {
      return this.index;
    }
    if (!playing) {
      this.index = latest;
      return this.index;
    }
    const framesPerSecond = speed * this.frameRateHz;
    const target = latest - framesPerSecond * RENDER_LAG_S;
    this.index += framesPerSecond * dt;
    const drift = target - this.index;
    if (Math.abs(drift) > Math.max(framesPerSecond, this.frameRateHz)) {
      this.index = target; // more than a second out (a jump): snap
    } else {
      this.index += drift * Math.min(1, dt * 2 * Math.min(1, speed)); // ease back; gently in slow motion, or it would pulse with every frame that arrives
    }
    this.index = Math.min(this.index, latest);
    return this.index;
  }
}
