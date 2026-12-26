import { useMemo, useState } from "react";
import type { RtpBoard, RtpCard, RtpCriterionLive, UsualLine } from "../../api/types";
import { Faces } from "../../ui/Faces";
import { Stage } from "../../ui/Stage";
import { formatShortDate, list } from "../../ui/format";
import { AREAS } from "../../ui/line/areas";
import { YourLine } from "../../ui/line/YourLine";
import { PlayerLink } from "../player/PlayerLink";
import { SignOff } from "./SignOff";
import type { Actions } from "./useBoard";

// Return to play in plain words: one player at a time, the climb back drawn as their line, the step they've reached, and
// how far each thing the staff look at has come back. The same case as the Science board, without columns and formulas.

/** A guide's bar runs from nothing to a little above the player's old level, so "all the way back" has room to show. */
const BAR_MAX_PCT = 120;
const OLD_LEVEL_PCT = 100;
/** The staff's guide for usual training is where the line's ribbon starts. */
const TRAINING = "ChronicLoadPctOfPreInjury";

/** "Right posterior thigh" as people say it. */
const plainRegion = (region: string) => region.replace(/^(left|right) posterior thigh$/i, (_, side: string) => `Back of the ${side.toLowerCase()} thigh`);
const firstNameOf = (card: { name: string }) => card.name.split(" ")[0]!;

/** Usual training since two weeks before the injury: falling while the player is out, then building up again. Null when there is nothing to draw. */
function comeback(card: RtpCard): UsualLine | null {
  const guide = card.criteria.find((c) => c.metric === TRAINING);
  const before = card.preInjuryChronicAu;
  if (!guide || before === null || card.chronicCurve.length < 2) return null;
  return {
    key: "comeback", level: "Green", availability: "Available", reason: "", numbers: true, have: 0, need: 0, unit: "AU/day",
    text: guide.valuePct === null ? `${card.name}'s usual training isn't available today.`
      : `${card.name}'s usual training is ${guide.valuePct}% of what it was before the injury. The staff's guide is ${guide.targetPct}%.`,
    points: card.chronicCurve.map((p) => {
      const low = (before * Math.min(guide.targetPct, OLD_LEVEL_PCT)) / 100; // a guide above their old level has no ribbon below it
      return { date: p.date, value: p.chronicAu, low, high: before, side: p.chronicAu < low ? "Below" : p.chronicAu > before ? "Above" : "Inside" };
    }),
  };
}

/** The five steps from injured to playing, with the player's number on the one they've reached. */
function Steps({ card, stages }: { card: RtpCard; stages: RtpBoard["stages"] }) {
  const at = stages.findIndex((s) => s.key === card.stage);
  return (
    <ol aria-label="The way back" className="grid gap-x-2 gap-y-1 sm:grid-cols-5">
      {stages.map((s, i) => (
        <li key={s.key} aria-current={i === at ? "step" : undefined} className={`flex items-center gap-3 rounded-2xl px-4 py-3 ${i === at ? "glass-lit text-text" : i < at ? "text-text/80" : "text-muted"}`}>
          <span aria-hidden="true" className={i === at ? "display text-3xl leading-none font-extrabold" : "text-sm"}>{i === at ? card.shirtNumber : i < at ? "✓" : "○"}</span>
          {s.plainTitle}
        </li>
      ))}
    </ol>
  );
}

function Guide({ c, firstName }: { c: RtpCriterionLive; firstName: string }) {
  const share = (pct: number) => `${Math.min(100, (pct / BAR_MAX_PCT) * 100)}%`;
  const from = Math.min(c.targetPct, OLD_LEVEL_PCT);
  return (
    <li>
      <div className="flex items-end justify-between gap-3">
        <span>{c.plainLabel}</span>
        {c.valuePct === null ? <span className="text-sm text-muted">not available</span> : (
          <span className="shrink-0 text-right text-sm whitespace-nowrap">{c.met && <span className="mr-3 text-ready">✓ reached</span>}<span className="display text-4xl leading-none font-semibold tabular-nums">{c.valuePct}%</span></span>
        )}
      </div>
      {/* Without a value there is no bar: an empty one would look like 0%. The tick is the guide; the ribbon runs from there to their old level. */}
      {c.valuePct !== null && (
        <div className="relative mt-3 h-5" aria-hidden="true">
          <span className="absolute inset-y-0 border-r border-tracking/60 bg-tracking/15" style={{ left: share(from), width: `calc(${share(OLD_LEVEL_PCT)} - ${share(from)})` }} />
          <span className="absolute -inset-y-0.5 w-0.5 rounded bg-tracking" style={{ left: share(c.targetPct) }} />
          <span className="absolute inset-x-0 top-1/2 h-px bg-white/15" />
          <span className="grow-x absolute top-1/2 left-0 h-[3px] -translate-y-1/2 rounded-full bg-gradient-to-r from-white/10 to-white" style={{ width: share(c.valuePct) }} />
          <span className={`absolute top-1/2 size-3 -translate-x-1/2 -translate-y-1/2 rounded-full ${c.met ? "bg-ready shadow-[0_0_16px_var(--color-ready)]" : "bg-text shadow-[0_0_14px_rgb(255_255_255/0.7)]"}`} style={{ left: share(c.valuePct) }} />
        </div>
      )}
      <p className="mt-1.5 text-sm text-muted">The staff's guide is {c.targetPct}% by the time {firstName} plays again.</p>
    </li>
  );
}

/** The player whose way back is on show, under the headline. */
function Climb({ card, board }: { card: RtpCard; board: RtpBoard }) {
  const line = useMemo(() => comeback(card), [card]);
  const area = AREAS["comeback"]!;
  return (
    <>
      {line && (
        <figure className="mt-2">
          <YourLine line={line} {...(card.injury ? { mark: { date: card.injury.dateOfInjury, label: `Injured ${formatShortDate(card.injury.dateOfInjury)}` } } : {})} className="h-56 md:h-64" />
          <figcaption className="mt-2 text-sm text-muted"><span className="text-text">{card.name}, usual training.</span> {area.about("their")}</figcaption>
        </figure>
      )}
      <p className={`mb-6 text-sm ${line ? "mt-2" : "mt-8"}`}>Each player is compared only with themselves before the injury. The numbers help people decide. They never move anyone on.</p>
      <Steps card={card} stages={board.stages} />
    </>
  );
}

function Details({ card, board, actions }: { card: RtpCard; board: RtpBoard; actions: Actions }) {
  const firstName = firstNameOf(card);
  if (card.dataAvailability !== "Available") {
    return <p className="glass rounded-3xl p-6 text-muted md:p-8">Health and medical sharing is off for {firstName}, so no details are shown.</p>;
  }
  const signing = card.stage === "ReturnToSport";
  return (
    <div className={`grid items-start gap-6 ${signing ? "xl:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]" : ""}`}>
      <section aria-labelledby="guides" className="glass rounded-3xl p-6 md:p-8">
        <h2 id="guides" className="display text-3xl font-semibold">Compared with {firstName} before the injury</h2>
        <ul className="mt-6 grid gap-x-12 gap-y-8 sm:grid-cols-2">{card.criteria.map((c) => <Guide key={c.id} c={c} firstName={firstName} />)}</ul>
        {card.criteria.some((c) => c.basis) && <p className="mt-6 text-sm text-muted">One of these rests on fewer matches than usual. Science shows which.</p>}
        {board.canMove && (
          <label className="mt-8 flex w-fit flex-wrap items-center gap-3 border-t border-white/10 pt-6 text-muted">Move {firstName} to
            <select value={card.stage} disabled={actions.move.isPending} onChange={(e) => actions.move.mutate({ caseId: card.caseId, stage: e.target.value })} className="field">
              {board.stages.filter((s) => s.key !== "ReturnToPerformance").map((s) => <option key={s.key} value={s.key}>{s.plainTitle}</option>)}
            </select>
          </label>
        )}
        {card.injury?.notes && (
          <details className="mt-6 text-sm text-muted"><summary className="cursor-pointer">Medical notes (medical staff only)</summary><p className="mt-2">{card.injury.type}. {card.injury.notes}</p></details>
        )}
      </section>
      {signing && <SignOff card={card} signOffAs={board.signOffAs} actions={actions} className="glass rounded-3xl p-6 text-sm md:p-8" />}
    </div>
  );
}

/** Who is on the way back, as one line. */
export function headline(open: { name: string }[]) {
  if (open.length === 0) return "Nobody is out injured";
  return `${list(open.map(firstNameOf))} ${open.length === 1 ? "is" : "are"} on the way back`;
}

function InjuryInWords({ card }: { card: RtpCard }) {
  const firstName = firstNameOf(card);
  return (
    <>
      <h2 className="text-text">{card.name}</h2>
      <p>
        {card.injury ? `${plainRegion(card.injury.bodyRegion)}, day ${card.injury.daysSinceInjury}.` : "Injury details aren't shown."}
        {card.injury?.expectedReturn && ` The staff are working towards ${formatShortDate(card.injury.expectedReturn)}. That can change.`}
      </p>
      <PlayerLink id={card.athleteId} className="btn-quiet mt-4 text-text">Open {firstName}'s page</PlayerLink>
    </>
  );
}

export function PlainBoard({ board, actions }: { board: RtpBoard; actions: Actions }) {
  const [choice, setChoice] = useState<number | null>(null);
  const open = board.cases.filter((c) => !c.closed).sort((a, b) => stageOf(board, b) - stageOf(board, a));
  const back = board.cases.filter((c) => c.closed);
  const shown = open.find((c) => c.athleteId === choice) ?? open[0];
  const error = actions.move.error ?? actions.signOff.error;
  return (
    <div className="mx-auto max-w-7xl space-y-8 pb-10">
      <Stage title={headline(open)} lead={shown && <InjuryInWords card={shown} />}
        aside={open.length > 1 && <Faces chosen={shown!.athleteId} onChoose={setChoice} people={open.map((c) => ({ id: c.athleteId, name: c.name, firstName: firstNameOf(c), number: c.shirtNumber, status: "Unavailable" }))} />}>
        {shown && <Climb card={shown} board={board} />}
      </Stage>
      {error && <p role="alert" className="rounded-2xl border border-caution/50 bg-caution/10 px-4 py-3 text-sm">{error.message}</p>}
      {shown && <Details key={shown.caseId} card={shown} board={board} actions={actions} />}
      {back.length > 0 && (
        <p className="max-w-3xl text-sm text-muted">Back recently: {back.map((c, i) => (
          <span key={c.caseId}>{i > 0 && ", "}<PlayerLink id={c.athleteId} className="border-b border-muted/60 text-text hover:border-text">{c.name}</PlayerLink>{c.injury?.returnedOn && `, ${formatShortDate(c.injury.returnedOn)}`}</span>
        ))}.</p>
      )}
    </div>
  );
}

const stageOf = (board: RtpBoard, card: RtpCard) => board.stages.findIndex((s) => s.key === card.stage);
