import { useMutation } from "@tanstack/react-query";
import QRCode from "qrcode";
import { Suspense, lazy, useEffect, useState } from "react";
import { ApiError, apiDelete, apiPost } from "../../api/client";
import type { LiveSession } from "../../api/types";
import { RUNNER_COLOURS, sizeNote } from "../stadium/track";
import { pageAddress } from "../../online/online";
import { Stage } from "../../ui/Stage";
import { useWide } from "../../ui/useWide";
import { useLiveWatch, useTestRunner, type SeenRunner } from "./useLive";

const RunStage = lazy(() => import("../stadium/RunStage"));

const reduced = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;
/** The panel floats over the right of the picture: the pitch moves left by this share of the width. */
const ROOM_FOR_PANEL = 0.12;
const LOCAL = ["localhost", "127.0.0.1", "[::1]"];

/** The code to scan, or why phones can't reach this address. */
function Invite({ code }: { code: string }) {
  const link = pageAddress(`/track/${code}`);
  const [qr, setQr] = useState("");
  useEffect(() => {
    void QRCode.toDataURL(link, { margin: 1, width: 440, color: { dark: "#07090b", light: "#e8edf2" } }).then(setQr);
  }, [link]);
  const unreachable = LOCAL.includes(window.location.hostname);
  const insecure = window.location.protocol !== "https:";
  return (
    <div>
      {qr && <img src={qr} alt={`QR code to join session ${code}`} className="w-full max-w-52 rounded-2xl" />}
      <p className="mt-4 text-sm text-muted">Scan it with a phone, or open <span className="break-all text-text">{link}</span></p>
      <p className="display mt-3 text-5xl font-extrabold tracking-widest">{code}</p>
      {(unreachable || insecure) && (
        <p className="mt-3 rounded-2xl border border-caution/40 bg-caution/10 px-4 py-3 text-sm">
          {unreachable ? "Phones can't open “localhost”. " : "Phones only share their location with a secure (https) page. "}
          Run <code className="num text-xs">scripts\live.ps1</code> on this computer and use the address it opens.
        </p>
      )}
    </div>
  );
}

/** A phone reports about once a second, so after this long something is in the way. */
const QUIET_S = 8;

/** The time, once a second, for "no signal for 12 s". */
function useNow() {
  const [now, setNow] = useState(() => performance.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(performance.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  return now;
}

/** With more than this many on the pitch the list goes to one line each, and comes first. */
const ROOMY = 4;

function RunnerRow({ runner, now, small, following, onFollow }: { runner: SeenRunner; now: number; small: boolean; following: boolean; onFollow: () => void }) {
  const silentS = Math.round((now - runner.seenMs) / 1000);
  const quiet = runner.signalLost || (runner.accuracyM !== null && silentS >= QUIET_S);
  const dot = <span aria-hidden="true" className={`size-3 shrink-0 rounded-full ${quiet ? "opacity-35" : ""}`} style={{ background: RUNNER_COLOURS[runner.colour] }} />;
  if (small) {
    return (
      <li>
        <button type="button" onClick={onFollow} aria-pressed={following} className={`flex min-h-11 w-full items-center gap-2 rounded-xl px-2 text-left text-sm ${following ? "glass-lit" : "hover:bg-white/8"}`}>
          {dot}
          {runner.number !== null && <span className="num w-5 text-muted">{runner.number}</span>}
          <span className="min-w-0 flex-1 truncate">{runner.name}{runner.isTest && runner.number === null && <span className="ml-2 text-xs text-muted">simulated</span>}</span>
          {quiet ? <span className="text-xs text-caution">no signal</span> : <span className="num w-10 text-right">{runner.kmh === null ? "…" : runner.kmh.toFixed(1)}<span className="sr-only"> kilometres an hour</span></span>}
          <span className="num w-14 text-right text-muted">{runner.distanceM} m</span>
        </button>
      </li>
    );
  }
  return (
    <li>
      <button type="button" onClick={onFollow} aria-pressed={following} className={`w-full rounded-2xl px-4 py-3 text-left ${following ? "glass-lit" : "glass hover:bg-white/8"}`}>
        <span className="flex items-center gap-2.5">
          {dot}
          <span className="truncate font-medium">{runner.name}</span>
          {runner.isTest && <span className="rounded-full bg-white/10 px-2 text-xs text-muted">simulated</span>}
          <span className="ml-auto text-xs text-muted">{following ? "Following" : "Follow"}</span>
        </span>
        <span className="mt-1.5 flex items-baseline gap-4">
          <span className="display text-4xl font-semibold tabular-nums">{runner.kmh === null || quiet ? "…" : runner.kmh.toFixed(1)}<span className="ml-1 text-base text-muted">km/h</span></span>
          <span className="text-sm text-muted"><span className="num text-text">{runner.distanceM}</span> m</span>
          {quiet ? <span className="text-sm text-caution">no signal{silentS >= QUIET_S ? ` for ${silentS} s` : ""}</span>
            : <span className="text-sm text-muted">{runner.accuracyM === null ? "finding satellites" : `±${Math.round(runner.accuracyM)} m`}</span>}
        </span>
      </button>
    </li>
  );
}

/** Something staff can let onto the pitch. */
function Switch({ label, note, on, onChange }: { label: string; note: string; on: boolean; onChange: (on: boolean) => void }) {
  return (
    <label className="flex items-center gap-4 py-2.5 text-sm">
      <span className="flex-1">{label}<span className="mt-0.5 block text-xs text-muted">{note}</span></span>
      <input type="checkbox" role="switch" checked={on} onChange={(e) => onChange(e.target.checked)} className="switch" />
    </label>
  );
}

/** Lets the club's trackers or the simulated vests into a session. The switch moves at once, and back if the server refuses. */
function useLiveSwitch(code: string | null, what: "trackers" | "simulation") {
  const [on, setOn] = useState<{ code: string | null; on: boolean }>({ code: null, on: false });
  const change = useMutation<unknown, ApiError, boolean>({
    mutationFn: (next) => apiPost(`/api/live/${code}/${what}`, { on: next }),
    onMutate: (next) => setOn({ code, on: next }),
    onError: (_, next) => setOn({ code, on: !next }),
  });
  return { on: on.on && on.code === code, error: change.error, set: (next: boolean) => { if (!change.isPending) change.mutate(next); } }; // a new session starts with everything off
}

/** /live: staff open a session, phones scan the code, and everyone becomes a dot in the stadium. */
export default function LivePage() {
  const [session, setSession] = useState<LiveSession | null>(null);
  const open = useMutation<LiveSession, ApiError>({ mutationFn: () => apiPost("/api/live", {}), onSuccess: setSession });
  const end = useMutation<void, ApiError, string>({ mutationFn: (code) => apiDelete(`/api/live/${code}`), onSettled: () => setSession(null) });
  const code = session?.code ?? null;
  const { stage, runners, error } = useLiveWatch(code);
  const test = useTestRunner(code);
  const trackers = useLiveSwitch(code, "trackers");
  const simulation = useLiveSwitch(code, "simulation");
  const [followed, setFollowed] = useState<number | null>(null);
  const follow = (id: number) => {
    stage.follow(id);
    setFollowed(followed === id ? null : id);
  };

  const wide = useWide();
  const now = useNow();
  const squad = runners.length > ROOMY;

  if (!session) {
    return (
      <div className="mx-auto max-w-7xl pb-10">
        <Stage title="Your phone is the tracker" lead="Open a session, let players scan the code, and watch them move around the stadium while they move around outside.">
          <button type="button" disabled={open.isPending} onClick={() => open.mutate()} className="btn mt-8 min-h-13 px-8 text-base">Start a live session</button>
          {open.error && <p role="alert" className="mt-4 text-sm text-flag">{open.error.message}</p>}
          <dl className="mt-14 grid gap-5 sm:grid-cols-2">
            <div className="glass rounded-2xl p-6"><dt className="display text-2xl font-semibold">What phones are good for</dt><dd className="mt-2 text-muted">Where someone went, how far, and roughly how fast. A phone knows its position about once a second, to within a few metres, so it can't time a sprint.</dd></div>
            <div className="glass rounded-2xl p-6"><dt className="display text-2xl font-semibold">Club vests</dt><dd className="mt-2 text-muted">They measure ten times a second. After a session, the Head of Performance adds the whole squad's file under Setup. Trackers that can send while they move show up here live, each with a key of its own.</dd></div>
          </dl>
        </Stage>
      </div>
    );
  }

  return (
    <div className="relative pb-6 md:pb-0">
      <h1 className="sr-only">Live session {session.code}</h1>
      <section aria-label="Live pitch" className="relative h-[55vh] overflow-hidden rounded-3xl border border-white/9 bg-bg md:h-[max(38rem,calc(100vh-8.5rem))]">
        <Suspense fallback={null}>
          <RunStage model={stage.model} label="Live positions in the stadium" reducedMotion={reduced()} left={wide ? ROOM_FOR_PANEL : 0} />
        </Suspense>
        <p className="pointer-events-none absolute top-4 left-4 flex items-center gap-2.5 rounded-full border border-white/12 bg-bg/75 px-4 py-1.5"><span aria-hidden="true" className="live-dot size-2.5 rounded-full bg-volt" />Live</p>
        {runners.length === 0 && <p className="display pointer-events-none absolute inset-x-0 bottom-[14%] text-center text-3xl font-semibold md:right-80">Waiting for the first player</p>}
        <p className="pointer-events-none absolute bottom-4 left-4 max-w-sm text-xs text-text/70">The ring around a dot is how far out its position may be.{stage.model.fit.scale < 0.99 ? ` ${sizeNote(stage.model.fit)}.` : ""}</p>
      </section>
      <aside className="mt-5 space-y-5 md:absolute md:inset-y-4 md:right-4 md:mt-0 md:w-76 md:overflow-y-auto md:rounded-2xl md:border md:border-white/12 md:bg-bg/80 md:p-5">
        {squad ? <details><summary className="cursor-pointer text-sm text-tracking">Let another phone in</summary><div className="mt-4"><Invite code={session.code} /></div></details> : <Invite code={session.code} />}
        {error && <p role="alert" className="text-sm text-flag">{error}</p>}
        <ul className={squad ? "-mx-2" : "space-y-2"} aria-label="Runners">{runners.map((r) => <RunnerRow key={r.id} runner={r} now={now} small={squad} following={followed === r.id} onFollow={() => follow(r.id)} />)}</ul>
        <div className="divide-y divide-white/8 border-y border-white/8">
          <Switch label="The club's trackers" note="Only players who agreed to be tracked live" on={trackers.on} onChange={trackers.set} />
          <Switch label="Ten simulated vests" note="Pretend players, no hardware" on={simulation.on} onChange={simulation.set} />
          <Switch label="A simulated phone" note="Joins the way a real one does" on={test.on} onChange={test.toggle} />
        </div>
        {(trackers.error ?? simulation.error) && <p role="alert" className="text-sm text-flag">{(trackers.error ?? simulation.error)!.message}</p>}
        <button type="button" onClick={() => end.mutate(session.code)} className="btn-quiet w-full">End session</button>
        <p className="text-xs text-muted">Nothing here is saved. When a player stops, their dot and track are deleted. If a phone or tracker goes quiet, its dot waits two minutes for it. Everything else goes when the session ends.</p>
      </aside>
    </div>
  );
}
