import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Suspense, lazy, useEffect, useRef, useState, type DragEvent } from "react";
import { ApiError, apiDelete, apiGet, apiPost } from "../../api/client";
import type { Run, RunSummary } from "../../api/types";
import { Go } from "../../app/transition";
import { publicFile } from "../../online/online";
import { isSignedIn, useSession } from "../../state/session";
import { formatShortDate } from "../../ui/format";
import { Stage } from "../../ui/Stage";
import { ZoneBars } from "../../ui/ZoneBars";
import { useWide } from "../../ui/useWide";
import { ZONES, zoneRanges } from "../pulse/zones";
import { sizeNote } from "../stadium/track";
import { Playback } from "./playback";

const RunStage = lazy(() => import("../stadium/RunStage"));

const SPEEDS = [1, 8, 30] as const;
/** The controls float over the lowest part of the picture: the pitch moves up by this share of the height. */
const ROOM_FOR_CONTROLS = 0.06;
const reduced = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;

const time = (s: number) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, "0")}`;
const distance = (m: number) => (m >= 1000 ? `${(m / 1000).toFixed(2)} km` : `${Math.round(m)} m`);

/** How the run's distance splits by speed. Slow GPS can't tell a sprint from a fast run, so there are four zones here, not five: the top one is everything above running. */
function RunZones({ zones, sprintsReliable }: { zones: NonNullable<Run["zones"]>; sprintsReliable: boolean }) {
  const labels = [...ZONES.slice(0, 3).map((z) => z.label), "Fast running"];
  const metres = [zones.walkM, zones.jogM, zones.runM, zones.fastM];
  const ranges = zoneRanges([zones.walkMaxKmh, zones.jogMaxKmh, zones.runMaxKmh]);
  return (
    <div className="mt-8 border-t border-white/8 pt-6">
      <h2 className="mb-2 px-3 text-sm text-muted">Distance by speed</h2>
      <ZoneBars rows={metres.map((m, i) => ({ label: labels[i]!, colour: ZONES[i]!.colour, range: ranges[i]!, metres: m }))} />
      {!sprintsReliable && <p className="mt-3 px-3 text-sm text-muted">At this recording speed, short bursts are smoothed, so some fast metres count in a slower zone.</p>}
    </div>
  );
}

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

  const wide = useWide();
  const chip = (on: boolean) => `min-h-11 rounded-full border px-4 text-sm ${on ? "border-transparent bg-text text-bg" : "border-white/13 bg-white/8 text-text hover:bg-white/15"}`;
  const facts: [string, string][] = [
    ["Distance", distance(run.distanceM)],
    ["Time moving", time(run.movingS)],
    ["Fastest 5 seconds", run.fastestKmh === null ? "too short" : `${run.fastestKmh.toFixed(1)} km/h`],
    run.sprintsReliable ? ["Sprints", String(run.sprints ?? 0)] : ["Positions", run.sampleRateHz >= 0.75 ? `${run.sampleRateHz.toFixed(0)} a second` : `one every ${(1 / run.sampleRateHz).toFixed(0)} s`],
  ];

  const controls = (
    <div className="flex flex-wrap items-center gap-2">
      <button type="button" onClick={() => playback.toggle()} className="btn min-w-24">{shown.playing ? "Pause" : "Play"}</button>
      {SPEEDS.map((s) => <button key={s} type="button" aria-pressed={shown.rate === s} onClick={() => playback.setRate(s)} className={chip(shown.rate === s)}>{s}×</button>)}
      {run.fastestKmh !== null && <button type="button" onClick={() => playback.showFastest()} className={chip(false)}>Your fastest 5 seconds</button>}
      <button type="button" aria-pressed={shown.following} onClick={() => playback.follow(!shown.following)} className={chip(shown.following)}>Follow</button>
      <input type="range" min={0} max={playback.totalS} step={1} value={shown.t} aria-label="Position in the run" onChange={(e) => playback.seek(Number(e.target.value))} className="min-w-40 flex-1 accent-tracking" />
    </div>
  );
  return (
    <div className="glass overflow-hidden rounded-3xl">
      <div className="relative aspect-[4/5] overflow-hidden bg-bg md:aspect-auto md:h-[clamp(28rem,50vw,calc(100vh-15rem))]">
        <Suspense fallback={null}>
          <RunStage model={playback.model} label={`Replay of ${run.name} in the stadium`} reducedMotion={reduced()} up={wide ? ROOM_FOR_CONTROLS : 0} />
        </Suspense>
        <div className="pointer-events-none absolute top-5 left-6" aria-hidden="true">
          <p className="display text-7xl leading-none font-extrabold tabular-nums md:text-8xl">{distance(shown.metres)}</p>
          <p className="mt-2 text-text/80"><span className="num text-text">{time(shown.t)}</span> · <span className="num text-text">{shown.kmh.toFixed(1)}</span> km/h</p>
        </div>
        <p className="pointer-events-none absolute top-6 right-6 max-w-48 text-right text-xs text-text/70">{sizeNote(playback.model.fit)}</p>
        {wide && <div className="pointer-events-none absolute inset-x-0 bottom-0 bg-gradient-to-t from-[#05070a] via-[#05070a]/80 to-transparent px-6 pt-16 pb-5 [&>*]:pointer-events-auto">{controls}</div>}
      </div>
      {!wide && <div className="border-t border-white/8 p-5">{controls}</div>}
      <div className="p-6 md:p-8">
        <dl className="grid grid-cols-2 gap-x-6 gap-y-6 sm:grid-cols-4">
          {facts.map(([k, v]) => <div key={k}><dt className="text-sm text-muted">{k}</dt><dd className="display mt-1 text-5xl leading-none font-semibold">{v}</dd></div>)}
        </dl>
        {run.zones && <RunZones zones={run.zones} sprintsReliable={run.sprintsReliable} />}
        <p className="mt-6 max-w-2xl text-sm text-muted">{run.note}</p>
      </div>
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
      className={`mt-10 mb-2 rounded-2xl border border-dashed px-6 py-12 text-center transition-colors ${over ? "border-tracking bg-tracking/10" : "border-white/20"}`}>
      <p className="display text-3xl font-semibold">Drop a run here</p>
      <p className="mx-auto mt-2 max-w-md text-sm text-muted">On Strava, open an activity on the website and choose <b className="font-medium text-text">Export GPX</b>. On Garmin Connect, choose <b className="font-medium text-text">Export to TCX</b>. A vest's spreadsheet (CSV) works too.</p>
      <div className="mt-6 flex flex-wrap justify-center gap-3">
        <button type="button" disabled={busy} onClick={() => input.current?.click()} className="btn">{busy ? "Reading…" : "Choose a file"}</button>
        <button type="button" disabled={busy} onClick={() => void sample()} className="btn-quiet">Try the sample run</button>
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
    <div className="mx-auto max-w-7xl pb-10">
      {keep.error && <p role="alert" className="mb-4 text-sm text-flag">{keep.error.message}</p>}
      {run ? (
        <>
          <header className="mb-6 flex flex-wrap items-end justify-between gap-4">
            <h1 className="display text-6xl leading-[0.92] font-extrabold uppercase">{run.name}</h1>
            <div className="flex flex-wrap gap-2">
              {athlete && run.id === null && file && <button type="button" disabled={keep.isPending} onClick={() => keep.mutate(file)} className="btn">Keep this run</button>}
              {athlete && run.id !== null && <button type="button" disabled={remove.isPending} onClick={() => remove.mutate(run.id!)} className="btn-quiet">Delete</button>}
              <button type="button" onClick={() => { setRun(null); preview.reset(); }} className="btn-quiet">Another run</button>
            </div>
          </header>
          <Replay key={`${run.id}-${run.name}-${run.durationS}`} run={run} />
        </>
      ) : (
        <Stage title="Your run, in the stadium" lead="Take a run you've already done and watch yourself do it again under the lights.">
          <PickFile onFile={(fileName, content) => preview.mutate({ fileName, content })} busy={preview.isPending} error={preview.error?.message ?? null} />
        </Stage>
      )}

      {athlete && (saved.data?.length ?? 0) > 0 && (
        <section className="glass mt-8 rounded-3xl p-6 md:p-8" aria-labelledby="kept">
          <h2 id="kept" className="display text-3xl font-semibold">Runs you've kept <span className="ml-2 font-sans text-sm font-normal text-muted">Only you can see these.</span></h2>
          <ul className="mt-3 divide-y divide-white/8 border-t border-white/8">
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
