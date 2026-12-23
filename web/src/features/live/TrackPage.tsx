import type { HubConnection } from "@microsoft/signalr";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useParams } from "react-router";
import { ApiError, apiGet } from "../../api/client";
import type { LiveInvite, LiveRunner } from "../../api/types";
import { RUNNER_COLOURS } from "../stadium/track";
import { connectLive } from "./useLive";

type Phase = "ready" | "starting" | "running" | "ended";

const WHY: Record<number, string> = {
  1: "Your phone said no to sharing its location. Allow it for this page in your browser's settings, then try again.",
  2: "Your phone can't find its position. Go outside, away from tall buildings.",
  3: "Finding your position is taking a while. Stay outside and give it a moment.",
};

/** Sends this phone's position while running, and stops completely when asked to. */
function usePhone(code: string) {
  const [phase, setPhase] = useState<Phase>("ready");
  const [me, setMe] = useState<LiveRunner | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const live = useRef<{ hub: HubConnection; watch: number; lock: WakeLockSentinel | null } | null>(null);

  const stop = (next: Phase) => {
    const l = live.current;
    live.current = null;
    if (l) {
      navigator.geolocation.clearWatch(l.watch);
      void l.lock?.release().catch(() => undefined);
      void l.hub.stop();
    }
    setPhase(next);
  };
  // Closing or leaving the page stops sharing too.
  useEffect(() => () => {
    const l = live.current;
    if (l) {
      navigator.geolocation.clearWatch(l.watch);
      void l.hub.stop();
    }
  }, []);

  const start = async (name: string) => {
    setProblem(null);
    if (!("geolocation" in navigator) || !window.isSecureContext) {
      setProblem("This page has to be opened over https for your phone to share its location. Ask for the secure address.");
      return;
    }
    setPhase("starting");
    const hub = connectLive(null);
    try {
      await hub.start();
      setMe(await hub.invoke<LiveRunner>("Join", code, name, false));
    } catch (e) {
      setProblem(e instanceof Error && e.message.includes("HubException:") ? e.message.split("HubException:")[1]!.trim() : "That didn't connect. Check the Wi-Fi and try again.");
      setPhase("ready");
      void hub.stop();
      return;
    }
    hub.on("ended", () => stop("ended"));
    hub.onclose(() => { if (live.current) stop("ended"); }); // a lost connection must never look like a live one
    const watch = navigator.geolocation.watchPosition(
      ({ coords, timestamp }) => {
        setProblem(null);
        void hub.invoke<LiveRunner | null>("Move", coords.latitude, coords.longitude, coords.accuracy, timestamp)
          .then((r) => (r ? setMe(r) : setProblem("Your position is too rough to use yet. Stay outside and it will settle.")))
          .catch((e: unknown) => { if (e instanceof Error && e.message.includes("session has ended")) stop("ended"); });
      },
      (e) => {
        setProblem(WHY[e.code] ?? e.message);
        if (e.code === 1) stop("ready");
      },
      { enableHighAccuracy: true, maximumAge: 0, timeout: 20_000 },
    );
    // Keeps the screen on: phones stop sending positions when it locks.
    const lock = "wakeLock" in navigator ? await navigator.wakeLock.request("screen").catch(() => null) : null;
    live.current = { hub, watch, lock };
    setPhase("running");
  };

  return { phase, me, problem, start, stop };
}

/** /track/:code: a phone joins a live session. Nothing is shared until Start is pressed. */
export default function TrackPage() {
  const { code = "" } = useParams();
  const invite = useQuery<LiveInvite, ApiError>({ queryKey: ["live", code], queryFn: () => apiGet(`/api/live/${encodeURIComponent(code)}`), retry: false });
  const phone = usePhone(code);
  const [name, setName] = useState("");
  const [allowed, setAllowed] = useState(false);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    void phone.start(name);
  };

  return (
    <main className="mx-auto flex min-h-dvh max-w-md flex-col px-5 pt-6 pb-8">
      <p className="display text-3xl font-extrabold tracking-wider text-volt uppercase">Redline</p>
      {invite.isError && <div className="my-auto"><h1 className="display text-5xl font-extrabold uppercase">Session not found</h1><p className="mt-3 text-muted">{invite.error.message}</p></div>}

      {invite.data && (phone.phase === "ready" || phone.phase === "starting") && (
        <form onSubmit={submit} className="my-auto">
          <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase">You're the dot</h1>
          <p className="mt-4 text-lg">Press start, walk or run around outside, and watch yourself move on the big screen.</p>
          <ul className="mt-6 space-y-2.5 text-sm text-muted">
            <li>Club staff, and anyone who can see the big screen, see the name you type, how you move, how far and how fast. It doesn't show where you are in the world.</li>
            <li>Your phone sends its position to {invite.data.clubName}'s session about once a second. Nothing is kept once the session ends.</li>
            <li>Stop any time. Closing this page stops it too.</li>
            <li>Under 18? Only start if your parent or guardian has said yes.</li>
          </ul>
          <label htmlFor="runner-name" className="mt-8 block text-sm text-muted">Name on the screen</label>
          <input id="runner-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={20} autoComplete="off" placeholder="First name or nickname" className="mt-1.5 w-full rounded-xl border border-line bg-surface px-4 py-3.5 text-lg" />
          <label className="mt-5 flex items-start gap-3 text-sm">
            <input type="checkbox" required checked={allowed} onChange={(e) => setAllowed(e.target.checked)} className="mt-0.5 size-5 shrink-0 accent-volt" />
            I'm 18 or older, or my parent or guardian has said yes.
          </label>
          <button type="submit" disabled={phone.phase === "starting"} className="mt-4 w-full rounded-full bg-volt px-6 py-4 text-lg font-medium text-bg disabled:opacity-60">{phone.phase === "starting" ? "Connecting…" : "Share my location and start"}</button>
          {phone.problem && <p role="alert" className="mt-4 text-sm text-flag">{phone.problem}</p>}
        </form>
      )}

      {phone.phase === "running" && phone.me && (
        <div className="my-auto text-center">
          <p className="flex items-center justify-center gap-2.5 text-lg"><span aria-hidden="true" className="live-dot size-3.5 rounded-full" style={{ background: RUNNER_COLOURS[phone.me.colour] }} />{phone.me.name}</p>
          <p className="display mt-4 text-[9rem] leading-none font-extrabold tabular-nums">{phone.me.kmh === null ? "…" : phone.me.kmh.toFixed(1)}</p>
          <p className="text-muted">km/h</p>
          <p className="mt-8 text-lg"><span className="num">{phone.me.distanceM}</span> m so far</p>
          <p className="mt-1 min-h-5 text-sm text-muted" role="status">{phone.problem ?? (phone.me.accuracyM === null ? "Finding your position. Go outside if you're indoors." : `Your phone is accurate to about ${Math.round(phone.me.accuracyM)} m`)}</p>
          <button type="button" onClick={() => phone.stop("ended")} className="mt-10 w-full rounded-full bg-text px-6 py-4 text-lg font-medium text-bg">Stop sharing</button>
          <p className="mt-3 text-sm text-muted">Keep this page open and the screen on.</p>
        </div>
      )}

      {phone.phase === "ended" && (
        <div className="my-auto">
          <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase">{phone.me && phone.me.distanceM > 0 ? `${phone.me.distanceM} metres` : "All done"}</h1>
          <p className="mt-4 text-lg">You've stopped sharing. Your dot and track are deleted, and nothing is left once the session ends.</p>
          <button type="button" onClick={() => phone.stop("ready")} className="mt-8 rounded-full bg-raised px-6 py-3 text-sm">Go again</button>
        </div>
      )}
    </main>
  );
}
