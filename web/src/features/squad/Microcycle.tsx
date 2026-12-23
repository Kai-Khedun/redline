import type { MicrocycleDay } from "../../api/types";
import { useView } from "../../state/view";
import { fmt, formatShortDate, mdLabel } from "../../ui/format";

const weekday = new Intl.DateTimeFormat("en-ZA", { weekday: "short", timeZone: "UTC" });

/** "MD-2 Tactical" → "Tactical": the code means nothing to most players. */
export const plainSession = (label: string) => label.replace(/^MD[+\-−]?\d*\s+/, "");

/** The week around today: how much the squad did each day, and how hard the days ahead are planned to be. */
export function Microcycle({ days }: { days: MicrocycleDay[] }) {
  const science = useView((s) => s.science);
  const max = Math.max(...days.map((d) => d.loadAu ?? 0), 1);
  return (
    <ol className="grid grid-cols-7 gap-1.5 sm:gap-3" aria-label="This week">
      {days.map((d, i) => {
        const planned = d.kind === "planned";
        const match = d.code === "MD";
        return (
          <li key={d.date} className="min-w-0">
            <div className="flex h-32 items-end" aria-hidden="true">
              <div className={`grow-y w-full rounded-t-md ${planned ? "border border-b-0 border-dashed border-muted/60" : match ? "bg-text" : "bg-text/35"}`} style={{ height: `${Math.max(4, ((d.loadAu ?? 0) / max) * 100)}%`, ["--i" as string]: i }} />
            </div>
            <div className={`border-t-2 pt-2 ${d.isToday ? "border-volt" : "border-line"}`}>
              <p className="display text-xl leading-none font-semibold">{d.isToday ? "Today" : weekday.format(new Date(`${d.date}T00:00:00Z`))}</p>
              <p className="mt-1 truncate text-xs sm:text-sm" title={d.label}>{science ? d.label : plainSession(d.label)}</p>
              {science
                ? <p className="mt-0.5 text-xs text-muted"><span className="num">{fmt(d.loadAu)}</span> AU {planned ? "planned (template)" : "actual (mean per player)"}<span className="num block">{mdLabel(d.code)} · {formatShortDate(d.date)}</span></p>
                : planned && d.effort && <p className="mt-0.5 hidden text-xs text-muted sm:block">{match ? "" : "planned "}{d.effort}</p>}
            </div>
          </li>
        );
      })}
    </ol>
  );
}
