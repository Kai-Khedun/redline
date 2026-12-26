import { area, line } from "d3-shape";
import { useCmj } from "../../api/hooks";
import { useView } from "../../state/view";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
import { fmt, formatShortDate, signed } from "../../ui/format";
import { DateAxis, Frame, PAD, YGrid, dateScale, valueScale } from "./chart";

/** CMJ trend vs the rolling baseline. Changes inside the typical error render faded as "within noise" (brief §5.6). */
export function NeuromuscularTab({ athleteId }: { athleteId: number }) {
  const cmj = useCmj(athleteId);
  const science = useView((s) => s.science);
  if (cmj.isPending) return <Loading />;
  if (cmj.isError) return <QueryError error={cmj.error} />;
  const view = cmj.data;
  if (view.availability === "NotConsented" || view.availability === "NotAvailable") return <EmptyState title="Not available for this athlete" />;
  if (view.tests.length === 0) return <EmptyState title="No jump tests yet" />;

  const H = 220;
  const tests = view.tests.slice(-16);
  const x = dateScale(tests.map((t) => t.date));
  const values = tests.flatMap((t) => [t.heightCm, (t.baselineCm ?? t.heightCm) - (t.typicalErrorCm ?? 0), (t.baselineCm ?? t.heightCm) + (t.typicalErrorCm ?? 0)]);
  const y = valueScale(Math.min(...values) - 1, Math.max(...values) + 1, H);
  const withBase = tests.filter((t) => t.baselineCm !== null);
  const noise = area<(typeof tests)[number]>().x((t) => x(t.date) ?? 0).y0((t) => y((t.baselineCm ?? 0) - (t.typicalErrorCm ?? 0))).y1((t) => y((t.baselineCm ?? 0) + (t.typicalErrorCm ?? 0)))(withBase) ?? "";
  const base = line<(typeof tests)[number]>().x((t) => x(t.date) ?? 0).y((t) => y(t.baselineCm ?? 0))(withBase) ?? "";
  const latest = tests[tests.length - 1]!;

  return (
    <div className="space-y-5">
      <Panel title={science ? "Countermovement jump" : "Jump height"} action={<InfoChip metricKey="cmj-change" />}>
        {view.availability === "BuildingBaseline" && (
          <p className="mb-3 rounded-xl border border-white/13 px-4 py-3 text-sm text-muted">Building baseline ({view.baselineTests}/{view.testsNeeded} tests). Changes are shown once there are {view.testsNeeded} earlier tests to compare with.</p>
        )}
        <Frame height={H} label="CMJ jump height per test against the rolling baseline and its noise band">
          <path d={noise} fill="var(--color-text)" opacity={0.09} />
          <YGrid y={y} format={(v) => `${v}`} />
          <path d={base} fill="none" stroke="var(--color-muted)" strokeWidth={1.5} strokeDasharray="4 3" />
          {tests.map((t) => (
            <circle key={t.date} cx={x(t.date)} cy={y(t.heightCm)} r={4.5} fill={t.isWithinNoise || t.baselineCm === null ? "var(--color-text)" : (t.changePct ?? 0) < 0 ? "var(--color-caution)" : "var(--color-tracking)"} opacity={t.isWithinNoise ? 0.6 : 1}>
              <title>{`${formatShortDate(t.date)}: ${fmt(t.heightCm, 1)} cm${t.changePct !== null ? ` (${signed(t.changePct)}% vs baseline, ${t.wording})` : ""}`}</title>
            </circle>
          ))}
          <DateAxis x={x} height={H} every={2} />
          <text x={PAD.left} y={8} fontSize={10} fill="currentColor">{science ? "jump height (cm) · dashed = mean of previous 6 tests · shaded = within typical error" : "centimetres · dashed: average of recent tests · shaded: normal test-to-test wobble"}</text>
        </Frame>
        <p className="mt-2 text-sm">
          Latest {formatShortDate(latest.date)}: <span className="num">{fmt(latest.heightCm, 1)}</span> cm
          {!science && latest.changePct !== null && <>, <span className="num">{signed(latest.changePct)}%</span> against recent tests{latest.isWithinNoise ? ", which is within the normal test-to-test wobble" : ""}</>}
          {science && latest.changePct !== null && <> (<span className="num">{signed(latest.changePct)}%</span>, {latest.wording}; TE <span className="num">{fmt(latest.typicalErrorCm, 2)}</span> cm, SWC <span className="num">{fmt(latest.swcCm, 2)}</span> cm)</>}
          {science && latest.rsiMod !== null && <> · RSImod <span className="num">{fmt(latest.rsiMod, 2)}</span> m/s</>}
        </p>
      </Panel>
    </div>
  );
}
