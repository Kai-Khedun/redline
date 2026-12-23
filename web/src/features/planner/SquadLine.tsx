import { useLayoutEffect, useRef, useState } from "react";
import type { AthleteProjection, PlannerSetup } from "../../api/types";
import { HIGHEST, LOWEST, along, swarm } from "./swarm";

const DOT = { phone: 25, screen: 36 };
const HEIGHT = 300;
const GAP = 4;
const PHONE_WIDTH = 560;
/** Names next to the dots help while there are only a few. */
const NAMED_DOTS = 5;
/** Room a first name needs beside its dot, in pixels. With less than this on the right, the name goes on the left. */
const NAME_ROOM = 90;

export const firstName = (name: string) => name.split(" ")[0] ?? name;

function useWidth() {
  const ref = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);
  useLayoutEffect(() => {
    const box = ref.current;
    if (!box) return;
    setWidth(box.clientWidth);
    const watch = new ResizeObserver(() => setWidth(box.clientWidth));
    watch.observe(box);
    return () => watch.disconnect();
  }, []);
  return { ref, width };
}

interface Props {
  athletes: AthleteProjection[];
  bands: PlannerSetup["bands"];
  /** A player's recent training ÷ what they're used to, on the day being shown. */
  ratioOf: (a: AthleteProjection) => number | null;
  selected: number | null;
  onSelect: (athleteId: number) => void;
}

/**
 * The squad on one line, one dot per player: left does less than they're used to, right does more. When the plan or the
 * day changes, every dot travels to its new place.
 */
export function SquadLine({ athletes, bands, ratioOf, selected, onSelect }: Props) {
  const { ref, width } = useWidth();
  const size = width < PHONE_WIDTH ? DOT.phone : DOT.screen;
  const dots = athletes.flatMap((a) => {
    const ratio = ratioOf(a);
    return ratio === null ? [] : [{ id: a.athleteId, ratio, athlete: a }];
  });
  const placed = swarm(dots, width, size + GAP);
  const places = new Map(placed.map((p) => [p.id, p]));
  // On a narrow phone a tall pile of dots closes up a little instead of growing out of the picture.
  const tallest = Math.max(0, ...placed.map((p) => Math.abs(p.row)));
  const rowHeight = Math.min(size + GAP, (HEIGHT / 2 - size) / Math.max(1, tallest));
  const over = dots.filter((d) => d.ratio > bands.typicalHigh).length;
  // The usual range, drawn with the same scale as the dots.
  const inside = Math.max(0, width - size - GAP);
  const at = (ratio: number) => (size + GAP) / 2 + along(ratio) * inside;

  return (
    <div>
      <div ref={ref} className="relative" style={{ height: HEIGHT }}>
        <div aria-hidden="true" className="absolute inset-y-0 rounded-2xl bg-surface" style={{ left: at(bands.typicalLow), width: at(bands.typicalHigh) - at(bands.typicalLow) }} />
        <div aria-hidden="true" className="absolute inset-x-0 top-1/2 h-px bg-line" />
        {width > 0 && (
          <ul aria-label="The squad, from less to more than they're used to">
            {[...dots].sort((a, b) => a.ratio - b.ratio).map(({ id, ratio, athlete }) => {
              const place = places.get(id)!;
              const more = ratio > bands.typicalHigh, less = ratio < bands.typicalLow, chosen = id === selected;
              const nameOnLeft = place.x + size / 2 + NAME_ROOM > width;
              const where = more ? "more than they're used to" : less ? "less than they're used to" : "about what they're used to";
              return (
                <li key={id} className="absolute top-1/2 left-0 transition-transform duration-700 ease-[cubic-bezier(0.3,0.9,0.2,1)] hover:z-10"
                  style={{ transform: `translate(${place.x - size / 2}px, ${place.row * rowHeight - size / 2}px)`, zIndex: chosen ? 10 : undefined }}>
                  <button type="button" aria-pressed={chosen} onClick={() => onSelect(id)} data-dot={chosen ? id : undefined}
                    className={`display group relative flex items-center justify-center rounded-full border-[1.5px] leading-none font-bold transition-[background-color,border-color,box-shadow,color] duration-500 ${more ? "border-caution bg-[color-mix(in_srgb,var(--color-caution)_85%,var(--color-surface))] text-bg shadow-[0_0_26px_color-mix(in_srgb,var(--color-caution)_55%,transparent)]" : less ? "border-dashed border-muted/70 bg-bg text-muted" : "border-muted/70 bg-raised text-text"} ${chosen ? "outline-2 outline-offset-3 outline-text" : ""}`}
                    style={{ width: size, height: size, fontSize: size * 0.52 }}>
                    {athlete.shirtNumber}
                    <span className={`pointer-events-none absolute ${nameOnLeft ? "right-full mr-1.5" : "left-full ml-1.5"} rounded bg-bg/80 px-1 font-sans text-xs font-medium whitespace-nowrap text-text transition-opacity group-hover:opacity-100 group-focus-visible:opacity-100 ${chosen || (more && over <= NAMED_DOTS) ? "opacity-100" : "opacity-0"}`}>{firstName(athlete.name)}</span>
                    <span className="sr-only">: {where}</span>
                  </button>
                </li>
              );
            })}
          </ul>
        )}
      </div>
      <div aria-hidden="true" className="relative mt-3 h-10 text-sm text-muted">
        <span className="absolute left-0 max-w-[30%]">← Less</span>
        <span className="absolute -translate-x-1/2 text-center text-text" style={{ left: at((bands.typicalLow + bands.typicalHigh) / 2) }}>What they're used to</span>
        <span className="absolute right-0 max-w-[30%] text-right">More →</span>
      </div>
      {(LOWEST > bands.typicalLow || HIGHEST < bands.typicalHigh) && <p className="text-xs text-muted">The usual range set in Setup is wider than this picture.</p>}
    </div>
  );
}
