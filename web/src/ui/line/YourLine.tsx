import { useEffect, useMemo, useRef, useState } from "react";
import type { UsualLine } from "../../api/types";
import { fmt, formatShortDate } from "../format";
import { AREAS } from "./areas";
import { lineOn } from "../../graphics/graphics";
import { ROOM, type Plot } from "./light";
import { between, paths, shapeOf, type Plan, type Shape } from "./shape";

/** The line arrives from the left once; after that it flows from one area or player into the next. */
const ARRIVE_MS = 1300;
const FLOW_MS = 750;
/** `shown` runs a little past the end, so the soft front edge leaves the picture. */
const ALL_SHOWN = 1.07;
/** The slow drift rests this long between two drawings; the arrival and the flow use every frame the screen has. */
const DRIFT_REST_MS = 13;

const FLAG = [1, 0.3, 0.31] as const; // --color-flag
const CAUTION = [1, 0.69, 0.13] as const; // --color-caution

const ease = (t: number) => (t < 0.5 ? 4 * t ** 3 : 1 - (-2 * t + 2) ** 3 / 2);
const arrive = (t: number) => 1 - (1 - t) ** 3;

/** Room on the right of the line, for today's glow and its label. */
export const roomRight = (width: number) => (width < 560 ? 44 : 92);

/** Room around the line: on the right, and below for the dates. */
function plotIn(width: number, height: number): Plot {
  const right = roomRight(width);
  return { left: 0, top: 14, width: Math.max(1, width - right), height: Math.max(1, height - 14 - 34) };
}

/** With more days than this, a dot for each would hide the line. */
const MOST_DOTS = 40;

/** In words, for people who don't see it: what it is, what it says, and how often it left the range. */
export function describe(line: UsualLine): string {
  const area = AREAS[line.key]!;
  if (area.badSide === null) return line.text;
  const known = line.points.filter((p) => p.side !== null);
  const out = known.filter((p) => p.side === area.badSide).length;
  const side = area.badSide === "Below" ? "below" : "above";
  return `${line.text}. ${out} of the ${known.length} ${area.each}s shown ${out === 1 ? "was" : "were"} ${side} the usual range.`;
}

/**
 * "Your line": the ribbon is the player's own usual range, the bright line is what was measured, and the glowing end is
 * the newest measurement. Without WebGL, on paper, and until the graphics chip is ready, the same shape is drawn plainly.
 * With a `plan` the line runs on past today, dashed, and the light sits on the day being looked at. A `mark` names one day. `calm` keeps the end from beating, whatever it says.
 */
export function YourLine({ line, plan, mark, label, calm = false, className = "h-72" }: {
  line: UsualLine; plan?: Plan; mark?: { date: string; label: string }; label?: string; calm?: boolean; className?: string;
}) {
  const area = AREAS[line.key]!;
  const { today, at } = plan ?? {};
  const shape = useMemo(() => shapeOf(line.points, area.badSide, today && at ? { today, at } : undefined), [line.points, area.badSide, today, at]);
  const box = useRef<HTMLDivElement>(null);
  const glow = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState({ width: 0, height: 0 });
  const [lit, setLit] = useState(false);
  const [near, setNear] = useState<number | null>(null);
  /** What the drawing loop needs, kept outside React: it runs for every frame. */
  const wanted = useRef<{ shape: Shape | null; alarm: readonly [number, number, number]; alert: boolean }>({ shape: null, alarm: FLAG, alert: false });

  const wake = useRef(() => {});

  // A planned line beats only on a day that needs a look.
  const alert = !calm && (plan ? shape?.end.out === 1 : line.level === "Red" || line.level === "Amber" || line.level === "Load");
  useEffect(() => {
    wanted.current = { shape, alarm: line.level === "Red" ? FLAG : CAUTION, alert };
    wake.current();
  }, [shape, line.level, alert]);

  useEffect(() => {
    const holder = box.current;
    const under = glow.current;
    if (!holder || !under) return;
    const surface = document.createElement("canvas");
    surface.className = "h-full w-full";
    under.replaceChildren(surface);
    const light = lineOn(surface);
    const still = window.matchMedia("(prefers-reduced-motion: reduce)");
    let plot = plotIn(1, 1);
    let canvas = { width: 1, height: 1 };
    let dense = 1;
    let request = 0;
    let rest = 0;
    let visible = true;
    let from: Shape | null = null;
    let to: Shape | null = null;
    let now: Shape | null = null;
    let changed = 0;
    let began = 0;

    const draw = (at: number) => {
      request = 0;
      const { shape: target, alarm, alert: beats } = wanted.current;
      if (!light || !visible) return;
      if (light.ready === null) {
        setLit(false); // the plain line comes back, with the right shape
        return;
      }
      if (!light.ready || !target) {
        request = requestAnimationFrame(draw);
        return;
      }
      if (target !== to) {
        from = now;
        to = target;
        changed = at;
        if (!from) {
          began = at;
          setLit(true);
        }
      }
      const moving = !still.matches;
      const flow = from && moving ? Math.min(1, (at - changed) / FLOW_MS) : 1;
      const shown = moving ? ALL_SHOWN * arrive(Math.min(1, (at - began) / ARRIVE_MS)) : ALL_SHOWN;
      if (now !== to) {
        now = flow < 1 ? between(from!, to, ease(flow)) : to;
        light.load(now);
      }
      light.draw(canvas, plot, dense, { time: moving ? at / 1000 : 0, shown, alarm, alert: beats && moving });
      if (flow < 1 || shown < ALL_SHOWN) request = requestAnimationFrame(draw);
      else if (moving) rest = window.setTimeout(start, DRIFT_REST_MS);
      // Without motion nothing changes any more: it sleeps until there is another line or another size.
    };
    const start = () => {
      window.clearTimeout(rest);
      if (!request) request = requestAnimationFrame(draw);
    };
    wake.current = start;

    const measure = new ResizeObserver(() => {
      dense = Math.min(2, window.devicePixelRatio || 1);
      plot = plotIn(holder.clientWidth, holder.clientHeight);
      canvas = { width: holder.clientWidth + 2 * ROOM, height: holder.clientHeight + 2 * ROOM };
      setSize({ width: holder.clientWidth, height: holder.clientHeight });
      start();
    });
    const onScreen = new IntersectionObserver(([entry]) => {
      visible = entry?.isIntersecting ?? true;
      if (visible) start();
    });
    still.addEventListener("change", start);
    measure.observe(holder);
    onScreen.observe(holder);
    return () => {
      measure.disconnect();
      onScreen.disconnect();
      still.removeEventListener("change", start);
      wake.current = () => {};
      window.clearTimeout(rest);
      cancelAnimationFrame(request);
      light?.stop();
    };
  }, []);

  if (!shape) return null;
  const plot = plotIn(size.width, size.height);
  const plain = paths(shape, plot.width, plot.height);
  const alarm = line.level === "Red" ? "var(--color-flag)" : "var(--color-caution)";
  const spot = (dot: Shape["dots"][number]) => ({ cx: dot.x * plot.width, cy: (1 - dot.y) * plot.height });
  const newest = shape.dots[shape.dots.length - 1]!;
  /** The dot the light sits on. It needs no mark of its own. */
  const light = (plan && shape.dots.find((dot) => dot.point.date === plan.at)) || newest;
  const last = line.points[line.points.length - 1]!;
  const marked = mark && line.points.findIndex((p) => p.date === mark.date);
  const markAt = marked === undefined || marked < 0 ? null : (marked / (line.points.length - 1)) * plot.width;
  const read = near === null ? null : shape.dots[near] ?? null;

  const look = (clientX: number) => {
    const x = (clientX - box.current!.getBoundingClientRect().left - plot.left) / plot.width;
    let best = 0;
    shape.dots.forEach((dot, i) => { if (Math.abs(dot.x - x) < Math.abs(shape.dots[best]!.x - x)) best = i; });
    setNear(best);
  };

  return (
    <div ref={box} role="img" aria-label={label ?? describe(line)} className={`relative ${className}`}
      onPointerMove={(e) => look(e.clientX)} onPointerDown={(e) => look(e.clientX)} onPointerLeave={() => setNear(null)}>
      <div ref={glow} className={`pointer-events-none absolute max-w-none transition-opacity duration-300 print:hidden ${lit ? "" : "opacity-0"}`}
        style={{ inset: -ROOM, width: `calc(100% + ${2 * ROOM}px)`, height: `calc(100% + ${2 * ROOM}px)` }} />
      {size.width > 0 && (
        <svg width={size.width} height={size.height} className="absolute inset-0 overflow-visible">
          <g transform={`translate(${plot.left} ${plot.top})`}>
            <g className={lit ? "opacity-0 print:opacity-100" : ""} fill="none" strokeWidth={2.5} strokeLinecap="round" strokeLinejoin="round">
              <path d={plain.band} fill="var(--color-tracking)" fillOpacity={0.14} stroke="var(--color-tracking)" strokeOpacity={0.35} strokeWidth={1} />
              <path d={plain.inside} stroke="var(--color-text)" />
              <path d={plain.outside} stroke={alarm} />
              <circle {...spot(light)} r={6} fill={light.out ? alarm : "var(--color-tracking)"} stroke="none" />
            </g>
            {/* A dot for each measurement, so it's clear what was measured and what only joins it up. */}
            <g key={line.key} className="line-dots">
              {shape.dots.length <= MOST_DOTS && shape.dots.filter((dot) => dot !== light).map((dot) => (
                dot.planned
                  ? <circle key={dot.point.date} {...spot(dot)} r={4.5} fill="var(--color-bg)" stroke={dot.out ? alarm : "var(--color-text)"} strokeWidth={1.75} />
                  : <circle key={dot.point.date} {...spot(dot)} r={line.key === "jump" ? 3.5 : 2} fill={dot.out ? alarm : "var(--color-text)"} opacity={line.key === "jump" ? 0.95 : 0.55} />
              ))}
            </g>
            {markAt !== null && <line x1={markAt} x2={markAt} y1={0} y2={plot.height + 10} stroke="var(--color-text)" strokeOpacity={0.3} strokeDasharray="2 4" />}
            {read && <line x1={spot(read).cx} x2={spot(read).cx} y1={0} y2={plot.height} stroke="var(--color-text)" strokeOpacity={0.25} />}
            <g fill="var(--color-muted)" fontSize={12}>
              {(markAt === null || markAt > 90) && <text x={0} y={plot.height + 26}>{formatShortDate(line.points[0]!.date)}</text>}
              {mark && markAt !== null && <text x={markAt} y={plot.height + 26} textAnchor={markAt > 40 ? "middle" : "start"} fill="var(--color-text)">{mark.label}</text>}
              {!plan && <text x={spot(newest).cx} y={plot.height + 26} textAnchor="middle" fill="var(--color-text)">{last.value === null || line.key === "jump" ? formatShortDate(newest.point.date) : "Today"}</text>}
            </g>
          </g>
        </svg>
      )}
      {read && (
        <p className="glass pointer-events-none absolute top-0 z-10 -translate-x-1/2 rounded-lg px-3 py-1.5 text-xs whitespace-nowrap" aria-hidden="true"
          style={{ left: Math.min(Math.max(spot(read).cx, 80), size.width - 80) }}>
          <span className="text-muted">{formatShortDate(read.point.date)}</span> {area.read(read.point, fmt)}
        </p>
      )}
    </div>
  );
}
