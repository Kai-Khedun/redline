import { useReducedMotion } from "motion/react";
import { Component, Suspense, lazy, useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { Navigate, useParams } from "react-router";
import { usePulseHeatmap, usePulseManifest, usePulseReplays, usePulseSummary } from "../../api/hooks";
import type { PulseManifest } from "../../api/types";
import { useSession } from "../../state/session";
import { useView } from "../../state/view";
import { Bar } from "../../ui/Bar";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
import { fmt } from "../../ui/format";
import { KMH_PER_MS, TEAM_COLOUR, nearest, teamShape } from "./geometry";
import { Leaders } from "./Leaders";
import { MetersPanel } from "./MetersPanel";
import { Pitch2D, type Overlays } from "./Pitch2D";
import { Scrubber } from "./Scrubber";
import { PulseController, usePulseStream, type PulseHud } from "./usePulseStream";
import type { PulseMeter } from "./types";

// three.js is large: the 3D pitch loads only when it is shown.
const Pitch3D = lazy(() => import("./Pitch3D"));

/** Runs a callback when the browser is idle (or after a short wait, where requestIdleCallback is missing). */
function whenIdle(callback: () => void): () => void {
  if (typeof window.requestIdleCallback === "function") {
    const id = window.requestIdleCallback(callback, { timeout: 1500 });
    return () => window.cancelIdleCallback(id);
  }
  const id = setTimeout(callback, 200); // Safari has no requestIdleCallback
  return () => clearTimeout(id);
}

/**
 * True once the 3D pitch may mount. Loading three.js and building the scene are two big pieces of main-thread work;
 * doing them in two separate idle moments (after the page has painted) keeps the page responsive while it starts.
 */
function useDeferred3d(): boolean {
  const [ready, setReady] = useState(false);
  useEffect(() => {
    let cancelMount = () => {};
    let cancelled = false;
    const cancelLoad = whenIdle(() => {
      void import("./Pitch3D").then(() => {
        if (!cancelled) cancelMount = whenIdle(() => setReady(true));
      });
    });
    return () => {
      cancelled = true;
      cancelLoad();
      cancelMount();
    };
  }, []);
  return ready;
}

/** How long the "cut-away skipped" notice stays up. */
const NOTICE_MS = 2500;

/** How often the side panel's read-outs (team shape, nearest opponent) refresh. */
const READOUT_MS = 250;

/**
 * Whether this browser knows WebGL 2. It only looks for the API: opening a trial context costs ~80 ms on every visit. If
 * the graphics card then refuses a context, NoWebGlBoundary switches to the 2D pitch.
 */
function hasWebGl(): boolean {
  return typeof WebGL2RenderingContext !== "undefined";
}

/** Falls back to the 2D pitch when the 3D one can't start (e.g. graphics acceleration is blocked). */
class NoWebGlBoundary extends Component<{ onFail: () => void; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() {
    return { failed: true };
  }
  componentDidCatch() {
    this.props.onFail();
  }
  render() {
    return this.state.failed ? null : this.props.children;
  }
}

/** /pulse: open the first replay. */
export function PulseLanding() {
  const replays = usePulseReplays();
  if (replays.isPending) return <Loading label="Loading replays" />;
  if (replays.isError) return <QueryError error={replays.error} />;
  const first = replays.data[0];
  if (!first) {
    return (
      <EmptyState title="No replays imported yet">
        Import open tracking data with <code className="num">Redline.Seeder import-tracking</code> (see data/tracking/README.md).
      </EmptyState>
    );
  }
  return <Navigate to={`/pulse/${first.sessionId}`} replace />;
}

/** /pulse/:sessionId: The Pulse, a live replay of open tracking data (brief §4.3). */
export default function PulsePage() {
  const { sessionId } = useParams();
  const { role } = useSession();
  const id = Number(sessionId);
  const manifest = usePulseManifest(id);
  if (manifest.isPending) return <Loading label="Preparing the replay" />;
  if (manifest.isError) return <QueryError error={manifest.error} />;
  // A new role or replay gets a fresh connection and playback.
  return <PulseView key={`${id}-${role}`} manifest={manifest.data} />;
}

interface Readout {
  homeAreaM2: number | null;
  awayAreaM2: number | null;
  nearestM: number | null;
  nearestName: string | null;
}

/** Team shape areas and the selected player's nearest opponent, a few times a second (works for both views). */
function useReadout(controller: PulseController, manifest: PulseManifest, selectedId: number | null): Readout {
  const [readout, setReadout] = useState<Readout>({ homeAreaM2: null, awayAreaM2: null, nearestM: null, nearestName: null });
  useEffect(() => {
    const players = new Map(manifest.players.map((p) => [p.objectId, p]));
    const timer = window.setInterval(() => {
      const state = controller.buffer.sample(controller.frameIndex(performance.now()));
      if (!state) return;
      const on = [...state.players.entries()].map(([id, p]) => ({ id, x: p.x, y: p.y, info: players.get(id) }));
      const area = (team: string) => teamShape(on.filter((p) => p.info?.team === team && p.info.role !== "GK").map((p) => [p.x, p.y] as [number, number]))?.areaM2 ?? null;
      const me = on.find((p) => p.id === selectedId);
      const near = me ? nearest(me, on.filter((p) => p.info && p.info.team !== me.info?.team)) : null;
      setReadout({ homeAreaM2: area("Home"), awayAreaM2: area("Away"), nearestM: near?.distanceM ?? null, nearestName: near?.item.info?.displayName ?? null });
    }, READOUT_MS);
    return () => window.clearInterval(timer);
  }, [controller, manifest, selectedId]);
  return readout;
}

/** Largest difference between the live meters at the end and the backend's post-session summary (brief §4.3 AC). */
function largestDifferencePct(meters: PulseMeter[], summary: { objectId: number; distanceM: number }[]): number | null {
  let worst: number | null = null;
  for (const total of summary) {
    const live = meters.find((m) => m.objectId === total.objectId);
    if (!live || total.distanceM <= 0) continue;
    const pct = (Math.abs(live.distanceM - total.distanceM) / total.distanceM) * 100;
    worst = Math.max(worst ?? 0, pct);
  }
  return worst;
}

/** The match clock on the picture, like a broadcast scoreboard. The open data has no score, so none is shown. */
function Scoreboard({ manifest, hud }: { manifest: PulseManifest; hud: PulseHud }) {
  const minutes = Math.floor(hud.clockS / 60);
  const seconds = Math.floor(hud.clockS % 60);
  return (
    <div className="pointer-events-none absolute top-3 left-3 z-10 flex overflow-hidden rounded-md text-sm" aria-hidden="true">
      <span className="num bg-volt px-3 py-1.5 font-semibold text-bg">{String(minutes).padStart(2, "0")}:{String(seconds).padStart(2, "0")}</span>
      <span className="hidden items-center gap-2 bg-raised/95 px-3 py-1.5 sm:flex">
        <span className="h-3 w-1 rounded-full" style={{ background: TEAM_COLOUR.Home }} />{manifest.homeTeam}
      </span>
      <span className="hidden items-center gap-2 border-l border-line bg-raised/95 px-3 py-1.5 sm:flex">
        <span className="h-3 w-1 rounded-full" style={{ background: TEAM_COLOUR.Away }} />{manifest.awayTeam}
      </span>
    </div>
  );
}

/** Top of the speed bar: a little above the fastest speeds in football, so a full sprint nearly fills it. */
const SPEED_BAR_MAX_KMH = 36;

/** The followed player's speed, large, on the picture. The bar's marks are the HSR and sprint thresholds. */
function Telemetry({ player, meter, manifest }: { player: PulseManifest["players"][number]; meter: PulseMeter | null; manifest: PulseManifest }) {
  const kmh = meter?.speedMs == null ? null : meter.speedMs * KMH_PER_MS;
  const hsr = manifest.thresholds.hsrThresholdMs * KMH_PER_MS;
  const sprint = manifest.thresholds.sprintThresholdMs * KMH_PER_MS;
  const colour = kmh !== null && kmh > sprint ? "var(--color-volt)" : kmh !== null && kmh > hsr ? "var(--color-caution)" : "var(--color-text)";
  const share = (v: number) => `${Math.min(100, (v / SPEED_BAR_MAX_KMH) * 100)}%`;
  return (
    <div className="pointer-events-none absolute right-3 bottom-3 z-10 w-60 rounded-lg bg-bg/80 p-3" aria-hidden="true">
      <p className="truncate text-sm"><span className="num mr-1.5 text-muted">{player.shirtNumber}</span>{player.displayName}</p>
      <p className="display mt-1 text-6xl leading-none font-extrabold tabular-nums" style={{ color: colour }}>
        {kmh === null ? "–" : `${meter?.estimated ? "~" : ""}${fmt(kmh, 1)}`}<span className="ml-1.5 text-xl font-semibold text-muted">km/h</span>
      </p>
      <div className="relative mt-2">
        <Bar share={(kmh ?? 0) / SPEED_BAR_MAX_KMH} colour={colour} durationMs={150} />
        {[hsr, sprint].map((t) => <span key={t} className="absolute -top-1 h-3.5 w-px bg-muted" style={{ left: share(t) }} />)}
      </div>
    </div>
  );
}

function PulseView({ manifest }: { manifest: PulseManifest }) {
  const [controller] = useState(() => new PulseController(manifest.frameRateHz));
  const stream = usePulseStream(manifest.sessionId, controller);
  const science = useView((v) => v.science);
  const reducedMotion = useReducedMotion() ?? false;
  const ready3d = useDeferred3d();
  const [view, setView] = useState<"3d" | "2d">(() => (hasWebGl() ? "3d" : "2d"));
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [follow, setFollow] = useState(true);
  const [overlays, setOverlays] = useState<Overlays>({ shape: true, heatmap: false, nearest: true });
  const readout = useReadout(controller, manifest, selectedId);
  const heatmap = usePulseHeatmap(manifest.sessionId, overlays.heatmap ? selectedId : null);
  const summary = usePulseSummary(manifest.sessionId, stream.hud.ended);
  const { cutaway, dismissCutaway, status, play } = stream;

  // The match starts by itself, like any video you open. Not with reduced motion: then it waits for Play.
  useEffect(() => {
    if (status === "ready" && !reducedMotion) play();
  }, [status, reducedMotion, play]);

  useEffect(() => {
    if (!cutaway) return;
    const timer = window.setTimeout(dismissCutaway, NOTICE_MS);
    return () => window.clearTimeout(timer);
  }, [cutaway, dismissCutaway]);

  const selected = manifest.players.find((p) => p.objectId === selectedId) ?? null;
  const selectedMeter = stream.meters.find((m) => m.objectId === selectedId) ?? null;
  const detectedPct = useMemo(() => {
    const weight = (p: PulseManifest["players"][number]) => p.lastIndex - p.firstIndex + 1;
    const total = manifest.players.reduce((sum, p) => sum + weight(p), 0);
    return total ? (manifest.players.reduce((sum, p) => sum + weight(p) * p.detectedShare, 0) / total) * 100 : 0;
  }, [manifest]);
  const t = manifest.thresholds;
  const toggle = (key: keyof Overlays) => setOverlays((o) => ({ ...o, [key]: !o[key] }));
  const select = (objectId: number) => setSelectedId((current) => (current === objectId ? null : objectId));
  const chooseFromEvent = useCallback((objectId: number | null) => { if (objectId !== null) setSelectedId(objectId); }, []);
  const difference = summary.data && stream.hud.ended ? largestDifferencePct(stream.meters, summary.data.players) : null;

  return (
    <div className="space-y-4">
      <header className="flex flex-wrap items-end justify-between gap-x-6 gap-y-2">
        <h1 className="display text-5xl leading-none font-extrabold uppercase">Match replay</h1>
        <p className="text-sm text-muted">{science ? manifest.label : "A real match, with made-up names. Tap a player to follow them."}</p>
      </header>

      {/* One object, like a video player: the picture on top, its controls attached underneath. */}
      <div className="overflow-hidden rounded-xl border border-line bg-surface">
        <div className="relative aspect-[4/3] overflow-hidden bg-bg md:aspect-[21/9]">
          <Scoreboard manifest={manifest} hud={stream.hud} />
          {selected && <Telemetry player={selected} meter={selectedMeter} manifest={manifest} />}
          <div className="absolute top-3 right-3 z-10 flex gap-1 rounded-md bg-bg/80 p-1 text-xs" role="group" aria-label="View">
            {(["3d", "2d"] as const).map((v) => (
              <button key={v} type="button" onClick={() => setView(v)} aria-pressed={view === v}
                className={`min-h-8 rounded px-3 ${view === v ? "bg-raised text-text" : "text-muted hover:text-text"}`}>
                {v === "3d" ? "Stadium" : "From above"}
              </button>
            ))}
          </div>
          {view === "3d" ? (
            ready3d ? (
              <Suspense fallback={<div className="p-4"><Loading label="Loading the 3D pitch" /></div>}>
                <NoWebGlBoundary onFail={() => setView("2d")}>
                  <Pitch3D manifest={manifest} controller={controller} selectedId={selectedId} follow={follow} reducedMotion={reducedMotion} />
                </NoWebGlBoundary>
              </Suspense>
            ) : <div className="p-4"><Loading label="Loading the 3D pitch" /></div>
          ) : (
            <Pitch2D manifest={manifest} controller={controller} selectedId={selectedId} onSelect={select}
              overlays={overlays} heatmap={overlays.heatmap ? heatmap.data : undefined} reducedMotion={reducedMotion} />
          )}
          {stream.status !== "ready" && (
            <div className="absolute inset-0 flex items-center justify-center bg-bg/70">
              {stream.status === "connecting" ? <Loading label="Connecting to the replay" /> : (
                <p className="text-sm text-flag">Lost the connection to the replay server. Reload the page to try again.</p>
              )}
            </div>
          )}
          {stream.cutaway && (
            <p role="status" className="absolute top-16 left-1/2 -translate-x-1/2 rounded-md border border-line bg-raised/90 px-3 py-1.5 text-xs text-muted">
              The TV picture cut away: {fmt(stream.cutaway.seconds)} s skipped
            </p>
          )}
          {view === "2d" && overlays.heatmap && selectedId === null && (
            <p className="absolute bottom-3 left-1/2 -translate-x-1/2 rounded-md bg-raised/90 px-3 py-1 text-xs text-muted">Select a player to see their heatmap.</p>
          )}
          {view === "2d" && overlays.heatmap && heatmap.data && heatmap.data.trackedSeconds > 0 && (
            <p className="absolute top-16 right-3 rounded-md bg-raised/90 px-3 py-1 text-xs text-muted">
              Heatmap: whole replay, second half rotated to face the same way · {fmt((1 - heatmap.data.detectedSeconds / heatmap.data.trackedSeconds) * 100)}% off-camera positions
            </p>
          )}
        </div>
        <Scrubber manifest={manifest} hud={stream.hud} onPlay={stream.play} onPause={stream.pause} onSeek={stream.seek} onSpeed={stream.setSpeed}
          onEvent={chooseFromEvent} />
      </div>

      <div className="flex flex-wrap items-center gap-x-5 gap-y-2 text-sm text-muted">
        {view === "3d" ? (
          <label className="flex min-h-8 items-center gap-2">
            <input type="checkbox" checked={follow} onChange={() => setFollow((f) => !f)} className="accent-volt" />
            Follow the chosen player
          </label>
        ) : (
          <>
            <label className="flex min-h-8 items-center gap-2"><input type="checkbox" checked={overlays.shape} onChange={() => toggle("shape")} className="accent-volt" />Team shape <InfoChip metricKey="team-shape" /></label>
            <label className="flex min-h-8 items-center gap-2"><input type="checkbox" checked={overlays.heatmap} onChange={() => toggle("heatmap")} className="accent-volt" />Where they've been <InfoChip metricKey="heatmap" /></label>
            <label className="flex min-h-8 items-center gap-2"><input type="checkbox" checked={overlays.nearest} onChange={() => toggle("nearest")} className="accent-volt" />Nearest opponent <InfoChip metricKey="nearest-opponent" /></label>
          </>
        )}
        {selected && !science && readout.nearestM !== null && (
          <p><span className="text-text">{selected.displayName}</span>: nearest opponent {fmt(readout.nearestM, 1)} m away</p>
        )}
        {science && (
          <p className="text-xs">
            Trail colour = speed: <span className="text-caution">&gt; {fmt(t.hsrThresholdMs * KMH_PER_MS, 1)} km/h</span> · <span className="text-volt">&gt; {fmt(t.sprintThresholdMs * KMH_PER_MS, 1)} km/h</span> · ⚡ = sprint held {fmt(t.sprintMinDwellS, 1)} s on camera · faded = off camera
          </p>
        )}
      </div>

      {!science ? (
        <div className="pt-6">
          <Leaders players={manifest.players} meters={stream.meters} selectedId={selectedId} onSelect={select}
            homeTeam={manifest.homeTeam} awayTeam={manifest.awayTeam} fastKmh={t.hsrThresholdMs * KMH_PER_MS} />
        </div>
      ) : (
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[minmax(0,1fr)_30rem]">
        <div className="space-y-4">
          <Panel title={selected ? selected.displayName : "Selected player"}>
            {selected ? (
              <dl className="grid grid-cols-2 gap-x-3 gap-y-2 text-sm">
                <dt className="text-muted">Team · role</dt>
                <dd>{selected.team === "Home" ? manifest.homeTeam : manifest.awayTeam} · {selected.role || "–"}</dd>
                <dt className="text-muted">Speed now</dt>
                <dd className="num">{selectedMeter?.speedMs == null ? "–" : `${selectedMeter.estimated ? "~" : ""}${fmt(selectedMeter.speedMs * KMH_PER_MS, 1)} km/h`}</dd>
                <dt className="flex items-center gap-1 text-muted">Nearest opponent <InfoChip metricKey="nearest-opponent" /></dt>
                <dd className="num">{readout.nearestM === null ? "–" : `${fmt(readout.nearestM, 1)} m`}<span className="ml-1 font-sans text-xs text-muted">{readout.nearestName}</span></dd>
                <dt className="text-muted">Seen by the camera</dt>
                <dd className="num">{fmt(selected.detectedShare * 100)}% of positions</dd>
              </dl>
            ) : (
              <p className="text-sm text-muted">Click a player on the pitch or in the table{view === "3d" ? " to follow them" : ""}.</p>
            )}
            <div className="mt-3 border-t border-line pt-3 text-sm">
              <p className="mb-1 flex items-center gap-1 text-muted">Team shape now (outfield players) <InfoChip metricKey="team-shape" /></p>
              <p className="num">
                <span style={{ color: TEAM_COLOUR.Home }}>●</span> {readout.homeAreaM2 === null ? "–" : `${fmt(readout.homeAreaM2)} m²`}
                <span className="ml-4" style={{ color: TEAM_COLOUR.Away }}>●</span> {readout.awayAreaM2 === null ? "–" : `${fmt(readout.awayAreaM2)} m²`}
              </p>
            </div>
          </Panel>
        </div>

        <div className="space-y-4">
          <Panel title="Live meters" action={<InfoChip metricKey="live-meters" />}>
            <MetersPanel players={manifest.players} meters={stream.meters} selectedId={selectedId} onSelect={select}
              homeTeam={manifest.homeTeam} awayTeam={manifest.awayTeam} />
            <p className="mt-3 text-xs text-muted">
              Computed from positions as the replay plays. Tracking covers {fmt(manifest.trackedShare * 100)}% of playing time (cut-aways are skipped), and the camera saw {fmt(detectedPct)}% of positions: the rest are extrapolated (faded players; "est." = share of a total from them). Peak only uses seconds the camera saw. HSR and sprint count once an effort has lasted {fmt(t.hsrMinDwellS, 1)} s / {fmt(t.sprintMinDwellS, 1)} s, so they can trail the picture by {fmt(t.decisionLagS, 1)} s.
            </p>
          </Panel>

          {stream.hud.ended && (
            <Panel title="End of replay">
              {difference === null ? <Loading label="Checking against the post-session summary" /> : (
                <p className="text-sm">
                  The live meters ended on the post-session summary computed by the backend: largest distance difference <span className="num">{fmt(difference, 2)}%</span> (target ±1%).
                </p>
              )}
            </Panel>
          )}
        </div>
      </div>
      )}

      <p className="text-xs text-muted">{manifest.credit} Source: {manifest.sourceDescription}. Player and team names are fictional; this replay is not part of the squad's season data.</p>
    </div>
  );
}
