import { HubConnectionBuilder, LogLevel, type HubConnection } from "@microsoft/signalr";
import { useEffect, useState } from "react";
import type { LiveJoined, LiveRunner } from "../../api/types";
import { useSession } from "../../state/session";
import type { StageModel } from "../stadium/RunStage";
import { RUNNER_COLOURS, Track } from "../stadium/track";
import { retryAfterMs } from "./pocket";

/** Dots play this far behind the newest position, so there is always a next point to glide to. */
const DELAY_S = 1.3;
/** The half-pitch a session may fill before the picture zooms out. */
const ROOM_X_M = 47;
const ROOM_Y_M = 29;
/** How fast the zoom follows, per position received. */
const ZOOM_STEP = 0.25;

/** The server says something every four seconds, so after this long without a word the connection is gone. */
const SILENCE_MS = 10_000;

/** A connection that puts itself back together. A phone tries for as long as the server waits for it; a big screen keeps trying. */
export function connectLive(token: string | null): HubConnection {
  const hub = new HubConnectionBuilder()
    .withUrl("/hubs/live", token ? { accessTokenFactory: () => token } : {})
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (c) => retryAfterMs(c.previousRetryCount, token ? 0 : c.elapsedMilliseconds) })
    .configureLogging(LogLevel.Error)
    .build();
  hub.serverTimeoutInMilliseconds = SILENCE_MS;
  hub.keepAliveIntervalInMilliseconds = 4000;
  return hub;
}

/** Says goodbye before hanging up, so the dot goes at once. Without a goodbye the server waits for the phone to come back. */
export function leaveLive(hub: HubConnection) {
  void hub.send("Leave").catch(() => undefined).finally(() => void hub.stop());
}

/** Everyone on the big screen, as the 3D stage reads them. Positions arrive once a second; the stage draws every frame. */
export class LiveStage {
  readonly model: StageModel = { tracks: new Map(), timeOf: (track) => this.timeOf(track), fit: { cx: 0, cy: 0, turned: false, scale: 1 }, followId: null };
  private readonly arrived = new Map<number, { t: number; atMs: number }>();
  private wanted = 1;

  receive(r: LiveRunner) {
    let track = this.model.tracks.get(r.id);
    if (!track) {
      track = new Track(r.id, r.number === null ? r.name : String(r.number), RUNNER_COLOURS[r.colour % RUNNER_COLOURS.length]!);
      this.model.tracks.set(r.id, track);
    }
    if (r.accuracyM === null) return; // joined, no position yet
    track.accuracyM = r.accuracyM;
    track.points.push({ t: r.elapsedS + this.fraction(track, r.elapsedS), x: r.x, y: r.y, kmh: r.kmh ?? 0 });
    this.arrived.set(r.id, { t: track.points[track.points.length - 1]!.t, atMs: performance.now() });
    this.wanted = Math.min(this.wanted, ROOM_X_M / Math.max(1, Math.abs(r.x)), ROOM_Y_M / Math.max(1, Math.abs(r.y)));
    this.model.fit.scale += (this.wanted - this.model.fit.scale) * ZOOM_STEP;
  }

  remove(id: number) {
    this.model.tracks.delete(id);
    this.arrived.delete(id);
    if (this.model.followId === id) this.model.followId = null;
  }

  follow(id: number | null) {
    this.model.followId = this.model.followId === id ? null : id;
  }

  /** The clock stands still over a pause, but every position still needs a moment of its own. */
  private fraction(track: Track, elapsedS: number) {
    const last = track.points[track.points.length - 1];
    return last && last.t >= elapsedS ? last.t - elapsedS + 0.25 : 0;
  }

  private timeOf(track: Track) {
    const last = this.arrived.get(track.id);
    return last ? Math.max(track.points[0]!.t, Math.min(last.t, last.t - DELAY_S + (performance.now() - last.atMs) / 1000)) : 0;
  }
}

/** A runner on the list, and when it was last heard from (by this screen's clock). */
export interface SeenRunner extends LiveRunner { seenMs: number }

/** Watches a session: the stage for the 3D view and a list for the panel. */
export function useLiveWatch(code: string | null) {
  const token = useSession((s) => s.token);
  const [stage] = useState(() => new LiveStage());
  const [runners, setRunners] = useState<SeenRunner[]>([]);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!code) return;
    const hub = connectLive(token);
    let closed = false;
    const show = (r: LiveRunner) => {
      stage.receive(r);
      setRunners((all) => [...all.filter((x) => x.id !== r.id), { ...r, seenMs: performance.now() }].sort((a, b) => a.id - b.id));
    };
    const remove = (id: number) => {
      stage.remove(id);
      setRunners((all) => all.filter((x) => x.id !== id));
    };
    const watch = async () => {
      const everyone = await hub.invoke<LiveRunner[]>("Watch", code);
      [...stage.model.tracks.keys()].filter((id) => !everyone.some((r) => r.id === id)).forEach(remove); // left while this screen was away
      everyone.forEach(show);
      setError(null);
    };
    const failed = () => { if (!closed) setError("The live screen couldn't connect. Reload the page to try again."); };
    hub.on("runner", show);
    hub.on("left", remove);
    hub.on("ended", () => setError("This session has ended."));
    hub.onreconnecting(() => setError("This screen lost its connection. Trying again…"));
    hub.onreconnected(() => void watch().catch(failed));
    hub.onclose(failed);
    hub.start().then(watch).catch(failed);
    return () => {
      closed = true;
      void hub.stop();
      stage.model.tracks.clear();
      setRunners([]);
      setError(null);
    };
  }, [code, token, stage]);

  return { stage, runners, error };
}

/** One lap of a figure of eight, as a phone would report it: once a second, a metre or two out. */
function testPosition(second: number) {
  const angle = second * 0.09;
  const wander = Math.sin(second * 1.7) * 0.6;
  const x = 38 * Math.sin(angle) + wander;
  const y = 20 * Math.sin(angle * 2) + wander;
  const metresPerDegree = 111_195;
  return { latitude: -0.5 + y / metresPerDegree, longitude: 0.5 + x / metresPerDegree };
}

/** A pretend phone, for showing the screen without one. It joins like any phone and is labelled as a test. */
export function useTestRunner(code: string | null) {
  const [on, setOn] = useState(false);
  useEffect(() => {
    if (!on || !code) return;
    const hub = connectLive(null);
    let second = 0;
    let timer = 0;
    hub.start()
      .then(() => hub.invoke<LiveJoined>("Join", code, "Test runner", true, "Adult"))
      .then(() => {
        const send = () => {
          const at = testPosition(second);
          void hub.invoke("Move", at.latitude, at.longitude, 4, second * 1000).catch(() => window.clearInterval(timer));
          second += 1;
        };
        send();
        timer = window.setInterval(send, 1000);
      })
      .catch(() => setOn(false));
    return () => {
      window.clearInterval(timer);
      leaveLive(hub);
    };
  }, [on, code]);
  return { on, toggle: () => setOn((v) => !v) };
}
