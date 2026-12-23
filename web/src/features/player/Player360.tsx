import { useRef, useState } from "react";
import { useParams } from "react-router";
import { useSummary } from "../../api/hooks";
import type { AthleteSummary } from "../../api/types";
import { Go } from "../../app/transition";
import { useView } from "../../state/view";
import { CountUp } from "../../ui/CountUp";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
import { PlayerDot } from "../../ui/PlayerDot";
import { LevelBadge, StatusBadge, statusMeta } from "../../ui/Status";
import { useSession } from "../../state/session";
import { GrowthTab } from "./GrowthTab";
import { LoadTab } from "./LoadTab";
import { MedicalTab } from "./MedicalTab";
import { NeuromuscularTab } from "./NeuromuscularTab";
import { Waterfall } from "./Waterfall";
import { WellnessTab } from "./WellnessTab";

type TabKey = "load" | "wellness" | "neuromuscular" | "medical" | "growth";

const DOMAIN_NAME: Record<string, string> = { Wellness: "Wellness", Hrv: "HRV", Cmj: "Jump (CMJ)" };

/**
 * The index takes the status colour only for a player who is fully available. In modified training or out, a big green
 * number would read as "good to go", so it stays neutral.
 */
function indexColour(summary: AthleteSummary): string {
  return summary.athlete.availability === "Available" ? statusMeta(summary.displayStatus).color : "var(--color-text)";
}

function Header({ summary, science }: { summary: AthleteSummary; science: boolean }) {
  const a = summary.athlete;
  return (
    <div className="flex flex-wrap items-center gap-x-8 gap-y-6">
      <PlayerDot id={a.id} number={a.shirtNumber} status={a.availability === "Available" ? summary.displayStatus : "Unavailable"} size="lg" />
      {/* On a phone the name gets the whole width, under the shirt number and the index: long surnames need it. */}
      <div className="order-3 min-w-0 basis-full sm:order-2 sm:flex-1 sm:basis-0">
        <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase md:text-8xl">{a.firstName} {a.lastName}</h1>
        <p className="mt-3 text-xl">{summary.plainVerdict}</p>
        <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-2 text-sm text-muted">
          <StatusBadge status={summary.displayStatus} />
          {summary.availabilityNote && <span>{summary.availabilityNote}</span>}
          {science && summary.loadFlags.length > 0 && <span className="text-caution">Load badge</span>}
          <span>{a.positionLabel} · age {a.age}{a.isMinor ? " · under 18" : ""}{science ? ` · ${a.daysOfHistory} days of history` : ""}</span>
        </div>
      </div>
      {summary.index && (
        <div className="order-2 ml-auto text-right sm:order-3">
          <p className="display text-8xl leading-[0.8] font-extrabold" style={{ color: indexColour(summary) }}>
            <CountUp value={summary.index.index} digits={science ? 1 : 0} className="tabular-nums" />
          </p>
          <p className="mt-2 text-sm text-muted">readiness index, out of 100</p>
        </div>
      )}
    </div>
  );
}

const SIGNAL_TAB: Record<string, TabKey> = { Wellness: "wellness", Hrv: "wellness", Cmj: "neuromuscular" };
const LEVEL_GLYPH: Record<string, { glyph: string; color: string; words: string }> = {
  Red: { glyph: "◆", color: "var(--color-flag)", words: "well below usual" },
  Amber: { glyph: "▲", color: "var(--color-caution)", words: "below usual" },
  Green: { glyph: "●", color: "var(--color-ready)", words: "not below usual" },
  Context: { glyph: "◇", color: "var(--color-tracking)", words: "above usual" },
  Load: { glyph: "▲", color: "var(--color-caution)", words: "worth a look" },
};

/** What today's data says, one sentence each. A sentence opens the charts behind it, if this role may see them. */
function PlainSignals({ summary, onOpen }: { summary: AthleteSummary; onOpen: (tab: TabKey) => void }) {
  const rows: { key: string; text: string; level: string; tab: TabKey; allowed: boolean }[] = [
    ...summary.domains.map((d) => ({ key: d.domain, text: d.plain, level: d.level, tab: SIGNAL_TAB[d.domain] ?? "load", allowed: d.domain === "Cmj" ? summary.tabs.neuromuscular : summary.tabs.wellness })),
    ...(summary.loadFlags.length > 0
      ? summary.loadFlags.map((f) => ({ key: f.kind, text: f.plain, level: "Load", tab: "load" as TabKey, allowed: summary.tabs.load }))
      : []),
  ];
  return (
    <ul className="divide-y divide-line">
      {rows.map((r, i) => {
        const g = LEVEL_GLYPH[r.level] ?? { glyph: "○", color: "var(--color-nodata)", words: "no reading" };
        const line = <><span aria-hidden="true" className="w-4 text-sm" style={{ color: g.color }}>{g.glyph}</span><span className="flex-1 text-lg leading-snug">{r.text}</span></>;
        return (
          <li key={r.key} className="rise" style={{ ["--i" as string]: i + 2 }}>
            {r.allowed
              ? <button type="button" onClick={() => onOpen(r.tab)} className="group flex w-full items-baseline gap-3 py-3 text-left">{line}<span aria-hidden="true" className="text-muted transition-transform group-hover:translate-y-0.5 group-hover:text-volt">↓</span><span className="sr-only"> ({g.words}). Show the charts.</span></button>
              : <p className="flex items-baseline gap-3 py-3">{line}</p>}
          </li>
        );
      })}
    </ul>
  );
}

function Signals({ summary }: { summary: AthleteSummary }) {
  return (
    <ul className="space-y-2">
      {summary.domains.map((d) => (
        <li key={d.domain} className="flex items-start justify-between gap-3 border-b border-line pb-2 text-sm last:border-0">
          <span className="text-text">{DOMAIN_NAME[d.domain] ?? d.domain}</span>
          <span className="text-right">
            <LevelBadge level={d.level} availability={d.availability} />
            <span className="block text-xs text-muted">{d.reason}</span>
          </span>
        </li>
      ))}
      {summary.loadFlags.map((f) => (
        <li key={f.kind} className="flex items-start justify-between gap-3 text-sm">
          <span className="text-text">Load</span>
          <span className="text-right text-xs text-caution">▴ <span className="text-muted">{f.text}</span></span>
        </li>
      ))}
    </ul>
  );
}

/** How to read each tab's charts, for someone who has never seen one. */
const HOW_TO_READ: Partial<Record<TabKey, string>> = {
  load: "Each bar is one day of training: minutes, times how hard the player said it felt. The blue line is recent training, where the past week counts most. The dotted line is what they're used to, over about a month. Blue well above dotted means more than they're used to. Faded bars: no rating was given, so it's estimated from team-mates' ratings of the same session.",
  wellness: "Five short questions every morning, compared only with this player's own normal. Heart-rate variability is one sign of how the body is recovering. Single days jump around, so the line to watch is the seven-day average.",
  neuromuscular: "How high this player jumps in a short test, compared with their own recent tests. A lower jump can mean tired legs, so it's a reason to ask.",
};

/** The same, for a player reading about themselves. */
const HOW_TO_READ_MINE: typeof HOW_TO_READ = {
  load: "Each bar is one day of training: minutes, times how hard you said it felt. The blue line is your recent training, where the past week counts most. The dotted line is what you're used to, over about a month. Faded bars: you gave no rating, so it's estimated from team-mates' ratings of the same session.",
  wellness: "Your answers every morning, compared only with your own normal. Heart-rate variability is one sign of how your body is recovering. Single days jump around, so watch the seven-day average.",
  neuromuscular: "How high you jump in a short test, compared with your own recent tests.",
};

function noIndexTitle(s: AthleteSummary) {
  if (s.athlete.availability === "Unavailable") return "No readiness index while unavailable";
  if (!s.tabs.wellness) return "Readiness index detail is for performance and medical staff";
  return "No readiness index today";
}

function noIndexDetail(s: AthleteSummary) {
  if (s.athlete.availability === "Unavailable") return s.tabs.medical ? "Return-to-play progress is on the Medical tab." : null;
  if (!s.tabs.wellness) return "You see the status for each signal above.";
  return s.reasons[0];
}

/** Player 360 (`/players/:id`, brief §4.2). */
export function Player360() {
  const id = Number(useParams().id);
  const summary = useSummary(id);
  const role = useSession((s) => s.role);
  const science = useView((v) => v.science);
  const [tab, setTab] = useState<TabKey>("load");
  const charts = useRef<HTMLDivElement>(null);

  if (summary.isPending) return <Loading label="Loading player" />;
  if (summary.isError) return <QueryError error={summary.error} />;
  const s = summary.data;

  const tabs: { key: TabKey; label: string; allowed: boolean }[] = [
    { key: "load", label: science ? "Load" : "Training", allowed: s.tabs.load },
    { key: "wellness", label: science ? "Wellness & HRV" : "Mornings", allowed: s.tabs.wellness },
    { key: "neuromuscular", label: science ? "Neuromuscular" : "Jump tests", allowed: s.tabs.neuromuscular },
    { key: "medical", label: "Medical", allowed: s.tabs.medical },
    { key: "growth", label: "Growth", allowed: s.tabs.growth },
  ];
  const mine = role === "Athlete";
  const howToRead = mine ? HOW_TO_READ_MINE : HOW_TO_READ;
  const visible = tabs.filter((t) => t.allowed);
  const active = visible.some((t) => t.key === tab) ? tab : "load";

  const open = (next: TabKey) => {
    setTab(next);
    charts.current?.scrollIntoView({ behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth", block: "start" });
  };

  return (
    <div className="mx-auto max-w-7xl space-y-10">
      {!mine && <Go to="/" options={{ dot: id }} className="text-sm text-muted hover:text-text">← Today</Go>}
      <Header summary={s} science={science} />

      <div className="grid gap-x-12 gap-y-8 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.3fr)]">
        <section aria-labelledby="signals">
          <h2 id="signals" className="mb-2 flex items-center justify-between text-base font-medium">What today's data says {science && <InfoChip metricKey="readiness-status" />}</h2>
          {science ? <Signals summary={s} /> : <PlainSignals summary={s} onOpen={open} />}
          {s.readinessStatus === "Flag" && <p className="mt-4 text-xs text-muted">{mine ? "A flag is a reason for a chat, never \"do not train\"." : "A flag is a reason to talk to the player, never \"do not train\"."}</p>}
        </section>
        <Panel title={s.index ? `How the ${Math.round(s.index.index)} adds up` : "Readiness index"} action={<InfoChip metricKey="readiness-index" />}>
          {s.index ? <Waterfall index={s.index} colour={indexColour(s)} plain={!science} /> : <EmptyState title={noIndexTitle(s)}>{noIndexDetail(s)}</EmptyState>}
        </Panel>
      </div>

      <div ref={charts} className="scroll-mt-20">
        <div role="tablist" aria-label="Player data" className="mb-4 flex flex-wrap gap-1 border-b border-line">
          {visible.map((t) => (
            <button key={t.key} role="tab" aria-selected={active === t.key} onClick={() => setTab(t.key)}
              className={`-mb-px border-b-2 px-2 py-2 text-sm sm:px-3 ${active === t.key ? "border-volt text-text" : "border-transparent text-muted hover:text-text"}`}>
              {t.label}
            </button>
          ))}
        </div>
        {!s.tabs.wellness && <p className="mb-4 text-xs text-muted">Medical notes and raw wellness answers are not available for your role. You see the composite status only.</p>}
        {!science && howToRead[active] && <p className="mb-5 max-w-3xl text-muted">{howToRead[active]}</p>}
        <div role="tabpanel">
          {active === "load" && <LoadTab athleteId={id} />}
          {active === "wellness" && <WellnessTab athleteId={id} />}
          {active === "neuromuscular" && <NeuromuscularTab athleteId={id} />}
          {active === "medical" && <MedicalTab athleteId={id} />}
          {active === "growth" && <GrowthTab athleteId={id} />}
        </div>
      </div>
    </div>
  );
}
