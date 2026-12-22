import { useState } from "react";
import { Link, useParams } from "react-router";
import { useSummary } from "../../api/hooks";
import type { AthleteSummary } from "../../api/types";
import { CountUp } from "../../ui/CountUp";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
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

function Header({ summary }: { summary: AthleteSummary }) {
  const a = summary.athlete;
  return (
    <div className="flex flex-wrap items-end gap-6">
      <div className="flex h-28 w-24 flex-col items-center justify-center rounded-xl bg-raised">
        <span className="display text-6xl leading-none font-extrabold text-text">{a.shirtNumber}</span>
        <span className="mt-1 text-xs text-muted">{a.positionLabel}</span>
      </div>
      <div className="min-w-0 flex-1">
        <p className="mb-2 text-sm text-muted">{a.positionGroup} · age {a.age}{a.isMinor ? " · under 18" : ""} · {a.daysOfHistory} days of history</p>
        <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase md:text-7xl">{a.firstName} {a.lastName}</h1>
        <div className="mt-3 flex flex-wrap items-center gap-2">
          <StatusBadge status={summary.displayStatus} />
          {summary.availabilityNote && <span className="rounded-md border border-line px-2 py-1 text-sm text-muted">{summary.availabilityNote}</span>}
          {summary.loadFlags.length > 0 && <span className="rounded-md border border-caution/50 px-2 py-1 text-sm text-caution">Load badge</span>}
        </div>
      </div>
      {summary.index && (
        <div className="text-right">
          <p className="display text-8xl leading-[0.8] font-extrabold" style={{ color: indexColour(summary) }}>
            <CountUp value={summary.index.index} digits={1} className="tabular-nums" />
          </p>
          <p className="mt-2 text-sm text-muted">readiness index, out of 100</p>
        </div>
      )}
    </div>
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
  const [tab, setTab] = useState<TabKey>("load");

  if (summary.isPending) return <Loading label="Loading player" />;
  if (summary.isError) return <QueryError error={summary.error} />;
  const s = summary.data;

  const tabs: { key: TabKey; label: string; allowed: boolean }[] = [
    { key: "load", label: "Load", allowed: s.tabs.load },
    { key: "wellness", label: "Wellness & HRV", allowed: s.tabs.wellness },
    { key: "neuromuscular", label: "Neuromuscular", allowed: s.tabs.neuromuscular },
    { key: "medical", label: "Medical", allowed: s.tabs.medical },
    { key: "growth", label: "Growth", allowed: s.tabs.growth },
  ];
  const visible = tabs.filter((t) => t.allowed);
  const active = visible.some((t) => t.key === tab) ? tab : "load";

  return (
    <div className="mx-auto max-w-7xl space-y-6">
      {role !== "Athlete" && <Link to="/" className="text-sm text-muted hover:text-text">← Command centre</Link>}
      <Header summary={s} />

      <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)]">
        <Panel title="Today's signals" action={<InfoChip metricKey="readiness-status" />}>
          <Signals summary={s} />
          {s.reasons.length > 0 && s.readinessStatus === "Flag" && <p className="mt-4 text-xs text-muted">Flag = a reason to talk to the player, never "do not train".</p>}
        </Panel>
        <Panel title={s.index ? "Where the index comes from" : "Readiness index"} action={<InfoChip metricKey="readiness-index" />}>
          {s.index ? <Waterfall index={s.index} colour={indexColour(s)} /> : <EmptyState title={noIndexTitle(s)}>{noIndexDetail(s)}</EmptyState>}
        </Panel>
      </div>

      <div>
        <div role="tablist" aria-label="Player data" className="mb-4 flex flex-wrap gap-1 border-b border-line">
          {visible.map((t) => (
            <button key={t.key} role="tab" aria-selected={active === t.key} onClick={() => setTab(t.key)}
              className={`-mb-px border-b-2 px-3 py-2 text-sm ${active === t.key ? "border-volt text-text" : "border-transparent text-muted hover:text-text"}`}>
              {t.label}
            </button>
          ))}
        </div>
        {!s.tabs.wellness && <p className="mb-4 text-xs text-muted">Medical notes and raw wellness answers are not available for your role. You see the composite status only.</p>}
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
