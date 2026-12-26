import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { useCallback, useEffect, useRef, useState } from "react";
import { connectReplay } from "../../online/engine";
import { ONLINE, type ReplayConnection } from "../../online/online";
import { useSession } from "../../state/session";
import { PlaybackClock, ReplayBuffer } from "./replayBuffer";
import type { PulseBatch, PulseCutaway, PulseMeter } from "./types";

/**
 * The clock, scrubber and meters table re-render at most four times a second (sooner when playback state changes);
 * the pitch reads the buffer every animation frame without React.
 */
const PANEL_INTERVAL_MS = 250;

/** Below the time between two frames on the fastest screens (about 2 ms). */
const SAME_FRAME_MS = 1;

/** Cut-aways shorter than this are skipped silently. */
const NOTICE_MIN_S = 2;

export interface PulseHud {
  index: number;
  clockS: number;
  period: number;
  playing: boolean;
  speed: number;
  ended: boolean;
}

/**
 * Playback state the renderers read every animation frame. Kept out of React state on purpose: 22 players at 60 fps
 * must not re-render the page. Only this class mutates it.
 */
export class PulseController {
  readonly buffer = new ReplayBuffer();
  private readonly clock: PlaybackClock;
  private playing = false;
  private speed = 1;
  private lastTickMs = -Infinity;
  private index = 0;

  constructor(readonly frameRateHz: number) {
    this.clock = new PlaybackClock(frameRateHz);
  }

  receive(batch: PulseBatch) {
    this.buffer.push(batch);
    this.playing = batch.playing;
    this.speed = batch.speed;
    if (batch.reset) {
      this.clock.snap(batch.index);
    }
  }

  /**
   * The (fractional) frame to draw now. The players, the camera and the panels each ask within one animation frame:
   * calls less than a millisecond apart get the same answer, so they all draw the same moment.
   */
  frameIndex(nowMs: number): number {
    if (nowMs - this.lastTickMs >= SAME_FRAME_MS) {
      this.index = this.clock.tick(nowMs, this.buffer.latestIndex, this.playing, this.speed);
      this.lastTickMs = nowMs;
    }
    return this.index;
  }
}

/** Connects to /hubs/pulse, joins the replay and exposes the controls (brief §8: JoinSession, Play, Pause, Seek, Speed). */
export function usePulseStream(sessionId: number, controller: PulseController) {
  const token = useSession((s) => s.token);
  const connection = useRef<ReplayConnection | null>(null);
  const [status, setStatus] = useState<"connecting" | "ready" | "error">("connecting");
  const [hud, setHud] = useState<PulseHud>({ index: 0, clockS: 0, period: 1, playing: false, speed: 1, ended: false });
  const [meters, setMeters] = useState<PulseMeter[]>([]);
  const [cutaway, setCutaway] = useState<PulseCutaway | null>(null);

  useEffect(() => {
    // The SignalR client sends the sign-in token itself (as ?access_token=… on the WebSocket, where headers can't go).
    const hub: ReplayConnection = ONLINE ? connectReplay() : new HubConnectionBuilder()
      .withUrl("/hubs/pulse", { accessTokenFactory: () => token ?? "" })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();
    connection.current = hub;

    let lastPanels = 0;
    let lastState = "";
    let latestMeters: PulseMeter[] = [];
    hub.on("frames", (batch: PulseBatch) => {
      controller.receive(batch);
      latestMeters = batch.meters ?? latestMeters;
      if (batch.cutaway && batch.cutaway.seconds >= NOTICE_MIN_S) setCutaway(batch.cutaway);
      const now = performance.now();
      const state = `${batch.playing}-${batch.speed}-${batch.ended}`;
      if (now - lastPanels >= PANEL_INTERVAL_MS || batch.reset || state !== lastState) {
        lastPanels = now;
        lastState = state;
        setHud({ index: batch.index, clockS: batch.clockS, period: batch.period, playing: batch.playing, speed: batch.speed, ended: batch.ended });
        setMeters(latestMeters);
      }
    });
    hub.onreconnected(() => void hub.invoke("JoinSession", sessionId));

    let cancelled = false;
    hub.start()
      .then(() => hub.invoke("JoinSession", sessionId))
      .then(() => { if (!cancelled) setStatus("ready"); })
      .catch(() => { if (!cancelled) setStatus("error"); });
    return () => {
      cancelled = true;
      connection.current = null;
      void hub.stop();
    };
  }, [sessionId, controller, token]);

  const send = useCallback((method: string, ...args: unknown[]) => {
    void connection.current?.invoke(method, ...args).catch(() => setStatus("error"));
  }, []);

  return {
    status,
    hud,
    meters,
    cutaway,
    dismissCutaway: useCallback(() => setCutaway(null), []),
    play: useCallback(() => send("Play"), [send]),
    pause: useCallback(() => send("Pause"), [send]),
    seek: useCallback((replayTimeS: number) => send("Seek", replayTimeS), [send]),
    setSpeed: useCallback((speed: number) => send("SetSpeed", speed), [send]),
  };
}
