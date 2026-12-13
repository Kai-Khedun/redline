import { useState } from "react";
import type { Onboarding } from "../../api/types";
import { BodyMap, REGIONS } from "./BodyMap";
import { Big, ConsentForm, ErrorText, stamp } from "./ConsentForm";
import { useStep } from "./api";

export { Big } from "./ConsentForm";

export interface StepProps {
  token: string;
  state: Onboarding;
}

/** Shown after a "yes" to a heart question, until the medical team records a doctor's clearance. */
export const SEE_THE_DOCTOR = "Thanks for telling us. Please see the club doctor before any maximal tests (sprints, 30-15 IFT, Yo-Yo). The medical team has been told.";

export function Welcome({ token, state }: StepProps) {
  const step = useStep(token, "welcome");
  return (
    <div className="space-y-6 text-center">
      <div className="mx-auto flex h-24 w-24 items-center justify-center rounded-full border-2 border-volt/60 bg-raised display text-3xl text-volt" aria-hidden="true">DB</div>
      <div>
        <p className="text-sm uppercase tracking-widest text-muted">{state.clubName}</p>
        <h1 className="display mt-2 text-5xl uppercase leading-none">You've been called up, {state.firstName}.</h1>
      </div>
      <p className="text-muted">About ten minutes: your privacy choices, a short profile, a few baseline tests, and then your Athlete Card.</p>
      <ErrorText error={step.error} />
      <Big disabled={step.isPending} onClick={() => step.mutate({})}>Let's go</Big>
    </div>
  );
}

export function Consent({ token, state }: StepProps) {
  const step = useStep(token, "consent");
  return (
    <div className="space-y-5">
      <h2 className="display text-3xl uppercase">Your data, your choice</h2>
      <ConsentForm isMinor={state.isMinor} version={state.consentVersion} choices={state.consent.choices} hasGuardian={!!state.consent.guardian}
        guardianLink={step.data?.consent.guardianLink ?? null} saving={step.isPending} error={step.error} saveLabel="Save my choices"
        onSave={(choices, guardian) => step.mutate({ choices, guardian })} />
    </div>
  );
}

const POSITIONS = [["GK", "Goalkeeper"], ["CB", "Centre-back"], ["FB", "Full-back"], ["CM", "Midfielder"], ["W", "Winger"], ["FW", "Forward"]] as const;

export function Profile({ token, state }: StepProps) {
  const step = useStep(token, "profile");
  const [p, setP] = useState({ ...state.profile });
  const input = "mt-1 w-full rounded-lg border border-line bg-bg px-3 py-2.5 text-base text-text";
  return (
    <div className="space-y-4">
      <h2 className="display text-3xl uppercase">About you</h2>
      <label className="block text-sm text-muted">Position
        <select value={p.position} onChange={(e) => setP({ ...p, position: e.target.value })} className={input}>
          {POSITIONS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
        </select>
      </label>
      <div className="text-sm text-muted">Date of birth
        <p className="num mt-1 rounded-lg border border-line/60 px-3 py-2.5 text-base text-text">{p.dateOfBirth}</p>
        <p className="mt-1 text-xs">From your club registration. If it's wrong, ask staff to correct it.</p>
      </div>
      <fieldset className="text-sm text-muted">
        <legend>Dominant foot</legend>
        <div className="mt-1 grid grid-cols-3 gap-2">
          {["Left", "Right", "Both"].map((f) => (
            <button key={f} type="button" aria-pressed={p.dominantFoot === f} onClick={() => setP({ ...p, dominantFoot: f })}
              className={`rounded-lg border py-2.5 text-base ${p.dominantFoot === f ? "border-volt text-text" : "border-line"}`}>{f}</button>
          ))}
        </div>
      </fieldset>
      <div className="grid grid-cols-2 gap-3">
        <label className="block text-sm text-muted">Height (cm){state.isMinor && <span className="block text-xs">from your growth tracker</span>}
          <input type="number" inputMode="decimal" value={p.heightCm} onChange={(e) => setP({ ...p, heightCm: Number(e.target.value) })} className={input} />
        </label>
        <label className="block text-sm text-muted">Body mass (kg)
          <input type="number" inputMode="decimal" value={p.massKg} onChange={(e) => setP({ ...p, massKg: Number(e.target.value) })} className={input} />
        </label>
      </div>
      <ErrorText error={step.error} />
      <Big disabled={step.isPending} onClick={() => step.mutate({ position: p.position, dateOfBirth: p.dateOfBirth, dominantFoot: p.dominantFoot, heightCm: p.heightCm, massKg: p.massKg })}>Save</Big>
    </div>
  );
}

// Heart questions follow the AHA 14-element screen (Maron et al. 2014, Circulation 130:1303–1334). They are a reason
// to see the doctor, never a diagnosis.
export const QUESTIONS: [string, string][] = [
  ["current-pain", "Do you have an injury or pain right now?"],
  ["surgery-2y", "Have you had surgery in the last 2 years?"],
  ["cardiac-symptoms", "During or just after exercise, have you ever fainted or nearly fainted, had chest pain or pressure, a racing or irregular heartbeat, or unusual shortness of breath?"],
  ["family-cardiac", "Has a close relative (parent, brother, sister, child) died suddenly or unexpectedly before 50, or been diagnosed with an inherited heart condition (e.g. cardiomyopathy, long QT, Marfan syndrome)?"],
  ["heart-told", "Has a doctor ever told you that you have a heart murmur, high blood pressure or a heart problem?"],
  ["medication", "Do you take any medication regularly?"],
  ["illness-2w", "Have you been ill in the last 2 weeks?"],
  ["concussion-12m", "Have you had a concussion in the last 12 months?"],
];

interface Injury { bodyRegion: string; side: string; year: number; kind: string }

export function Health({ token, state, onSkip }: StepProps & { onSkip: () => void }) {
  const step = useStep(token, "health");
  const [answers, setAnswers] = useState<Record<string, boolean>>({});
  const [injuries, setInjuries] = useState<Injury[]>([]);
  const year = Number(state.today.slice(0, 4));
  const health = state.consent.choices.find((c) => c.type === "HealthMedical");

  if (!state.healthAllowed) {
    return (
      <div className="space-y-4">
        <h2 className="display text-3xl uppercase">Health screen</h2>
        <p className="text-muted">{health?.pending ? "This step opens once your guardian has confirmed health & medical consent." : "You chose not to share health information, so this step is skipped. You can change that in your privacy choices."}</p>
        <Big kind="quiet" onClick={onSkip}>Continue</Big>
      </div>
    );
  }
  const toggleRegion = (key: string) =>
    setInjuries((list) => (list.some((i) => i.bodyRegion === key) ? list.filter((i) => i.bodyRegion !== key) : [...list, { bodyRegion: key, side: "Left", year, kind: "Muscle" }]));
  const update = (key: string, patch: Partial<Injury>) => setInjuries((list) => list.map((i) => (i.bodyRegion === key ? { ...i, ...patch } : i)));

  return (
    <div className="space-y-5">
      <h2 className="display text-3xl uppercase">Health screen</h2>
      <p className="text-sm text-muted">Only the club's medical team sees these answers. If something needs a follow-up, the medical team (doctor or physio) will talk to you: there are no wrong answers.</p>
      {state.medicalReviewOpen && <p role="status" className="rounded-xl border border-caution/50 bg-caution/10 p-3 text-sm text-text">{SEE_THE_DOCTOR}</p>}
      {state.healthCompletedUtc && <p className="text-xs text-muted">Last completed {stamp(state.healthCompletedUtc)}. Saving again adds a new screen.</p>}
      <ul className="space-y-2">
        {QUESTIONS.map(([key, text]) => (
          <li key={key} className="flex items-center justify-between gap-3 rounded-xl border border-line p-3 text-sm">
            <span>{text}</span>
            <span className="flex shrink-0 gap-1">
              {[true, false].map((v) => (
                <button key={String(v)} type="button" aria-pressed={answers[key] === v} onClick={() => setAnswers((a) => ({ ...a, [key]: v }))}
                  className={`rounded-lg border px-3 py-2 ${answers[key] === v ? "border-volt text-text" : "border-line text-muted"}`}>{v ? "Yes" : "No"}</button>
              ))}
            </span>
          </li>
        ))}
      </ul>
      <div>
        <h3 className="text-sm font-semibold">Earlier injuries</h3>
        <p className="text-xs text-muted">Tap where an earlier injury was (one that stopped you training or playing).</p>
        <BodyMap selected={injuries.map((i) => i.bodyRegion)} onPick={toggleRegion} />
        <ul className="mt-2 space-y-2">
          {injuries.map((i) => (
            <li key={i.bodyRegion} className="grid grid-cols-2 gap-2 rounded-xl border border-line p-2 text-sm sm:grid-cols-4">
              <span className="col-span-2 text-text sm:col-span-1">{REGIONS.find((r) => r.key === i.bodyRegion)?.label}</span>
              <select aria-label="Side" value={i.side} onChange={(e) => update(i.bodyRegion, { side: e.target.value })} className="rounded-lg border border-line bg-bg px-2 py-2">
                {["Left", "Right", "Central"].map((s) => <option key={s}>{s}</option>)}
              </select>
              <select aria-label="Kind" value={i.kind} onChange={(e) => update(i.bodyRegion, { kind: e.target.value })} className="rounded-lg border border-line bg-bg px-2 py-2">
                {["Muscle", "Tendon", "Ligament", "Bone", "Other"].map((s) => <option key={s}>{s}</option>)}
              </select>
              <input aria-label="Year" type="number" value={i.year} min={year - 30} max={year} onChange={(e) => update(i.bodyRegion, { year: Number(e.target.value) })}
                className="rounded-lg border border-line bg-bg px-2 py-2" />
            </li>
          ))}
        </ul>
      </div>
      <ErrorText error={step.error} />
      <Big disabled={step.isPending || Object.keys(answers).length < QUESTIONS.length} onClick={() => step.mutate({ answers, injuries })}>
        {Object.keys(answers).length < QUESTIONS.length ? `Answer all ${QUESTIONS.length} questions` : "Save health screen"}
      </Big>
    </div>
  );
}

const TESTS: Record<string, { label: string; how: string }> = {
  Cmj: { label: "Countermovement jump", how: "Three jumps about 1 min apart, hands on hips throughout, land on the same spot with straight legs; we keep the highest (cm). Note the device (mat, force plate or app) and compare like with like." },
  Sprint10: { label: "10 m sprint", how: "Standing start 0.5 m behind the first gate. Recorded as the 10 m split of your 30 m sprint. Best of 2–3 runs, 2–3 min rest between." },
  Sprint30: { label: "30 m sprint", how: "Same run as the 10 m: your time at the 30 m gate. Best of 2–3 runs, 2–3 min rest between." },
  MaxSpeed: { label: "Maximal sprint speed", how: "A flying 10–20 m at full speed after a build-up. Fastest split, in m/s. Best of 2–3 runs, 2–3 min rest between." },
  Ift3015: { label: "30-15 Intermittent Fitness Test", how: "30 s runs with 15 s walking, 0.5 km/h faster each stage. Your last completed stage is V_IFT (km/h)." },
  YoYoIr1: { label: "Yo-Yo IR1 (instead of the 30-15 IFT)", how: "2 × 20 m shuttles with 10 s active recovery, faster each level. Total distance in metres (a multiple of 40)." },
  RestingHr: { label: "Resting heart rate", how: "On waking, lying still for 1 minute. Beats per minute." },
  MorningHrv: { label: "Morning HRV", how: "On waking, seated, breathe normally for 1–5 minutes with your HRV app. Enter RMSSD in ms." },
};

const CONSENT_LABEL: Record<string, string> = { GpsPerformance: "GPS & performance", HrvWellness: "HRV & wellness" };

/** Maximal efforts that wait for the doctor after a heart "yes" (the API enforces the same list). */
const MAXIMAL = new Set(["Sprint10", "Sprint30", "MaxSpeed", "Ift3015", "YoYoIr1"]);

export function Baselines({ token, state }: StepProps) {
  const step = useStep(token, "baselines");
  const [entries, setEntries] = useState<Record<string, { value?: string; scheduledOn?: string }>>({});
  const [height, setHeight] = useState("");
  const changed = Object.entries(entries).filter(([, e]) => e.value || e.scheduledOn);
  const submit = () => step.mutate({
    tests: changed.map(([type, e]) => ({ type, value: e.value ? Number(e.value) : null, scheduledOn: e.value ? null : e.scheduledOn ?? null })),
    standingHeightCm: height ? Number(height) : null,
  });
  return (
    <div className="space-y-4">
      <h2 className="display text-3xl uppercase">Baseline tests</h2>
      <p className="text-sm text-muted">Do them with staff, or set a date. The first 2–4 weeks of check-ins and sessions build your personal baseline: daily readiness compares you with yourself. Only your Athlete Card compares your tests with a published reference.</p>
      {state.medicalReviewOpen && <p role="status" className="rounded-xl border border-caution/50 bg-caution/10 p-3 text-sm text-text">{SEE_THE_DOCTOR} You can still set a date for them.</p>}
      <ul className="space-y-3">
        {state.baselines.map((b) => {
          const t = TESTS[b.type] ?? { label: b.type, how: "" };
          const e = entries[b.type] ?? {};
          const waitForDoctor = state.medicalReviewOpen && MAXIMAL.has(b.type);
          return (
            <li key={b.type} className={`rounded-xl border p-3 ${b.allowed ? "border-line" : "border-line/50 opacity-60"}`}>
              <div className="flex items-baseline justify-between gap-2">
                <span className="font-semibold">{t.label}</span>
                <span className="num text-xs text-muted">
                  {b.state === "Completed" ? `${b.value} ${b.unit} ✓` : b.state === "Scheduled" ? `scheduled ${b.date}` : "to do"}
                </span>
              </div>
              <details className="text-xs text-muted"><summary className="cursor-pointer text-tracking">How to do this test</summary><p className="mt-1">{t.how}</p></details>
              {b.allowed && b.state === "Completed" && !entries[b.type] ? (
                <button type="button" onClick={() => setEntries((x) => ({ ...x, [b.type]: {} }))} className="mt-1 text-xs text-muted underline">Redo this test</button>
              ) : b.allowed ? (
                <div className="mt-2 grid grid-cols-2 gap-2">
                  {waitForDoctor ? <p className="self-center text-xs text-caution">After the doctor's OK</p> : (
                    <label className="text-xs text-muted">Result ({b.unit})
                      <input type="number" inputMode="decimal" value={e.value ?? ""} onChange={(ev) => setEntries((x) => ({ ...x, [b.type]: { ...e, value: ev.target.value } }))}
                        className="mt-1 w-full rounded-lg border border-line bg-bg px-3 py-2 text-base text-text" />
                    </label>
                  )}
                  <label className="text-xs text-muted">or schedule for
                    <input type="date" min={state.today} value={e.scheduledOn ?? ""} onChange={(ev) => setEntries((x) => ({ ...x, [b.type]: { ...e, scheduledOn: ev.target.value } }))}
                      className="mt-1 w-full rounded-lg border border-line bg-bg px-3 py-2 text-base text-text" />
                  </label>
                </div>
              ) : <p className="mt-1 text-xs text-muted">Covered by {CONSENT_LABEL[b.consentType] ?? b.consentType} consent, which is off.</p>}
            </li>
          );
        })}
      </ul>
      {state.isMinor && state.healthAllowed && (
        <label className="block rounded-xl border border-line p-3 text-sm">
          <span className="font-semibold">Standing height for your growth tracker</span>
          <span className="block text-xs text-muted">Under-18s re-measure every 3–4 months: fast growth is a reason to adapt training.</span>
          <input type="number" inputMode="decimal" placeholder="cm" value={height} onChange={(e) => setHeight(e.target.value)}
            className="mt-2 w-full rounded-lg border border-line bg-bg px-3 py-2 text-base text-text" />
        </label>
      )}
      <ErrorText error={step.error} />
      <Big disabled={step.isPending || (changed.length === 0 && !height)} onClick={submit}>Save tests</Big>
    </div>
  );
}

export function Device({ token, state, onSkip }: StepProps & { onSkip: () => void }) {
  const step = useStep(token, "device");
  const [serial, setSerial] = useState(state.deviceSerial ?? "");
  if (!state.deviceAllowed) {
    return (
      <div className="space-y-4">
        <h2 className="display text-3xl uppercase">Pair your vest</h2>
        <p className="text-muted">GPS & performance consent is off, so there's no vest to pair.</p>
        <Big kind="quiet" onClick={onSkip}>Continue</Big>
      </div>
    );
  }
  return (
    <div className="space-y-4">
      <h2 className="display text-3xl uppercase">Pair your vest</h2>
      <p className="text-sm text-muted">Type the serial printed under the QR code on your GPS vest (demo vests are simulated).</p>
      {state.deviceSerial && <p className="text-sm">Paired: <span className="num text-volt">{state.deviceSerial}</span></p>}
      <input value={serial} onChange={(e) => setSerial(e.target.value)} placeholder="DBFC-VEST-026" autoCapitalize="characters"
        className="num w-full rounded-lg border border-line bg-bg px-3 py-3 text-lg tracking-wider text-text" aria-label="Vest serial" />
      <ErrorText error={step.error} />
      <Big disabled={step.isPending || serial.trim().length === 0} onClick={() => step.mutate({ serial })}>Pair vest</Big>
    </div>
  );
}

export function CheckIn({ token, state, onSkip }: StepProps & { onSkip: () => void }) {
  const step = useStep(token, "checkin");
  const [time, setTime] = useState(state.checkInReminder ?? "07:30");
  if (!state.wellnessAllowed) {
    const pending = state.consent.choices.find((c) => c.type === "HrvWellness")?.pending;
    return (
      <div className="space-y-4">
        <h2 className="display text-3xl uppercase">Daily check-in</h2>
        <p className="text-muted">{pending ? "This step opens once your guardian has confirmed HRV & wellness consent." : "HRV & wellness consent is off, so there's no morning check-in to set up."}</p>
        <Big kind="quiet" onClick={onSkip}>Continue</Big>
      </div>
    );
  }
  return (
    <div className="space-y-4">
      <h2 className="display text-3xl uppercase">Daily check-in</h2>
      <p className="text-sm text-muted">Each morning: five quick sliders (fatigue, sleep, soreness, stress, mood) and, if you like, your HRV. About 30 seconds. When should we remind you?</p>
      <input type="time" value={time} onChange={(e) => setTime(e.target.value)} aria-label="Reminder time"
        className="num w-full rounded-lg border border-line bg-bg px-3 py-3 text-2xl text-text" />
      <ErrorText error={step.error} />
      <Big disabled={step.isPending} onClick={() => step.mutate({ reminder: time })}>Set reminder</Big>
    </div>
  );
}
