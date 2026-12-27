import { useCallback, useEffect, useState } from "react";
import type { PulseManifest, PulseMoment } from "../../api/types";
import { fmt } from "../../ui/format";
import { KMH_PER_MS } from "./geometry";
import type { PulseController } from "./usePulseStream";

export type MomentKind = "Burst" | "Stop" | "Sprint";

/** What each kind is called, and its colour on the grass, on the timeline and on its card. */
export const KINDS: Record<MomentKind, { one: string; many: string; colour: string }> = {
  Burst: { one: "Burst", many: "Bursts", colour: "#3dd9ff" },
  Stop: { one: "Hard stop", many: "Hard stops", colour: "#b48cff" },
  Sprint: { one: "Sprint", many: "Sprints", colour: "#d4ff3a" },
};

export const kindOf = (m: PulseMoment) => KINDS[m.kind as MomentKind];

/** The number that says it: "25 → 4" for a change of speed, "31.3" for a sprint's top speed (km/h). */
export function headline(m: PulseMoment): string {
  const kmh = (ms: number, digits = 0) => fmt(ms * KMH_PER_MS, digits);
  return m.kind === "Sprint" ? kmh(m.toMs, 1) : `${kmh(m.fromMs)} → ${kmh(m.toMs)}`;
}

/** "in 1.3 seconds" for a change of speed, "top speed in a 42 metre sprint" for a sprint. */
export const detail = (m: PulseMoment) => (m.kind === "Sprint" ? `top speed in a ${fmt(m.distanceM)} metre sprint` : `in ${fmt(m.durationS, 1)} seconds`);

/** How big it is, compared with others of its kind: top speed for a sprint, otherwise how much the speed changed. */
const size = (m: PulseMoment) => (m.kind === "Sprint" ? m.toMs : Math.abs(m.toMs - m.fromMs));

/** The best few of each kind, in match order. */
export function best(moments: PulseMoment[], ofEach: number): PulseMoment[] {
  return Object.keys(KINDS)
    .flatMap((kind) => moments.filter((m) => m.kind === kind).sort((a, b) => size(b) - size(a)).slice(0, ofEach))
    .sort((a, b) => a.peakIndex - b.peakIndex);
}

/** A moment plays from this long before its hardest point to this long after it, and slows down around it (seconds of the match). */
const LEAD_S = 3;
const AFTER_S = 2.2;
const SLOW_FROM_S = -0.5;
const SLOW_TO_S = 0.5;
export const SLOW_MOTION = 0.25;
const CHECK_MS = 40;

/** What to do at a point in a moment, in seconds from its hardest point. */
export const stepAt = (s: number) => ({ slow: s >= SLOW_FROM_S && s < SLOW_TO_S, hit: s >= 0, over: s >= AFTER_S });

interface Controls {
  seek: (replayTimeS: number) => void;
  play: () => void;
  setSpeed: (speed: number) => void;
}

/** Plays moments one after another: jump in before each, follow the player, slow down for the hit, then on to the next. */
export function useReel(manifest: PulseManifest, controller: PulseController, { seek, play, setSpeed }: Controls, follow: (objectId: number) => void) {
  const [queue, setQueue] = useState<PulseMoment[]>([]);
  /** The moment whose hardest point has been reached. */
  const [reached, setReached] = useState<PulseMoment | null>(null);
  const moment = queue[0] ?? null;
  const fps = manifest.frameRateHz;

  useEffect(() => {
    if (!moment) return;
    follow(moment.objectId);
    setSpeed(1);
    seek(Math.max(0, moment.peakIndex / fps - LEAD_S));
    play();
    let landed = false;
    let slow = false;
    const timer = window.setInterval(() => {
      const s = (controller.frameIndex(performance.now()) - moment.peakIndex) / fps;
      landed ||= s >= -LEAD_S - 0.5 && s < 0; // until the jump arrives, the picture is still somewhere else
      if (!landed) return;
      const now = stepAt(s);
      if (now.slow !== slow) {
        slow = now.slow;
        setSpeed(slow ? SLOW_MOTION : 1);
      }
      if (now.hit) setReached(moment);
      if (now.over) setQueue((q) => q.slice(1));
    }, CHECK_MS);
    return () => {
      window.clearInterval(timer);
      if (slow) setSpeed(1);
    };
  }, [moment, fps, controller, seek, play, setSpeed, follow]);

  return {
    moment,
    /** True from the hardest point on: time for the big words. */
    hit: moment !== null && reached === moment,
    left: queue.length,
    start: useCallback((moments: PulseMoment[]) => { setReached(null); setQueue(moments.map((m) => ({ ...m }))); }, []),
    stop: useCallback(() => setQueue([]), []),
  };
}

export type Reel = ReturnType<typeof useReel>;
