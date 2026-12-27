import { Bar } from "./Bar";
import { fmt } from "./format";

export interface ZoneRow { label: string; range: string; metres: number; colour: string }

const metres = (m: number) => (m >= 1000 ? `${fmt(m / 1000, 2)} km` : `${fmt(m)} m`);

/** Distance in each speed zone, fastest on top. The zone someone is in right now is lit. */
export function ZoneBars({ rows, lit = null }: { rows: ZoneRow[]; lit?: number | null }) {
  const most = Math.max(1, ...rows.map((r) => r.metres));
  return (
    <dl className="space-y-1">
      {rows.map((r, i) => ({ ...r, i })).reverse().map((r) => (
        <div key={r.label} data-lit={r.i === lit || undefined}
          className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-1.5 rounded-xl border border-transparent px-3 py-2 transition-colors duration-200 data-lit:border-white/12 data-lit:bg-white/8 sm:grid-cols-[11.5rem_minmax(0,1fr)_5.5rem]">
          <dt className="flex items-baseline gap-2 text-sm">
            <span aria-hidden="true" className="size-2 shrink-0 self-center rounded-full" style={{ background: r.colour }} />
            <span className="whitespace-nowrap">{r.label}</span><span className="text-xs whitespace-nowrap text-muted">{r.range} km/h</span>
          </dt>
          <dd className="display text-right text-xl leading-none tabular-nums sm:order-3">{metres(r.metres)}</dd>
          <dd className="col-span-2 sm:order-2 sm:col-span-1"><Bar share={r.metres / most} colour={r.colour} /></dd>
        </div>
      ))}
    </dl>
  );
}
