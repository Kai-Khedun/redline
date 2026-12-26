import { scaleLinear, scalePoint } from "d3-scale";
import type { ReactNode } from "react";
import { ScrollStrip } from "../../ui/Panel";
import { formatShortDate } from "../../ui/format";

export const W = 760;
/** The glow of a line that matters, and the ribbon of a usual range: the same light as "your line". */
export const GLOW = { filter: "drop-shadow(0 0 5px var(--color-tracking))" };
export const RIBBON = { fill: "var(--color-tracking)", fillOpacity: 0.13, stroke: "var(--color-tracking)", strokeOpacity: 0.4, strokeWidth: 1 };

export const PAD = { top: 12, right: 84, bottom: 24, left: 40 };

/**
 * A responsive SVG with a fixed coordinate system (viewBox), thin gridlines and a date axis. It never shrinks below the
 * size its labels can be read at: on a phone it scrolls sideways instead, and starts at the newest day.
 */
export function Frame({ height, label, children }: { height: number; label: string; children: ReactNode }) {
  return (
    <ScrollStrip label={`Chart: ${label}`} fromEnd>
      <svg role="img" aria-label={label} viewBox={`0 0 ${W} ${height}`} className="h-auto w-full min-w-[680px] text-muted">
        {children}
      </svg>
    </ScrollStrip>
  );
}

export function dateScale(dates: string[]) {
  return scalePoint<string>().domain(dates).range([PAD.left, W - PAD.right]).padding(0.5);
}

export function valueScale(min: number, max: number, height: number) {
  return scaleLinear().domain([min, max]).nice().range([height - PAD.bottom, PAD.top]);
}

export function YGrid({ y, ticks = 4, format = (v: number) => String(v) }: { y: ReturnType<typeof scaleLinear<number, number>>; ticks?: number; format?: (v: number) => string }) {
  return (
    <g>
      {y.ticks(ticks).map((t) => (
        <g key={t}>
          <line x1={PAD.left} x2={W - PAD.right} y1={y(t)} y2={y(t)} stroke="white" strokeOpacity={0.08} strokeWidth={1} />
          <text x={PAD.left - 6} y={y(t)} dy="0.32em" textAnchor="end" fontSize={10} fill="currentColor" className="num">{format(t)}</text>
        </g>
      ))}
    </g>
  );
}

export function DateAxis({ x, height, every = 7 }: { x: ReturnType<typeof scalePoint<string>>; height: number; every?: number }) {
  const domain = x.domain();
  return (
    <g>
      {domain.filter((_, i) => (domain.length - 1 - i) % every === 0).map((d) => (
        <text key={d} x={x(d)} y={height - 6} textAnchor="middle" fontSize={10} fill="currentColor">{formatShortDate(d)}</text>
      ))}
    </g>
  );
}

/** A label at the end of a line instead of a legend (brief §9). */
export function EndLabel({ x, y, color, children }: { x: number; y: number; color: string; children: ReactNode }) {
  return <text x={x + 6} y={y} dy="0.32em" fontSize={11} fill={color}>{children}</text>;
}
