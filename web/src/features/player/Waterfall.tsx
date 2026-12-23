import type { ReadinessIndex } from "../../api/types";
import { InfoChip } from "../../ui/InfoDrawer";
import { fmt } from "../../ui/format";

/** Running totals for the waterfall: 100 → each penalty → index. Exported for tests (the bars must sum exactly). */
export function waterfallRows(index: ReadinessIndex) {
  let level = index.start;
  const rows = index.steps.map((step) => {
    const from = level;
    level = Math.round((level - step.penalty) * 10) / 10;
    return { step, from, to: level };
  });
  return { rows, end: level };
}

/** The steps in everyday words. */
const PLAIN_STEP: Record<string, string> = { wellness: "Morning answers", hrv: "Heart-rate variability", cmj: "Jumping", load: "Training" };

/**
 * The explainable Readiness Index (brief §1 "The Why", §5.8): 100 → each penalty → final index, with the evidence and the
 * formula behind every bar. It is a summary of today's signals, not a prediction. `colour` is the page header's index colour.
 */
export function Waterfall({ index, colour, plain = false }: { index: ReadinessIndex; colour: string; plain?: boolean }) {
  const { rows, end } = waterfallRows(index);
  const pct = (v: number) => `${Math.max(0, Math.min(100, v))}%`;
  return (
    <div>
      <ol className="space-y-2" aria-label="Readiness index breakdown" style={{ ["--label" as string]: plain ? "9rem" : "7rem" }}>
        <li className="grid grid-cols-[var(--label)_1fr_3.5rem] items-center gap-3 text-sm">
          <span className="text-muted">Start</span>
          <div className="relative h-3 rounded bg-bg"><div className="absolute inset-y-0 left-0 rounded bg-line" style={{ width: "100%" }} /></div>
          <span className="num text-right">{fmt(index.start)}</span>
        </li>
        {rows.map(({ step, from, to }, i) => (
          <li key={step.key} className="grid grid-cols-[var(--label)_1fr_3.5rem] items-start gap-x-3 gap-y-1 text-sm">
            <span className="flex items-center gap-1.5 pt-0.5 text-text">{plain ? (PLAIN_STEP[step.key.toLowerCase()] ?? step.label) : <>{step.label}<InfoChip metricKey={step.metricKey} /></>}</span>
            <div className="relative mt-1.5 h-3 rounded bg-bg">
              {step.penalty > 0 ? (
                <div className="grow-x absolute inset-y-0 rounded bg-flag/80" style={{ left: pct(to), width: pct(from - to), transformOrigin: "right", ["--i" as string]: i * 3 }} />
              ) : (
                <div className="absolute inset-y-0 w-0.5 bg-line" style={{ left: pct(from) }} />
              )}
            </div>
            <span className={`num pt-0.5 text-right ${step.penalty > 0 ? "text-flag" : "text-muted"}`}>{step.penalty > 0 ? `−${fmt(step.penalty, 1)}` : "0"}</span>
            {/* Under the bar, or across the whole width on a phone. */}
            {!plain && <p className="col-span-3 text-xs text-muted sm:col-span-1 sm:col-start-2">{step.evidence}{step.unit && step.penalty > 0 ? ` · ${step.weight} × ${fmt(step.deviationUsed, step.unit === "flags" ? 0 : 2)} ${step.unit}` : ""}</p>}
          </li>
        ))}
        <li className="grid grid-cols-[var(--label)_1fr_3.5rem] items-center gap-3 border-t border-line pt-2 text-sm">
          <span className="text-text">Index</span>
          <div className="relative h-3 rounded bg-bg"><div className="absolute inset-y-0 left-0 rounded" style={{ width: pct(end), background: colour }} /></div>
          <span className="num text-right" style={{ color: colour }}>{fmt(index.index, 1)}</span>
        </li>
      </ol>
      <p className="mt-3 text-xs text-muted">{index.label}. {plain ? "Each bar is what today's data takes off a perfect 100. Small dips inside the normal range still take off a few points." : "Bars add up exactly to the index."}</p>
    </div>
  );
}
