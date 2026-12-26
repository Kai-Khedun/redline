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

/** The last step: two people sign, each after asking the player. Its sizes follow the text size it is given. */
export function SignOff({ card, signOffAs, actions, className }: { card: RtpCard; signOffAs: string | null; actions: Actions; className: string }) {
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
    <div className={className}>
      <p className="text-muted">Going back to playing is a shared decision, with {firstName}:</p>
      <ul className="mt-[0.7em] space-y-[0.5em]">
        <li>{s.physioUtc ? "✓" : "○"} Physio {s.physioUtc && <span className="text-muted">({formatShortDate(s.physioUtc.slice(0, 10))})</span>}
          {s.physioPlayerView && <span className="block pl-3 text-muted">{firstName} told the physio: {said(s.physioPlayerView)}</span>}
          {s.physioNote && <span className="block pl-3 text-muted">“{s.physioNote}”</span>}</li>
        <li>{s.performanceUtc ? "✓" : "○"} Head of performance {s.performanceUtc && <span className="text-muted">({formatShortDate(s.performanceUtc.slice(0, 10))})</span>}
          {s.performancePlayerView && <span className="block pl-3 text-muted">{firstName} told the head of performance: {said(s.performancePlayerView)}</span>}
          {s.performanceNote && <span className="block pl-3 text-muted">“{s.performanceNote}”</span>}</li>
      </ul>
      {signOffAs && !mine && (
        <form className="mt-[1.2em] space-y-[1.2em]" onSubmit={(e) => { e.preventDefault(); actions.signOff.mutate({ caseId: card.caseId, playerView: view, note }); }}>
          <fieldset>
            <legend className="text-muted">Ask {firstName} first: how do they feel about returning?</legend>
            <div className="mt-[0.6em] flex flex-wrap gap-[0.5em]">
              {PLAYER_VIEWS.map((v) => (
                <label key={v.key} className={`cursor-pointer rounded-full px-[1em] py-[0.55em] has-focus-visible:outline-2 has-focus-visible:outline-volt ${view === v.key ? "glass-lit text-text" : "glass text-muted hover:text-text"}`}>
                  <input type="radio" name={`view-${card.caseId}`} value={v.key} checked={view === v.key} onChange={() => setView(v.key)} className="sr-only" />
                  {v.label}
                </label>
              ))}
            </div>
          </fieldset>
          {notReady && (
            <p role="status" className="rounded-xl border border-caution/50 bg-caution/10 px-[1em] py-[0.7em] text-text">
              Then it isn't time to sign off: talk with {firstName} again first. A player who doesn't feel ready isn't overruled by two signatures.
            </p>
          )}
          <label className="block text-muted">
            {needsReason
              ? `Reason for signing off${unmet.length > 0 ? ` with ${unmet.length} criteri${unmet.length === 1 ? "on" : "a"} not met` : ""}${view === "NotSure" ? ` while ${firstName} isn't sure` : ""} (required)`
              : "Note (optional)"}
            <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={2} maxLength={500}
              className="field mt-[0.5em] block w-full" />
          </label>
          <button type="submit" disabled={actions.signOff.isPending || view === "" || notReady || (needsReason && note.trim().length < MIN_REASON)}
            className="btn w-full">
            Sign off as {signOffAs === "Physio" ? "physio" : "head of performance"}
          </button>
        </form>
      )}
    </div>
  );
}
