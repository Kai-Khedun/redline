import type { ReactNode } from "react";
import { useMeta, useOverview } from "../../api/hooks";
import { CountUp } from "../../ui/CountUp";
import { InfoChip } from "../../ui/InfoDrawer";
import { Loading, Panel, QueryError } from "../../ui/Panel";
import { fmt } from "../../ui/format";
import { Constellation } from "./Constellation";
import { Microcycle } from "./Microcycle";
import { TodaysBrief } from "./TodaysBrief";

function Kpi({ label, children, sub, info }: { label: string; children: ReactNode; sub?: ReactNode; info?: string }) {
  return (
    <div className="rounded-xl border border-line bg-surface px-4 py-3">
      <p className="flex items-center gap-2 text-xs uppercase tracking-wider text-muted">{label}{info && <InfoChip metricKey={info} />}</p>
      <p className="display mt-1 text-4xl leading-none text-text">{children}</p>
      {sub && <p className="mt-1 text-xs text-muted">{sub}</p>}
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
      <h1 className="display text-4xl uppercase tracking-wide">Command centre</h1>

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        <Kpi label="Availability" sub={`${kpis.availableCount} of ${kpis.squadSize} available`}>
          <CountUp value={kpis.availabilityPct} suffix="%" />
        </Kpi>
        <Kpi label="Players flagged" sub={<a href="#brief" className="underline-offset-2 hover:underline">{kpis.cautionCount} more on caution</a>} info="readiness-status">
          <CountUp value={kpis.flaggedCount} />
        </Kpi>
        <Kpi label="Squad acute vs chronic" sub={kpis.squadAcuteAu !== null ? `${fmt(kpis.squadAcuteAu)} vs ${fmt(kpis.squadChronicAu)} AU/day · EWMA` : "needs 28 days of history"} info="acwr-ewma">
          <CountUp value={kpis.squadAcwrEwma} digits={2} />
        </Kpi>
        {kpis.checkInCompliancePct !== null && (
          <Kpi label="Check-ins today" sub={`${kpis.checkInsToday} of ${kpis.checkInsExpected} expected`}>
            <CountUp value={kpis.checkInCompliancePct} suffix="%" />
          </Kpi>
        )}
        <Kpi label="Days to next match" sub={nextMatchDay(meta.data?.asOf, kpis.daysToNextMatch)}>
          <CountUp value={kpis.daysToNextMatch} />
        </Kpi>
      </div>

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
