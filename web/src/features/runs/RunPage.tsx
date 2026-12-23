import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Suspense, lazy, useEffect, useRef, useState, type DragEvent } from "react";
import { ApiError, apiDelete, apiGet, apiPost } from "../../api/client";
import type { Run, RunSummary } from "../../api/types";
import { Go } from "../../app/transition";
import { publicFile } from "../../online/online";
import { isSignedIn, useSession } from "../../state/session";
import { formatShortDate } from "../../ui/format";
import { sizeNote } from "../stadium/track";
import { Playback } from "./playback";

const RunStage = lazy(() => import("../stadium/RunStage"));

const SPEEDS = [1, 8, 30] as const;
const reduced = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;

const time = (s: number) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, "0")}`;
const distance = (m: number) => (m >= 1000 ? `${(m / 1000).toFixed(2)} km` : `${Math.round(m)} m`);

/** A run playing in the stadium, with its clock, its numbers and a jump to the fastest five seconds. */
export function Replay({ run, highlight = false }: { run: Run; highlight?: boolean }) {
  const [playback] = useState(() => {
    const p = new Playback(run);
    if (highlight) p.showFastest();
    return p;
  });
  const [shown, setShown] = useState(() => playback.view());

  useEffect(() => {
    let frame = 0;
    let previous = performance.now();
    let sinceUpdate = 0;
    const tick = (now: number) => {
      const dt = Math.min(0.1, (now - previous) / 1000);
      previous = now;
      playback.advance(dt);
      sinceUpdate += dt;
      if (sinceUpdate > 0.1) {
        sinceUpdate = 0;
        setShown(playback.view());
      }
      frame = requestAnimationFrame(tick);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [playback]);

  const chip = (on: boolean) => `rounded-full px-3.5 py-2 text-sm ${on ? "bg-text text-bg" : "bg-raised text-text hover:bg-line"}`;
  const facts: [string, string][] = [
    ["Distance", distance(run.distanceM)],
    ["Time moving", time(run.movingS)],
    ["Fastest 5 seconds", run.fastestKmh === null ? "too short" : `${run.fastestKmh.toFixed(1)} km/h`],
    run.sprintsReliable ? ["Sprints", String(run.sprints ?? 0)] : ["Positions", run.sampleRateHz >= 0.75 ? `${run.sampleRateHz.toFixed(0)} a second` : `one every ${(1 / run.sampleRateHz).toFixed(0)} s`],
  ];

  return (
    <div>
      <div className="relative aspect-[4/5] overflow-hidden rounded-2xl bg-bg sm:aspect-[16/9] lg:aspect-[21/9]">
        <Suspense fallback={null}>
          <RunStage model={playback.model} label={`Replay of ${run.name} in the stadium`} reducedMotion={reduced()} />
        </Suspense>
        <div className="pointer-events-none absolute top-4 left-4 rounded-xl bg-bg/75 px-4 py-3" aria-hidden="true">
          <p className="display text-6xl leading-none font-extrabold tabular-nums">{distance(shown.metres)}</p>
          <p className="mt-1 text-sm text-muted"><span className="num text-text">{time(shown.t)}</span> · <span className="num text-text">{shown.kmh.toFixed(1)}</span> km/h</p>
        </div>
        <p className="pointer-events-none absolute right-4 bottom-4 rounded-md bg-bg/75 px-2.5 py-1 text-xs text-muted">{sizeNote(playback.model.fit)}</p>
      </div>
      <div className="mt-4 flex flex-wrap items-center gap-2">
        <button type="button" onClick={() => playback.toggle()} className="rounded-full bg-volt px-6 py-2 text-sm font-medium text-bg">{shown.playing ? "Pause" : "Play"}</button>
        {SPEEDS.map((s) => <button key={s} type="button" aria-pressed={shown.rate === s} onClick={() => playback.setRate(s)} className={chip(shown.rate === s)}>{s}×</button>)}
        {run.fastestKmh !== null && <button type="button" onClick={() => playback.showFastest()} className={chip(false)}>Your fastest 5 seconds</button>}
        <button type="button" aria-pressed={shown.following} onClick={() => playback.follow(!shown.following)} className={chip(shown.following)}>Follow</button>
        <input type="range" min={0} max={playback.totalS} step={1} value={shown.t} aria-label="Position in the run" onChange={(e) => playback.seek(Number(e.target.value))} className="min-w-40 flex-1 accent-volt" />
      </div>
      <dl className="mt-8 grid grid-cols-2 gap-x-6 gap-y-5 sm:grid-cols-4">
        {facts.map(([k, v]) => <div key={k}><dt className="text-sm text-muted">{k}</dt><dd className="display mt-1 text-4xl font-semibold">{v}</dd></div>)}
      </dl>
      <p className="mt-6 max-w-2xl text-sm text-muted">{run.note}</p>
    </div>
  );
}

/** Choose or drop a file, or use the made-up sample. */
function PickFile({ onFile, busy, error }: { onFile: (name: string, content: string) => void; busy: boolean; error: string | null }) {
  const input = useRef<HTMLInputElement>(null);
  const [over, setOver] = useState(false);
  const read = async (file: File | undefined) => {
    if (file) onFile(file.name, await file.text());
  };
  const drop = (e: DragEvent) => {
    e.preventDefault();
    setOver(false);
    void read(e.dataTransfer.files[0]);
  };
  const sample = async () => onFile("Sample run.gpx", await fetch(publicFile("sample-run.gpx")).then((r) => r.text()));
  return (
    <div onDragOver={(e) => { e.preventDefault(); setOver(true); }} onDragLeave={() => setOver(false)} onDrop={drop}
      className={`rounded-2xl border border-dashed px-6 py-12 text-center transition-colors ${over ? "border-volt bg-volt/5" : "border-line"}`}>
      <p className="text-lg">Drop a run here</p>
      <p className="mx-auto mt-2 max-w-md text-sm text-muted">On Strava, open an activity on the website and choose <b className="font-medium text-text">Export GPX</b>. On Garmin Connect, choose <b className="font-medium text-text">Export to TCX</b>. A vest's spreadsheet (CSV) works too.</p>
      <div className="mt-6 flex flex-wrap justify-center gap-3">
        <button type="button" disabled={busy} onClick={() => input.current?.click()} className="rounded-full bg-volt px-6 py-3 text-sm font-medium text-bg disabled:opacity-60">{busy ? "Reading…" : "Choose a file"}</button>
        <button type="button" disabled={busy} onClick={() => void sample()} className="rounded-full bg-raised px-6 py-3 text-sm hover:bg-line disabled:opacity-60">Try the sample run</button>
      </div>
      <input ref={input} type="file" accept=".gpx,.tcx,.csv,.fit" className="sr-only" aria-label="Run file" onChange={(e) => { void read(e.target.files?.[0]); e.target.value = ""; }} />
      {error && <p role="alert" className="mx-auto mt-5 max-w-md text-sm text-flag">{error}</p>}
      <p className="mx-auto mt-6 max-w-md text-xs text-muted">Redline keeps the shape of your run, not where you ran. The file is read once and not saved.</p>
    </div>
  );
}

/** /run: anyone can drop in a run and watch it in the stadium. A signed-in athlete can also keep it. */
export default function RunPage() {
  const session = useSession();
  const athlete = isSignedIn(session) && session.role === "Athlete";
  const client = useQueryClient();
  const [file, setFile] = useState<{ fileName: string; content: string } | null>(null);
  const [run, setRun] = useState<Run | null>(null);
  const listKey = [session.role, session.athleteId, "runs"];
  const saved = useQuery<RunSummary[], ApiError>({ queryKey: listKey, queryFn: () => apiGet("/api/me/runs"), enabled: athlete, retry: false });
  const refresh = () => void client.invalidateQueries({ queryKey: listKey });
  const preview = useMutation<Run, ApiError, { fileName: string; content: string }>({ mutationFn: (body) => apiPost("/api/runs/preview", body), onSuccess: (r, body) => { setRun(r); setFile(body); } });
  const keep = useMutation<Run, ApiError, { fileName: string; content: string }>({ mutationFn: (body) => apiPost("/api/me/runs", body), onSuccess: (r) => { setRun(r); refresh(); } });
  const open = useMutation<Run, ApiError, number>({ mutationFn: (id) => apiGet(`/api/me/runs/${id}`), onSuccess: (r) => { setRun(r); setFile(null); } });
  const remove = useMutation<void, ApiError, number>({ mutationFn: (id) => apiDelete(`/api/me/runs/${id}`), onSuccess: () => { setRun(null); refresh(); } });

  return (
    <div className="mx-auto max-w-6xl">
      <header className="mb-8 flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="display text-5xl leading-none font-extrabold uppercase md:text-7xl">{run ? run.name : "Your run, in the stadium"}</h1>
          {!run && <p className="mt-3 max-w-xl text-lg text-muted">Take a run you've already done and watch yourself do it again under the lights.</p>}
        </div>
        {run && (
          <div className="flex gap-2">
            {athlete && run.id === null && file && <button type="button" disabled={keep.isPending} onClick={() => keep.mutate(file)} className="rounded-full bg-volt px-5 py-2.5 text-sm font-medium text-bg">Keep this run</button>}
            {athlete && run.id !== null && <button type="button" disabled={remove.isPending} onClick={() => remove.mutate(run.id!)} className="rounded-full bg-raised px-5 py-2.5 text-sm hover:bg-line">Delete</button>}
            <button type="button" onClick={() => { setRun(null); preview.reset(); }} className="rounded-full bg-raised px-5 py-2.5 text-sm hover:bg-line">Another run</button>
          </div>
        )}
      </header>
      {keep.error && <p role="alert" className="mb-4 text-sm text-flag">{keep.error.message}</p>}
      {run ? <Replay key={`${run.id}-${run.name}-${run.durationS}`} run={run} />
        : <PickFile onFile={(fileName, content) => preview.mutate({ fileName, content })} busy={preview.isPending} error={preview.error?.message ?? null} />}

      {athlete && (saved.data?.length ?? 0) > 0 && (
        <section className="mt-12" aria-labelledby="kept">
          <h2 id="kept" className="text-lg font-medium">Runs you've kept <span className="text-sm font-normal text-muted">Only you can see these.</span></h2>
          <ul className="mt-3 divide-y divide-line border-y border-line">
            {saved.data!.map((r) => (
              <li key={r.id}>
                <button type="button" onClick={() => open.mutate(r.id)} className="group flex w-full items-baseline justify-between gap-4 py-3 text-left">
                  <span className="font-medium group-hover:text-volt">{r.name}</span>
                  <span className="num text-sm text-muted">{r.recordedOn ? `${formatShortDate(r.recordedOn)} · ` : ""}{distance(r.distanceM)} · {time(r.durationS)}</span>
                </button>
              </li>
            ))}
          </ul>
        </section>
      )}
      {!isSignedIn(session) && <p className="mt-10 text-sm text-muted">This is one corner of Redline. <Go to="/" className="text-text underline underline-offset-4">See the rest</Go></p>}
    </div>
  );
}
