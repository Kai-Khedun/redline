import { useState, type ReactNode } from "react";
import type { ConsentChoice } from "../../api/types";
import { CONSENT_ORDER, CONSENT_TEXT, NOTICE, WHO_SEES, type ConsentType } from "./consentCopy";

// The privacy notice and the consent toggles, shared by onboarding (/join), the guardian page and the athlete's
// Consent Centre (/me/privacy), so the wording and the rules shown never drift apart.

export const stamp = (iso: string | null | undefined) => (iso ? new Date(iso).toLocaleDateString("en-ZA", { day: "numeric", month: "short", year: "numeric" }) : "");

/** A primary action button sized for thumbs. */
export function Big({ children, disabled, onClick, kind = "primary" }: { children: ReactNode; disabled?: boolean; onClick: () => void; kind?: "primary" | "quiet" }) {
  return (
    <button type="button" disabled={disabled} onClick={onClick}
      className={`min-h-14 w-full text-lg ${kind === "primary" ? "btn" : "btn-quiet"}`}>
      {children}
    </button>
  );
}

/** Why a form didn't go through. A 403 ("not for your role", or the public demo saving nothing) is an answer, not a fault. */
export function ErrorText({ error }: { error: { message: string; status?: number } | null }) {
  if (!error) return null;
  const tone = error.status === 403 ? "border-white/13 bg-white/6" : "border-flag/40 bg-flag/10";
  return <p role="alert" className={`rounded-xl border px-4 py-3 text-sm text-text ${tone}`}>{error.message}</p>;
}

/** The POPIA s18 notice: who is responsible, sources, why, what's optional, where, how long, rights. */
export function PrivacyNotice({ version, open = false }: { version: string; open?: boolean }) {
  const rows: [string, string][] = [
    ["Who is responsible", NOTICE.who],
    ["Where it comes from", NOTICE.sources],
    ["Why we collect it", NOTICE.why],
    ["What's optional", NOTICE.optional],
    ["Where it's stored", NOTICE.where],
    ["How long we keep it", NOTICE.retention],
    ["Your rights", NOTICE.rights],
  ];
  return (
    <details open={open} className="glass rounded-2xl p-4 text-sm">
      <summary className="cursor-pointer font-semibold">Privacy notice (version {version})</summary>
      <dl className="mt-3 space-y-3 text-muted">
        {rows.map(([title, text]) => <div key={title}><dt className="text-text">{title}</dt><dd>{text}</dd></div>)}
      </dl>
    </details>
  );
}

/** Who sees what: the same rules the API enforces. */
export function WhoSees({ open = false }: { open?: boolean }) {
  return (
    <details open={open} className="glass rounded-2xl p-4 text-sm">
      <summary className="cursor-pointer font-semibold">Who sees what</summary>
      <ul className="mt-3 space-y-2 text-muted">
        {WHO_SEES.map((w) => <li key={w.role}><span className="text-text">{w.role}:</span> {w.sees}</li>)}
      </ul>
    </details>
  );
}

export interface GuardianInput { name: string; email: string; relationship: string }

interface ConsentFormProps {
  isMinor: boolean;
  version: string;
  choices: ConsentChoice[];
  hasGuardian: boolean;
  guardianLink: string | null;
  saving: boolean;
  error: { message: string } | null;
  saveLabel: string;
  onSave: (choices: Record<ConsentType, boolean>, guardian: GuardianInput | null) => void;
  /** Open "who sees what" from the start (the Consent Centre). */
  whoSeesOpen?: boolean;
}

/** The five toggles, each with "what this means" and "if you say no", plus the under-18 guardian rule. */
export function ConsentForm({ isMinor, version, choices: saved, hasGuardian, guardianLink, saving, error, saveLabel, onSave, whoSeesOpen = false }: ConsentFormProps) {
  const current = Object.fromEntries(saved.map((c) => [c.type, c.granted || c.pending])) as Record<ConsentType, boolean>;
  const [choices, setChoices] = useState<Record<ConsentType, boolean>>(current);
  const [guardian, setGuardian] = useState<GuardianInput>({ name: "", email: "", relationship: "" });
  const needsGuardianForm = isMinor && !hasGuardian && CONSENT_ORDER.some((t) => choices[t] && !saved.find((c) => c.type === t)?.granted);

  return (
    <div className="space-y-5">
      <p className="rounded-2xl border border-volt/40 bg-volt/5 p-4 text-lg text-text">{NOTICE.selection}</p>
      {isMinor && <p className="rounded-2xl border border-tracking/40 bg-tracking/5 p-4 text-sm">{NOTICE.minors}</p>}
      <PrivacyNotice version={version} />
      <WhoSees open={whoSeesOpen} />

      <ul className="space-y-3">
        {CONSENT_ORDER.map((type) => {
          const text = CONSENT_TEXT[type];
          const choice = saved.find((c) => c.type === type);
          return (
            <li key={type} className="glass rounded-2xl p-4">
              <label className="flex items-center justify-between gap-3">
                <span className="text-lg font-medium">{text.title}</span>
                <input type="checkbox" role="switch" checked={choices[type]} onChange={(e) => setChoices((c) => ({ ...c, [type]: e.target.checked }))}
                  className="switch" aria-describedby={`${type}-what`} />
              </label>
              <p className="mt-1 text-xs text-muted">
                {choices[type] !== current[type] ? "Not saved yet."
                  : choice?.pending ? "Waiting for your guardian to confirm."
                  : choice?.givenBy ? `${choice.granted ? "On" : "Off"} since ${stamp(choice.since)}${choice.givenBy === "Guardian" ? ", confirmed by your guardian" : ""}.`
                  : "Not chosen yet."}
              </p>
              <details className="mt-1 text-sm text-muted" id={`${type}-what`}>
                <summary className="cursor-pointer text-xs text-tracking">What this means</summary>
                <p className="mt-1">{text.what}</p>
                <p className="mt-1"><span className="text-text">If you say no:</span> {text.ifNo}</p>
              </details>
            </li>
          );
        })}
      </ul>

      {needsGuardianForm && (
        <fieldset className="glass space-y-3 rounded-2xl p-4">
          <legend className="px-1 text-sm font-semibold">Your parent or guardian</legend>
          {(["name", "email", "relationship"] as const).map((field) => (
            <label key={field} className="block text-sm text-muted">
              {field === "name" ? "Full name" : field === "email" ? "Email" : "Relationship to you"}
              <input type={field === "email" ? "email" : "text"} value={guardian[field]} onChange={(e) => setGuardian((g) => ({ ...g, [field]: e.target.value }))}
                className="field mt-1 w-full text-base" />
            </label>
          ))}
        </fieldset>
      )}

      <ErrorText error={error} />
      {guardianLink && (
        <div className="rounded-2xl border border-tracking/40 bg-tracking/5 p-4 text-sm">
          <p className="text-text">Your guardian needs to confirm. In a real club this link is emailed to them; in the demo you can open it here.</p>
          <a href={guardianLink} target="_blank" rel="noreferrer" className="mt-2 inline-block break-all text-tracking underline">Open the guardian's page</a>
        </div>
      )}
      <Big disabled={saving} onClick={() => onSave(choices, needsGuardianForm ? guardian : null)}>{saveLabel}</Big>
    </div>
  );
}
