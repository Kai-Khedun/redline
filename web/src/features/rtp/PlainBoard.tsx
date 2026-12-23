import { Link } from "react-router";
import type { RtpBoard, RtpCard, RtpCriterionLive } from "../../api/types";
import { formatShortDate, list } from "../../ui/format";
import { SignOff } from "./SignOff";
import type { Actions } from "./useBoard";

// Return to play in plain words: a staircase per player, with the player standing on the step they've reached, and how
// far each thing the staff look at has come back. The same case as the Science board, without its columns and formulas.

/** Heights of the first and last step (px). */
const FIRST_STEP = 20;
const LAST_STEP = 116;
const DOT = 44;

/** A guide's bar runs from nothing to a little above the player's old level, so "all the way back" has room to show. */
const BAR_MAX_PCT = 120;

/** "Right posterior thigh" as people say it. */
const plainRegion = (region: string) => region.replace(/^(left|right) posterior thigh$/i, (_, side: string) => `Back of the ${side.toLowerCase()} thigh`);

function Staircase({ card, stages }: { card: RtpCard; stages: RtpBoard["stages"] }) {
  const at = stages.findIndex((s) => s.key === card.stage);
  const height = (i: number) => FIRST_STEP + (i * (LAST_STEP - FIRST_STEP)) / (stages.length - 1);
  return (
    <div>
      <div className="relative" style={{ height: LAST_STEP + DOT + 8 }} aria-hidden="true">
        <div className="absolute inset-0 grid items-end gap-1" style={{ gridTemplateColumns: `repeat(${stages.length}, 1fr)` }}>
          {stages.map((s, i) => (
            <span key={s.key} className={`rounded-t-md ${i === at ? "bg-text" : i < at ? "bg-muted/45" : "border border-b-0 border-dashed border-line"}`} style={{ height: height(i) }} />
          ))}
        </div>
        <span className="display absolute flex -translate-x-1/2 items-center justify-center rounded-full border-2 border-text bg-bg text-2xl leading-none font-extrabold transition-[left,bottom] duration-700 ease-[cubic-bezier(.3,1.4,.5,1)] motion-reduce:transition-none"
          style={{ width: DOT, height: DOT, left: `${((at + 0.5) / stages.length) * 100}%`, bottom: height(at) + 5 }}>{card.shirtNumber}</span>
      </div>
      <ol className="mt-2 grid gap-1 text-center text-xs leading-tight sm:text-sm" style={{ gridTemplateColumns: `repeat(${stages.length}, 1fr)` }} aria-label="The way back">
        {stages.map((s, i) => (
          <li key={s.key} aria-current={i === at ? "step" : undefined} className={i === at ? "font-medium text-text" : "text-muted"}>{s.plainTitle}</li>
        ))}
      </ol>
    </div>
  );
}

function Guide({ c, firstName }: { c: RtpCriterionLive; firstName: string }) {
  const share = (pct: number) => `${Math.min(100, (pct / BAR_MAX_PCT) * 100)}%`;
  return (
    <li>
      <div className="flex items-baseline justify-between gap-3">
        <span className="text-sm">{c.plainLabel}</span>
        {c.valuePct === null ? <span className="text-sm text-muted">not available</span> : (
          <span className="shrink-0 text-right text-sm whitespace-nowrap text-muted"><span className="display text-xl leading-none text-text tabular-nums">{c.valuePct}%</span>{c.met && <span className="ml-2 text-ready">✓ reached</span>}</span>
        )}
      </div>
      {/* Without a value there is no bar: an empty one would look like 0%. */}
      {c.valuePct !== null && (
        <div className="relative mt-2 h-2 rounded-full bg-line" aria-hidden="true">
          <span className={`absolute inset-y-0 left-0 rounded-full ${c.met ? "bg-ready" : "bg-text"}`} style={{ width: share(c.valuePct) }} />
          <span className="absolute -inset-y-1 w-0.5 bg-muted" style={{ left: share(c.targetPct) }} />
        </div>
      )}
      <p className="mt-1.5 text-xs text-muted">The staff's guide is {c.targetPct}% by the time {firstName} plays again.</p>
    </li>
  );
}

function Case({ card, board, actions }: { card: RtpCard; board: RtpBoard; actions: Actions }) {
  const firstName = card.name.split(" ")[0]!;
  const shared = card.dataAvailability === "Available";
  const heading = `rtp-${card.caseId}`;
  return (
    <section aria-labelledby={heading} className="rounded-2xl bg-surface p-5 sm:p-8">
      <div className="grid gap-8 lg:grid-cols-[minmax(0,5fr)_minmax(0,6fr)] lg:gap-14">
        <div>
          <h2 id={heading} className="display text-4xl leading-none font-extrabold uppercase">{card.name}</h2>
          <p className="mt-2 text-muted">
            {card.injury ? `${plainRegion(card.injury.bodyRegion)}, day ${card.injury.daysSinceInjury}.` : "Injury details aren't shown."}
            {card.injury?.expectedReturn && ` The staff are working towards ${formatShortDate(card.injury.expectedReturn)}. That can change.`}
          </p>
          <Link to={`/players/${card.athleteId}`} className="mt-3 inline-block text-sm underline decoration-muted underline-offset-4 hover:decoration-volt">Open {firstName}'s page</Link>
        </div>
        <Staircase card={card} stages={board.stages} />
      </div>
      {!shared ? (
        <p className="mt-6 border-t border-line pt-6 text-sm text-muted">Health and medical sharing is off for {firstName}, so no details are shown.</p>
      ) : (
        <>
          <h3 className="mt-8 border-t border-line pt-6 text-base font-medium">Compared with {firstName} before the injury</h3>
          <ul className="mt-4 grid gap-x-10 gap-y-6 sm:grid-cols-2">{card.criteria.map((c) => <Guide key={c.id} c={c} firstName={firstName} />)}</ul>
          {card.criteria.some((c) => c.basis) && <p className="mt-4 text-xs text-muted">One of these rests on fewer matches than usual. Science shows which.</p>}
          {card.stage === "ReturnToSport" && <div className="mt-6 max-w-xl [&>div]:p-4 [&>div]:text-sm"><SignOff card={card} signOffAs={board.signOffAs} actions={actions} /></div>}
          {board.canMove && (
            <label className="mt-6 flex w-fit items-center gap-3 text-sm text-muted">Move {firstName} to
              <select value={card.stage} disabled={actions.move.isPending} onChange={(e) => actions.move.mutate({ caseId: card.caseId, stage: e.target.value })}
                className="rounded-lg border border-line bg-bg px-3 py-2 text-text">
                {board.stages.filter((s) => s.key !== "ReturnToPerformance").map((s) => <option key={s.key} value={s.key}>{s.plainTitle}</option>)}
              </select>
            </label>
          )}
          {card.injury?.notes && (
            <details className="mt-6 text-sm text-muted"><summary className="cursor-pointer">Medical notes (medical staff only)</summary><p className="mt-2">{card.injury.type}. {card.injury.notes}</p></details>
          )}
        </>
      )}
    </section>
  );
}

/** Who is on the way back, as one line. */
export function headline(open: { name: string }[]) {
  if (open.length === 0) return "Nobody is out injured";
  return `${list(open.map((c) => c.name.split(" ")[0]!))} ${open.length === 1 ? "is" : "are"} on the way back`;
}

export function PlainBoard({ board, actions }: { board: RtpBoard; actions: Actions }) {
  const open = board.cases.filter((c) => !c.closed).sort((a, b) => stageOf(board, b) - stageOf(board, a));
  const back = board.cases.filter((c) => c.closed);
  const error = actions.move.error ?? actions.signOff.error;
  return (
    <div className="space-y-6">
      <header className="max-w-3xl pb-2">
        <h1 className="display text-5xl leading-[.96] font-extrabold uppercase sm:text-7xl">{headline(open)}</h1>
        <p className="mt-5 text-lg text-muted">Each player is compared only with themselves before the injury. The numbers help people decide. They never move anyone on.</p>
      </header>
      {error && <p role="alert" className="rounded-lg border border-caution/50 bg-caution/10 px-3 py-2 text-sm">{error.message}</p>}
      {open.map((c) => <Case key={c.caseId} card={c} board={board} actions={actions} />)}
      {back.length > 0 && (
        <p className="text-sm text-muted">Back recently: {back.map((c, i) => (
          <span key={c.caseId}>{i > 0 && ", "}<Link to={`/players/${c.athleteId}`} className="text-text underline decoration-muted underline-offset-4 hover:decoration-volt">{c.name}</Link>{c.injury?.returnedOn && `, ${formatShortDate(c.injury.returnedOn)}`}</span>
        ))}.</p>
      )}
    </div>
  );
}

const stageOf = (board: RtpBoard, card: RtpCard) => board.stages.findIndex((s) => s.key === card.stage);
