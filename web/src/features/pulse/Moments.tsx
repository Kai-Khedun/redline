import { AnimatePresence, motion } from "motion/react";
import { useState } from "react";
import type { PulseManifest, PulseMoment } from "../../api/types";
import { useView } from "../../state/view";
import { InfoChip } from "../../ui/InfoDrawer";
import { fmt } from "../../ui/format";
import { KMH_PER_MS } from "./geometry";
import { KINDS, best, detail, headline, kindOf, type MomentKind, type Reel } from "./reel";

const CURVE_WIDTH = 200;
const CURVE_HEIGHT = 56;
/** Top of every card's curve, so they can be compared: a little above the fastest speeds in football. */
const CURVE_MAX_KMH = 36;
/** How many of each kind "Play the best" shows. */
const BEST_OF_EACH = 2;

/** The player's speed through the moment, from four seconds before to four seconds after. */
function SpeedCurve({ moment }: { moment: PulseMoment }) {
  const { colour } = kindOf(moment);
  const speeds = moment.speedCurveMs;
  const x = (i: number) => (i / (speeds.length - 1)) * CURVE_WIDTH;
  const y = (ms: number) => CURVE_HEIGHT - (ms * KMH_PER_MS / CURVE_MAX_KMH) * CURVE_HEIGHT;
  // A missing speed breaks the line instead of being drawn as a guess.
  const line = speeds.map((v, i) => (v === null ? "" : `${i === 0 || speeds[i - 1] === null ? "M" : "L"}${x(i).toFixed(1)} ${y(v).toFixed(1)}`)).join("");
  const peak = speeds[Math.floor(speeds.length / 2)];
  return (
    <svg viewBox={`0 -4 ${CURVE_WIDTH} ${CURVE_HEIGHT + 6}`} className="mt-3 h-14 w-full overflow-visible" preserveAspectRatio="none" aria-hidden="true">
      <line x1="0" x2={CURVE_WIDTH} y1={CURVE_HEIGHT} y2={CURVE_HEIGHT} stroke="white" strokeOpacity="0.14" vectorEffect="non-scaling-stroke" />
      <path d={line} fill="none" stroke={colour} strokeWidth="2" strokeLinejoin="round" vectorEffect="non-scaling-stroke" />
      {typeof peak === "number" && <line x1={CURVE_WIDTH / 2} x2={CURVE_WIDTH / 2} y1={y(peak)} y2={CURVE_HEIGHT} stroke={colour} strokeOpacity="0.55" strokeDasharray="2 3" vectorEffect="non-scaling-stroke" />}
    </svg>
  );
}

/** "25 → 4" on screen, "25 to 4" out loud. */
function Spoken({ text }: { text: string }) {
  const [from, to] = text.split(" → ");
  return to ? <>{from} <span aria-hidden="true">→</span><span className="sr-only">to</span> {to}</> : <>{from}</>;
}

/** The match's biggest bursts, hardest stops and fastest sprints: press one to watch it, slowed down at the hardest point. */
export function Moments({ manifest, reel }: { manifest: PulseManifest; reel: Reel }) {
  const science = useView((v) => v.science);
  const [kind, setKind] = useState<MomentKind | null>(null);
  const shown = manifest.moments.filter((m) => kind === null || m.kind === kind);
  const players = new Map(manifest.players.map((p) => [p.objectId, p]));
  const pill = (on: boolean) => `min-h-10 rounded-full px-4 text-sm ${on ? "glass-lit" : "text-muted hover:text-text"}`;
  if (manifest.moments.length === 0) return null;

  return (
    <section aria-labelledby="moments" className="glass rounded-3xl p-5 md:p-8">
      <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3">
        <h2 id="moments" className="display flex items-center gap-2 text-4xl leading-none font-semibold">The big moments <InfoChip metricKey="moments" /></h2>
        <button type="button" onClick={() => (reel.moment ? reel.stop() : reel.start(kind ? shown : best(shown, BEST_OF_EACH)))} className={reel.moment ? "btn-quiet" : "btn"}>
          {reel.moment ? "Back to the match" : kind ? `Play all ${shown.length}` : `Play the best ${best(shown, BEST_OF_EACH).length}`}
        </button>
      </div>
      <div className="mt-4 flex flex-wrap gap-1" role="group" aria-label="Kind of moment">
        <button type="button" aria-pressed={kind === null} onClick={() => setKind(null)} className={pill(kind === null)}>All</button>
        {(Object.keys(KINDS) as MomentKind[]).map((k) => (
          <button key={k} type="button" aria-pressed={kind === k} onClick={() => setKind(k)} className={pill(kind === k)}>
            <span aria-hidden="true" className="mr-2 inline-block size-2 rounded-full" style={{ background: KINDS[k].colour }} />{KINDS[k].many}
          </button>
        ))}
      </div>
      <ul className="-mx-5 mt-4 flex snap-x scroll-px-5 gap-3 overflow-x-auto px-5 pb-3 md:-mx-8 md:scroll-px-8 md:px-8" aria-label="Moments">
        {shown.map((m) => {
          const player = players.get(m.objectId);
          const now = reel.moment?.peakIndex === m.peakIndex && reel.moment.objectId === m.objectId;
          const minute = Math.floor(m.clockS / 60) + 1;
          return (
            <li key={`${m.kind}-${m.objectId}`} className="relative w-60 shrink-0 snap-start">
              <button type="button" aria-pressed={now} onClick={() => reel.start([m])}
                className={`h-full w-full rounded-2xl border p-4 text-left transition-colors ${now ? "border-white/40 bg-white/12" : "border-white/10 bg-white/4 hover:border-white/25 hover:bg-white/8"}`}>
                <span className="flex items-center justify-between text-xs text-muted">
                  <span className="flex items-center gap-2 text-text"><span aria-hidden="true" className="size-2 rounded-full" style={{ background: kindOf(m).colour }} />{kindOf(m).one}</span>
                  {" "}<span className="num"><span className="sr-only">minute </span>{minute}'</span>{" "}
                </span>
                <SpeedCurve moment={m} />
                <span className="display mt-3 block text-4xl leading-none font-extrabold whitespace-nowrap tabular-nums"><Spoken text={headline(m)} />{" "}<span className="ml-1 text-base font-semibold text-muted">km/h</span>{" "}</span>
                <span className="mt-1.5 block text-sm text-text/80">{detail(m)}{science && m.kind !== "Sprint" && <span className="num ml-1.5 text-xs text-muted">{fmt(Math.abs(m.toMs - m.fromMs) / m.durationS, 1)} m/s²</span>}{" "}</span>
                <span className="mt-3 block truncate border-t border-white/8 pt-3 text-sm"><span className="num mr-1 text-muted">{player?.shirtNumber}</span>{" "}{player?.displayName}</span>
              </button>
            </li>
          );
        })}
      </ul>
      <p className="mt-3 max-w-3xl text-sm text-muted">
        The biggest of each kind the TV camera saw, one per player. Speeds are estimated from the TV picture, so read them as rough: a tracking error can still slip in. Collisions aren't here: a position can't show one. That takes the motion sensor inside a vest.
      </p>
    </section>
  );
}

/** The words that land on the picture when a moment hits. */
export function MomentCaption({ manifest, reel, raised, reducedMotion }: { manifest: PulseManifest; reel: Reel; raised: boolean; reducedMotion: boolean }) {
  const m = reel.hit ? reel.moment : null;
  const player = m && manifest.players.find((p) => p.objectId === m.objectId);
  return (
    <div className={`pointer-events-none absolute left-4 z-10 md:left-8 ${raised ? "bottom-40" : "bottom-4"}`} aria-hidden="true">
      <AnimatePresence>
        {m && (
          <motion.div key={`${m.kind}-${m.peakIndex}`} className="origin-left"
            initial={reducedMotion ? { opacity: 0 } : { opacity: 0, scale: 1.35 }} animate={{ opacity: 1, scale: 1 }} exit={{ opacity: 0 }} transition={{ duration: reducedMotion ? 0.2 : 0.32, ease: [0.16, 1, 0.3, 1] }}>
            <p className="display text-3xl leading-none font-extrabold uppercase md:text-5xl" style={{ color: kindOf(m).colour }}>{kindOf(m).one}</p>
            <p className="display mt-1 text-5xl leading-[0.9] font-extrabold whitespace-nowrap tabular-nums [text-shadow:0_2px_24px_#05070a] md:text-8xl">{headline(m)}<span className="ml-2 text-xl font-semibold text-text/80 md:text-3xl">km/h</span></p>
            <p className="mt-2 text-sm [text-shadow:0_1px_8px_#05070a] md:text-lg">{player?.displayName}, {detail(m)}</p>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}
