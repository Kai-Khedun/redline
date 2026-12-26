import { useMemo, type ReactNode } from "react";
import type { AthleteProjection, PlannerSetup, UsualLine } from "../../api/types";
import { YourLine, roomRight } from "../../ui/line/YourLine";
import { fmt, list } from "../../ui/format";
import { useWidth } from "../../ui/useWidth";
import { plainSession } from "../squad/Microcycle";
import { firstName } from "./SquadLine";
import { weekday } from "./WeekBars";

/** Days up to and including today that lead into the plan. A phone has room for today only. */
const PAST_DAYS = { screen: 7, phone: 1 };
const PHONE_WIDTH = 560;

const days = (n: number) => `${n} ${n === 1 ? "day" : "days"}`;

/** The bands come from the unrounded numbers, so they decide, not the rounded ratio. */
const isMore = (band: string | null) => band === "AboveTypical" || band === "RapidIncrease";
const moreDays = (athlete: AthleteProjection) => athlete.days.filter((d) => d.isPlanned && isMore(d.band));

/** What the suggested change does for the player, in one sentence. */
function gain(s: NonNullable<AthleteProjection["suggestion"]>) {
  if (s.aboveTypicalDaysAfter < s.aboveTypicalDaysBefore) {
    return s.aboveTypicalDaysAfter === 0 ? "Then it doesn't happen on any day." : `Then that happens on ${days(s.aboveTypicalDaysAfter)} instead of ${s.aboveTypicalDaysBefore}.`;
  }
  return "Then fewer days stand out.";
}

/** One player's week in a sentence. */
export function WeekInWords({ athlete }: { athlete: AthleteProjection }) {
  const name = firstName(athlete.name);
  const more = moreDays(athlete);
  const unknown = athlete.days.filter((d) => d.isPlanned).every((d) => d.acwrEwma === null);
  return (
    <>
      <p>
        {unknown ? <>We can't compare {name}'s week yet: there isn't a month of training to compare with.</>
          : more.length === 0 ? <>{name}'s recent training stays close to what they're used to, or below it.</>
          : <>By the end of <span className="text-text">{list(more.map((d) => weekday(d.date)))}</span>, {name}'s recent training adds up to more than they're used to.</>}
      </p>
      {athlete.availability === "Modified" && <p className="mt-2 text-sm">{name} has limited availability, so agree this week with the medical staff first. "Used to" means the past month only, which may be below {name}'s full training.</p>}
    </>
  );
}

/** The same week as three ratios, for staff who read them. */
export function WeekInNumbers({ athlete }: { athlete: AthleteProjection }) {
  const ratios = [["Today", athlete.todayAcwrEwma], ["Highest planned", athlete.peakAcwrEwma], ["End of the week", athlete.endAcwrEwma]] as const;
  return (
    <div>
      <dl className="flex gap-8">
        {ratios.map(([label, value]) => <div key={label}><dt className="text-sm text-muted">{label}</dt><dd className="display mt-1 text-4xl leading-none font-semibold tabular-nums">{fmt(value, 2)}</dd></div>)}
      </dl>
      <p className="mt-3 text-sm text-muted">Acute vs chronic load (EWMA)</p>
    </div>
  );
}

/** The one change that would ease a player's week, or that there is none. */
export function Suggestion({ athlete, setup, stale, onApply }: { athlete: AthleteProjection; setup: PlannerSetup; stale: boolean; onApply: () => void }) {
  const name = firstName(athlete.name);
  const title = (key: string) => plainSession(setup.templates.find((t) => t.key === key)?.title ?? key).toLowerCase();
  const s = athlete.suggestion;
  if (!s) return athlete.noSuggestion ? <p className="text-muted">No single lighter session changes that. Playing {name}, and how much, is the coach's call.</p> : null;
  return (
    <div>
      <p><span className="block text-lg leading-snug">Try {title(s.toTemplateKey)} instead of {title(s.fromTemplateKey)} on {weekday(s.date)}.</span><span className="mt-1 block text-sm text-muted">{gain(s)} It's an idea to weigh up, not a decision.</span></p>
      <button type="button" disabled={stale} onClick={onApply} className="btn mt-4 disabled:cursor-wait">Try it for {name}</button>
    </div>
  );
}

/** The player's training as "your line": what they did up to today, and where the plan would take it. */
function lineOf(athlete: AthleteProjection, setup: PlannerSetup, past: number): UsualLine {
  const { typicalLow, typicalHigh } = setup.bands;
  const shown = [...athlete.days.filter((d) => !d.isPlanned).slice(-past), ...athlete.days.filter((d) => d.isPlanned)];
  return {
    key: "training", level: moreDays(athlete).length > 0 ? "Load" : "Green", availability: "Available", text: "", reason: "", numbers: true, have: 0, need: 0, unit: "AU/day",
    points: shown.map((d) => {
      const known = d.acwrEwma !== null && d.chronicEwmaAu !== null;
      return {
        date: d.date, value: d.acuteEwmaAu,
        low: known ? d.chronicEwmaAu! * typicalLow : null, high: known ? d.chronicEwmaAu! * typicalHigh : null,
        side: !known ? null : isMore(d.band) ? "Above" : d.band === "BelowTypical" ? "Below" : "Inside",
      };
    }),
  };
}

/**
 * The picture the planner is about: a player's own line running into the week ahead, with the squad's seven days under
 * it as bars. Each bar stands under its day on the line, so a drag down here is a bend up there.
 */
export function PlayerWeek({ athlete, setup, shown, bars, children }: {
  athlete: AthleteProjection; setup: PlannerSetup;
  /** The day the squad is shown on, or null for today. The light sits there. */
  shown: string | null;
  bars: ReactNode;
  /** Beside the bars, under the days that have been. */
  children: ReactNode;
}) {
  const { ref, width } = useWidth();
  const past = width < PHONE_WIDTH ? PAST_DAYS.phone : PAST_DAYS.screen;
  const line = useMemo(() => lineOf(athlete, setup, past), [athlete, setup, past]);
  const today = athlete.days.filter((d) => !d.isPlanned).at(-1)?.date ?? "";
  const steps = past + setup.days.length - 1; // from the first day on the picture to the last
  const drawable = line.points.filter((p) => p.low !== null).length > 1;
  const more = moreDays(athlete);
  const label = `${athlete.name}'s training for the week ahead, against what they're used to. ${more.length === 0 ? "No planned day is above their usual range." : `Above their usual range by the end of ${list(more.map((d) => weekday(d.date)))}.`}`;
  /** Where the bars start and how wide they are, so that each is centred under its day. */
  const line_ = width - roomRight(width);
  const barsAt = { marginLeft: ((past - 0.5) / steps) * line_, width: (setup.days.length / steps) * line_ };

  return (
    <div ref={ref} className="mt-2">
      {width > 0 && (
        <>
          {drawable
            ? <YourLine line={line} plan={{ today, at: shown ?? today }} mark={{ date: today, label: "Today" }} label={label} className="h-56 md:h-72" />
            : <p className="grid h-56 place-items-center text-center text-muted md:h-72">{firstName(athlete.name)}'s line starts after a month of training. The squad's week is below.</p>}
          <div className="relative">
            <div style={barsAt}>{bars}</div>
            <div className={width < PHONE_WIDTH ? "mt-6" : "absolute inset-y-0 left-0 flex flex-col justify-end pr-8"} style={width < PHONE_WIDTH ? undefined : { width: barsAt.marginLeft }}>{children}</div>
          </div>
        </>
      )}
    </div>
  );
}
