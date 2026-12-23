import { useEffect, useMemo, useState } from "react";
import { usePlannerProjection, usePlannerSetup } from "../../api/hooks";
import type { AthleteProjection, PlannerSetup } from "../../api/types";
import { useSession } from "../../state/session";
import { useView } from "../../state/view";
import { InfoChip } from "../../ui/InfoDrawer";
import { Loading, Panel, QueryError } from "../../ui/Panel";
import { list } from "../../ui/format";
import { PlayerWeek } from "./PlayerWeek";
import { Projections } from "./Projections";
import { SquadLine, firstName } from "./SquadLine";
import { WeekBars, weekday } from "./WeekBars";
import { WeekGrid } from "./WeekGrid";
import { applySuggestion, changedPlayers, initialPlan, setCell, setSquadDay, toRequest, type PlanState } from "./plan";

/** Wait this long after the last change before projecting again. */
const DEBOUNCE_MS = 150;
/** Playing the week: how long the squad stays on each day. */
const DAY_MS = 850;
/** With more names than this the headline gives a number instead. */
const NAMES_IN_HEADLINE = 3;

function useDebounced<T>(value: T, ms: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), ms);
    return () => window.clearTimeout(timer);
  }, [value, ms]);
  return debounced;
}

/**
 * The day the squad is shown on: -1 is today, then the seven planned days. The week plays through once when the page
 * opens (not with reduced motion), so the first thing you see is what the squad's dots are for.
 */
function useWeekPlayer(ready: boolean, lastDay: number) {
  const still = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const [day, setDay] = useState(still ? lastDay : -1);
  const [playing, setPlaying] = useState(!still);
  useEffect(() => {
    if (!playing || !ready) return;
    const timer = window.setTimeout(() => {
      if (day >= lastDay) setPlaying(false);
      else setDay(day + 1);
    }, DAY_MS);
    return () => window.clearTimeout(timer);
  }, [playing, ready, day, lastDay]);
  return {
    day, playing,
    show: (next: number) => { setPlaying(false); setDay(next); },
    toggle: () => { if (!playing && day >= lastDay) setDay(-1); setPlaying(!playing); },
  };
}

/** The plan in one line: who would do more than they're used to. */
export function headline(names: string[]) {
  if (names.length === 0) return "Nobody goes well over their usual";
  return `More than usual for ${names.length <= NAMES_IN_HEADLINE ? list(names) : `${names.length} players`}`;
}

/** /planner: the What-If Week Planner (brief §4.4). Change a day, and the squad's dots move to where it would leave them. */
export default function PlannerPage() {
  const setup = usePlannerSetup();
  const { role } = useSession();
  if (setup.isPending) return <Loading label="Loading the planner" />;
  if (setup.isError) return <QueryError error={setup.error} />;
  return <Planner key={role} setup={setup.data} />;
}

/** Players the line can't show, and why. */
function NotShown({ athletes }: { athletes: AthleteProjection[] }) {
  const learning = athletes.filter((a) => a.days.length > 0 && a.endAcwrEwma === null);
  const medical = athletes.filter((a) => a.availability === "Unavailable");
  const other = athletes.filter((a) => a.days.length === 0 && a.availability !== "Unavailable");
  const names = (group: AthleteProjection[]) => list(group.map((a) => firstName(a.name)));
  if (learning.length + medical.length + other.length === 0) return null;
  return (
    <p className="text-sm text-muted">
      Not on the line:{" "}
      {[learning.length > 0 && `${names(learning)} (new, so there isn't a month of training to compare with yet)`,
        medical.length > 0 && `${names(medical)} (planned by the medical staff)`,
        other.length > 0 && `${names(other)} (training data not available)`].filter(Boolean).join("; ")}.
    </p>
  );
}

function Planner({ setup }: { setup: PlannerSetup }) {
  const science = useView((s) => s.science);
  const [plan, setPlan] = useState<PlanState>(() => initialPlan(setup));
  const [selected, setSelected] = useState<number | null>(null);
  const current = useMemo(() => toRequest(setup, plan), [setup, plan]);
  const request = useDebounced(current, DEBOUNCE_MS);
  const projection = usePlannerProjection(request);
  // The projection on screen may be for an older plan (debounce + request time): don't let a stale suggestion be applied.
  const stale = request !== current || projection.isFetching || projection.isPlaceholderData;
  const athletes = projection.data?.athletes ?? [];
  const week = useWeekPlayer(projection.data !== undefined, setup.days.length - 1);
  const shown = setup.days[week.day]?.date ?? null;

  const chosen = athletes.find((a) => a.athleteId === selected) ?? athletes.find((a) => a.days.length > 0) ?? null;
  const steppingUp = athletes.filter((a) => a.aboveTypicalDays > 0);
  const rows = [...new Set([...changedPlayers(plan), ...(selected ? [selected] : [])])];
  const changed = JSON.stringify(plan) !== JSON.stringify(initialPlan(setup));
  const ratioOf = (a: AthleteProjection) => (shown === null ? a.todayAcwrEwma : a.days.find((d) => d.date === shown)?.acwrEwma) ?? null;

  const apply = () => {
    if (!chosen?.suggestion) return;
    const { suggestion, athleteId } = chosen;
    setPlan((p) => applySuggestion(p, athleteId, suggestion));
    setSelected(athleteId);
    week.show(setup.days.length - 1);
  };
  const onEdit = (key: string, durationMin: number, rpe: number) => setPlan((p) => ({
    ...p,
    edits: { ...p.edits, [key]: { durationMin: Math.min(240, Math.max(1, durationMin || 1)), rpe: Math.min(10, Math.max(1, rpe || 1)) } },
  }));

  if (projection.isError) return <QueryError error={projection.error} />;
  if (!projection.data) return <Loading label="Working out the week" />;

  return (
    <div className="mx-auto max-w-7xl space-y-14 pb-10">
      <section className="grid gap-x-12 gap-y-10 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.25fr)] lg:items-end">
        <div>
          <h1 aria-live="polite" className="rise display text-6xl leading-[0.88] font-extrabold uppercase md:text-7xl">{headline(steppingUp.map((a) => firstName(a.name)))}</h1>
          <p className="mt-6 max-w-md text-lg text-muted">Drag a day up or down to make it harder or easier. The squad moves with it.</p>
          {changed && <button type="button" onClick={() => setPlan(initialPlan(setup))} className="mt-5 rounded-full bg-raised px-5 py-2.5 text-sm hover:bg-line">Back to the club's plan</button>}
        </div>
        <WeekBars setup={setup} plan={plan} shown={shown} onShow={(date) => week.show(setup.days.findIndex((d) => d.date === date))}
          onChange={(date, key) => setPlan((p) => setSquadDay(setup, p, date, key))} />
      </section>

      <section aria-labelledby="line">
        <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
          <h2 id="line" className="display flex items-center gap-3 text-3xl font-semibold">{shown ? `The squad by ${weekday(shown)} night` : "The squad today"} {science && <InfoChip metricKey="acwr-ewma" />}</h2>
          <button type="button" onClick={week.toggle} className="rounded-full bg-raised px-5 py-2.5 text-sm hover:bg-line">{week.playing ? "Pause" : "Play the week"}</button>
        </div>
        <SquadLine athletes={athletes} bands={setup.bands} ratioOf={ratioOf} selected={selected ?? chosen?.athleteId ?? null} onSelect={setSelected} />
        <div className="mt-4 max-w-3xl space-y-2">
          <p className="text-sm text-muted">Each dot is a player. It compares their recent training with their own past month, never with a team-mate. Going over is a reason to talk, not a prediction.</p>
          <NotShown athletes={athletes} />
        </div>
      </section>

      {!science && chosen && <PlayerWeek key={chosen.athleteId} athlete={chosen} setup={setup} stale={stale} onApply={apply} />}
      {!science && <p className="max-w-3xl text-sm text-muted">Match day copies the last match, so someone who didn't play is planned a day off. After a match, players who played less than 45 minutes are planned a top-up instead of recovery, as the club has done all season. Dragging a day sets it for everyone.</p>}

      {science && (
        <>
          <Panel title="The week, session by session" action={<InfoChip metricKey="srpe-load" />}>
            <WeekGrid setup={setup} plan={plan} rows={rows} onChange={(athleteId, date, key) => setPlan((p) => setCell(p, athleteId, date, key))} onEditTemplate={onEdit} />
            <p className="mt-2 text-xs text-muted">{setup.defaultsRule} Pick a player to see and change their own row.</p>
          </Panel>
          <Projections setup={setup} athletes={athletes} chosen={chosen} stale={stale} onSelect={setSelected} onApply={apply} />
        </>
      )}
    </div>
  );
}
