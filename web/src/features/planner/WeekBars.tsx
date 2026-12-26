import { useRef } from "react";
import type { PlannerSetup } from "../../api/types";
import { plainSession } from "../squad/Microcycle";
import { templateValues, type PlanState } from "./plan";

const short = new Intl.DateTimeFormat("en-ZA", { weekday: "short", timeZone: "UTC" });
const long = new Intl.DateTimeFormat("en-ZA", { weekday: "long", timeZone: "UTC" });
export const weekday = (iso: string, style: "short" | "long" = "long") => (style === "long" ? long : short).format(new Date(`${iso}T00:00:00Z`));

/** Sessions only some players do (after or instead of a match): not something to set for the whole squad. */
const NOT_FOR_THE_SQUAD = ["md+1-top-up"];

interface Props {
  setup: PlannerSetup;
  plan: PlanState;
  /** The day the squad is shown on. */
  shown: string | null;
  onShow: (date: string) => void;
  onChange: (date: string, key: string) => void;
}

/** The week as seven bars, each under its day on the player's line. Drag one up or down (or use the arrow keys) to make that day harder or easier for the squad. */
export function WeekBars({ setup, plan, shown, onShow, onChange }: Props) {
  // The sessions a day can be, easiest first.
  const steps = setup.templates
    .filter((t) => !t.isMatch && !NOT_FOR_THE_SQUAD.includes(t.key))
    .map((t) => ({ ...t, load: templateValues(setup, plan, t.key).loadAu }))
    .sort((a, b) => a.load - b.load);
  const highest = Math.max(1, ...setup.templates.map((t) => templateValues(setup, plan, t.key).loadAu));
  const track = useRef<HTMLDivElement | null>(null);

  /** The session whose bar would end closest to the pointer. */
  const under = (clientY: number) => {
    const box = track.current!.getBoundingClientRect();
    const load = (1 - (clientY - box.top) / box.height) * highest;
    return steps.reduce((best, s) => (Math.abs(s.load - load) < Math.abs(best.load - load) ? s : best)).key;
  };

  const shownSession = setup.templates.find((t) => t.key === plan.squad[shown ?? ""]);

  return (
    <div>
    <ol className="grid grid-cols-7" aria-label="The week ahead">
      {setup.days.map((day, i) => {
        const key = plan.squad[day.date] ?? "off";
        const session = setup.templates.find((t) => t.key === key);
        const match = session?.isMatch ?? false;
        const step = steps.findIndex((s) => s.key === key);
        const height = `${Math.max(3, (templateValues(setup, plan, key).loadAu / highest) * 100)}%`;
        const changed = key !== day.defaultTemplateKey;
        const isShown = day.date === shown;
        const name = session ? plainSession(session.title) : "Off";
        const set = (next: string) => { if (next !== key) onChange(day.date, next); };
        const fill = match ? "bg-text" : changed ? "bg-volt" : isShown ? "bg-tracking/80" : "bg-white/20 group-hover:bg-white/35";
        return (
          <li key={day.date} className="min-w-0 px-[3px] sm:px-1.5">
            {match || step < 0 ? (
              <div className="flex h-28 items-end" aria-hidden="true"><div className={`grow-y w-full rounded-t-md ${fill}`} style={{ height, ["--i" as string]: i }} /></div>
            ) : (
              <div ref={i === 0 ? track : undefined} role="slider" tabIndex={0} aria-label={`${weekday(day.date)}'s session`} aria-orientation="vertical"
                aria-valuemin={0} aria-valuemax={steps.length - 1} aria-valuenow={step} aria-valuetext={`${name}, ${session?.effort ?? "rest"}`}
                className="group flex h-28 cursor-ns-resize touch-none items-end rounded-t-md"
                onPointerDown={(e) => { track.current = e.currentTarget; e.currentTarget.setPointerCapture(e.pointerId); onShow(day.date); set(under(e.clientY)); }}
                onPointerMove={(e) => { if (e.currentTarget.hasPointerCapture(e.pointerId)) set(under(e.clientY)); }}
                onKeyDown={(e) => {
                  const by = e.key === "ArrowUp" || e.key === "ArrowRight" ? 1 : e.key === "ArrowDown" || e.key === "ArrowLeft" ? -1 : 0;
                  const next = steps[step + by];
                  if (by === 0) return;
                  e.preventDefault();
                  if (next) { onShow(day.date); set(next.key); }
                }}>
                <div className={`grow-y relative w-full rounded-t-md transition-[height,background-color] duration-300 ease-out ${fill}`} style={{ height, ["--i" as string]: i }}>
                  <span className="absolute inset-x-0 -top-3 mx-auto h-1 w-7 rounded-full bg-text/70 group-hover:bg-volt" />
                </div>
              </div>
            )}
            <button type="button" aria-pressed={isShown} onClick={() => onShow(day.date)}
              className={`block w-full border-t-2 pt-2 pb-1 text-left transition-colors ${isShown ? "border-tracking" : "border-white/15 hover:border-muted"}`}>
              <span className="display block text-xl leading-none font-semibold">{weekday(day.date, "short")}</span>
              <span className="mt-1.5 hidden text-sm leading-tight sm:block">{name}</span>
              {!match && <span className="mt-1 hidden text-xs text-muted sm:block">{session?.effort}</span>}
            </button>
          </li>
        );
      })}
    </ol>
    {/* A phone's columns are too narrow for the sessions' names, so the chosen day is written out below them. */}
    <p className="mt-3 min-h-5 text-sm text-muted sm:hidden">{shown && shownSession && <>{weekday(shown)}: <span className="text-text">{plainSession(shownSession.title).toLowerCase()}</span>{shownSession.isMatch ? "" : `, ${shownSession.effort}`}</>}</p>
    </div>
  );
}
