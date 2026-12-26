import type { AthleteTrust, DataTrust } from "../../api/types";
import { CountUp } from "../../ui/CountUp";
import { PlayerDot } from "../../ui/PlayerDot";
import { Stage } from "../../ui/Stage";
import { list } from "../../ui/format";
import { PlayerLink } from "../player/PlayerLink";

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

function Rows({ athletes, text }: { athletes: AthleteTrust[]; text: (a: AthleteTrust) => string }) {
  return (
    <ul className="mt-5 divide-y divide-white/8 border-t border-white/8">
      {athletes.map((a) => (
        <li key={a.athleteId} className="grid items-center gap-x-5 gap-y-2 py-3 sm:grid-cols-[14rem_minmax(0,1fr)]">
          <PlayerLink id={a.athleteId} className="flex items-center gap-3 font-medium hover:underline"><PlayerDot id={a.athleteId} number={a.shirtNumber} status="Unavailable" size="sm" />{a.name}</PlayerLink>
          <p className="text-sm text-muted">{text(a)}</p>
        </li>
      ))}
    </ul>
  );
}

/** How much of one kind of data arrived: the line runs as far as the data does, and the rest is the dark. */
function Arrived({ title, unit, share, order }: { title: string; unit: string; share: ReturnType<typeof squadShare>; order: number }) {
  return (
    <div>
      <dt className="text-muted">{title}</dt>
      <dd>
        <span className="display mt-1 block text-7xl leading-none font-extrabold tabular-nums">{share.pct === null ? "–" : <CountUp value={share.pct} suffix="%" className="tabular-nums" />}</span>
        {share.pct !== null && (
          <span className="relative mt-5 block h-5" aria-hidden="true">
            <span className="absolute inset-x-0 top-1/2 border-t border-dashed border-white/20" />
            <span className="grow-x absolute top-1/2 left-0 h-[3px] -translate-y-1/2 rounded-full bg-gradient-to-r from-tracking/20 to-white shadow-[0_0_18px_rgb(61_217_255/0.6)]" style={{ width: `${share.pct}%`, ["--i" as string]: order * 3 }} />
            <span className="absolute top-1/2 size-3 -translate-x-1/2 -translate-y-1/2 rounded-full bg-white shadow-[0_0_18px_4px_rgb(61_217_255/0.7)]" style={{ left: `${share.pct}%` }} />
          </span>
        )}
        <span className="mt-3 block text-sm text-muted">{share.done} of {share.expected} {unit}</span>
      </dd>
    </div>
  );
}

export function PlainTrust({ trust }: { trust: DataTrust }) {
  const gaps = trust.athletes.filter((a) => SOURCES.some((s) => a[s.key].low));
  const hidden = trust.athletes.filter((a) => a.suppressed.length > 0);
  return (
    <div className="mx-auto max-w-7xl space-y-8 pb-10">
      <Stage title={gaps.length === 0 ? "Nobody has big gaps" : `${NUMBERS[gaps.length] ?? gaps.length} player${gaps.length === 1 ? " has" : "s have"} gaps`}
        lead={`Redline can only be as good as what it's given. This is what arrived in the last ${trust.windowDays} days.`}>
        <dl className="mt-12 mb-4 grid gap-x-14 gap-y-10 sm:grid-cols-3">
          {SOURCES.map((s, i) => <Arrived key={s.key} title={s.title} unit={s.unit} share={squadShare(trust.athletes, s.key)} order={i} />)}
        </dl>
      </Stage>

      <div className="grid items-start gap-8 xl:grid-cols-2">
        {gaps.length > 0 && (
          <section aria-labelledby="gaps" className="glass rounded-3xl p-6 md:p-8">
            <h2 id="gaps" className="display text-3xl font-semibold">Worth asking about</h2>
            <p className="mt-2 text-sm text-muted">Less than {trust.lowCutoffPct}% of something arrived. Ask before assuming: it may only be a flat phone or a loose vest.</p>
            <Rows athletes={gaps} text={(a) => `${capital(list(SOURCES.filter((s) => a[s.key].low).map((s) => s.gap(a[s.key].expected - a[s.key].done, a[s.key].expected))))}.`} />
          </section>
        )}

        {hidden.length > 0 && (
          <section aria-labelledby="hidden" className="glass rounded-3xl p-6 md:p-8">
            <h2 id="hidden" className="display text-3xl font-semibold">What we don't show, and why</h2>
            <p className="mt-2 text-sm text-muted">When there isn't enough to go on, Redline says so. One thing is estimated: if a player didn't rate a session, it uses their team-mates' typical rating for it.</p>
            <Rows athletes={hidden} text={(a) => reasons(a).join(" ")} />
          </section>
        )}
      </div>
    </div>
  );
}
