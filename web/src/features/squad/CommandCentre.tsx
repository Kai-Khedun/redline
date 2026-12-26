import type { ReactNode } from "react";
import { useOverview } from "../../api/hooks";
import type { SquadOverview } from "../../api/types";
import { useView } from "../../state/view";
import { CountUp } from "../../ui/CountUp";
import { InfoChip } from "../../ui/InfoDrawer";
import { Loading, QueryError } from "../../ui/Panel";
import { fmt } from "../../ui/format";
import { Constellation } from "./Constellation";
import { Microcycle, plainSession } from "./Microcycle";
import { AlsoToday, WhoToTalkTo } from "./TodaysBrief";

function Kpi({ label, children, sub, info }: { label: string; children: ReactNode; sub?: ReactNode; info?: string }) {
  return (
    <div className="py-1 pr-4 lg:border-l lg:border-line lg:pl-5 lg:first:border-0 lg:first:pl-0">
      <dt className="flex min-h-6 items-center gap-2 text-sm text-muted">{label}{info && <InfoChip metricKey={info} />}</dt>
      <dd className="display mt-1 text-5xl leading-none font-semibold text-text">{children}</dd>
      {sub && <dd className="mt-1.5 text-xs text-muted">{sub}</dd>}
    </div>
  );
}

/** The squad's numbers with their methods, for staff who want them. */
function Numbers({ kpis }: { kpis: SquadOverview["kpis"] }) {
  return (
    <dl className={`rise glass grid grid-cols-2 gap-x-2 gap-y-5 rounded-3xl px-6 py-5 md:px-8 ${kpis.checkInCompliancePct !== null ? "lg:grid-cols-4" : "lg:grid-cols-3"}`}>
      <Kpi label="Availability" sub={`${kpis.availableCount} of ${kpis.squadSize} available`}><CountUp value={kpis.availabilityPct} suffix="%" className="tabular-nums" /></Kpi>
      <Kpi label="Players flagged" sub={`${kpis.cautionCount} more on caution`} info="readiness-status"><CountUp value={kpis.flaggedCount} className="tabular-nums" /></Kpi>
      <Kpi label="Squad acute vs chronic" sub={kpis.squadAcuteAu !== null ? `${fmt(kpis.squadAcuteAu)} vs ${fmt(kpis.squadChronicAu)} AU/day · EWMA` : "needs 28 days of history"} info="acwr-ewma">
        <CountUp value={kpis.squadAcwrEwma} digits={2} className="tabular-nums" />
      </Kpi>
      {kpis.checkInCompliancePct !== null && (
        <Kpi label="Check-ins today" sub={`${kpis.checkInsToday} of ${kpis.checkInsExpected} expected`}><CountUp value={kpis.checkInCompliancePct} suffix="%" className="tabular-nums" /></Kpi>
      )}
    </dl>
  );
}

const longDay = new Intl.DateTimeFormat("en-ZA", { weekday: "long", timeZone: "UTC" });

/** "Match on Saturday"; more than a week away, "Match in 9 days". */
function nextMatch(today: string, days: number | null) {
  if (days === null) return "No match planned";
  if (days === 0) return "Match today";
  if (days >= 7) return `Match in ${days} days`;
  const date = new Date(`${today}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return `Match on ${longDay.format(date)}`;
}

/** Today (`/`, brief §4.1): who to talk to, who is available, what's next. The science is one switch away. */
export function CommandCentre() {
  const overview = useOverview();
  const science = useView((s) => s.science);
  if (overview.isPending) return <Loading label="Loading the squad" />;
  if (overview.isError) return <QueryError error={overview.error} />;
  const { kpis, players, brief, microcycle } = overview.data;
  const next = microcycle.find((d) => d.kind === "planned");

  return (
    <div className="mx-auto max-w-7xl space-y-12 pb-10">
      <WhoToTalkTo brief={brief} players={players}>
        <p className="max-w-sm text-muted"><span className="text-text">{kpis.availableCount} of {kpis.squadSize}</span> players are fully available. {nextMatch(overview.data.asOf, kpis.daysToNextMatch)}.</p>
      </WhoToTalkTo>

      {science && <Numbers kpis={kpis} />}

      <section aria-labelledby="squad" className="glass grid gap-8 rounded-3xl p-6 md:p-8 xl:grid-cols-[minmax(0,2.1fr)_minmax(0,1fr)]">
        <div>
          <h2 id="squad" className="display mb-4 flex items-center gap-3 text-3xl font-semibold">The squad {science && <InfoChip metricKey="readiness-status" />}</h2>
          <Constellation players={players} />
          <p className="mt-3 flex flex-wrap gap-x-5 gap-y-1 text-xs text-muted">
            <span><span className="text-flag">◆</span> Flag: talk to them</span>
            <span><span className="text-caution">▲</span> Caution: keep an eye on</span>
            <span><span className="text-ready">●</span> Ready: nothing clearly below usual</span>
            <span><span className="text-nodata">○</span> No status today</span>
            <span>✕ Unavailable</span>
            <span>Thicker ring: more training lately</span>
            <span>MOD: limited availability</span>
          </p>
        </div>
        <AlsoToday brief={brief} />
      </section>

      <section aria-labelledby="next" className="glass rounded-3xl p-6 md:p-8">
        <h2 id="next" className="display text-3xl font-semibold">{nextMatch(overview.data.asOf, kpis.daysToNextMatch)}</h2>
        <p className="mt-1 mb-5 text-muted">
          {next && <>Tomorrow: {plainSession(next.label).toLowerCase()}{next.effort && ` (${next.effort})`}. </>}
          Squad training compared with the past month: {kpis.squadTrainingPlain.toLowerCase()}.
        </p>
        <Microcycle days={microcycle} />
      </section>
    </div>
  );
}
