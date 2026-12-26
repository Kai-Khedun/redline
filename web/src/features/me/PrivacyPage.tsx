import { Loading, Panel, QueryError } from "../../ui/Panel";
import { Stage } from "../../ui/Stage";
import { ConsentForm, stamp } from "../onboarding/ConsentForm";
import { CONSENT_TEXT, type ConsentType } from "../onboarding/consentCopy";
import { useConsentCentre, useSetConsent } from "./api";

const GIVEN_BY: Record<string, string> = { Self: "you", Guardian: "your guardian" };

/**
 * /me/privacy: the Consent Centre (brief §4.6). The same toggles and wording as onboarding, who sees what, and the
 * full history of every decision. Something switched off stops for every staff view as soon as it is saved.
 */
export default function PrivacyPage() {
  const centre = useConsentCentre();
  const save = useSetConsent();
  if (centre.isPending) return <Loading label="Loading your privacy choices" />;
  if (centre.isError) return <QueryError error={centre.error} />;
  const c = centre.data;
  return (
    <div className="mx-auto max-w-6xl space-y-5 pb-10">
      <Stage title="My privacy" lead="Change any choice at any time, then press Save changes. What you switch off stops as soon as it's saved." />
      {c.turnedEighteen && (
        <div role="status" className="rounded-2xl border border-caution/50 bg-caution/10 p-5">
          <p className="font-semibold">You're 18 now: these choices are yours.</p>
          <p className="mt-1 text-muted">
            The choices your parent or guardian made for you no longer count, so each one is off until you choose. What happens when
            something is off is written under each choice. Pick what you're happy with below and save.
          </p>
        </div>
      )}
      <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_24rem]">
        {/* Keyed by the saved state so the toggles reset to what the server holds after each save. */}
        <ConsentForm key={JSON.stringify(c.choices)} isMinor={c.isMinor} version={c.consentVersion} choices={c.choices} hasGuardian={!!c.guardian}
          guardianLink={c.guardianLink ?? null} saving={save.isPending} error={save.error} saveLabel="Save changes"
          onSave={(choices, guardian) => save.mutate({ choices, guardian })} whoSeesOpen />
        <Panel title="History">
          {c.history.length === 0 ? <p className="text-sm text-muted">No decisions yet.</p> : (
            <ol className="space-y-1.5 text-sm">
              {c.history.map((h, i) => (
                <li key={`${h.timestampUtc}-${h.type}-${i}`} className="flex justify-between gap-3 border-t border-white/8 pt-1.5">
                  <span><span className={h.granted ? "text-ready" : "text-muted"}>{h.granted ? "On" : "Off"}</span> · {CONSENT_TEXT[h.type as ConsentType]?.title ?? h.type}</span>
                  <span className="text-right text-xs text-muted">{stamp(h.timestampUtc)}, by {GIVEN_BY[h.givenBy] ?? h.givenBy} · v{h.version}</span>
                </li>
              ))}
            </ol>
          )}
        </Panel>
      </div>
    </div>
  );
}
