import { area, line } from "d3-shape";
import { useHrv, useWellness } from "../../api/hooks";
import type { HrvView, WellnessView } from "../../api/types";
import { useView } from "../../state/view";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError, ScrollStrip } from "../../ui/Panel";
import { fmt, formatShortDate } from "../../ui/format";
import { DateAxis, EndLabel, Frame, PAD, YGrid, dateScale, valueScale } from "./chart";

const ITEMS = ["Fatigue", "Sleep", "Soreness", "Stress", "Mood"];

/** z → cell colour. Worse than usual = flag hue, better = tracking hue, within ±1 SD = near-neutral. */
export function zColour(z: number | null | undefined): string {
  if (z === null || z === undefined) return "transparent";
  const strength = Math.min(1, Math.abs(z) / 3);
  const hue = z < 0 ? "var(--color-flag)" : "var(--color-tracking)";
  const pct = Math.abs(z) <= 1 ? 12 : Math.round(25 + strength * 60);
  return `color-mix(in srgb, ${hue} ${pct}%, var(--color-surface))`;
}

function Heatmap({ view }: { view: WellnessView }) {
  const science = useView((s) => s.science);
  return (
    <>
      <ScrollStrip label="Wellness answers by day" fromEnd>
        <table className="border-separate border-spacing-[2px] text-[10px]" aria-label="Wellness z-scores per item per day">
          <tbody>
            {ITEMS.map((item) => (
              <tr key={item}>
                <th scope="row" className="pr-2 text-left text-xs font-normal text-muted">{item}</th>
                {view.days.map((d) => {
                  const cell = d.items.find((i) => i.item === item);
                  const label = cell?.raw != null
                    ? `${item} ${formatShortDate(d.date)}: answered ${cell.raw}/5${cell.z != null ? `, z ${fmt(cell.z, 1)}` : " (building baseline)"}`
                    : `${item} ${formatShortDate(d.date)}: no check-in`;
                  return (
                    <td key={d.date} title={label} aria-label={label} className="h-5 w-3.5 rounded-sm text-center text-text/70" style={{ background: cell?.raw != null ? zColour(cell.z) : "transparent", outline: cell?.raw == null ? "1px dashed var(--color-line)" : undefined }}>
                      {cell?.raw ?? ""}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </ScrollStrip>
      <p className="mt-2 text-xs text-muted">Numbers are the answers (1–5, higher is better). {science ? "Colour is the z-score vs this athlete's previous 28 days (red = worse than usual, blue = better)." : "Red: worse than usual. Blue: better."}</p>
    </>
  );
}

function Today({ view }: { view: WellnessView }) {
  const science = useView((s) => s.science);
  const today = view.days[view.days.length - 1];
  if (!today) return null;
  return (
    <table className="w-full text-sm">
      <thead className="text-left text-xs text-muted"><tr><th className="py-1 font-normal">Today</th><th className="font-normal">Answer</th>{science && <th className="font-normal">z vs usual</th>}</tr></thead>
      <tbody>
        {today.items.map((i) => (
          <tr key={i.item} className="border-t border-line">
            <td className="py-1.5">{i.item}</td>
            <td className="num">{i.raw ?? "—"}<span className="text-muted">/5</span></td>
            {science && <td className="num" style={{ color: i.z !== null && i.z < -1 ? "var(--color-caution)" : undefined }}>{fmt(i.z, 1)}</td>}
          </tr>
        ))}
        {science && <tr className="border-t border-line"><td className="py-1.5 text-muted">Wellness z (mean)</td><td /><td className="num">{fmt(today.wellnessZ, 2)}</td></tr>}
      </tbody>
    </table>
  );
}

function HrvChart({ view }: { view: HrvView }) {
  const science = useView((s) => s.science);
  const H = 220;
  const days = view.days;
  const values = days.flatMap((d) => [d.lnRmssd, d.bandLower, d.bandUpper, d.rolling7]).filter((v): v is number => v !== null);
  const x = dateScale(days.map((d) => d.date));
  const y = valueScale(Math.min(...values) - 0.05, Math.max(...values) + 0.05, H);
  const band = area<(typeof days)[number]>().defined((d) => d.bandLower !== null).x((d) => x(d.date) ?? 0).y0((d) => y(d.bandLower ?? 0)).y1((d) => y(d.bandUpper ?? 0))(days) ?? "";
  const trend = line<(typeof days)[number]>().defined((d) => d.rolling7 !== null).x((d) => x(d.date) ?? 0).y((d) => y(d.rolling7 ?? 0))(days) ?? "";
  const last = [...days].reverse().find((d) => d.rolling7 !== null);
  return (
    <Frame height={H} label="HRV: daily lnRMSSD, 7-day average and the athlete's normal band">
      <path d={band} fill="var(--color-text)" opacity={0.08} />
      <YGrid y={y} format={(v) => (science ? v.toFixed(2) : "")} />
      {days.filter((d) => d.lnRmssd !== null).map((d) => (
        <circle key={d.date} cx={x(d.date)} cy={y(d.lnRmssd!)} r={2.5} fill="var(--color-muted)" opacity={0.7}>
          <title>{`${formatShortDate(d.date)}: lnRMSSD ${fmt(d.lnRmssd, 2)}${d.restingHr ? `, resting HR ${d.restingHr}` : ""}`}</title>
        </circle>
      ))}
      <path d={trend} fill="none" stroke="var(--color-tracking)" strokeWidth={2.2} strokeLinecap="round" />
      {last?.rolling7 != null && <EndLabel x={x(last.date) ?? 0} y={y(last.rolling7)} color="var(--color-tracking)">{science ? `7-day ${fmt(last.rolling7, 2)}` : "7 days"}</EndLabel>}
      <DateAxis x={x} height={H} />
      <text x={PAD.left} y={8} fontSize={10} fill="currentColor">{science ? "lnRMSSD · shaded = normal band (60-day mean ± 0.5 SD, i.e. SWC = 0.5 × CV)" : "dots: single mornings · line: seven-day average · shaded: normal range"}</text>
    </Frame>
  );
}

const POSITION_TEXT: Record<string, string> = {
  Below: "7-day average below the normal range",
  Within: "7-day average within the normal range",
  Above: "7-day average above the normal range: check context (higher isn't automatically better)",
};

export function WellnessTab({ athleteId }: { athleteId: number }) {
  const science = useView((s) => s.science);
  const wellness = useWellness(athleteId, true);
  const hrv = useHrv(athleteId, true);
  return (
    <div className="space-y-5">
      <Panel title={science ? "Wellness vs usual" : "Morning answers"} action={<InfoChip metricKey="wellness-z" />}>
        {wellness.isPending ? <Loading /> : wellness.isError ? <QueryError error={wellness.error} /> :
          wellness.data.availability === "NotConsented" ? <EmptyState title="Not available for this athlete" /> :
          <div className="grid grid-cols-1 gap-5 xl:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
            <div>
              {wellness.data.availability === "BuildingBaseline" && (
                <p className="mb-3 rounded-md border border-line px-3 py-2 text-sm text-muted">Building baseline ({wellness.data.baselineEntries}/{wellness.data.entriesNeeded} check-ins). z-scores appear once there are {wellness.data.entriesNeeded} in the last 28 days.</p>
              )}
              <Heatmap view={wellness.data} />
            </div>
            <Today view={wellness.data} />
          </div>}
      </Panel>
      <Panel title={science ? "HRV trend" : "Heart-rate variability"} action={<InfoChip metricKey="hrv-trend" />}>
        {hrv.isPending ? <Loading /> : hrv.isError ? <QueryError error={hrv.error} /> :
          hrv.data.availability === "NotConsented" ? <EmptyState title="Not available for this athlete" /> :
          hrv.data.availability === "BuildingBaseline" ? <EmptyState title="Building the HRV baseline">The normal band needs 28 readings in 60 days. Never flagged on a single day.</EmptyState> :
          <>
            <HrvChart view={hrv.data} />
            <p className="mt-2 text-sm text-text">{POSITION_TEXT[hrv.data.days[hrv.data.days.length - 1]?.position ?? ""] ?? "No trend today (needs 3 readings in 7 days)."}{hrv.data.isProvisional ? " Baseline provisional (< 60 days)." : ""}</p>
            <p className="text-xs text-muted">Resting HR: 7-day mean <span className="num text-text">{fmt(hrv.data.restingHr7, 0)}</span> vs 60-day <span className="num text-text">{fmt(hrv.data.restingHr60, 0)}</span> bpm. Read the two together; neither tells you how someone feels.</p>
          </>}
      </Panel>
    </div>
  );
}
