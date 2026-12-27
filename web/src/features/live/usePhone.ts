import { HubConnectionState, type HubConnection } from "@microsoft/signalr";
import { useEffect, useRef, useState } from "react";
import type { LiveJoined, LiveRunner } from "../../api/types";
import { Pocket, type Fix } from "./pocket";
import { connectLive, leaveLive } from "./useLive";

export type Phase = "ready" | "starting" | "running" | "ended";

const WHY: Record<number, string> = {
  1: "Your phone said no to sharing its location. Allow it for this page in your browser's settings, then try again.",
  2: "Your phone can't find its position. Go outside, away from tall buildings.",
  3: "Finding your position is taking a while. Stay outside and give it a moment.",
};
const TOO_ROUGH = "Your position is too rough to use yet. Stay outside and it will settle.";
const AWAY_TOO_LONG = "Your phone had no connection for more than two minutes, so you were taken off the screen. Start again when you're back online.";

/** Everything that runs while a phone is sharing, so that one function can stop all of it. */
interface Sharing { hub: HubConnection; watch: number; lock: WakeLockSentinel | null; pocket: Pocket }

const keepScreenOn = async () => ("wakeLock" in navigator ? navigator.wakeLock.request("screen").catch(() => null) : null);

function stopAll(l: Sharing) {
  navigator.geolocation.clearWatch(l.watch);
  void l.lock?.release().catch(() => undefined);
  l.pocket.empty();
  leaveLive(l.hub);
}

/**
 * Sends this phone's position while running, and stops completely when asked to. When the connection drops, the phone
 * saves its positions, tries again for two minutes, and carries on as the same dot with nothing missing.
 */
export function usePhone(code: string) {
  const [phase, setPhase] = useState<Phase>("ready");
  const [me, setMe] = useState<LiveRunner | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [online, setOnline] = useState(true);
  const live = useRef<Sharing | null>(null);

  const stop = (next: Phase, why: string | null = null) => {
    if (live.current) stopAll(live.current);
    live.current = null;
    setProblem(why);
    setPhase(next);
  };

  useEffect(() => {
    const leave = () => {
      if (!live.current) return;
      stopAll(live.current);
      live.current = null;
      setPhase("ended");
    };
    // A phone lets go of the screen whenever the page is hidden, so it has to be asked again.
    const back = () => {
      const l = live.current;
      if (l && document.visibilityState === "visible") void keepScreenOn().then((lock) => { l.lock = lock; });
    };
    window.addEventListener("pagehide", leave);
    document.addEventListener("visibilitychange", back);
    return () => {
      window.removeEventListener("pagehide", leave);
      document.removeEventListener("visibilitychange", back);
      leave(); // leaving the page stops sharing too
    };
  }, []);

  const start = async (name: string, agreedBy: "Adult" | "Guardian") => {
    setProblem(null);
    if (!("geolocation" in navigator) || !window.isSecureContext) {
      setProblem("This page has to be opened over https for your phone to share its location. Ask for the secure address.");
      return;
    }
    setPhase("starting");
    const hub = connectLive(null);
    const pocket = new Pocket();
    let joined: LiveJoined;
    try {
      await hub.start();
      joined = await hub.invoke<LiveJoined>("Join", code, name, false, agreedBy);
    } catch (e) {
      setProblem(e instanceof Error && e.message.includes("HubException:") ? e.message.split("HubException:")[1]!.trim() : "That didn't connect. Check the Wi-Fi and try again.");
      setPhase("ready");
      void hub.stop();
      return;
    }
    setMe(joined.runner);
    setOnline(true);

    /** False between a drop and the moment this phone is itself again: until then positions go in the pocket. */
    let ready = true;
    const send = async (fixes: Fix[]) => {
      if (fixes.length === 0) return;
      try {
        const runner = await hub.invoke<LiveRunner | null>("CatchUp", fixes);
        if (runner) setMe(runner);
        setProblem(runner ? null : TOO_ROUGH);
      } catch (e) {
        if (e instanceof Error && e.message.includes("session has ended")) stop("ended");
        else pocket.put(...fixes);
      }
    };
    hub.on("ended", () => stop("ended"));
    hub.onreconnecting(() => { ready = false; setOnline(false); });
    hub.onreconnected(async () => {
      const runner = await hub.invoke<LiveRunner | null>("Resume", code, joined.resumeKey).catch(() => null);
      if (!live.current) return;
      if (!runner) return stop("ready", AWAY_TOO_LONG);
      setMe(runner);
      await send(pocket.empty());
      ready = true;
      setOnline(true);
    });
    hub.onclose(() => { if (live.current) stop("ready", AWAY_TOO_LONG); }); // a lost connection must never look like a live one

    const watch = navigator.geolocation.watchPosition(
      ({ coords, timestamp }) => {
        pocket.put({ latitude: coords.latitude, longitude: coords.longitude, accuracyM: coords.accuracy, timeMs: timestamp });
        if (ready && hub.state === HubConnectionState.Connected) void send(pocket.empty());
      },
      (e) => {
        if (e.code === 1) stop("ready", WHY[1]);
        else setProblem(WHY[e.code] ?? e.message);
      },
      { enableHighAccuracy: true, maximumAge: 0, timeout: 20_000 },
    );
    live.current = { hub, watch, lock: await keepScreenOn(), pocket };
    setPhase("running");
  };

  return { phase, me, problem, online, start, stop };
}
