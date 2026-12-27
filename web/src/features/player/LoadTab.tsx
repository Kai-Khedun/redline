import { line } from "d3-shape";
import { useState } from "react";
import { useLoad } from "../../api/hooks";
import type { Acwr, LoadView } from "../../api/types";
import { useView } from "../../state/view";
import { InfoChip } from "../../ui/InfoDrawer";
import { EmptyState, Loading, Panel, QueryError, ScrollStrip } from "../../ui/Panel";
import { fmt, formatShortDate, signed } from "../../ui/format";
import { DateAxis, EndLabel, Frame, GLOW, PAD, RIBBON, W, YGrid, dateScale, valueScale } from "./chart";

const BAND_TEXT: Record<string, string> = {
  BelowTypical: "Below the typical range",
  Typical: "Typical range",
  AboveTypical: "Above the typical range",
  RapidIncrease: "Rapid increase — review",
};

/** The hero: daily sRPE bars with acute and chronic EWMA lines (brief §4.2, §5.2). */
function LoadChart({ view, science }: { view: LoadView; science: boolean }) {
  const H = 240;
  const days = view.days;
  const x = dateScale(days.map((d) => d.date));
  const max = Math.max(...days.map((d) => d.loadAu), ...days.map((d) => d.acuteEwmaAu ?? 0), 100);
  const y = valueScale(0, max, H);
  const bar = Math.max(2, x.step() * 0.6);
  const path = (key: "acuteEwmaAu" | "chronicEwmaAu") =>
    line<(typeof days)[number]>().defined((d) => d[key] !== null).x((d) => x(d.date) ?? 0).y((d) => y(d[key] ?? 0))(days) ?? "";
  const last = days[days.length - 1];
  const locked = view.ewma.availability === "BuildingBaseline";
  return (
    <Frame height={H} label={`Daily session load with acute and chronic load lines, ${formatShortDate(view.from)} to ${formatShortDate(view.to)}`}>
      <YGrid y={y} format={(v) => (science ? fmt(v) : "")} />
      {days.map((d) => (
        <rect key={d.date} x={(x(d.date) ?? 0) - bar / 2} y={y(d.loadAu)} width={bar} height={y(0) - y(d.loadAu)} rx={1.5}
          fill="white" fillOpacity={d.imputedSessions > 0 ? 0.1 : 0.24} {...(d.imputedSessions > 0 ? { stroke: "white", strokeOpacity: 0.45, strokeDasharray: "2 2" } : {})}>
          <title>{`${formatShortDate(d.date)}: ${fmt(d.loadAu)} AU${d.imputedSessions ? " (includes an imputed RPE)" : ""}`}</title>
        </rect>
      ))}
      {!locked && (
        <>
          <path d={path("chronicEwmaAu")} fill="none" stroke="var(--color-tracking)" strokeWidth={2} strokeDasharray="2 5" strokeLinecap="round" />
          <path d={path("acuteEwmaAu")} fill="none" stroke="var(--color-text)" strokeWidth={2.4} strokeLinecap="round" style={GLOW} />
          {last?.acuteEwmaAu != null && <EndLabel x={x(last.date) ?? 0} y={y(last.acuteEwmaAu)} color="var(--color-text)">{science ? `Acute ${fmt(last.acuteEwmaAu)}` : "Recent"}</EndLabel>}
          {last?.chronicEwmaAu != null && <EndLabel x={x(last.date) ?? 0} y={y(last.chronicEwmaAu) + 12} color="var(--color-tracking)">{science ? `Chronic ${fmt(last.chronicEwmaAu)}` : "Used to"}</EndLabel>}
        </>
      )}
      <DateAxis x={x} height={H} />
      {science && <text x={PAD.left} y={8} fontSize={10} fill="currentColor">AU per day</text>}
    </Frame>
  );
}

/** The ratio as a secondary readout, with the method always named. Bands only on the EWMA view. */
function RatioChart({ view, method }: { view: LoadView; method: "Ewma" | "UncoupledRolling" }) {
  const H = 150;
  const key = method === "Ewma" ? "acwrEwma" : "acwrUncoupled";
  const days = view.days;
  const values = days.map((d) => d[key]).filter((v): v is number => v !== null);
  const x = dateScale(days.map((d) => d.date));
  const y = valueScale(0, Math.max(2, ...values), H);
  const path = line<(typeof days)[number]>().defined((d) => d[key] !== null).x((d) => x(d.date) ?? 0).y((d) => y(d[key] ?? 0))(days) ?? "";
  // Band edges come from the squad's thresholds (sent by the API), never hard-coded.
  const { typicalLow: low, typicalHigh: high, reviewThreshold: review } = view.ewma;
  return (
    <Frame height={H} label={`Acute vs chronic load ratio, ${method === "Ewma" ? "EWMA" : "uncoupled rolling"}`}>
      {method === "Ewma" && low !== null && high !== null && (
        <>
          <rect x={PAD.left} width={W - PAD.left - PAD.right} y={y(high)} height={y(low) - y(high)} {...RIBBON} />
          <text x={W - PAD.right + 6} y={(y(high) + y(low)) / 2} dy="0.32em" fontSize={10} fill="currentColor">typical {low}–{high}</text>
        </>
      )}
      {method === "Ewma" && review !== null && (
        <>
          <line x1={PAD.left} x2={W - PAD.right} y1={y(review)} y2={y(review)} stroke="var(--color-caution)" strokeDasharray="6 4" strokeWidth={1.5} />
          <text x={W - PAD.right + 6} y={y(review)} dy="0.32em" fontSize={10} fill="var(--color-caution)">{review} review</text>
        </>
      )}
      <YGrid y={y} ticks={4} format={(v) => v.toFixed(1)} />
      <path d={path} fill="none" stroke="var(--color-text)" strokeWidth={2.4} strokeLinecap="round" style={GLOW} />
      <DateAxis x={x} height={H} />
    </Frame>
  );
}

function RatioReadout({ acwr }: { acwr: Acwr }) {
  if (acwr.availability === "BuildingBaseline") {
    return <p className="text-sm text-muted">Unlocks in <span className="num text-text">{acwr.unlocksInDays}</span> days ({acwr.historyDays}/{acwr.daysNeeded} days of history).</p>;
  }
  if (acwr.ratio === null) return <p className="text-sm text-muted">n/a (no chronic load yet)</p>;
  return (
    <p className="flex items-baseline gap-3">
      <span className="display text-6xl leading-none font-extrabold text-text tabular-nums">{fmt(acwr.ratio, 2)}</span>
      <span className="text-sm text-muted">{acwr.band ? BAND_TEXT[acwr.band] : "no band on this view"}</span>
    </p>
  );
}

const PLAIN_SESSIONS = 6;

/** The same data without the ratio, the methods and the tables: how much, compared with what they're used to. */
function PlainLoad({ view, locked }: { view: LoadView; locked: boolean }) {
  const sessions = view.gpsSessions.slice(0, PLAIN_SESSIONS);
  return (
    <div className="space-y-5">
      <Panel title="Training, day by day">
        <LoadChart view={view} science={false} />
        {locked && <p className="mt-2 text-sm text-muted">The lines appear in {view.ewma.unlocksInDays} days, once there's a month of history to compare with.</p>}
      </Panel>
      {sessions.length > 0 && (
        <section aria-labelledby="last-sessions" className="glass rounded-2xl p-5">
          <h3 id="last-sessions" className="text-base font-medium">Last sessions, from the GPS vest</h3>
          <ul className="mt-2 divide-y divide-white/8">
            {sessions.map((g) => (
              <li key={`${g.date}-${g.title}`} className="flex flex-wrap items-baseline gap-x-6 py-2.5">
                <span className="num w-16 text-sm text-muted">{formatShortDate(g.date)}</span>
                <span className="min-w-40 flex-1">{g.title.replace(/^MD[+\-−]?\d*\s+/, "")}{g.dataQuality === "Poor" && <span className="ml-2 text-xs text-caution">poor signal, too low</span>}</span>
                <span className="w-24 text-right"><span className="num">{fmt(g.totalDistanceM / 1000, 1)}</span> <span className="text-sm text-muted">km</span></span>
                <span className="w-40 text-right"><span className="text-sm text-muted">top speed</span> <span className="num">{fmt(g.maxSpeedKmh, 1)}</span> <span className="text-sm text-muted">km/h</span></span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  );
}

export function LoadTab({ athleteId }: { athleteId: number }) {
  const load = useLoad(athleteId);
  const science = useView((s) => s.science);
  const [method, setMethod] = useState<"Ewma" | "UncoupledRolling">("Ewma");
  if (load.isPending) return <Loading />;
  if (load.isError) return <QueryError error={load.error} />;
  const view = load.data;
  if (view.availability === "NotConsented" || view.availability === "NotAvailable") return <EmptyState title="Not available for this athlete" />;

  const acwr = method === "Ewma" ? view.ewma : view.uncoupled;
  const locked = view.ewma.availability === "BuildingBaseline";
  if (!science) return <PlainLoad view={view} locked={locked} />;
  return (
    <div className="space-y-5">
      <Panel title="Acute vs chronic load" action={<InfoChip metricKey="acwr-ewma" label="Why is this metric contested?" />}>
        <div className="relative">
          <div className={locked ? "opacity-60" : ""}><LoadChart view={view} science /></div>
          {locked && (
            <div className="absolute inset-0 flex items-center justify-center">
              <p className="glass rounded-2xl bg-bg/90 px-5 py-4 text-center text-sm">
                Acute vs chronic load unlocks in <span className="num text-volt">{view.ewma.unlocksInDays}</span> days.<br />
                <span className="text-muted">Chronic load needs {view.ewma.daysNeeded} days of history.</span>
              </p>
            </div>
          )}
        </div>
        <p className="mt-2 text-xs text-muted">Bars: daily session load (sRPE, AU; rest days are 0; faded bars include an imputed RPE). Lines: EWMA acute (7-day) and chronic (28-day).</p>
      </Panel>

      <div className="grid grid-cols-1 gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
        <Panel title="Ratio" action={<InfoChip metricKey={method === "Ewma" ? "acwr-ewma" : "acwr-uncoupled"} />}>
          <div role="radiogroup" aria-label="Calculation method" className="glass mb-4 inline-flex rounded-full p-1 text-sm">
            {(["Ewma", "UncoupledRolling"] as const).map((m) => (
              <button key={m} role="radio" aria-checked={method === m} onClick={() => setMethod(m)}
                className={`min-h-9 rounded-full px-4 ${method === m ? "bg-white/15 text-text" : "text-muted hover:text-text"}`}>
                {m === "Ewma" ? "EWMA" : "Uncoupled rolling"}
              </button>
            ))}
          </div>
          <div className={view.isLowCompliance ? "opacity-50" : ""}>
            <RatioReadout acwr={acwr} />
            <p className="mt-1 text-xs text-muted">Method: {method === "Ewma" ? `EWMA, λ = 2/(N+1), N = ${view.ewma.acuteWindowDays} / ${view.ewma.chronicWindowDays}` : "last 7 days ÷ mean week of weeks 2–4"}. Thresholds don't transfer between methods.</p>
          </div>
          {view.isLowCompliance && <p className="mt-2 text-xs text-caution">Greyed out: only {fmt(view.rpeCompliancePct)}% of sessions in the last 28 days have an RPE.</p>}
          <dl className="mt-4 grid grid-cols-2 gap-3 text-sm">
            <div><dt className="text-xs text-muted">Week-on-week</dt><dd className="num">{view.weekChange.changePct !== null ? `${signed(view.weekChange.changePct, 0)}%` : "—"}</dd></div>
            <div><dt className="text-xs text-muted">Last 7 days</dt><dd className="num">{fmt(view.weekChange.thisWeekAu)} AU</dd></div>
          </dl>
          {view.flags.length > 0 && (
            <ul className="mt-4 space-y-1 text-sm">
              {view.flags.map((f) => <li key={f.kind} className="text-caution">▴ <span className="text-text">{f.text}</span></li>)}
            </ul>
          )}
        </Panel>
        <Panel title={method === "Ewma" ? "Ratio over time (EWMA)" : "Ratio over time (uncoupled rolling)"}>
          {locked ? <EmptyState title={`Not shown until ${view.ewma.daysNeeded} days of history`} /> : <div className={view.isLowCompliance ? "opacity-50" : ""}><RatioChart view={view} method={method} /></div>}
          {method === "Ewma" && !locked && view.ewma.typicalLow !== null && (
            <p className="mt-2 text-xs text-muted">Typical range {view.ewma.typicalLow}–{view.ewma.typicalHigh}: one setting for every player. Being inside it doesn't mean safe, and being above it doesn't predict an injury.</p>
          )}
          {method === "UncoupledRolling" && <p className="mt-2 text-xs text-muted">No band on this view: there is no published "typical range" for the uncoupled ratio.</p>}
        </Panel>
      </div>

      <Panel title="Monotony and strain by week" action={<InfoChip metricKey="monotony" />}>
        <table className="w-full text-sm">
          <thead className="text-left text-xs text-muted"><tr><th className="py-1 font-normal">Week ending</th><th className="font-normal">Load (AU)</th><th className="font-normal">Monotony</th><th className="font-normal">Strain</th></tr></thead>
          <tbody>
            {view.weeks.map((w) => (
              <tr key={w.weekEnding} className="border-t border-white/8">
                <td className="py-1.5">{formatShortDate(w.weekEnding)}</td>
                <td className="num">{fmt(w.loadAu)}</td>
                <td className="num">{w.monotony !== null ? fmt(w.monotony, 2) : "n/a"}</td>
                <td className="num">{fmt(w.strainAu)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <p className="mt-2 text-xs text-muted">The {view.ewma.monotonyCutOff} monotony cut-off is a practitioner heuristic, not a threshold from Foster's papers.</p>
      </Panel>

      <Panel title="GPS sessions" action={<InfoChip metricKey="hsr-distance" />}>
        <ScrollStrip label="GPS sessions">
          <table className="w-full min-w-[720px] text-sm">
            <thead className="text-left text-xs text-muted">
              <tr>{["Date", "Session", "Min", "Distance (m)", "HSR (m)", "Sprint (m)", "Acc / Dec", "Max (km/h)", "% MSS", "Hz"].map((h) => <th key={h} className="py-1 font-normal">{h}</th>)}</tr>
            </thead>
            <tbody>
              {view.gpsSessions.slice(0, 20).map((g) => (
                <tr key={`${g.date}-${g.title}`} className={`border-t border-white/8 ${g.dataQuality !== "Good" ? "text-muted" : ""}`} title={g.dataQuality !== "Good" ? `GPS quality: ${g.dataQuality}` : undefined}>
                  <td className="py-1.5">{formatShortDate(g.date)}</td>
                  <td className="max-w-[14rem] truncate">{g.title}{g.dataQuality !== "Good" ? ` · ${g.dataQuality.toLowerCase()} signal` : ""}{g.fromVestFile ? " · vest file" : ""}</td>
                  <td className="num">{g.durationMin}</td>
                  <td className="num">{fmt(g.totalDistanceM)}</td>
                  <td className="num">{fmt(g.hsrDistanceM)}</td>
                  <td className="num">{fmt(g.sprintDistanceM)}</td>
                  <td className="num">{g.accels} / {g.decels}</td>
                  <td className="num">{fmt(g.maxSpeedKmh, 1)}</td>
                  <td className="num">{fmt(g.pctOfMss)}</td>
                  <td className="num">{g.sampleRateHz}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </ScrollStrip>
        <p className="mt-2 text-xs text-muted">HSR = 19.8–25.2 km/h (sprint excluded); sprint &gt; 25.2 km/h; accels/decels beyond ±3 m/s². PlayerLoad needs accelerometer data and is not derived from positions. Accelerations and decelerations are the least certain numbers here: compare them only within the same vest system.</p>
      </Panel>
    </div>
  );
}
