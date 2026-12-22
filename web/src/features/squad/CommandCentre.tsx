import type { ReactNode } from "react";
import { useMeta, useOverview } from "../../api/hooks";
import { CountUp } from "../../ui/CountUp";
import { InfoChip } from "../../ui/InfoDrawer";
import { Loading, Panel, QueryError } from "../../ui/Panel";
import { fmt } from "../../ui/format";
import { Constellation } from "./Constellation";
import { Microcycle } from "./Microcycle";
import { BriefLead, TodaysBrief } from "./TodaysBrief";

function Kpi({ label, children, sub, info }: { label: string; children: ReactNode; sub?: ReactNode; info?: string }) {
  return (
    <div className="py-1 pr-4 lg:border-l lg:border-line lg:pl-5 lg:first:border-0 lg:first:pl-0">
      <dt className="flex min-h-6 items-center gap-2 text-sm text-muted">{label}{info && <InfoChip metricKey={info} />}</dt>
      <dd className="display mt-1 text-5xl leading-none font-semibold text-text">{children}</dd>
      {sub && <dd className="mt-1.5 text-xs text-muted">{sub}</dd>}
    </div>
  );
}

/** "Saturday fixture" from the demo's today + days to the next match (never hard-coded). */
function nextMatchDay(asOf: string | undefined, days: number | null) {
  if (!asOf || days === null) return "no fixture planned";
  const date = new Date(`${asOf}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return `${date.toLocaleDateString("en-ZA", { weekday: "long", timeZone: "UTC" })} fixture`;
}

/** Squad Command Centre (`/`, brief §4.1). */
export function CommandCentre() {
  const overview = useOverview();
  const meta = useMeta();
  if (overview.isPending) return <Loading label="Loading the squad" />;
  if (overview.isError) return <QueryError error={overview.error} />;
  const { kpis, players, brief, microcycle } = overview.data;

  return (
    <div className="mx-auto max-w-7xl space-y-6">
      <h1 className="text-sm text-muted">Command centre</h1>
      <BriefLead brief={brief} players={players} />

      <dl className={`grid grid-cols-2 gap-x-2 gap-y-5 border-y border-line py-4 ${kpis.checkInCompliancePct !== null ? "lg:grid-cols-5" : "lg:grid-cols-4"}`}>
        <Kpi label="Availability" sub={`${kpis.availableCount} of ${kpis.squadSize} available`}>
          <CountUp value={kpis.availabilityPct} suffix="%" className="tabular-nums" />
        </Kpi>
        <Kpi label="Players flagged" sub={<a href="#brief-list" className="underline-offset-2 hover:underline">{kpis.cautionCount} more on caution</a>} info="readiness-status">
          <CountUp value={kpis.flaggedCount} className="tabular-nums" />
        </Kpi>
        <Kpi label="Squad acute vs chronic" sub={kpis.squadAcuteAu !== null ? `${fmt(kpis.squadAcuteAu)} vs ${fmt(kpis.squadChronicAu)} AU/day · EWMA` : "needs 28 days of history"} info="acwr-ewma">
          <CountUp value={kpis.squadAcwrEwma} digits={2} className="tabular-nums" />
        </Kpi>
        {kpis.checkInCompliancePct !== null && (
          <Kpi label="Check-ins today" sub={`${kpis.checkInsToday} of ${kpis.checkInsExpected} expected`}>
            <CountUp value={kpis.checkInCompliancePct} suffix="%" className="tabular-nums" />
          </Kpi>
        )}
        <Kpi label="Days to next match" sub={nextMatchDay(meta.data?.asOf, kpis.daysToNextMatch)}>
          <CountUp value={kpis.daysToNextMatch} className="tabular-nums" />
        </Kpi>
      </dl>

      <div className="grid gap-6 xl:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
        <Panel title="Readiness constellation" action={<InfoChip metricKey="readiness-status" />}>
          <Constellation players={players} />
          <p className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted">
            <span><span className="text-ready">●</span> Ready</span>
            <span><span className="text-caution">▲</span> Caution</span>
            <span><span className="text-flag">◆</span> Flag</span>
            <span><span className="text-nodata">○</span> No status today</span>
            <span>✕ Unavailable</span>
            <span>Ring thickness = acute load</span>
            <span>MOD = limited availability</span>
          </p>
        </Panel>
        <TodaysBrief brief={brief} />
      </div>

      <Panel title="This week">
        <Microcycle days={microcycle} />
      </Panel>
    </div>
  );
}
