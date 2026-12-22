import { useState } from "react";
import { useParams } from "react-router";
import { Big, ErrorText, PrivacyNotice, WhoSees } from "./ConsentForm";
import { CONSENT_ORDER, CONSENT_TEXT, NOTICE, type ConsentType } from "./consentCopy";
import { PhoneShell } from "./JoinPage";
import { useGuardian, useGuardianDecision } from "./api";

/**
 * /guardian/:token: a parent or guardian confirms (or not) what an under-18 asked for (POPIA ss34–35). They can say
 * yes or no to each request and switch off anything that is on, but never switch on something the athlete didn't ask
 * for: the athlete's own "no" stands (the API enforces the same rule).
 */
export default function GuardianPage() {
  const { token = "" } = useParams();
  const view = useGuardian(token);
  const decide = useGuardianDecision(token);
  const [edits, setEdits] = useState<Partial<Record<ConsentType, boolean>>>({});

  if (view.isPending) return <PhoneShell><p className="text-muted">Loading…</p></PhoneShell>;
  if (decide.isSuccess) {
    return (
      <PhoneShell>
        <h1 className="display text-5xl leading-none font-extrabold uppercase">Thank you</h1>
        <p className="mt-2 text-muted">Your choices are saved, and this link has now been used. {decide.data.athleteFirstName} can switch anything off at any time in the app.</p>
        <p className="mt-2 text-muted">{NOTICE.guardianChanges}</p>
      </PhoneShell>
    );
  }
  if (view.isError) {
    return <PhoneShell><h1 className="display text-5xl leading-none font-extrabold uppercase">Link not valid</h1><p className="mt-2 text-muted">{view.error.message}</p></PhoneShell>;
  }
  const v = view.data;
  const name = v.athleteFirstName;
  const choice = (type: ConsentType) => v.choices.find((c) => c.type === type);
  // Consent is an active choice: a request has no answer until the guardian gives one. What is on stays on unless
  // the guardian switches it off; what nobody asked for stays off.
  const decision = (type: ConsentType) => edits[type] ?? (choice(type)?.pending ? undefined : !!choice(type)?.granted);
  const undecided = CONSENT_ORDER.filter((t) => decision(t) === undefined);
  const decisions = Object.fromEntries(CONSENT_ORDER.map((t) => [t, decision(t) ?? false]));

  return (
    <PhoneShell>
      <div className="space-y-5">
        <p className="text-sm uppercase tracking-widest text-muted">{v.clubName}</p>
        <h1 className="display text-5xl leading-none font-extrabold uppercase">Hello {v.guardianName}</h1>
        <p className="text-muted">
          {name} is under 18, so the club needs your consent before collecting health, wellness or performance data. You can confirm or refuse what {name} asked for, and switch off anything that is on.
        </p>
        <p className="rounded-xl border border-volt/40 bg-volt/5 p-3 text-text">{NOTICE.selection}</p>
        <PrivacyNotice version={v.consentVersion} />
        <WhoSees />
        <ul className="space-y-3">
          {CONSENT_ORDER.map((type) => {
            const c = choice(type);
            return (
              <li key={type} className="rounded-xl border border-line p-3">
                <div className="flex items-center justify-between gap-3">
                  <span className="font-semibold">{CONSENT_TEXT[type].title}</span>
                  {c?.pending ? (
                    <span className="flex shrink-0 gap-1" role="group" aria-label={`Your answer for ${CONSENT_TEXT[type].title}`}>
                      {[true, false].map((yes) => (
                        <button key={String(yes)} type="button" aria-pressed={decision(type) === yes} onClick={() => setEdits((x) => ({ ...x, [type]: yes }))}
                          className={`rounded-lg border px-3 py-2 text-sm ${decision(type) === yes ? "border-volt text-text" : "border-line text-muted"}`}>{yes ? "Yes" : "No"}</button>
                      ))}
                    </span>
                  ) : c?.granted ? (
                    <input type="checkbox" role="switch" aria-label={`${CONSENT_TEXT[type].title} on`} checked={decision(type) ?? true}
                      onChange={(e) => setEdits((x) => ({ ...x, [type]: e.target.checked }))} className="h-6 w-11 accent-volt" />
                  ) : null}
                </div>
                <p className={`mt-1 text-xs ${c?.pending ? "text-tracking" : "text-muted"}`}>
                  {c?.pending ? `${name} asked for this: your answer?` : c?.granted ? "On. You can switch it off." : `Off: ${name} hasn't asked for this.`}
                </p>
                <details className="mt-1 text-sm text-muted">
                  <summary className="cursor-pointer text-xs text-tracking">What {name} was told</summary>
                  <p className="mt-1">{CONSENT_TEXT[type].what}</p>
                  <p className="mt-1"><span className="text-text">If the answer is no:</span> {CONSENT_TEXT[type].ifNo}</p>
                </details>
              </li>
            );
          })}
        </ul>
        <p className="text-xs text-muted">{NOTICE.guardianChanges}</p>
        <ErrorText error={decide.error} />
        <Big disabled={decide.isPending || undecided.length > 0} onClick={() => decide.mutate(decisions)}>
          {undecided.length > 0 ? `Answer ${undecided.length === 1 ? "the request" : `all ${undecided.length} requests`} first` : "Confirm my choices"}
        </Big>
      </div>
    </PhoneShell>
  );
}
