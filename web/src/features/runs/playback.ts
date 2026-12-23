import type { Run } from "../../api/types";
import type { StageModel } from "../stadium/RunStage";
import { fitToPitch, trackFromRun, type Track } from "../stadium/track";

/** How much of the run before the fastest five seconds the highlight starts, and how long it lasts. */
const LEAD_S = 5;
const HIGHLIGHT_S = 13;

export interface PlaybackView { t: number; kmh: number; metres: number; playing: boolean; rate: number; following: boolean }

/**
 * The clock of one replay. The 3D stage reads `model` on every frame and the page asks for a `view` ten times a second,
 * so playing a run never re-renders the scene.
 */
export class Playback {
  readonly track: Track;
  readonly model: StageModel;
  readonly totalS: number;
  private t = 0;
  private rate = 8;
  private playing = true;
  private stopAtS: number | null = null;

  constructor(private readonly run: Run) {
    this.track = trackFromRun(run);
    this.totalS = run.path.t[run.path.t.length - 1] ?? 0;
    this.model = { tracks: new Map([[this.track.id, this.track]]), timeOf: () => this.t, fit: fitToPitch(this.track.points), followId: null };
  }

  advance(seconds: number) {
    if (!this.playing) return;
    this.t = Math.min(this.totalS, this.t + seconds * this.rate);
    if (this.t >= this.totalS || (this.stopAtS !== null && this.t >= this.stopAtS)) {
      this.playing = false;
      this.stopAtS = null;
    }
  }

  toggle() {
    if (this.t >= this.totalS) this.t = 0;
    this.playing = !this.playing;
    this.stopAtS = null;
  }

  seek(t: number) {
    this.t = Math.min(this.totalS, Math.max(0, t));
    this.stopAtS = null;
  }

  setRate(rate: number) {
    this.rate = rate;
  }

  follow(on: boolean) {
    this.model.followId = on ? this.track.id : null;
  }

  /** Real speed, close up, from just before the fastest five seconds to just after. */
  showFastest() {
    this.seek((this.run.fastestStartS ?? 0) - LEAD_S);
    this.stopAtS = this.t + HIGHLIGHT_S;
    this.rate = 1;
    this.playing = true;
    this.follow(true);
  }

  view(): PlaybackView {
    return { t: this.t, kmh: this.track.at(this.t)?.kmh ?? 0, metres: this.track.distanceAt(this.t), playing: this.playing, rate: this.rate, following: this.model.followId !== null };
  }
}
