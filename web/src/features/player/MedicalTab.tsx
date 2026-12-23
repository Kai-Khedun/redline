import { useMedical } from "../../api/hooks";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError } from "../../ui/Panel";
import { formatShortDate } from "../../ui/format";

const STAGES = ["Injured", "RehabControl", "ReturnToParticipation", "ReturnToSport", "ReturnToPerformance"];
const STAGE_LABEL: Record<string, string> = {
  Injured: "Injured", RehabControl: "Rehab (control)", ReturnToParticipation: "Return to participation", ReturnToSport: "Return to sport", ReturnToPerformance: "Return to performance",
};
const METRIC_LABEL: Record<string, string> = {
  MaxSpeedPctOfBaselineMss: "Max speed (% of baseline MSS)",
  CmjPctOfBaseline: "CMJ (% of pre-injury)",
  ChronicLoadPctOfPreInjury: "Chronic load (% of pre-injury)",
  HsrPctOfMatchDemand: "HSR exposure (% of own match demand)",
};

/** Rough body-map position for a region description ("Right posterior thigh", "Left calf", …). */
export function regionPoint(region: string): { x: number; y: number } {
  const r = region.toLowerCase();
  const right = r.includes("right");
  const side = right ? 38 : 62; // drawn facing the viewer: the athlete's right is on the left
  if (r.includes("ankle")) return { x: side, y: 182 };
  if (r.includes("calf")) return { x: side, y: 150 };
  if (r.includes("thigh") || r.includes("hamstring")) return { x: side, y: 112 };
  if (r.includes("groin") || r.includes("adductor")) return { x: 50, y: 92 };
  return { x: 50, y: 60 };
}

function BodyMap({ regions }: { regions: string[] }) {
  return (
    <svg viewBox="0 0 100 200" className="h-56 w-auto" role="img" aria-label={`Body map: ${regions.join(", ")}`}>
      <g fill="none" stroke="var(--color-line)" strokeWidth={2}>
        <circle cx="50" cy="16" r="10" />
        <path d="M34 30 h32 l6 48 h-10 l-2 -30 v40 h-20 v-40 l-2 30 h-10 z" />
        <path d="M40 88 l-4 100 h8 l6 -70 l6 70 h8 l-4 -100 z" />
      </g>
      {regions.map((r, i) => {
        const p = regionPoint(r);
        return <circle key={i} cx={p.x} cy={p.y} r={6} fill="var(--color-flag)" opacity={0.75}><title>{r}</title></circle>;
      })}
    </svg>
  );
}

/** Medical tab (Physio / Head of Performance only; every read is audit-logged by the API). */
export function MedicalTab({ athleteId }: { athleteId: number }) {
  const medical = useMedical(athleteId, true);
  if (medical.isPending) return <Loading />;
  if (medical.isError) return <QueryError error={medical.error} />;
  if (medical.data.availability === "NotConsented") return <EmptyState title="Not available for this athlete" />;
  const injuries = medical.data.injuries;
  if (injuries.length === 0) return <EmptyState title="No injuries recorded" />;

  return (
    <div className="grid gap-5 lg:grid-cols-[auto_minmax(0,1fr)]">
      <Panel title="Body map"><BodyMap regions={injuries.map((i) => i.bodyRegion)} /></Panel>
      <div className="space-y-4">
        {injuries.map((injury) => (
          <Panel key={injury.id} title={injury.type} action={injury.rtp && <InfoChip metricKey="rtp-cmj-pct" />}>
            <p className="text-sm text-muted">{formatShortDate(injury.dateOfInjury)} · {injury.bodyRegion} · {injury.severity.toLowerCase()} · {injury.mechanism}</p>
            {injury.notes && <p className="mt-2 text-sm">{injury.notes}</p>}
            {injury.rtp && (
              <>
                <ol className="mt-4 grid gap-1 text-xs sm:grid-cols-5" aria-label="Return-to-play stage">
                  {STAGES.map((s) => {
                    const current = s === injury.rtp!.stage;
                    const done = STAGES.indexOf(s) < STAGES.indexOf(injury.rtp!.stage);
                    return (
                      <li key={s} aria-current={current ? "step" : undefined} className={`rounded border px-1.5 py-1 ${current ? "border-volt text-text" : done ? "border-line text-muted" : "border-dashed border-line text-nodata"}`}>
                        {done ? "✓ " : current ? "● " : ""}{STAGE_LABEL[s]}
                      </li>
                    );
                  })}
                </ol>
                <p className="mt-2 text-xs text-muted">In {STAGE_LABEL[injury.rtp.stage]?.toLowerCase()} since {formatShortDate(injury.rtp.stageEnteredOn)}. Moving to return to performance needs a shared sign-off (physio + head of performance){injury.rtp.sharedSignOffComplete ? ": signed off." : "."}</p>
                <h3 className="mt-4 text-xs uppercase tracking-wider text-muted">Staff-set criteria</h3>
                <ul className="mt-1 space-y-1 text-sm">
                  {injury.rtp.criteria.map((c) => (
                    <li key={c.metric}>{METRIC_LABEL[c.metric] ?? c.metric} {c.operator === "GreaterOrEqual" ? "≥" : "≤"} <span className="num">{c.target}%</span> <span className="text-xs text-muted">· see where they are now on Return to play</span></li>
                  ))}
                </ul>
              </>
            )}
          </Panel>
        ))}
      </div>
    </div>
  );
}
