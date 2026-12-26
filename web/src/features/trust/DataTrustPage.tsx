import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";
import { ApiError, apiGet } from "../../api/client";
import type { AthleteTrust, DataTrust, TrustShare } from "../../api/types";
import { useSession } from "../../state/session";
import { formatDate, formatShortDate } from "../../ui/format";
import { useView } from "../../state/view";
import { Loading, Panel, QueryError, ScrollStrip } from "../../ui/Panel";
import { PlainTrust } from "./PlainTrust";

/** States whose detail adds numbers ("13 of 28 days"); for the others the state says it all. */
const WITH_DETAIL = new Set(["BuildingBaseline", "LowCompliance", "InsufficientData", "NotApplicable"]);

const STATE_TEXT: Record<string, string> = {
  BuildingBaseline: "building baseline",
  NoRecentData: "no recent data",
  NotConsented: "consent off",
  LowCompliance: "greyed out",
  InsufficientData: "not shown",
  NotApplicable: "n/a",
};

/** One share as a small bar with "done of expected"; low shares are marked in words, not only colour. */
function Share({ share, label }: { share: TrustShare; label: string }) {
  if (share.state === "NotConsented") return <span className="text-xs text-nodata">consent off</span>;
  if (share.state === "NothingExpected" || share.pct === null) return <span className="text-xs text-nodata">nothing expected</span>;
  return (
    <div className="min-w-24" aria-label={`${label}: ${share.pct}%, ${share.done} of ${share.expected}${share.low ? ", low" : ""}`}>
      <div className="flex items-baseline justify-between gap-2 text-xs">
        <span className={`num ${share.low ? "text-caution" : "text-text"}`}>{share.pct}%</span>
        <span className="num text-[10px] text-muted">{share.done}/{share.expected}{share.low && <span className="ml-1 text-caution">low</span>}</span>
      </div>
      <div className="mt-0.5 h-1 rounded bg-white/12">
        <div className={`h-1 rounded ${share.low ? "bg-caution" : "bg-tracking/70"}`} style={{ width: `${share.pct}%` }} />
      </div>
    </div>
  );
}

function Row({ a }: { a: AthleteTrust }) {
  return (
    <tr className="border-t border-white/8 align-top">
      <td className="py-2 pr-2">
        <Link to={`/players/${a.athleteId}`} className="hover:underline"><span className="num mr-1 text-muted">{a.shirtNumber}</span>{a.name}</Link>
        <span className="block text-[11px] text-muted">{a.positionLabel} · {a.historyDays} days of history</span>
      </td>
      <td className="num py-2 pr-3 text-right text-lg">{a.score ?? "–"}</td>
      <td className="py-2 pr-3"><Share share={a.checkIns} label="Check-ins" /></td>
      <td className="py-2 pr-3"><Share share={a.rpe} label="Session RPE" /></td>
      <td className="py-2 pr-3">
        <Share share={a.gps} label="Clean GPS" />
        {a.gpsIssues.length > 0 && (
          <details className="mt-1 text-[11px] text-muted">
            <summary className="cursor-pointer">{a.gpsIssues.length} session{a.gpsIssues.length === 1 ? "" : "s"} to check</summary>
            <ul>{a.gpsIssues.map((i) => <li key={`${i.date}-${i.title}`}>{formatShortDate(i.date)} {i.title}: <span className={i.quality === "Fair" ? "" : "text-caution"}>{i.quality === "Poor" ? "major dropout" : i.quality === "Missing" ? "no GPS record" : "short gaps"}</span></li>)}</ul>
          </details>
        )}
      </td>
      <td className="py-2">
        {a.suppressed.length === 0 ? <span className="text-xs text-ready">all shown</span> : (
          <ul className="flex flex-wrap gap-1">
            {a.suppressed.map((s) => (
              <li key={s.metric} className="rounded-full border border-white/13 px-2 py-0.5 text-[11px]" title={s.detail}>
                <span className="text-text">{s.metric}</span> <span className="text-muted">{STATE_TEXT[s.state] ?? s.state}{WITH_DETAIL.has(s.state) && `: ${s.detail}`}</span>
              </li>
            ))}
          </ul>
        )}
      </td>
    </tr>
  );
}

/** /data-trust (brief §4.8): bad data creates false flags, so how much of the data arrived is shown next to everything. */
export default function DataTrustPage() {
  const { role, athleteId } = useSession();
  const science = useView((v) => v.science);
  const trust = useQuery<DataTrust, ApiError>({ queryKey: [role, athleteId, "/api/data-trust"], queryFn: () => apiGet("/api/data-trust"), retry: false });
  if (trust.isPending) return <Loading label="Loading data trust" />;
  if (trust.isError) return <QueryError error={trust.error} page="Data trust" />;
  if (!science) return <PlainTrust trust={trust.data} />;
  const t = trust.data;
  const low = t.athletes.filter((a) => [a.checkIns, a.rpe, a.gps].some((s) => s.low)).length;
  return (
    <div className="space-y-6 pb-10">
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="display text-6xl leading-[0.92] font-extrabold uppercase lg:text-7xl">Data trust</h1>
          <p className="mt-3 max-w-3xl text-sm text-muted">{formatDate(t.from)} – {formatDate(t.to)} ({t.windowDays} days). A share below {t.lowCutoffPct}% is marked low. Days before an athlete's current consent was given are not counted.</p>
        </div>
        <div className="text-right">
          <p className="display text-7xl leading-none font-extrabold tabular-nums">{t.squadScore ?? "–"}<span className="text-xl text-muted">/100</span></p>
          <p className="text-xs text-muted">squad data quality · {low} athlete{low === 1 ? "" : "s"} with a low share</p>
        </div>
      </header>
      <details className="text-sm text-muted"><summary className="cursor-pointer text-tracking">How is the score worked out?</summary><p className="mt-1 max-w-3xl">{t.scoreFormula}</p></details>
      <Panel title="Per athlete, least complete first">
        <ScrollStrip label="Data trust by player">
          <table className="w-full text-sm">
            <thead className="text-xs text-muted">
              <tr>
                <th scope="col" className="py-1 text-left font-normal">Athlete</th>
                <th scope="col" className="py-1 pr-3 text-right font-normal">Score</th>
                <th scope="col" className="py-1 text-left font-normal">Check-ins</th>
                <th scope="col" className="py-1 text-left font-normal">Session RPE</th>
                <th scope="col" className="py-1 text-left font-normal">Clean GPS</th>
                <th scope="col" className="py-1 text-left font-normal">Not shown today</th>
              </tr>
            </thead>
            <tbody>{t.athletes.map((a) => <Row key={a.athleteId} a={a} />)}</tbody>
          </table>
        </ScrollStrip>
      </Panel>
    </div>
  );
}
