import { line } from "d3-shape";
import type { AthleteProjection, PlannerSetup } from "../../api/types";
import { DateAxis, EndLabel, Frame, GLOW, PAD, RIBBON, W, dateScale, valueScale, YGrid } from "../player/chart";

/** Load and acute vs chronic (EWMA) for the last 21 days and the 7 planned ones; planned days dashed and outlined. */
export function ProjectionChart({ athlete, setup }: { athlete: AthleteProjection; setup: PlannerSetup }) {
  const days = athlete.days;
  const x = dateScale(days.map((d) => d.date));
  const todayIndex = days.findIndex((d) => d.isPlanned) - 1;
  const todayX = todayIndex >= 0 ? (x(days[todayIndex]?.date ?? "") ?? 0) + x.step() / 2 : null;
  const bar = Math.max(2, x.step() * 0.6);

  const H1 = 190;
  const maxLoad = Math.max(100, ...days.map((d) => Math.max(d.loadAu, d.acuteEwmaAu ?? 0, d.chronicEwmaAu ?? 0)));
  const y1 = valueScale(0, maxLoad, H1);
  const ewma = (key: "acuteEwmaAu" | "chronicEwmaAu", planned: boolean) =>
    line<(typeof days)[number]>()
      .defined((d, i) => d[key] !== null && (planned ? i >= todayIndex : i <= todayIndex))
      .x((d) => x(d.date) ?? 0).y((d) => y1(d[key] ?? 0))(days) ?? "";

  const H2 = 140;
  const ratios = days.map((d) => d.acwrEwma).filter((v): v is number => v !== null);
  const y2 = valueScale(0, Math.max(2, ...ratios), H2);
  const ratio = (planned: boolean) =>
    line<(typeof days)[number]>()
      .defined((d, i) => d.acwrEwma !== null && (planned ? i >= todayIndex : i <= todayIndex))
      .x((d) => x(d.date) ?? 0).y((d) => y2(d.acwrEwma ?? 0))(days) ?? "";
  const { typicalLow: low, typicalHigh: high, reviewThreshold: review } = setup.bands;
  const last = days.at(-1);

  return (
    <div className="space-y-2">
      <Frame height={H1} label={`${athlete.name}: daily load and acute vs chronic load (EWMA), last 21 days and the planned week`}>
        <YGrid y={y1} ticks={4} />
        {todayX !== null && <line x1={todayX} x2={todayX} y1={PAD.top} y2={H1 - PAD.bottom} stroke="var(--color-muted)" strokeDasharray="2 3" />}
        {todayX !== null && <text x={todayX + 4} y={PAD.top + 8} fontSize={10} fill="currentColor">plan →</text>}
        {days.map((d) => (
          <rect key={d.date} x={(x(d.date) ?? 0) - bar / 2} width={bar} y={y1(d.loadAu)} height={Math.max(0, y1(0) - y1(d.loadAu))}
            fill={d.isPlanned ? "none" : "white"} fillOpacity={0.24} stroke={d.isPlanned ? "white" : "none"} strokeOpacity={0.5} />
        ))}
        <path d={ewma("chronicEwmaAu", false)} fill="none" stroke="var(--color-tracking)" strokeDasharray="2 5" strokeWidth={2} strokeLinecap="round" />
        <path d={ewma("chronicEwmaAu", true)} fill="none" stroke="var(--color-tracking)" strokeDasharray="2 5" strokeWidth={2} strokeLinecap="round" opacity={0.6} />
        <path d={ewma("acuteEwmaAu", false)} fill="none" stroke="var(--color-text)" strokeWidth={2.4} style={GLOW} />
        <path d={ewma("acuteEwmaAu", true)} fill="none" stroke="var(--color-text)" strokeWidth={2.4} strokeDasharray="7 5" />
        {last?.acuteEwmaAu != null && <EndLabel x={W - PAD.right + 6} y={y1(last.acuteEwmaAu)} color="var(--color-text)">Acute</EndLabel>}
        {last?.chronicEwmaAu != null && <EndLabel x={W - PAD.right + 6} y={y1(last.chronicEwmaAu) + 12} color="var(--color-tracking)">Chronic</EndLabel>}
        <DateAxis x={x} height={H1} />
      </Frame>
      <Frame height={H2} label={`${athlete.name}: acute vs chronic ratio (EWMA), with the typical range and review marker from the squad's thresholds`}>
        <rect x={PAD.left} width={W - PAD.left - PAD.right} y={y2(high)} height={y2(low) - y2(high)} {...RIBBON} />
        <text x={W - PAD.right + 6} y={(y2(high) + y2(low)) / 2} dy="0.32em" fontSize={10} fill="currentColor">typical {low}–{high}</text>
        <line x1={PAD.left} x2={W - PAD.right} y1={y2(review)} y2={y2(review)} stroke="var(--color-caution)" strokeDasharray="6 4" strokeWidth={1.5} />
        <text x={W - PAD.right + 6} y={y2(review)} dy="0.32em" fontSize={10} fill="var(--color-caution)">{review} review</text>
        <YGrid y={y2} ticks={4} format={(v) => v.toFixed(1)} />
        {todayX !== null && <line x1={todayX} x2={todayX} y1={PAD.top} y2={H2 - PAD.bottom} stroke="var(--color-muted)" strokeDasharray="2 3" />}
        <path d={ratio(false)} fill="none" stroke="var(--color-text)" strokeWidth={2.4} style={GLOW} />
        <path d={ratio(true)} fill="none" stroke="var(--color-text)" strokeWidth={2.4} strokeDasharray="4 3" />
        <DateAxis x={x} height={H2} />
      </Frame>
      <p className="text-xs text-muted">Bars: daily load (outlined = planned). White: acute load (7-day EWMA). Blue dots: chronic load (28-day EWMA). After today both are projected, with the same maths as the Load tab.</p>
    </div>
  );
}
