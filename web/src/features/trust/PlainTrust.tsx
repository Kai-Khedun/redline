import { Link } from "react-router";
import type { AthleteTrust, DataTrust } from "../../api/types";
import { list } from "../../ui/format";

// Data trust in plain words: how much arrived, who has gaps, and what Redline won't show because of them.

type ShareKey = "checkIns" | "rpe" | "gps";

const SOURCES: { key: ShareKey; title: string; unit: string; gap: (missing: number, expected: number) => string }[] = [
  { key: "checkIns", title: "Morning check-ins", unit: "answered", gap: (n, of) => `${n} of ${of} morning check-ins didn't arrive` },
  { key: "rpe", title: "Session ratings", unit: "sessions rated", gap: (n, of) => `${n} of ${of} sessions weren't rated` },
  { key: "gps", title: "GPS vests", unit: "clean recordings", gap: (n, of) => `the GPS had gaps in ${n} of ${of} sessions` },
];

/** The API's metric names in the words the rest of the app uses. */
const METRIC: Record<string, string> = {
  "Acute vs chronic load": "training compared with usual",
  "Load ratios": "training compared with usual",
  Wellness: "morning answers",
  HRV: "heart-rate variability",
  CMJ: "jump tests",
  Readiness: "today's status",
};

const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);

const NUMBERS = ["No", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine"];

/** The squad's total for one kind of data. Players who don't share it aren't counted. */
export function squadShare(athletes: AthleteTrust[], key: ShareKey) {
  const shared = athletes.map((a) => a[key]).filter((s) => s.pct !== null);
  const done = shared.reduce((sum, s) => sum + s.done, 0);
  const expected = shared.reduce((sum, s) => sum + s.expected, 0);
  return { done, expected, pct: expected === 0 ? null : Math.round((done / expected) * 100) };
}

/** Why something isn't shown for a player, one sentence per reason. */
export function reasons(a: AthleteTrust): string[] {
  const firstName = a.name.split(" ")[0];
  const names = (state: string) => a.suppressed.filter((s) => s.state === state).map((s) => METRIC[s.metric] ?? s.metric);
  const learning = a.suppressed.filter((s) => s.state === "BuildingBaseline").map((s) => `${METRIC[s.metric] ?? s.metric} (${s.detail})`);
  const off = names("NotConsented"), old = names("NoRecentData"), few = names("LowCompliance"), notEnough = names("InsufficientData");
  return [
    learning.length > 0 && `Still learning what's normal for ${firstName}: ${list(learning)}.`,
    off.length > 0 && `Sharing is off for ${list(off)}. That is ${firstName}'s right, not a gap.`,
    old.length > 0 && `Nothing recent: ${list(old)}.`,
    few.length > 0 && `Too few to judge: ${list(few)}.`,
    notEnough.length > 0 && `So there isn't enough for ${list(notEnough)}.`,
  ].filter((r): r is string => r !== false);
}

function Name({ a }: { a: AthleteTrust }) {
  return (
    <Link to={`/players/${a.athleteId}`} className="flex items-center gap-3 font-medium hover:underline">
      <span className="display flex size-10 shrink-0 items-center justify-center rounded-full border border-muted/60 text-xl leading-none font-extrabold" aria-hidden="true">{a.shirtNumber}</span>{a.name}
    </Link>
  );
}

function Rows({ athletes, text }: { athletes: AthleteTrust[]; text: (a: AthleteTrust) => string }) {
  return (
    <ul className="mt-4 divide-y divide-line border-y border-line">
      {athletes.map((a) => (
        <li key={a.athleteId} className="grid items-center gap-x-6 gap-y-2 py-3 sm:grid-cols-[15rem_minmax(0,1fr)]"><Name a={a} /><p className="text-sm text-muted">{text(a)}</p></li>
      ))}
    </ul>
  );
}

export function PlainTrust({ trust }: { trust: DataTrust }) {
  const gaps = trust.athletes.filter((a) => SOURCES.some((s) => a[s.key].low));
  const hidden = trust.athletes.filter((a) => a.suppressed.length > 0);
  return (
    <div className="space-y-14">
      <header>
        <h1 className="display max-w-4xl text-5xl leading-[.9] font-extrabold uppercase sm:text-7xl">
          {gaps.length === 0 ? "Nobody has big gaps" : `${NUMBERS[gaps.length] ?? gaps.length} player${gaps.length === 1 ? " has" : "s have"} gaps`}
        </h1>
        <p className="mt-5 max-w-2xl text-lg text-muted">Redline can only be as good as what it's given. This is what arrived in the last {trust.windowDays} days.</p>
        <dl className="mt-10 grid gap-8 sm:grid-cols-3">
          {SOURCES.map((s) => {
            const total = squadShare(trust.athletes, s.key);
            return (
              <div key={s.key}>
                <dt className="text-sm text-muted">{s.title}</dt>
                <dd>
                  <span className="display mt-1 block text-6xl leading-none font-extrabold tabular-nums">{total.pct === null ? "–" : `${total.pct}%`}</span>
                  <span className="mt-3 block h-1.5 rounded-full bg-line" aria-hidden="true"><span className="block h-full rounded-full bg-text" style={{ width: `${total.pct ?? 0}%` }} /></span>
                  <span className="mt-2 block text-sm text-muted">{total.done} of {total.expected} {s.unit}</span>
                </dd>
              </div>
            );
          })}
        </dl>
      </header>

      {gaps.length > 0 && (
        <section aria-labelledby="gaps">
          <h2 id="gaps" className="display text-3xl font-semibold">Worth asking about</h2>
          <p className="mt-1 text-sm text-muted">Less than {trust.lowCutoffPct}% of something arrived. Ask before assuming: it may only be a flat phone or a loose vest.</p>
          <Rows athletes={gaps} text={(a) => `${capital(list(SOURCES.filter((s) => a[s.key].low).map((s) => s.gap(a[s.key].expected - a[s.key].done, a[s.key].expected))))}.`} />
        </section>
      )}

      {hidden.length > 0 && (
        <section aria-labelledby="hidden">
          <h2 id="hidden" className="display text-3xl font-semibold">What we don't show, and why</h2>
          <p className="mt-1 max-w-3xl text-sm text-muted">When there isn't enough to go on, Redline says so. One thing is estimated: if a player didn't rate a session, it uses their team-mates' typical rating for it.</p>
          <Rows athletes={hidden} text={(a) => reasons(a).join(" ")} />
        </section>
      )}
    </div>
  );
}
