import { DndContext, KeyboardSensor, PointerSensor, useDraggable, useDroppable, useSensor, useSensors, type DragEndEvent } from "@dnd-kit/core";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";
import { ApiError, apiGet, apiPatch, apiPost, apiPut } from "../../api/client";
import type { ChronicPoint, RtpBoard, RtpCard, RtpCriterionLive } from "../../api/types";
import { useSession } from "../../state/session";
import { formatShortDate } from "../../ui/format";
import { Loading, QueryError } from "../../ui/Panel";

// The return-to-play board (brief §4.7): five columns from injured to return to performance. Criteria are staff-set
// and always against the player's own pre-injury values; the last step needs two people to sign off.

function useBoard() {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const key = [role, athleteId, "/api/rtp"];
  const board = useQuery<RtpBoard, ApiError>({ queryKey: key, queryFn: () => apiGet("/api/rtp", role, athleteId), retry: false });
  // A move changes availability everywhere (Command Centre, planner): refresh everything for this role.
  const onSuccess = (fresh: RtpBoard) => {
    void client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== "meta" && q.queryKey[2] !== "/api/rtp" });
    client.setQueryData(key, fresh);
  };
  const move = useMutation<RtpBoard, ApiError, { caseId: number; stage: string }>({
    mutationFn: ({ caseId, stage }) => apiPatch(`/api/rtp/${caseId}/stage`, { stage }, role, athleteId), onSuccess,
  });
  const signOff = useMutation<RtpBoard, ApiError, number>({ mutationFn: (caseId) => apiPost(`/api/rtp/${caseId}/sign-off`, {}, role, athleteId), onSuccess });
  const setTarget = useMutation<RtpBoard, ApiError, { caseId: number; criterionId: number; targetPct: number }>({
    mutationFn: ({ caseId, criterionId, targetPct }) => apiPut(`/api/rtp/${caseId}/criteria/${criterionId}`, { targetPct }, role, athleteId), onSuccess,
  });
  return { board, move, signOff, setTarget };
}

type Actions = ReturnType<typeof useBoard>;

/** Chronic load since two weeks before the injury, against the pre-injury level (dashed): the rebuilding curve. */
function ChronicCurve({ points, preInjury, injuryDate }: { points: ChronicPoint[]; preInjury: number | null; injuryDate: string }) {
  if (points.length < 2 || preInjury === null) return null;
  const widthPx = 220, heightPx = 44;
  const max = Math.max(preInjury, ...points.map((p) => p.chronicAu)) * 1.1;
  const x = (i: number) => (i / (points.length - 1)) * widthPx;
  const y = (au: number) => heightPx - (au / max) * heightPx;
  const injuryIndex = points.findIndex((p) => p.date >= injuryDate);
  const last = points[points.length - 1]!;
  return (
    <figure className="mt-2">
      <svg viewBox={`0 0 ${widthPx} ${heightPx}`} className="h-11 w-full" role="img"
        aria-label={`Chronic load ${Math.round(last.chronicAu)} AU/day today against ${Math.round(preInjury)} AU/day before the injury`}>
        <line x1={0} x2={widthPx} y1={y(preInjury)} y2={y(preInjury)} stroke="var(--color-muted)" strokeDasharray="3 3" strokeWidth={1} />
        {injuryIndex > 0 && <line x1={x(injuryIndex)} x2={x(injuryIndex)} y1={0} y2={heightPx} stroke="var(--color-line)" strokeWidth={1} />}
        <polyline points={points.map((p, i) => `${x(i)},${y(p.chronicAu)}`).join(" ")} fill="none" stroke="var(--color-tracking)" strokeWidth={1.5} />
      </svg>
      <figcaption className="text-[11px] text-muted">Chronic load (AU/day) from 2 weeks before the injury. Dashed: pre-injury level {Math.round(preInjury)}.</figcaption>
    </figure>
  );
}

function Criterion({ c, card, editable, actions }: { c: RtpCriterionLive; card: RtpCard; editable: boolean; actions: Actions }) {
  const [target, setTarget] = useState(String(c.targetPct));
  const state = c.met === null ? { glyph: "–", word: "no value yet", className: "text-nodata" }
    : c.met ? { glyph: "✓", word: "met", className: "text-ready" } : { glyph: "✗", word: "not yet", className: "text-caution" };
  return (
    <li className="border-t border-line py-1.5 text-xs">
      <div className="flex items-baseline justify-between gap-2">
        <span className="text-text">{c.label}</span>
        <span className={`num shrink-0 ${state.className}`}>
          <span aria-hidden="true">{state.glyph} </span>{c.valuePct !== null ? `${c.valuePct}%` : ""}<span className="sr-only"> {state.word}</span>
        </span>
      </div>
      <details className="text-muted">
        <summary className="cursor-pointer">
          {c.valuePct !== null ? `${c.current} of ${c.reference} ${c.unit}${c.currentOn ? `, ${formatShortDate(c.currentOn)}` : ""}` : c.missing}
        </summary>
        <p className="mt-1">{c.formula}</p>
        {editable && !card.closed && (
          <label className="mt-1 flex items-center gap-2">Target %
            <input type="number" min={50} max={120} value={target} onChange={(e) => setTarget(e.target.value)}
              className="num w-16 rounded border border-line bg-bg px-1.5 py-0.5 text-text" />
            <button type="button" className="rounded border border-line px-2 py-0.5 hover:border-volt" disabled={actions.setTarget.isPending || Number(target) === c.targetPct}
              onClick={() => actions.setTarget.mutate({ caseId: card.caseId, criterionId: c.id, targetPct: Number(target) })}>Save</button>
          </label>
        )}
      </details>
    </li>
  );
}

function SignOff({ card, signOffAs, actions }: { card: RtpCard; signOffAs: string | null; actions: Actions }) {
  const s = card.signOff;
  const mine = signOffAs === "Physio" ? s.physioUtc : signOffAs === "Performance" ? s.performanceUtc : null;
  return (
    <div className="mt-2 rounded-lg border border-line p-2 text-xs">
      <p className="text-muted">Return to performance is a shared decision:</p>
      <ul className="mt-1 space-y-0.5">
        <li>{s.physioUtc ? "✓" : "○"} Physio {s.physioUtc && <span className="text-muted">({formatShortDate(s.physioUtc.slice(0, 10))})</span>}</li>
        <li>{s.performanceUtc ? "✓" : "○"} Head of performance {s.performanceUtc && <span className="text-muted">({formatShortDate(s.performanceUtc.slice(0, 10))})</span>}</li>
      </ul>
      {signOffAs && !mine && (
        <button type="button" disabled={actions.signOff.isPending} onClick={() => actions.signOff.mutate(card.caseId)}
          className="mt-2 w-full rounded-md border border-volt/60 px-2 py-1.5 text-text hover:bg-volt/10">
          Sign off as {signOffAs === "Physio" ? "physio" : "head of performance"}
        </button>
      )}
    </div>
  );
}

function CaseCard({ card, board, actions }: { card: RtpCard; board: RtpBoard; actions: Actions }) {
  const draggable = board.canMove && !card.closed && card.dataAvailability === "Available";
  const { attributes, listeners, setNodeRef, transform, isDragging } = useDraggable({ id: `case:${card.caseId}`, disabled: !draggable });
  const style = transform ? { transform: `translate(${transform.x}px, ${transform.y}px)` } : undefined;
  const met = card.criteria.filter((c) => c.met).length;
  return (
    <article ref={setNodeRef} style={style} className={`rounded-xl border bg-surface p-3 ${isDragging ? "z-10 border-volt shadow-lg" : "border-line"} ${card.closed ? "opacity-70" : ""}`}>
      <header className="flex items-start justify-between gap-2">
        <div>
          <Link to={`/players/${card.athleteId}`} className="font-semibold hover:underline"><span className="num mr-1 text-muted">{card.shirtNumber}</span>{card.name}</Link>
          <p className="text-xs text-muted">{card.positionLabel} · {card.closed ? `returned ${card.injury?.returnedOn ? formatShortDate(card.injury.returnedOn) : ""}` : `${card.daysInStage} d in stage`}</p>
        </div>
        {draggable && <button type="button" {...listeners} {...attributes} aria-label={`Move ${card.name}`} className="cursor-grab rounded px-1 text-muted hover:text-text">⠿</button>}
      </header>
      {card.dataAvailability === "NotConsented" ? (
        <p className="mt-2 text-xs text-muted">Health & medical consent is off, so no injury details are shown.</p>
      ) : (
        <>
          {card.injury && (
            <p className="mt-1 text-xs text-muted">{card.injury.type} ({card.injury.severity.toLowerCase()}), day {card.injury.daysSinceInjury}
              {card.injury.expectedReturn && !card.closed && ` · expected back ${formatShortDate(card.injury.expectedReturn)}`}</p>
          )}
          {card.injury?.notes && <p className="mt-1 text-[11px] text-nodata">Notes (medical staff only): {card.injury.notes}</p>}
          <p className="mt-2 text-[11px] uppercase tracking-wider text-muted">Staff-set criteria · {met} of {card.criteria.length} met</p>
          <ul>{card.criteria.map((c) => <Criterion key={c.id} c={c} card={card} editable={board.canMove} actions={actions} />)}</ul>
          {card.injury && <ChronicCurve points={card.chronicCurve} preInjury={card.preInjuryChronicAu} injuryDate={card.injury.dateOfInjury} />}
          {card.stage === "ReturnToSport" && !card.closed && <SignOff card={card} signOffAs={board.signOffAs} actions={actions} />}
          {draggable && (
            <label className="mt-2 flex items-center gap-2 text-xs text-muted">Move to
              <select value={card.stage} onChange={(e) => actions.move.mutate({ caseId: card.caseId, stage: e.target.value })}
                className="flex-1 rounded border border-line bg-bg px-1.5 py-1 text-text">
                {board.stages.filter((s) => s.key !== "ReturnToPerformance").map((s) => <option key={s.key} value={s.key}>{s.title}</option>)}
              </select>
            </label>
          )}
        </>
      )}
    </article>
  );
}

function Column({ stage, cards, board, actions }: { stage: RtpBoard["stages"][number]; cards: RtpCard[]; board: RtpBoard; actions: Actions }) {
  const { setNodeRef, isOver } = useDroppable({ id: `stage:${stage.key}` });
  return (
    <section ref={setNodeRef} aria-label={stage.title}
      className={`flex min-h-48 w-64 shrink-0 flex-col gap-2 rounded-xl border p-2 xl:w-auto xl:min-w-0 xl:flex-1 ${isOver ? "border-volt bg-volt/5" : "border-line/60"}`}>
      <header className="px-1">
        <h2 className="display text-lg uppercase">{stage.title} <span className="num text-sm text-muted">{cards.length}</span></h2>
        <p className="text-[11px] text-muted">{stage.description}</p>
      </header>
      {cards.map((c) => <CaseCard key={c.caseId} card={c} board={board} actions={actions} />)}
    </section>
  );
}

/** /rtp: the return-to-play board, for the medical team and the head of performance. */
export default function RtpPage() {
  const actions = useBoard();
  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 4 } }), useSensor(KeyboardSensor));
  if (actions.board.isPending) return <Loading label="Loading the return-to-play board" />;
  if (actions.board.isError) return <QueryError error={actions.board.error} />;
  const board = actions.board.data;
  const onDragEnd = (event: DragEndEvent) => {
    const caseId = Number(String(event.active.id).split(":")[1]);
    const stage = event.over ? String(event.over.id).split(":")[1] : undefined;
    const card = board.cases.find((c) => c.caseId === caseId);
    if (card && stage && stage !== card.stage) actions.move.mutate({ caseId, stage });
  };
  const error = actions.move.error ?? actions.signOff.error ?? actions.setTarget.error;
  return (
    <div className="space-y-4">
      <header>
        <h1 className="display text-4xl uppercase">Return to play</h1>
        <p className="max-w-3xl text-sm text-muted">{board.criteriaNote} Stages follow the return-to-sport continuum (Ardern et al. 2016) and control → chaos running (Taberner et al. 2019).</p>
      </header>
      {error && <p role="alert" className="rounded-lg border border-caution/50 bg-caution/10 px-3 py-2 text-sm">{error.message}</p>}
      <DndContext sensors={sensors} onDragEnd={onDragEnd}>
        <div className="flex gap-3 overflow-x-auto pb-2">
          {board.stages.map((s) => <Column key={s.key} stage={s} cards={board.cases.filter((c) => c.stage === s.key)} board={board} actions={actions} />)}
        </div>
      </DndContext>
    </div>
  );
}
