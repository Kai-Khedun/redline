import type { MicrocycleDay } from "../../api/types";
import { fmt, formatShortDate, mdLabel } from "../../ui/format";

/** The week around today as match-day tiles: actual squad load for days done, planned load for days ahead. */
export function Microcycle({ days }: { days: MicrocycleDay[] }) {
  const max = Math.max(...days.map((d) => d.loadAu ?? 0), 1);
  return (
    <ol className="grid grid-cols-7 gap-2" aria-label="This week's microcycle">
      {days.map((d) => (
        <li key={d.date} className={`rounded-lg border p-2 ${d.isToday ? "border-volt" : "border-line"} ${d.kind === "planned" ? "border-dashed bg-transparent" : "bg-surface"}`}>
          <p className="display text-lg leading-none">{mdLabel(d.code)}</p>
          <p className="mt-0.5 truncate text-[11px] text-muted" title={d.label}>{d.label}</p>
          <div className="mt-2 h-10 w-full rounded bg-bg" aria-hidden="true">
            <div className={`mt-auto h-full origin-bottom rounded ${d.kind === "planned" ? "bg-line" : "bg-tracking/60"}`} style={{ transform: `scaleY(${(d.loadAu ?? 0) / max})` }} />
          </div>
          <p className="mt-1 text-[11px] text-muted">
            <span className="num text-text">{fmt(d.loadAu)}</span> AU {d.kind === "planned" ? "planned (template)" : "actual (mean per player)"}
          </p>
          <p className="num text-[10px] text-nodata">{formatShortDate(d.date)}{d.isToday ? " · today" : ""}</p>
        </li>
      ))}
    </ol>
  );
}
