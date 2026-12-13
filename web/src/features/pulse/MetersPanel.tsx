import { useMemo, useState } from "react";
import type { PulsePlayer } from "../../api/types";
import { fmt } from "../../ui/format";
import { KMH_PER_MS } from "./geometry";
import type { PulseMeter } from "./types";

type SortKey = "name" | "distanceM" | "hsrDistanceM" | "sprintDistanceM" | "efforts" | "speedMs" | "peakSpeedMs";
type TeamFilter = "Home" | "Away" | "Both";

const COLUMNS: { key: SortKey; label: string; title: string }[] = [
  { key: "name", label: "Player", title: "Player (fictional name)" },
  { key: "distanceM", label: "Dist m", title: "Distance (m)" },
  { key: "hsrDistanceM", label: "HSR m", title: "High-speed running distance (m), sprint excluded" },
  { key: "sprintDistanceM", label: "Sprint m", title: "Sprint distance (m)" },
  { key: "efforts", label: "Acc/Dec", title: "High-intensity accelerations / decelerations" },
  { key: "speedMs", label: "Now km/h", title: "Current speed (km/h)" },
  { key: "peakSpeedMs", label: "Peak", title: "Peak speed: best 1 s the camera saw (km/h)" },
];

interface Row {
  player: PulsePlayer;
  meter: PulseMeter;
}

function sortValue(row: Row, key: SortKey): number | string {
  switch (key) {
    case "name": return row.player.displayName;
    case "efforts": return row.meter.accels + row.meter.decels;
    case "speedMs": return row.meter.speedMs ?? -1;
    case "peakSpeedMs": return row.meter.peakSpeedMs ?? -1;
    default: return row.meter[key];
  }
}

/**
 * Live meters per player (brief §4.3): sort by any column, click a player to select (and follow in 3D).
 * "~" marks values while the player is off camera right now; "est." under the distance is the share of the total that
 * came from extrapolated positions. Peak only uses seconds the camera saw ("–" until there is one).
 */
export function MetersPanel({ players, meters, selectedId, onSelect, homeTeam, awayTeam }: {
  players: PulsePlayer[];
  meters: PulseMeter[];
  selectedId: number | null;
  onSelect: (objectId: number) => void;
  homeTeam: string;
  awayTeam: string;
}) {
  const [sort, setSort] = useState<{ key: SortKey; descending: boolean }>({ key: "distanceM", descending: true });
  const [team, setTeam] = useState<TeamFilter>("Home");
  const byId = useMemo(() => new Map(players.map((p) => [p.objectId, p])), [players]);

  const rows = meters
    .map((meter) => ({ meter, player: byId.get(meter.objectId) }))
    .filter((r): r is Row => !!r.player && (team === "Both" || r.player.team === team))
    .sort((a, b) => {
      const x = sortValue(a, sort.key);
      const y = sortValue(b, sort.key);
      const order = typeof x === "string" ? x.localeCompare(String(y)) : x - (y as number);
      return sort.descending ? -order : order;
    });

  const toggle = (key: SortKey) => setSort((s) => ({ key, descending: s.key === key ? !s.descending : key !== "name" }));

  return (
    <div>
      <div className="mb-2 flex gap-1 text-xs" role="group" aria-label="Team">
        {(["Home", "Away", "Both"] as const).map((t) => (
          <button key={t} type="button" onClick={() => setTeam(t)} aria-pressed={team === t}
            className={`rounded-md border px-2 py-1 ${team === t ? "border-volt text-text" : "border-line text-muted hover:text-text"}`}>
            {t === "Home" ? homeTeam : t === "Away" ? awayTeam : "Both"}
          </button>
        ))}
      </div>
      {rows.length === 0 ? (
        <p className="py-6 text-center text-sm text-muted">Meters appear once the replay starts.</p>
      ) : (
        <div className="max-h-[30rem] overflow-y-auto">
          <table className="w-full text-sm">
            <thead className="sticky top-0 bg-surface text-xs text-muted">
              <tr>
                {COLUMNS.map((c) => (
                  <th key={c.key} scope="col" className={`py-1 font-normal ${c.key === "name" ? "text-left" : "pl-3 text-right"}`}
                    aria-sort={sort.key === c.key ? (sort.descending ? "descending" : "ascending") : "none"}>
                    <button type="button" title={c.title} onClick={() => toggle(c.key)} className="hover:text-text">
                      {c.label}{sort.key === c.key ? (sort.descending ? " ↓" : " ↑") : ""}
                    </button>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map(({ player, meter }) => {
                const est = meter.estimated ? "~" : "";
                const selected = player.objectId === selectedId;
                return (
                  <tr key={player.objectId}
                    className={`cursor-pointer border-t border-line ${selected ? "bg-raised" : "hover:bg-raised/60"} ${meter.onPitch ? "" : "text-muted"}`}
                    onClick={() => onSelect(player.objectId)}>
                    <td className="py-1 pr-2">
                      <button type="button" className="text-left" aria-pressed={selected} onClick={(e) => { e.stopPropagation(); onSelect(player.objectId); }}>
                        <span className="num mr-1 text-muted">{player.shirtNumber}</span>
                        {player.displayName}
                        {!meter.onPitch && <span className="ml-1 whitespace-nowrap text-[10px] uppercase text-nodata">off</span>}
                        {meter.estimated && <span className="ml-1 whitespace-nowrap text-[10px] uppercase text-muted" title="Off camera right now: position extrapolated">off cam</span>}
                      </button>
                    </td>
                    <td className="num pl-3 text-right">
                      {est}{fmt(meter.distanceM)}
                      {meter.distanceM > 0 && meter.estimatedDistanceM > 0 && (
                        <span className="block font-sans text-[10px] text-muted" title="Share of this distance from off-camera (extrapolated) positions">
                          {fmt((meter.estimatedDistanceM / meter.distanceM) * 100)}% est.
                        </span>
                      )}
                    </td>
                    <td className="num pl-3 text-right">{est}{fmt(meter.hsrDistanceM)}</td>
                    <td className="num pl-3 text-right">{est}{fmt(meter.sprintDistanceM)}</td>
                    <td className="num pl-3 text-right">{meter.accels}/{meter.decels}</td>
                    <td className="num pl-3 text-right">{meter.speedMs === null ? "–" : `${est}${fmt(meter.speedMs * KMH_PER_MS, 1)}`}</td>
                    <td className="num pl-3 text-right" title={meter.peakSpeedMs === null ? "The camera hasn't seen a full second of this player yet" : undefined}>
                      {meter.peakSpeedMs === null ? "–" : fmt(meter.peakSpeedMs * KMH_PER_MS, 1)}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
