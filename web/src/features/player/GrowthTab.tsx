import { line } from "d3-shape";
import { useGrowth } from "../../api/hooks";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
import { fmt, formatShortDate } from "../../ui/format";
import { Frame, GLOW, YGrid, dateScale, valueScale } from "./chart";

/** Youth growth tracker (under-18s only, brief §4.2). Never on squad or public leaderboards. */
export function GrowthTab({ athleteId }: { athleteId: number }) {
  const growth = useGrowth(athleteId, true);
  if (growth.isPending) return <Loading />;
  if (growth.isError) return <QueryError error={growth.error} />;
  const view = growth.data;
  if (view.availability === "NotConsented") return <EmptyState title="Not available for this athlete" />;
  if (view.measurements.length === 0) return <EmptyState title="No height measurements yet" />;

  const H = 200;
  const x = dateScale(view.measurements.map((m) => m.date));
  const heights = view.measurements.map((m) => m.heightCm);
  const y = valueScale(Math.min(...heights) - 1, Math.max(...heights) + 1, H);
  const path = line<(typeof view.measurements)[number]>().x((m) => x(m.date) ?? 0).y((m) => y(m.heightCm))(view.measurements) ?? "";
  return (
    <Panel title="Growth" action={<InfoChip metricKey="growth-velocity" />}>
      <Frame height={H} label="Standing height over time">
        <YGrid y={y} format={(v) => `${v}`} />
        <path d={path} fill="none" stroke="var(--color-text)" strokeWidth={2.4} style={GLOW} />
        {view.measurements.map((m) => (
          <g key={m.date}>
            <circle cx={x(m.date)} cy={y(m.heightCm)} r={4} fill="var(--color-tracking)"><title>{`${formatShortDate(m.date)}: ${m.heightCm} cm${m.source ? ` (${m.source})` : ""}`}</title></circle>
            <text x={x(m.date)} y={H - 6} textAnchor="middle" fontSize={10} fill="currentColor">{formatShortDate(m.date)}</text>
          </g>
        ))}
      </Frame>
      <p className="mt-2 text-sm">Growth velocity <span className="num">{fmt(view.velocityCmPerYear, 1)}</span> cm/yr {view.isRapid ? <span className="text-caution">(above {view.rapidThresholdCmPerYear} cm/yr)</span> : <span className="text-muted">(rapid growth note above {view.rapidThresholdCmPerYear} cm/yr)</span>}</p>
      <p className="text-xs text-muted">{view.note}</p>
    </Panel>
  );
}
