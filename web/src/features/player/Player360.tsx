import { useState } from "react";
import { useParams } from "react-router";
import { useLines, useSummary } from "../../api/hooks";
import type { AthleteSummary, UsualLine } from "../../api/types";
import { Go } from "../../app/transition";
import { useView } from "../../state/view";
import { CountUp } from "../../ui/CountUp";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
import { PlayerDot } from "../../ui/PlayerDot";
import { StatusBadge, statusMeta } from "../../ui/Status";
import { AREAS } from "../../ui/line/areas";
import { YourLine } from "../../ui/line/YourLine";
import { useSession } from "../../state/session";
import { GrowthTab } from "./GrowthTab";
import { LoadTab } from "./LoadTab";
import { MedicalTab } from "./MedicalTab";
import { NeuromuscularTab } from "./NeuromuscularTab";
import { Waterfall } from "./Waterfall";
import { WellnessTab } from "./WellnessTab";

type TabKey = "load" | "wellness" | "neuromuscular" | "medical" | "growth";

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

/** Which charts each area belongs to. */
const AREA_TAB: Record<string, TabKey> = { mornings: "wellness", heart: "wellness", jump: "neuromuscular", training: "load" };
/** Load findings the training line doesn't show: they are about single weeks, not about the month. */
const RAPID_INCREASE = "RapidIncrease";

/**
 * "Your line" for one player: one big picture, and four areas to switch it with. The area that most needs a look opens
 * first. Choosing one also opens its charts below.
 */
function Lines({ summary, lines, choice, onChoose, science, mine }: {
  summary: AthleteSummary; lines: ReturnType<typeof useLines>; choice: string | null; onChoose: (area: string) => void; science: boolean; mine: boolean;
}) {
  if (lines.isPending) return <div className="glass h-[34rem] rounded-3xl p-8"><Loading label="Drawing the line" /></div>;
  if (lines.isError) return <QueryError error={lines.error} />;
  const all = lines.data.lines;
  const shown = all.find((l) => l.key === choice) ?? all[0]!;
  const area = AREAS[shown.key]!;
  const whose = mine ? "your" : "their";
  const extra = summary.loadFlags.filter((f) => f.kind !== RAPID_INCREASE);
  const drawable = shown.points.filter((p) => p.value !== null && p.low !== null).length > 1;

  return (
    <section aria-labelledby="line" className="glass stage relative overflow-hidden rounded-3xl p-5 md:p-8">
      <header className="flex flex-wrap items-baseline justify-between gap-x-6 gap-y-1">
        <h2 id="line" className="display text-3xl font-semibold">{science ? area.science : area.plain}</h2>
        <p className="max-w-2xl text-sm text-muted">{science ? area.method : area.about(whose)}</p>
      </header>
      {drawable
        ? <YourLine line={shown} className="mt-4 h-64 md:h-80" />
        : <div className="mt-4 grid h-64 place-items-center md:h-80"><NoLineYet line={shown} mine={mine} /></div>}
      <ul className="mt-5 grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        {all.map((l, i) => {
          const level = LEVEL_GLYPH[l.level] ?? NO_READING;
          const words = l.key === "training" && l.level === "Green" ? "no flag" : level.words; // for training, more is what matters
          const on = l.key === shown.key;
          return (
            <li key={l.key} className="rise" style={{ ["--i" as string]: i + 1 }}>
              <button type="button" aria-pressed={on} onClick={() => onChoose(l.key)}
                className={`flex h-full w-full flex-col gap-1.5 rounded-2xl p-4 text-left transition-colors ${on ? "glass-lit" : "glass hover:bg-white/8"}`}>
                <span className="flex items-center gap-2 text-sm text-muted">
                  <span aria-hidden="true" style={{ color: level.color }}>{level.glyph}</span>{science && <>{AREAS[l.key]!.science}: </>}{words}
                </span>
                <span className="text-base leading-snug first-letter:uppercase">{science && l.reason ? l.reason : l.text}</span>
                {l.key === "training" && extra.map((f) => <span key={f.kind} className="text-sm leading-snug text-muted">{science ? f.text : f.plain}</span>)}
              </button>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

/** A usual range takes some history. Until then: how far along it is, or that this role can't see it. */
function NoLineYet({ line, mine }: { line: UsualLine; mine: boolean }) {
  if (!line.numbers) return <p className="max-w-sm text-center text-muted">{line.text}. A line here would show health data, so only the player and the performance and medical staff can see one.</p>;
  if (line.availability !== "BuildingBaseline") return <p className="text-muted">{line.text}.</p>;
  const unit = { mornings: "mornings", heart: "morning readings", jump: "earlier tests", training: "days" }[line.key];
  return (
    <div className="w-72 max-w-full text-center">
      <p className="display text-3xl font-semibold">Building {mine ? "your" : "their"} line</p>
      <div className="mt-4 h-2 overflow-hidden rounded-full bg-white/10"><div className="grow-x h-full rounded-full bg-tracking" style={{ width: `${Math.min(100, (line.have / Math.max(1, line.need)) * 100)}%` }} /></div>
      <p className="mt-3 text-sm text-muted"><span className="num text-text">{line.have}</span> of <span className="num text-text">{line.need}</span> {unit}. After that there's enough to compare with.</p>
    </div>
  );
}

const LEVEL_GLYPH: Record<string, { glyph: string; color: string; words: string }> = {
  Red: { glyph: "◆", color: "var(--color-flag)", words: "well below usual" },
  Amber: { glyph: "▲", color: "var(--color-caution)", words: "below usual" },
  Green: { glyph: "●", color: "var(--color-ready)", words: "not below usual" },
  Context: { glyph: "◇", color: "var(--color-tracking)", words: "outside usual, worth a question" },
  Load: { glyph: "▲", color: "var(--color-caution)", words: "worth a look" },
};
const NO_READING = { glyph: "○", color: "var(--color-nodata)", words: "no reading" };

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
  const lines = useLines(id);
  // The picture and the charts under it are about the same area, until someone picks another chart.
  const [chosen, setChosen] = useState<{ area?: string; tab?: TabKey }>({});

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
  const area = chosen.area ?? lines.data?.first ?? null;
  const wanted = chosen.tab ?? (area ? AREA_TAB[area] : undefined);
  const active = visible.find((t) => t.key === wanted)?.key ?? "load";

  return (
    <div className="mx-auto max-w-7xl space-y-8 pb-10">
      {!mine && <Go to="/" options={{ dot: id }} className="text-sm text-muted hover:text-text">← Today</Go>}
      <Header summary={s} science={science} />

      <Lines summary={s} lines={lines} choice={area} onChoose={(next) => setChosen({ area: next })} science={science} mine={mine} />
      {s.readinessStatus === "Flag" && <p className="!mt-4 text-xs text-muted">{mine ? "A flag is a reason for a chat, never \"do not train\"." : "A flag is a reason to talk to the player, never \"do not train\"."}</p>}

      <div>
        <Panel title={s.index ? `How the ${Math.round(s.index.index)} adds up` : "Readiness index"} action={<InfoChip metricKey="readiness-index" />}>
          {s.index ? <Waterfall index={s.index} colour={indexColour(s)} plain={!science} /> : <EmptyState title={noIndexTitle(s)}>{noIndexDetail(s)}</EmptyState>}
        </Panel>
      </div>

      <div>
        <div role="tablist" aria-label="Player data" className="mb-4 flex flex-wrap gap-1 border-b border-line">
          {visible.map((t) => (
            <button key={t.key} role="tab" aria-selected={active === t.key} onClick={() => setChosen({ ...chosen, tab: t.key })}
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
