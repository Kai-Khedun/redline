import { useState } from "react";
import type { RtpCard } from "../../api/types";
import { formatShortDate } from "../../ui/format";
import type { Actions } from "./useBoard";

/** The player's answers to "how do you feel about returning?" (asked before signing; Ardern et al. 2016). */
const PLAYER_VIEWS: { key: string; label: string }[] = [
  { key: "Ready", label: "Feels ready" },
  { key: "NotSure", label: "Not sure yet" },
  { key: "NotReady", label: "Doesn't feel ready" },
];

/** Shortest reason the API accepts: a sentence, not a tick. */
const MIN_REASON = 15;

/** The last step: two people sign, each after asking the player. */
export function SignOff({ card, signOffAs, actions }: { card: RtpCard; signOffAs: string | null; actions: Actions }) {
  const s = card.signOff;
  const mine = signOffAs === "Physio" ? s.physioUtc : signOffAs === "Performance" ? s.performanceUtc : null;
  const [view, setView] = useState<string>("");
  const [note, setNote] = useState("");
  const firstName = card.name.split(" ")[0];
  const unmet = card.criteria.filter((c) => c.met !== true);
  const needsReason = unmet.length > 0 || view === "NotSure";
  const notReady = view === "NotReady";
  const said = (key: string | null) => PLAYER_VIEWS.find((v) => v.key === key)?.label.toLowerCase();
  return (
    <div className="mt-2 rounded-lg border border-line p-2 text-xs">
      <p className="text-muted">Going back to playing is a shared decision, with {firstName}:</p>
      <ul className="mt-1 space-y-0.5">
        <li>{s.physioUtc ? "✓" : "○"} Physio {s.physioUtc && <span className="text-muted">({formatShortDate(s.physioUtc.slice(0, 10))})</span>}
          {s.physioPlayerView && <span className="block pl-3 text-muted">{firstName} told the physio: {said(s.physioPlayerView)}</span>}
          {s.physioNote && <span className="block pl-3 text-muted">“{s.physioNote}”</span>}</li>
        <li>{s.performanceUtc ? "✓" : "○"} Head of performance {s.performanceUtc && <span className="text-muted">({formatShortDate(s.performanceUtc.slice(0, 10))})</span>}
          {s.performancePlayerView && <span className="block pl-3 text-muted">{firstName} told the head of performance: {said(s.performancePlayerView)}</span>}
          {s.performanceNote && <span className="block pl-3 text-muted">“{s.performanceNote}”</span>}</li>
      </ul>
      {signOffAs && !mine && (
        <form className="mt-2 space-y-2" onSubmit={(e) => { e.preventDefault(); actions.signOff.mutate({ caseId: card.caseId, playerView: view, note }); }}>
          <fieldset>
            <legend className="text-muted">Ask {firstName} first: how do they feel about returning?</legend>
            <div className="mt-1 flex flex-wrap gap-1">
              {PLAYER_VIEWS.map((v) => (
                <label key={v.key} className={`cursor-pointer rounded border px-2 py-1 ${view === v.key ? "border-volt text-text" : "border-line text-muted"}`}>
                  <input type="radio" name={`view-${card.caseId}`} value={v.key} checked={view === v.key} onChange={() => setView(v.key)} className="sr-only" />
                  {v.label}
                </label>
              ))}
            </div>
          </fieldset>
          {notReady && (
            <p role="status" className="rounded border border-caution/50 bg-caution/10 px-2 py-1.5 text-text">
              Then it isn't time to sign off: talk with {firstName} again first. A player who doesn't feel ready isn't overruled by two signatures.
            </p>
          )}
          <label className="block text-muted">
            {needsReason
              ? `Reason for signing off${unmet.length > 0 ? ` with ${unmet.length} criteri${unmet.length === 1 ? "on" : "a"} not met` : ""}${view === "NotSure" ? ` while ${firstName} isn't sure` : ""} (required)`
              : "Note (optional)"}
            <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={2} maxLength={500}
              className="mt-1 block w-full rounded border border-line bg-bg px-1.5 py-1 text-text" />
          </label>
          <button type="submit" disabled={actions.signOff.isPending || view === "" || notReady || (needsReason && note.trim().length < MIN_REASON)}
            className="w-full rounded-md border border-volt/60 px-2 py-1.5 text-text hover:bg-volt/10 disabled:opacity-50">
            Sign off as {signOffAs === "Physio" ? "physio" : "head of performance"}
          </button>
        </form>
      )}
    </div>
  );
}
