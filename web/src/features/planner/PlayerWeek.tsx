import type { AthleteProjection, PlannerSetup } from "../../api/types";
import { list } from "../../ui/format";
import { PlayerLink } from "../player/PlayerLink";
import { plainSession } from "../squad/Microcycle";
import { firstName } from "./SquadLine";
import { along } from "./swarm";
import { weekday } from "./WeekBars";

const days = (n: number) => `${n} ${n === 1 ? "day" : "days"}`;

/** What the suggested change does for the player, in one sentence. */
function gain(s: NonNullable<AthleteProjection["suggestion"]>) {
  if (s.aboveTypicalDaysAfter < s.aboveTypicalDaysBefore) {
    return s.aboveTypicalDaysAfter === 0 ? "Then it doesn't happen on any day." : `Then that happens on ${days(s.aboveTypicalDaysAfter)} instead of ${s.aboveTypicalDaysBefore}.`;
  }
  return "Then fewer days stand out.";
}

/** One player's week in plain words, and the one change that would ease it. */
export function PlayerWeek({ athlete, setup, stale, onApply }: { athlete: AthleteProjection; setup: PlannerSetup; stale: boolean; onApply: () => void }) {
  const name = firstName(athlete.name);
  const { typicalLow: low, typicalHigh: high } = setup.bands;
  const planned = athlete.days.filter((d) => d.isPlanned);
  const more = planned.filter((d) => d.acwrEwma !== null && d.acwrEwma > high);
  const unknown = planned.every((d) => d.acwrEwma === null);
  const title = (key: string) => plainSession(setup.templates.find((t) => t.key === key)?.title ?? key).toLowerCase();
  const s = athlete.suggestion;

  return (
    <section aria-label={athlete.name} className="grid items-center gap-x-12 gap-y-8 rounded-2xl bg-surface p-6 lg:grid-cols-2 lg:p-8">
      <div>
        <h2 className="display text-4xl leading-none font-extrabold uppercase">{athlete.name}</h2>
        <p className="mt-3 text-lg text-muted">
          {unknown ? <>We can't compare {name}'s week yet: there isn't a month of training to compare with.</>
            : more.length === 0 ? <>{name}'s recent training stays close to what they're used to, or below it.</>
            : <>By the end of <span className="text-text">{list(more.map((d) => weekday(d.date)))}</span>, {name}'s recent training adds up to more than they're used to.</>}
        </p>
        {athlete.availability === "Modified" && <p className="mt-2 text-sm text-muted">{name} has limited availability, so agree this week with the medical staff first. "Used to" means the past month only, which may be below {name}'s full training.</p>}
        <p className="mt-4 text-sm"><PlayerLink id={athlete.athleteId} className="border-b border-muted/60 hover:border-text">Open {name}'s page</PlayerLink></p>
      </div>

      <div>
        <ol aria-hidden="true" className="relative grid h-32 grid-cols-7">
          <span className="absolute inset-x-0 rounded-md bg-raised" style={{ bottom: `${along(low) * 100}%`, height: `${(along(high) - along(low)) * 100}%` }} />
          {planned.map((d) => (
            <li key={d.date} className="relative">
              {d.acwrEwma !== null && (
                <span className="absolute inset-x-0 bottom-0 h-full transition-transform duration-700 ease-[cubic-bezier(0.3,0.9,0.2,1)]" style={{ transform: `translateY(${-along(d.acwrEwma) * 100}%)` }}>
                  <span className={`absolute bottom-0 left-1/2 size-3.5 -translate-x-1/2 translate-y-1/2 rounded-full transition-colors duration-500 ${d.acwrEwma > high ? "bg-caution" : "bg-text"}`} />
                </span>
              )}
            </li>
          ))}
        </ol>
        <ol aria-hidden="true" className="mt-2 grid grid-cols-7 text-center text-xs text-muted">{planned.map((d) => <li key={d.date}>{weekday(d.date, "short")}</li>)}</ol>
        <p className="mt-2 text-xs text-muted">The band runs from {Math.round(low * 100)}% to {Math.round(high * 100)}% of {name}'s own past month. The staff set that range for everyone. A dot above it is more than usual.</p>
      </div>

      {s ? (
        <div className="flex flex-wrap items-center justify-between gap-x-8 gap-y-4 border-t border-line pt-6 lg:col-span-2">
          <p className="max-w-xl"><span className="block text-text">Try {title(s.toTemplateKey)} instead of {title(s.fromTemplateKey)} on {weekday(s.date)}.</span><span className="text-muted">{gain(s)} It's an idea to weigh up, not a decision.</span></p>
          <button type="button" disabled={stale} onClick={onApply} className="rounded-full bg-volt px-6 py-3 font-semibold text-bg hover:brightness-110 disabled:cursor-wait disabled:opacity-60">Try it for {name}</button>
        </div>
      ) : athlete.noSuggestion && (
        <p className="border-t border-line pt-6 text-muted lg:col-span-2">No single lighter session changes that. Playing {name}, and how much, is the coach's call.</p>
      )}
    </section>
  );
}
