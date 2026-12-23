import { useMutation } from "@tanstack/react-query";
import QRCode from "qrcode";
import { Suspense, lazy, useEffect, useState } from "react";
import { ApiError, apiDelete, apiPost } from "../../api/client";
import type { LiveRunner, LiveSession } from "../../api/types";
import { RUNNER_COLOURS, sizeNote } from "../stadium/track";
import { pageAddress } from "../../online/online";
import { useLiveWatch, useTestRunner } from "./useLive";

const RunStage = lazy(() => import("../stadium/RunStage"));

const reduced = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;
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
      {qr && <img src={qr} alt={`QR code to join session ${code}`} className="w-full max-w-56 rounded-xl" />}
      <p className="mt-4 text-sm text-muted">Scan it with a phone, or open <span className="break-all text-text">{link}</span></p>
      <p className="display mt-3 text-5xl font-extrabold tracking-widest">{code}</p>
      {(unreachable || insecure) && (
        <p className="mt-3 rounded-lg bg-caution/10 px-3 py-2 text-sm">
          {unreachable ? "Phones can't open “localhost”. " : "Phones only share their location with a secure (https) page. "}
          Run <code className="num text-xs">scripts\live.ps1</code> on this computer and use the address it opens.
        </p>
      )}
    </div>
  );
}

function RunnerRow({ runner, following, onFollow }: { runner: LiveRunner; following: boolean; onFollow: () => void }) {
  return (
    <li>
      <button type="button" onClick={onFollow} aria-pressed={following} className={`w-full rounded-xl px-3 py-3 text-left ${following ? "bg-raised" : "hover:bg-raised/60"}`}>
        <span className="flex items-center gap-2.5">
          <span aria-hidden="true" className="size-3 rounded-full" style={{ background: RUNNER_COLOURS[runner.colour] }} />
          <span className="truncate font-medium">{runner.name}</span>
          {runner.isTest && <span className="rounded bg-line px-1.5 text-xs text-muted">simulated</span>}
          <span className="ml-auto text-xs text-muted">{following ? "Following" : "Follow"}</span>
        </span>
        <span className="mt-1.5 flex items-baseline gap-4">
          <span className="display text-4xl font-semibold tabular-nums">{runner.kmh === null ? "…" : runner.kmh.toFixed(1)}<span className="ml-1 text-base text-muted">km/h</span></span>
          <span className="text-sm text-muted"><span className="num text-text">{runner.distanceM}</span> m</span>
          <span className="text-sm text-muted">{runner.accuracyM === null ? "finding satellites" : `±${Math.round(runner.accuracyM)} m`}</span>
        </span>
      </button>
    </li>
  );
}

/** /live: staff open a session, phones scan the code, and everyone becomes a dot in the stadium. */
export default function LivePage() {
  const [session, setSession] = useState<LiveSession | null>(null);
  const open = useMutation<LiveSession, ApiError>({ mutationFn: () => apiPost("/api/live", {}), onSuccess: setSession });
  const end = useMutation<void, ApiError, string>({ mutationFn: (code) => apiDelete(`/api/live/${code}`), onSettled: () => setSession(null) });
  const code = session?.code ?? null;
  const { stage, runners, error } = useLiveWatch(code);
  const test = useTestRunner(code);
  const [followed, setFollowed] = useState<number | null>(null);
  const follow = (id: number) => {
    stage.follow(id);
    setFollowed(followed === id ? null : id);
  };

  if (!session) {
    return (
      <div className="mx-auto max-w-3xl py-[8vh]">
        <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase md:text-8xl">Your phone is the tracker</h1>
        <p className="mt-5 max-w-xl text-lg text-muted">Open a session, let players scan the code, and watch them move around the stadium while they move around outside.</p>
        <button type="button" disabled={open.isPending} onClick={() => open.mutate()} className="mt-8 rounded-full bg-volt px-8 py-4 text-base font-medium text-bg disabled:opacity-60">Start a live session</button>
        {open.error && <p role="alert" className="mt-4 text-sm text-flag">{open.error.message}</p>}
        <dl className="mt-14 grid gap-8 border-t border-line pt-8 sm:grid-cols-2">
          <div><dt className="font-medium">What phones are good for</dt><dd className="mt-1 text-sm text-muted">Where someone went, how far, and roughly how fast. A phone knows its position about once a second, to within a few metres, so it can't time a sprint.</dd></div>
          <div><dt className="font-medium">Club vests</dt><dd className="mt-1 text-sm text-muted">They measure ten times a second. They aren't connected live yet, but a file exported from one already plays in Your run.</dd></div>
        </dl>
      </div>
    );
  }

  return (
    <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_18rem]">
      <section aria-label="Live pitch" className="relative h-[70vh] overflow-hidden rounded-2xl bg-bg lg:h-[calc(100vh-8.5rem)]">
        <Suspense fallback={null}>
          <RunStage model={stage.model} label="Live positions in the stadium" reducedMotion={reduced()} />
        </Suspense>
        <p className="pointer-events-none absolute top-4 left-4 flex items-center gap-2 rounded-full bg-bg/75 px-3.5 py-1.5 text-sm"><span aria-hidden="true" className="live-dot size-2 rounded-full bg-volt" />Live</p>
        {runners.length === 0 && <p className="pointer-events-none absolute inset-x-0 bottom-[18%] text-center text-lg">Waiting for the first phone</p>}
        <p className="pointer-events-none absolute bottom-4 left-4 max-w-sm rounded-md bg-bg/75 px-2.5 py-1 text-xs text-muted">The ring around a dot is how far out the phone may be.{stage.model.fit.scale < 0.99 ? ` ${sizeNote(stage.model.fit)}.` : ""}</p>
      </section>
      <aside className="space-y-6">
        <Invite code={session.code} />
        {error && <p role="alert" className="text-sm text-flag">{error}</p>}
        <ul className="space-y-1" aria-label="Runners">{runners.map((r) => <RunnerRow key={r.id} runner={r} following={followed === r.id} onFollow={() => follow(r.id)} />)}</ul>
        <div className="flex flex-wrap gap-2">
          <button type="button" onClick={test.toggle} className="rounded-full bg-raised px-4 py-2 text-sm hover:bg-line">{test.on ? "Remove the test runner" : "Add a test runner"}</button>
          <button type="button" onClick={() => end.mutate(session.code)} className="rounded-full bg-raised px-4 py-2 text-sm hover:bg-line">End session</button>
        </div>
        <p className="text-xs text-muted">Nothing here is saved. When a phone leaves, its dot and track are deleted. Everything else goes when the session ends.</p>
      </aside>
    </div>
  );
}
