import type { AthleteProjection, PlannerSetup } from "../../api/types";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Panel, ScrollStrip } from "../../ui/Panel";
import { fmt } from "../../ui/format";
import { ProjectionChart } from "./ProjectionChart";

function availabilityText(a: AthleteProjection) {
  if (a.availability === "Unavailable") return "Unavailable: planned by the medical team";
  if (a.availability === "NotAvailable" || a.availability === "NotConsented") return "Not available for this athlete";
  if (a.availability === "Modified") return "Limited availability";
  if (a.peakAcwrEwma === null && (a.chronicUnlocksInDays ?? 0) > 0) return `Acute vs chronic unlocks ${a.chronicUnlocksInDays ?? 0} days after this plan`;
  return null;
}

const day = (iso: string) => new Date(`${iso}T00:00:00Z`).toLocaleDateString("en-ZA", { weekday: "short", day: "numeric", month: "short", timeZone: "UTC" });

function PlayerDetail({ athlete, setup, stale, onApply }: { athlete: AthleteProjection; setup: PlannerSetup; stale: boolean; onApply: () => void }) {
  const planned = athlete.days.filter((d) => d.isPlanned);
  const above = planned.filter((d) => d.band === "AboveTypical" || d.band === "RapidIncrease");
  const below = planned.filter((d) => d.band === "BelowTypical");
  const notes = athlete.flags.filter((f) => f.kind !== "RapidIncrease");
  const last = setup.days.at(-1)?.date;
  return (
    <div className="space-y-3">
      <ProjectionChart athlete={athlete} setup={setup} />
      <p className="num text-xs text-muted">
        End of plan{last ? ` (${day(last)})` : ""}: acute vs chronic (EWMA) <span className="text-text">{fmt(athlete.endAcwrEwma, 2)}</span>
        {" · "}uncoupled rolling (no band) <span className="text-text">{fmt(athlete.endAcwrUncoupled, 2)}</span>
        {" · "}monotony <span className="text-text">{fmt(athlete.endMonotony, 2)}</span>
        {" · "}strain <span className="text-text">{fmt(athlete.endStrainAu)}</span> AU over the last 7 days
        {athlete.plannedHsrM !== null && <> · planned HSR ~<span className="text-text">{fmt(athlete.plannedHsrM)}</span> m (own match HSR ~{fmt(athlete.hsrPer90M)} m per 90)</>}
      </p>
      {above.length > 0 && (
        <ul className="space-y-1 text-sm">
          {above.map((d) => (
            <li key={d.date}><span className="text-caution">▲</span> {day(d.date)}: {fmt(d.acwrEwma, 2)}, above the typical range{d.band === "RapidIncrease" ? ` and the ${setup.bands.reviewThreshold} review marker` : ""}</li>
          ))}
        </ul>
      )}
      {(notes.length > 0 || below.length > 0) && (
        <ul className="space-y-1 text-sm text-muted">
          {below.length > 0 && <li>▼ {below.length} day{below.length === 1 ? "" : "s"} below {setup.bands.typicalLow} (lower load than usual)</li>}
          {notes.map((f, i) => <li key={`${f.date}-${f.kind}-${i}`}>· {day(f.date)}: projected {f.text}</li>)}
        </ul>
      )}
      {athlete.suggestion ? (
        <div className="rounded-lg border border-volt/40 bg-volt/5 p-3 text-sm">
          <p className="text-text"><span className="text-volt">Suggestion:</span> {athlete.suggestion.text}</p>
          <p className="mt-1 text-xs text-muted">Rule: {setup.suggestionRule} A suggestion for staff to weigh up, not a decision.</p>
          <button type="button" disabled={stale} onClick={onApply}
            className="mt-2 rounded-md bg-volt px-3 py-1.5 text-sm font-semibold text-bg hover:brightness-110 disabled:cursor-wait disabled:opacity-50">
            {stale ? "Updating…" : `Apply suggestion to ${athlete.name}`}
          </button>
        </div>
      ) : athlete.noSuggestion ? (
        <p className="text-sm text-muted">{athlete.noSuggestion}</p>
      ) : null}
    </div>
  );
}

/** The same projections with their numbers: every player's ratio, the plan's load, and the chosen player's charts. */
export function Projections({ setup, athletes, chosen, stale, onSelect, onApply }: {
  setup: PlannerSetup; athletes: AthleteProjection[]; chosen: AthleteProjection | null; stale: boolean; onSelect: (athleteId: number) => void; onApply: () => void;
}) {
  return (
    <div className="grid grid-cols-1 gap-4 xl:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]">
      <Panel title="Projections" action={<InfoChip metricKey="acwr-ewma" />}>
        <ScrollStrip label="Projected load by player">
          <table className="w-full text-sm">
            <thead className="text-xs text-muted">
              <tr>
                <th scope="col" className="py-1 text-left font-normal">Player</th>
                <th scope="col" className="py-1 pl-2 text-right font-normal" title="Acute vs chronic (EWMA) today">Now</th>
                <th scope="col" className="py-1 pl-2 text-right font-normal" title="Highest projected acute vs chronic (EWMA)">Peak</th>
                <th scope="col" className="py-1 pl-2 text-right font-normal" title="Acute vs chronic (EWMA) on the last planned day">End</th>
                <th scope="col" className="py-1 pl-2 text-right font-normal" title="Expected load of the plan">Plan AU</th>
                <th scope="col" className="py-1 pl-2 text-left font-normal" title="Planned days above the typical range; notes below">Above range</th>
              </tr>
            </thead>
            <tbody>
              {athletes.map((a) => {
                const note = availabilityText(a);
                return (
                  <tr key={a.athleteId} onClick={() => a.days.length > 0 && onSelect(a.athleteId)}
                    className={`border-t border-white/8 ${a.days.length > 0 ? "cursor-pointer hover:bg-white/5" : "text-muted"} ${chosen?.athleteId === a.athleteId ? "bg-tracking/15" : ""} ${a.aboveTypicalDays > 0 ? "border-l-2 border-l-caution" : ""}`}>
                    <td className="py-1.5 pr-2 pl-2">
                      <button type="button" disabled={a.days.length === 0} onClick={() => onSelect(a.athleteId)} className="text-left">
                        <span className="num mr-1 text-muted">{a.shirtNumber}</span>{a.name}
                      </button>
                      {note && <span className="block text-xs text-muted">{note}</span>}
                    </td>
                    <td className="num pl-2 text-right">{fmt(a.todayAcwrEwma, 2)}</td>
                    <td className={`num pl-2 text-right ${a.peakAcwrEwma !== null && a.peakAcwrEwma > setup.bands.typicalHigh ? "text-caution" : ""}`}>{fmt(a.peakAcwrEwma, 2)}</td>
                    <td className="num pl-2 text-right">{fmt(a.endAcwrEwma, 2)}</td>
                    <td className="num pl-2 text-right">{a.days.length > 0 ? fmt(a.plannedLoadAu) : "–"}</td>
                    <td className="py-1.5 pl-3 text-xs whitespace-nowrap">
                      {a.aboveTypicalDays > 0 ? (
                        <span className="text-caution">▲ {a.aboveTypicalDays} day{a.aboveTypicalDays === 1 ? "" : "s"}{a.rapidIncreaseDays > 0 ? `, ${a.rapidIncreaseDays} over ${setup.bands.reviewThreshold}` : ""}</span>
                      ) : a.days.length > 0 ? <span className="text-muted">no</span> : null}
                      {a.days.length > 0 && (a.belowTypicalDays >= 3 || a.days.at(-1)?.band === "BelowTypical") && <span className="block text-muted">▼ {a.belowTypicalDays} below {setup.bands.typicalLow}</span>}
                      {a.days.length > 0 && a.noteDays > 0 && <span className="block text-muted">notes on {a.noteDays} day{a.noteDays === 1 ? "" : "s"}</span>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
          <p className="mt-2 text-xs text-muted">
            Highlighted: projected acute vs chronic (EWMA) above the typical range {setup.bands.typicalLow}–{setup.bands.typicalHigh} (review marker {setup.bands.reviewThreshold}). Notes: week-on-week change above {setup.bands.weekChangeReviewPct}% or monotony above {setup.bands.monotonyCutOff} (practitioner heuristics). Context for a conversation, not an injury prediction.
          </p>
        </ScrollStrip>
      </Panel>
      <Panel title={chosen ? chosen.name : "Player"}>
        {!chosen ? <EmptyState title="Pick a player to see their projection" /> : <PlayerDetail athlete={chosen} setup={setup} stale={stale} onApply={onApply} />}
      </Panel>
    </div>
  );
}
