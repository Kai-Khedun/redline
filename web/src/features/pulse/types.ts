// SignalR messages from /hubs/pulse. They are not in the OpenAPI document, so they mirror
// src/Redline.Api/Contracts/PulseDtos.cs by hand (the JSON hub protocol camel-cases the names).

/** One frame, packed: b = [x, y, z, detected] for the ball (or null); p = [objectId, x, y, detected, speedMs, …]. */
export interface PulseFrame {
  i: number;
  b: number[] | null;
  p: number[];
}

/** Numbers per player in PulseFrame.p. */
export const PLAYER_STRIDE = 5;

/** A player's running meters at the batch's frame. */
export interface PulseMeter {
  objectId: number;
  onPitch: boolean;
  /** The current position is extrapolated (off camera). */
  estimated: boolean;
  distanceM: number;
  hsrDistanceM: number;
  sprintDistanceM: number;
  hsrEfforts: number;
  sprintEfforts: number;
  accels: number;
  decels: number;
  speedMs: number | null;
  /** Peak so far over 1 s the camera saw; null until there is one. */
  peakSpeedMs: number | null;
  /** Part of distanceM that came from off-camera (extrapolated) positions. */
  estimatedDistanceM: number;
  walkDistanceM: number;
  jogDistanceM: number;
}

/** A stretch without tracking that playback skipped. */
export interface PulseCutaway {
  fromIndex: number;
  toIndex: number;
  seconds: number;
}

/** What the server pushes ("frames") about ten times a second while playing. */
export interface PulseBatch {
  index: number;
  clockS: number;
  period: number;
  playing: boolean;
  speed: number;
  ended: boolean;
  reset: boolean;
  frames: PulseFrame[];
  /** Null when they aren't due (about two batches in three): keep showing the last ones. */
  meters: PulseMeter[] | null;
  cutaway: PulseCutaway | null;
}

export interface PulseJoined {
  sessionId: number;
  frameCount: number;
  frameRateHz: number;
}
