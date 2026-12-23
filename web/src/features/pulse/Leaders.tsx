import { motion } from "motion/react";
import { useMemo, useState } from "react";
import type { PulsePlayer } from "../../api/types";
import { fmt } from "../../ui/format";
import { KMH_PER_MS, TEAM_COLOUR } from "./geometry";
import type { PulseMeter } from "./types";

type Race = "ground" | "fast" | "top";

/** What the players can be ranked by, in the words people use on the touchline. */
const RACES: { key: Race; label: string; value: (m: PulseMeter) => number; show: (value: number) => string }[] = [
  { key: "ground", label: "Most ground", value: (m) => m.distanceM, show: (v) => (v >= 1000 ? `${fmt(v / 1000, 1)} km` : `${fmt(v)} m`) },
  { key: "fast", label: "Most fast running", value: (m) => m.hsrDistanceM + m.sprintDistanceM, show: (v) => `${fmt(v)} m` },
  { key: "top", label: "Top speed", value: (m) => (m.peakSpeedMs ?? 0) * KMH_PER_MS, show: (v) => `${fmt(v, 1)} km/h` },
];

/** Rows shown for one team: the eleven on the pitch. */
const ROWS = 11;

/** The replay's meters as a race: one team, one thing at a time, the bars overtaking each other as the match plays. */
export function Leaders({ players, meters, selectedId, onSelect, homeTeam, awayTeam, fastKmh }: {
  players: PulsePlayer[];
  meters: PulseMeter[];
  selectedId: number | null;
  onSelect: (objectId: number) => void;
  homeTeam: string;
  awayTeam: string;
  fastKmh: number;
}) {
  const [team, setTeam] = useState<"Home" | "Away">("Home");
  const [key, setKey] = useState<Race>("ground");
  const race = RACES.find((r) => r.key === key)!;
  const byId = useMemo(() => new Map(players.map((p) => [p.objectId, p])), [players]);
  const rows = meters
    .map((meter) => ({ meter, player: byId.get(meter.objectId), value: race.value(meter) }))
    .filter((r) => r.player?.team === team && r.value > 0)
    .sort((a, b) => b.value - a.value)
    .slice(0, ROWS);
  const most = rows[0]?.value ?? 1;
  const distanceM = rows.reduce((sum, r) => sum + r.meter.distanceM, 0);
  const estimatedPct = distanceM > 0 ? (rows.reduce((sum, r) => sum + r.meter.estimatedDistanceM, 0) / distanceM) * 100 : null;
  const pill = (on: boolean) => `min-h-10 rounded-full px-4 text-sm ${on ? "bg-raised text-text" : "text-muted hover:text-text"}`;

  return (
    <section aria-labelledby="leaders">
      <h2 id="leaders" className="sr-only">Who has run the most</h2>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap gap-1" role="group" aria-label="Rank by">
          {RACES.map((r) => <button key={r.key} type="button" aria-pressed={key === r.key} onClick={() => setKey(r.key)} className={pill(key === r.key)}>{r.label}</button>)}
        </div>
        <div className="flex flex-wrap gap-1" role="group" aria-label="Team">
          {(["Home", "Away"] as const).map((t) => (
            <button key={t} type="button" aria-pressed={team === t} onClick={() => setTeam(t)} className={pill(team === t)}>
              <span aria-hidden="true" className="mr-2 inline-block size-2 rounded-full" style={{ background: TEAM_COLOUR[t] }} />{t === "Home" ? homeTeam : awayTeam}
            </button>
          ))}
        </div>
      </div>
      {rows.length === 0 ? <p className="py-10 text-muted">The race starts with the match.</p> : (
        <ol className="mt-4 space-y-1">
          {rows.map(({ player, meter, value }) => (
            <motion.li key={meter.objectId} layout="position" transition={{ duration: 0.45, ease: [0.2, 0.8, 0.2, 1] }}>
              <button type="button" aria-pressed={meter.objectId === selectedId} onClick={() => onSelect(meter.objectId)}
                className={`grid w-full grid-cols-[2.25rem_minmax(0,1fr)_auto] items-center gap-3 rounded-lg px-2 py-1.5 text-left sm:grid-cols-[2.25rem_11rem_minmax(0,1fr)_6rem] ${meter.objectId === selectedId ? "bg-raised" : "hover:bg-raised/60"}`}>
                <span className="display text-center text-2xl leading-none font-extrabold">{player!.shirtNumber}</span>
                <span className="truncate text-sm">{player!.displayName}</span>
                <span className="col-span-3 row-start-2 h-1.5 rounded-full bg-line sm:col-span-1 sm:row-start-auto" aria-hidden="true">
                  <span className="block h-full rounded-full transition-[width] duration-300" style={{ width: `${(value / most) * 100}%`, background: TEAM_COLOUR[team] }} />
                </span>
                <span className="display text-right text-xl leading-none tabular-nums">{race.show(value)}</span>
              </button>
            </motion.li>
          ))}
        </ol>
      )}
      <p className="mt-5 max-w-3xl text-sm text-muted">
        {key === "fast" && `Fast running is anything above ${fmt(fastKmh, 1)} km/h. `}
        The TV camera only sees part of the pitch. When a player is out of shot, their position is worked out{estimatedPct !== null && `: about ${fmt(estimatedPct)}% of this distance so far`}.
        Nothing counts while the TV cuts away, so totals are below the full match. More running isn't better: it depends on position. {key === "top" && "Top speed only counts when the camera could see them."}
      </p>
    </section>
  );
}
