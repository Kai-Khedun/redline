import { Suspense, lazy, useState } from "react";
import { useParams } from "react-router";
import type { Onboarding } from "../../api/types";

// The Card Mint (and its animation library) loads only when the athlete reaches it.
const CardMintStep = lazy(() => import("./CardMint").then((m) => ({ default: m.CardMintStep })));
import { Baselines, CheckIn, Consent, Device, Health, Profile, Welcome } from "./Steps";
import { useOnboarding } from "./api";

const TITLES: Record<string, string> = {
  Welcome: "Welcome", Consent: "Privacy", GuardianConsent: "Guardian", Profile: "Profile", HealthScreen: "Health",
  BaselineTests: "Tests", DevicePairing: "Vest", CheckinSetup: "Check-in", CardMint: "Card",
};

const DONE = new Set(["Complete", "NotRequired"]);

/** Mobile-first wrapper for the athlete's and guardian's links: no staff navigation, big touch targets. */
export function PhoneShell({ children }: { children: React.ReactNode }) {
  return (
    <div className="flex min-h-screen flex-col">
      <div aria-hidden="true" className="night" />
      <main className="mx-auto w-full max-w-md flex-1 px-4 pb-16 pt-6">{children}</main>
      <footer className="mx-auto max-w-md px-4 pb-6 text-center text-[11px] text-muted">Redline demo: fictional club and athletes. Data stays in this demo.</footer>
    </div>
  );
}

/** The step bar: done steps can be revisited, the current one is highlighted. */
function Progress({ state, viewing, onPick }: { state: Onboarding; viewing: string; onPick: (step: string) => void }) {
  const steps = state.steps.filter((s) => s.step !== "GuardianConsent" || state.isMinor);
  return (
    <nav aria-label="Onboarding steps" className="mb-6">
      <ol className="flex gap-1">
        {steps.map((s) => {
          const done = DONE.has(s.state);
          const current = s.step === viewing;
          const reachable = done || s.step === state.nextStep || s.state === "WaitingForGuardian" || s.state === "InProgress";
          return (
            <li key={s.step} className="flex-1">
              <button type="button" disabled={!reachable || s.step === "GuardianConsent"} onClick={() => onPick(s.step)}
                aria-current={current ? "step" : undefined} aria-label={`${TITLES[s.step]}: ${s.state}`}
                className={`h-1.5 w-full rounded-full ${current ? "bg-volt shadow-[0_0_12px_var(--color-volt)]" : done ? "bg-tracking/70" : s.state === "WaitingForGuardian" ? "bg-caution/70" : "bg-white/12"}`} />
            </li>
          );
        })}
      </ol>
      <p className="mt-2 text-xs text-muted">{TITLES[viewing]} · step {steps.findIndex((s) => s.step === viewing) + 1} of {steps.length}</p>
    </nav>
  );
}

/** /join/:token: the athlete's onboarding (brief §4.5), opened from a magic link. */
export default function JoinPage() {
  const { token = "" } = useParams();
  const onboarding = useOnboarding(token);
  const [picked, setPicked] = useState<string | null>(null);

  if (onboarding.isPending) return <PhoneShell><p className="text-muted">Loading…</p></PhoneShell>;
  if (onboarding.isError) {
    return (
      <PhoneShell>
        <h1 className="display text-5xl leading-none font-extrabold uppercase">Link not valid</h1>
        <p className="mt-2 text-muted">{onboarding.error.message}</p>
      </PhoneShell>
    );
  }
  const state = onboarding.data;
  const order = state.steps.map((s) => s.step);
  // Show what was picked; else the next step to do; when everything is done, the card.
  const viewing = picked ?? state.nextStep ?? "CardMint";
  const next = () => {
    const after = order.slice(order.indexOf(viewing) + 1).find((s) => !DONE.has(state.steps.find((x) => x.step === s)?.state ?? ""));
    setPicked(after ?? null);
  };
  const props = { token, state };
  const waitingForGuardian = viewing === "GuardianConsent";

  return (
    <PhoneShell>
      <Progress state={state} viewing={viewing} onPick={setPicked} />
      <div key={viewing} className="rise">
        {viewing === "Welcome" && <Welcome {...props} />}
        {viewing === "Consent" && <Consent {...props} />}
        {waitingForGuardian && (
          <div className="space-y-4">
            <h2 className="display text-5xl leading-none font-extrabold uppercase">Waiting for your guardian</h2>
            <p className="text-muted">We've asked {state.consent.guardian?.name ?? "your guardian"} to confirm your choices. You can carry on with the steps that don't need them.</p>
            <button type="button" onClick={next} className="btn-quiet min-h-14 w-full text-lg">Carry on</button>
          </div>
        )}
        {viewing === "Profile" && <Profile {...props} />}
        {viewing === "HealthScreen" && <Health {...props} onSkip={next} />}
        {viewing === "BaselineTests" && <Baselines {...props} />}
        {viewing === "DevicePairing" && <Device {...props} onSkip={next} />}
        {viewing === "CheckinSetup" && <CheckIn {...props} onSkip={next} />}
        {viewing === "CardMint" && <Suspense fallback={<p className="text-muted">Getting your card…</p>}><CardMintStep token={token} /></Suspense>}
      </div>
      {picked && DONE.has(state.steps.find((s) => s.step === picked)?.state ?? "") && (
        <button type="button" onClick={() => setPicked(null)} className="mt-4 w-full text-center text-sm text-tracking underline">
          {state.nextStep ? `Back to ${TITLES[state.nextStep]}` : "Back to my card"}
        </button>
      )}
    </PhoneShell>
  );
}
