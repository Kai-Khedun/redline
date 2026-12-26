import { useQuery } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router";
import { ApiError, apiGet } from "../../api/client";
import type { ReportDay, ReportPlayer, ReportRtp, WeeklyReport } from "../../api/types";
import { useSession } from "../../state/session";
import { formatDate, formatShortDate } from "../../ui/format";
import { Loading, QueryError, ScrollStrip } from "../../ui/Panel";
import { Stage } from "../../ui/Stage";
import { STATUS } from "../../ui/Status";

// The weekly report (brief §4.9): one Monday–Sunday week on one printable page. "Print / save as PDF" uses the
// browser's print dialog; the print styles in styles.css turn the page black on white and hide the app's chrome.

/** A pane on the screen; on paper its glass and its room fall away (see the print styles). */
const PANE = "glass rounded-3xl p-5 md:p-8";
const HEADING = "display text-3xl font-semibold print:text-xl";

const DAY_NAMES = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

/** A day's status as a glyph and a letter, so it reads in black and white too (status is never colour-only). */
const DAY_STATUS: Record<string, { glyph: string; letter: string; label: string; color: string }> = {
  Ready: { ...STATUS.Ready, letter: "R" },
  Caution: { ...STATUS.Caution, letter: "C" },
  Flag: { ...STATUS.Flag, letter: "F" },
  InsufficientData: { ...STATUS.InsufficientData, letter: "–", label: "No status (building baseline or missing data)" },
  NotAssessed: { glyph: "✕", letter: "×", label: "Not assessed (out injured)", color: "var(--color-muted)" },
};

const round = (v: number | null | undefined) => (v === null || v === undefined ? "–" : Math.round(v).toLocaleString("en-ZA"));

function DayCell({ status, date }: { status: string; date: string }) {
  if (status === "") return <td className="px-1 text-center text-nodata" aria-label={`${formatDate(date)}: no data`}>·</td>;
  const meta = DAY_STATUS[status] ?? DAY_STATUS.InsufficientData!;
  return (
    <td className="px-1 text-center" title={`${formatDate(date)}: ${meta.label}`}>
      <span aria-hidden="true" style={{ color: meta.color }}>{meta.glyph}</span>
      <span className="ml-0.5 hidden text-[10px] print:inline" aria-hidden="true">{meta.letter}</span>
      <span className="sr-only">{formatDate(date)}: {meta.label}</span>
    </td>
  );
}

function Microcycle({ days, showsHealth }: { days: ReportDay[]; showsHealth: boolean }) {
  return (
    <section aria-labelledby="micro-title" className={`${PANE} break-inside-avoid`}>
      <h2 id="micro-title" className={HEADING}>Microcycle: planned vs reported</h2>
      <p className="text-xs text-muted">Planned = the session template's RPE × planned minutes. Reported = the median of what the players rated.</p>
      <table className="mt-2 w-full text-sm">
        <thead className="text-left text-xs text-muted">
          <tr>
            <th scope="col" className="py-1 pr-2 font-normal">Day</th>
            <th scope="col" className="pr-2 font-normal">Session</th>
            <th scope="col" className="pr-2 text-right font-normal">Planned</th>
            <th scope="col" className="pr-2 text-right font-normal">Reported (median)</th>
            {showsHealth && <th scope="col" className="text-right font-normal">Rated by</th>}
          </tr>
        </thead>
        <tbody>
          {days.map((d) => d.sessions.length === 0 ? (
            <tr key={d.date} className="border-t border-white/8 print:border-line">
              <td className="py-1 pr-2">{formatShortDate(d.date)}</td>
              <td className="pr-2 text-muted" colSpan={showsHealth ? 4 : 3}>Off</td>
            </tr>
          ) : d.sessions.map((s, i) => (
            <tr key={`${d.date}-${i}`} className="border-t border-white/8 print:border-line">
              <td className="py-1 pr-2">{i === 0 ? <>{formatShortDate(d.date)} <span className="text-xs text-muted">{d.code}</span></> : ""}</td>
              <td className="pr-2">{s.title}</td>
              <td className="num pr-2 text-right">{s.plannedRpe !== null ? `RPE ${s.plannedRpe} × ${s.plannedDurationMin}′ = ${round(s.plannedAu)} AU` : "–"}</td>
              <td className="num pr-2 text-right">{s.medianRpe !== null ? `RPE ${s.medianRpe} × ${round(s.medianMinutes)}′ → ${round(s.medianAu)} AU` : "no ratings"}</td>
              {showsHealth && <td className="num text-right">{s.rated ?? "–"}</td>}
            </tr>
          )))}
        </tbody>
      </table>
    </section>
  );
}

/**
 * This week's load as a bar, with a mark at the player's own week before. Each bar has its own scale, so its length never
 * ranks one player against another. Without a week before there is nothing to compare with, and no bar.
 */
function LoadBar({ now, before }: { now: number | null; before: number | null }) {
  if (before === null) return null;
  const most = Math.max(1, now ?? 0, before);
  return (
    <span aria-hidden="true" className="relative block h-1.5 w-full min-w-16 rounded-full bg-white/8">
      <span className="grow-x absolute inset-y-0 left-0 rounded-full bg-tracking" style={{ width: `${((now ?? 0) / most) * 100}%` }} />
      <span className="absolute -inset-y-1 w-0.5 rounded bg-text" style={{ left: `calc(${(before / most) * 100}% - 1px)` }} />
    </span>
  );
}

function PlayerRow({ p, report }: { p: ReportPlayer; report: WeeklyReport }) {
  const dates = DAY_NAMES.map((_, i) => {
    const d = new Date(`${report.weekStart}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + i);
    return d.toISOString().slice(0, 10);
  });
  const load = p.loadAvailability === "Available" || p.loadAvailability === "NoSessions";
  return (
    <tr className="border-t border-white/8 print:border-line">
      <th scope="row" className="py-1 pr-2 text-left font-normal whitespace-nowrap">
        <Link to={`/players/${p.athleteId}`} className="hover:underline print:no-underline"><span className="num mr-1 text-muted">{p.shirtNumber}</span>{p.name}</Link>
        <span className="ml-1 text-xs text-muted">{p.positionLabel}</span>
        {p.availabilityNow === "Modified" && <span className="ml-1 rounded border border-line px-1 text-[10px] uppercase text-muted" title="Limited availability today">mod</span>}
        {p.availabilityNow === "Unavailable" && <span className="ml-1 rounded border border-line px-1 text-[10px] uppercase text-muted" title="Unavailable today">out</span>}
      </th>
      {p.statuses.map((s, i) => <DayCell key={dates[i]} status={s} date={dates[i]!} />)}
      <td className="num px-1 text-right">{p.sessions}</td>
      <td className="num px-1 text-right">{p.matchMinutes || "–"}</td>
      <td className="num pr-1 pl-4 text-right">{load ? round(p.weekLoadAu) : <span className="text-muted">n/a</span>}</td>
      <td className="px-2 print:hidden">{load && <LoadBar now={p.weekLoadAu} before={p.previousWeekLoadAu} />}</td>
      <td className="num px-1 text-right text-muted" title={load && p.previousWeekLoadAu === null ? "Joined during those days: no comparison" : undefined}>{load ? round(p.previousWeekLoadAu) : ""}</td>
      <td className="num px-1 text-right">
        {load ? round(p.hsrM) : ""}
        {load && p.hsrSessions !== null && p.hsrSessionsExpected !== null && p.hsrSessions < p.hsrSessionsExpected && (
          <span className="block text-[10px] text-caution">{p.hsrSessions} of {p.hsrSessionsExpected} sessions</span>
        )}
      </td>
      <td className="num px-1 text-right">{p.acwrEwma !== null ? p.acwrEwma.toFixed(2) : <span className="text-xs text-muted">{p.acwrAvailability === "BuildingBaseline" ? "building" : "n/a"}</span>}</td>
      {report.showsHealth && (
        <td className="num px-1 text-right">
          {p.checkInState === "NotConsented" ? <span className="text-xs text-muted">consent off</span> : `${p.checkIns ?? 0}/${p.checkInsExpected ?? 0}`}
        </td>
      )}
    </tr>
  );
}

function Players({ report }: { report: WeeklyReport }) {
  const flagged = report.players.filter((p) => p.statuses.includes("Flag")).length;
  const caution = report.players.filter((p) => !p.statuses.includes("Flag") && p.statuses.includes("Caution")).length;
  return (
    <section aria-labelledby="players-title" className={PANE}>
      <h2 id="players-title" className={HEADING}>Players</h2>
      <p className="text-xs text-muted">
        {flagged} player{flagged === 1 ? "" : "s"} flagged on at least one day, {caution} more on caution. A flag means "talk to the player", not "don't train".
        Load {report.isPartial ? "so far this week, against the same days last week" : "this week, against last week"}.
      </p>
      <ScrollStrip label="Load by player">
        <table className="mt-2 w-full min-w-[900px] text-sm print:min-w-0 print:text-[11px]">
          <thead className="text-xs text-muted">
            <tr>
              <th scope="col" className="py-1 pr-2 text-left font-normal">Player</th>
              {DAY_NAMES.map((d) => <th key={d} scope="col" className="px-1 font-normal">{d}</th>)}
              <th scope="col" className="px-1 text-right font-normal">Sessions</th>
              <th scope="col" className="px-1 text-right font-normal">Match min</th>
              <th scope="col" className="pr-1 pl-4 text-right font-normal">Load AU</th>
              <th scope="col" className="w-1/5 px-2 text-left font-normal print:hidden">This week, with a mark at their own {report.isPartial ? "same days last week" : "last week"}. Each bar has its own scale.</th>
              <th scope="col" className="px-1 text-right font-normal">{report.isPartial ? "Same days last wk" : "Last week"}</th>
              <th scope="col" className="px-1 text-right font-normal">HSR m</th>
              <th scope="col" className="px-1 text-right font-normal" title="Acute vs chronic load (EWMA 7:28) at the end of the week">A:C</th>
              {report.showsHealth && <th scope="col" className="px-1 text-right font-normal">Check-ins</th>}
            </tr>
          </thead>
          <tbody>{report.players.map((p) => <PlayerRow key={p.athleteId} p={p} report={report} />)}</tbody>
        </table>
      </ScrollStrip>
      <p className="mt-1 text-xs text-muted">
        {Object.values(DAY_STATUS).map((s) => <span key={s.letter} className="mr-3"><span style={{ color: s.color }} aria-hidden="true">{s.glyph}</span> {s.letter} {s.label}</span>)}
        {report.isPartial && <span className="mr-3">MOD / OUT = limited availability / unavailable today</span>}
        <span>– in the last-week column = joined during those days</span>
      </p>
    </section>
  );
}

function Rtp({ cases }: { cases: ReportRtp[] }) {
  return (
    <section aria-labelledby="rtp-title" className={`${PANE} break-inside-avoid`}>
      <h2 id="rtp-title" className={HEADING}>Return to play</h2>
      {cases.length === 0 ? <p className="text-sm text-muted">No open cases this week.</p> : (
        <ul className="mt-4 grid gap-4 text-sm lg:grid-cols-2 print:grid-cols-2">
          {cases.map((c) => (
            <li key={c.caseId} className="glass rounded-2xl p-4 print:rounded-lg print:p-2">
              <p><span className="font-semibold">{c.name}</span>{c.bodyRegion && <span className="text-muted"> · {c.bodyRegion}</span>}
                <span className="text-muted"> · now: {c.closed ? "returned" : `${c.stageNow.replace(/([a-z])([A-Z])/g, "$1 $2").toLowerCase()}, ${c.daysInStage} d in stage`}</span></p>
              {c.dataAvailability === "NotConsented" ? <p className="text-xs text-muted">Health & medical consent is off: no detail.</p> : (
                <ul className="mt-1 text-xs">
                  {c.criteria.map((k) => (
                    <li key={k.label} className="flex justify-between gap-2 border-t border-white/8 print:border-line py-0.5">
                      <span>{k.label}</span>
                      <span className="num shrink-0 whitespace-nowrap">
                        {k.startPct !== null ? `${k.startPct}%` : "–"} → {k.endPct !== null ? `${k.endPct}%` : "–"}{" "}
                        <span className={k.metAtEnd ? "text-ready" : "text-muted"}>{k.metAtEnd === null ? "(no value)" : k.metAtEnd ? "met" : "not yet"}</span>
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

/** /reports/weekly?week=yyyy-MM-dd: the printable weekly report (staff). */
export default function WeeklyReportPage() {
  const [params, setParams] = useSearchParams();
  const week = params.get("week");
  const { role, athleteId } = useSession();
  const path = `/api/reports/weekly${week ? `?week=${week}` : ""}`;
  const report = useQuery<WeeklyReport, ApiError>({ queryKey: [role, athleteId, path], queryFn: () => apiGet(path), retry: false });

  if (report.isPending) return <Loading label="Building the report" />;
  if (report.isError) return <QueryError error={report.error} />;
  const r = report.data;

  return (
    <article className="report mx-auto max-w-7xl space-y-6 pb-10 print:max-w-none">
      <Stage title="Weekly report" lead={<>{r.clubName} · {r.squadName} · {formatDate(r.weekStart)} to {formatDate(r.weekEnd)}{r.isPartial && " (week so far)"}</>}
        aside={<div className="flex flex-wrap gap-2 print:hidden">
          <button type="button" className="btn-quiet" disabled={!r.previousWeek} onClick={() => r.previousWeek && setParams({ week: r.previousWeek })}>← Previous week</button>
          <button type="button" className="btn-quiet" disabled={!r.nextWeek} onClick={() => r.nextWeek && setParams({ week: r.nextWeek })}>Next week →</button>
          <button type="button" className="btn" onClick={() => window.print()}>Print / save as PDF</button>
        </div>}>
      <section aria-label="Availability" className="mt-10 grid grid-cols-2 gap-x-6 gap-y-6 sm:grid-cols-4 print:mt-4">
        {[
          ["Squad", r.availability.squad],
          ["Available at the end", r.availability.availableAtEnd],
          ["New injuries", r.availability.newInjuries],
          ["Returned", r.availability.returned],
        ].map(([label, value]) => (
          <div key={label}>
            <p className="text-sm text-muted">{label}</p>
            <p className="display mt-1 text-6xl leading-none font-extrabold print:text-3xl">{value}</p>
          </div>
        ))}
        <p className="col-span-full text-xs text-muted">Available: {r.availability.basis}</p>
      </section>
      </Stage>

      <Microcycle days={r.days} showsHealth={r.showsHealth} />
      <Players report={r} />
      {r.rtp && <Rtp cases={r.rtp} />}

      <section aria-labelledby="notes-title" className="break-inside-avoid px-2 text-xs text-muted">
        <h2 id="notes-title" className="text-sm font-medium text-text">How to read this report</h2>
        <ul className="mt-1 list-disc space-y-0.5 pl-4">{r.notes.map((n) => <li key={n}>{n}</li>)}</ul>
        <p className="mt-2">Generated {new Date(r.generatedUtc).toLocaleString("en-ZA")} for the {r.generatedFor === "HeadOfPerformance" ? "Head of Performance" : r.generatedFor}.
          {!r.showsHealth && " This copy has no health data (check-ins, return to play)."}</p>
      </section>
    </article>
  );
}
