import { Suspense, lazy, useState } from "react";
import { Link } from "react-router";
import { useLines } from "../../api/hooks";
import type { CheckInAnswers, Me, MyRtp, MyWeek, SessionToRate } from "../../api/types";
import { formatDate, formatShortDate } from "../../ui/format";
import { AREAS } from "../../ui/line/areas";
import { LinePicture } from "../../ui/line/LinePicture";
import { drawable } from "../../ui/line/shape";
import { Loading, Panel, QueryError } from "../../ui/Panel";
import { Stage } from "../../ui/Stage";
import { Big, ErrorText } from "../onboarding/ConsentForm";
import { CHECK_IN_INTRO, CR10, RPE_INTRO, WELLNESS_ITEMS, type WellnessKey } from "./checkInCopy";
import { useView } from "../../state/view";
import { useCheckIn, useLatestRun, useMe, useMyCard, useRate } from "./api";

const Replay = lazy(() => import("../runs/RunPage").then((m) => ({ default: m.Replay })));
const AthleteCardView = lazy(() => import("../onboarding/CardMint").then((m) => ({ default: m.AthleteCardView })));

const weekday = new Intl.DateTimeFormat("en-ZA", { weekday: "short", timeZone: "UTC" });

/**
 * The top of the player's day: their own line. Until today's check-in is done it opens on training, so yesterday's
 * answers don't sit above today's questions. It never opens on something the player chose not to share.
 */
function MyLine({ me }: { me: Me }) {
  const lines = useLines(me.athleteId);
  const [choice, setChoice] = useState<string | null>(null);
  const all = lines.data?.lines ?? [];
  const waiting = me.wellnessAllowed && !me.checkIn;
  const besides = ["training", "jump"].map((key) => all.find((l) => l.key === key)).find((l) => l && drawable(l.points));
  const opening = waiting || !me.wellnessAllowed ? besides ?? all[0] : all[0];
  const shown = all.find((l) => l.key === choice) ?? opening;
  const nudge = waiting && (choice === null || choice === "mornings");
  return (
    <Stage title={`Hi ${me.firstName}`}
      lead={nudge ? "Five quick questions are waiting below. There are no right answers." : shown && <span className="text-text first-letter:uppercase">{shown.text}</span>}
      aside={me.reminder && <p className="text-sm text-muted">Check-in reminder at {me.reminder}</p>}>
      {lines.isPending && <div className="h-[25.3rem] md:h-[25rem]"><Loading label="Drawing your line" /></div>}
      {lines.isError && <div className="mt-6"><QueryError error={lines.error} /></div>}
      {shown && (
        <>
          <LinePicture line={shown} mine className="mt-4 h-48 md:h-72" />
          <div role="group" aria-label="Your lines" className="relative z-10 mt-4 grid grid-cols-4 gap-1.5 sm:flex sm:gap-2">
            {all.map((l) => (
              <button key={l.key} type="button" aria-pressed={l === shown} onClick={() => setChoice(l.key)}
                className={`min-h-10 rounded-full px-1 text-[13px] sm:px-5 sm:text-sm ${l === shown ? "glass-lit" : "glass text-muted hover:text-text"}`}>{AREAS[l.key]!.short}</button>
            ))}
          </div>
          {drawable(shown.points) && (
            <p className="mt-4 max-w-2xl text-sm text-muted">
              {AREAS[shown.key]!.about("your")}
              {shown.key === "mornings" && " There are no right answers. A low morning is something to talk about, not a bad mark."}
            </p>
          )}
        </>
      )}
    </Stage>
  );
}

/** One 1–5 item as five big buttons, the scale's ends written underneath. */
function ScaleItem({ item, value, onChange }: { item: (typeof WELLNESS_ITEMS)[number]; value: number | undefined; onChange: (v: number) => void }) {
  return (
    <fieldset>
      <legend className="font-medium">{item.label}</legend>
      <div className="mt-2 grid grid-cols-5 gap-2">
        {[1, 2, 3, 4, 5].map((v) => (
          <button key={v} type="button" aria-pressed={value === v} aria-label={`${item.label} ${v} of 5${v === 1 ? `: ${item.low}` : v === 5 ? `: ${item.high}` : ""}`}
            onClick={() => onChange(v)}
            className={`display min-h-13 rounded-xl text-2xl transition-colors ${value === v ? "glass-lit text-text" : "glass text-muted hover:text-text"}`}>{v}</button>
        ))}
      </div>
      <div className="mt-1 flex justify-between text-xs text-muted"><span>{item.low}</span><span>{item.high}</span></div>
    </fieldset>
  );
}

const optionalNumber = (s: string) => (s.trim() === "" ? null : Number(s));

function CheckInForm({ me, onDone }: { me: Me; onDone: () => void }) {
  const checkIn = useCheckIn();
  const prev = me.checkIn;
  const [answers, setAnswers] = useState<Partial<Record<WellnessKey, number>>>(prev ? { fatigue: prev.fatigue, sleep: prev.sleep, soreness: prev.soreness, stress: prev.stress, mood: prev.mood } : {});
  const [extra, setExtra] = useState({ sleepHours: prev?.sleepHours?.toString() ?? "", rmssdMs: prev?.rmssdMs?.toString() ?? "", restingHr: prev?.restingHr?.toString() ?? "" });
  const complete = WELLNESS_ITEMS.every((i) => answers[i.key] !== undefined);
  const input = "field mt-1 w-full text-base";
  const submit = () => {
    const body: CheckInAnswers = {
      fatigue: answers.fatigue ?? 0, sleep: answers.sleep ?? 0, soreness: answers.soreness ?? 0, stress: answers.stress ?? 0, mood: answers.mood ?? 0,
      sleepHours: optionalNumber(extra.sleepHours), rmssdMs: optionalNumber(extra.rmssdMs), restingHr: optionalNumber(extra.restingHr),
    };
    checkIn.mutate(body, { onSuccess: onDone });
  };
  return (
    <div className="space-y-5">
      <p className="text-muted">{CHECK_IN_INTRO}</p>
      {WELLNESS_ITEMS.map((item) => <ScaleItem key={item.key} item={item} value={answers[item.key]} onChange={(v) => setAnswers((a) => ({ ...a, [item.key]: v }))} />)}
      <details className="glass rounded-2xl p-4 text-sm" open={!!prev?.rmssdMs}>
        <summary className="cursor-pointer text-muted">Sleep hours and HRV (optional)</summary>
        <div className="mt-2 grid grid-cols-3 gap-2">
          <label className="text-xs text-muted">Sleep (h)<input type="number" inputMode="decimal" value={extra.sleepHours} onChange={(e) => setExtra({ ...extra, sleepHours: e.target.value })} className={input} /></label>
          <label className="text-xs text-muted">HRV RMSSD (ms)<input type="number" inputMode="decimal" value={extra.rmssdMs} onChange={(e) => setExtra({ ...extra, rmssdMs: e.target.value })} className={input} /></label>
          <label className="text-xs text-muted">Resting HR (bpm)<input type="number" inputMode="numeric" value={extra.restingHr} onChange={(e) => setExtra({ ...extra, restingHr: e.target.value })} className={input} /></label>
        </div>
        <p className="mt-2 text-xs text-muted">From your HRV app, measured on waking, before getting up. Resting HR is saved with your HRV reading.</p>
      </details>
      <ErrorText error={checkIn.error} />
      <Big disabled={!complete || checkIn.isPending} onClick={submit}>{complete ? "Save check-in" : "Answer all five"}</Big>
    </div>
  );
}

function CheckInPanel({ me }: { me: Me }) {
  const [editing, setEditing] = useState(false);
  if (!me.wellnessAllowed) {
    return (
      <Panel title="Morning check-in">
        <p className="text-sm text-muted">Check-ins are off because HRV & wellness consent is off. You can switch it on in <Link to="/me/privacy" className="text-tracking underline">My privacy</Link>.</p>
      </Panel>
    );
  }
  const done = me.checkIn;
  return (
    <Panel title="Morning check-in" action={done && !editing ? <button type="button" onClick={() => setEditing(true)} className="text-xs text-tracking underline">Change</button> : undefined}>
      {done && !editing ? (
        <div>
          <p className="text-ready">Done for today. Thanks.</p>
          <ul className="mt-4 grid grid-cols-5 gap-1 text-center text-xs text-muted">
            {WELLNESS_ITEMS.map((i) => (
              <li key={i.key}>
                <span className="display block text-4xl leading-tight font-semibold text-text">{done[i.key]}</span>{i.short}
                {/* The scale's end words, so "Stress 5" can't be read as "very stressed". */}
                {(done[i.key] === 1 || done[i.key] === 5) && <span className="block text-[10px] text-nodata">{done[i.key] === 1 ? i.low : i.high}</span>}
              </li>
            ))}
          </ul>
          <p className="mt-3 text-xs text-muted">Each answer 1–5, higher is better.</p>
          {done.rmssdMs !== null && <p className="mt-2 text-xs text-muted">HRV <span className="num text-text">{done.rmssdMs} ms</span>{done.restingHr !== null && <> · resting HR <span className="num text-text">{done.restingHr} bpm</span></>}</p>}
        </div>
      ) : <CheckInForm me={me} onDone={() => setEditing(false)} />}
    </Panel>
  );
}

function RateSession({ session }: { session: SessionToRate }) {
  const rate = useRate();
  const [picked, setPicked] = useState<number | null>(session.rpe);
  return (
    <li className="glass rounded-2xl p-4">
      <p className="font-medium">{session.title}</p>
      <p className="text-xs text-muted">{formatShortDate(session.date)}, {session.durationMin} minutes</p>
      <div className="mt-3 grid grid-cols-11 gap-1" role="group" aria-label={`How hard was ${session.title}?`}>
        {Array.from({ length: 11 }, (_, v) => (
          <button key={v} type="button" aria-pressed={picked === v} aria-label={`${v}${CR10[v] ? `: ${CR10[v]}` : ""}`} disabled={rate.isPending}
            onClick={() => { setPicked(v); rate.mutate({ sessionId: session.sessionId, rpe: v }); }}
            className={`display min-h-11 rounded-lg text-lg transition-colors ${picked === v ? "glass-lit text-text" : "bg-white/6 text-muted hover:bg-white/12 hover:text-text"}`}>{v}</button>
        ))}
      </div>
      <p className="mt-2 text-xs text-muted">
        {picked === null ? "Not rated yet." : `${picked}${CR10[picked] ? `: ${CR10[picked]}` : ""}`}
        {session.rpe !== null && picked === session.rpe && " · saved"}
      </p>
      <ErrorText error={rate.error} />
    </li>
  );
}

function SessionsPanel({ me }: { me: Me }) {
  if (!me.performanceAllowed) {
    return <Panel title="Rate your sessions"><p className="text-sm text-muted">Session ratings are part of GPS & performance consent, which is off.</p></Panel>;
  }
  return (
    <Panel title="Rate your sessions">
      <p className="mb-3 text-sm text-muted">{RPE_INTRO}</p>
      {me.sessions.length === 0 ? <p className="text-sm text-muted">No sessions today or yesterday.</p> : (
        <ul className="space-y-3">{me.sessions.map((s) => <RateSession key={s.sessionId} session={s} />)}</ul>
      )}
    </Panel>
  );
}

/** The athlete's own week, drawn before it is explained. Never compared with anyone. */
function WeekPanel({ week, performance }: { week: MyWeek; performance: boolean }) {
  const science = useView((s) => s.science);
  const max = Math.max(1, ...week.days.map((d) => d.loadAu ?? 0));
  const weeks = [{ label: "Last 7 days", au: week.thisWeekAu }, { label: "7 days before", au: week.lastWeekAu }];
  const biggest = Math.max(1, ...weeks.map((w) => w.au ?? 0));
  return (
    <Panel title="My week">
      {!performance && <p className="text-sm text-muted">Training load is part of GPS & performance consent, which is off.</p>}
      <div className="mt-1 grid grid-cols-7 gap-1.5 text-center" role="list" aria-label="The last 7 days">
        {week.days.map((d, i) => (
          <div key={d.date} role="listitem" aria-label={`${formatDate(d.date)}: load ${d.loadAu ?? "not shown"} AU, check-in ${d.wellnessMean ?? "none"}`}>
            {performance && (
              <div className="flex h-32 flex-col justify-end">
                {science && <span className="num text-[10px] text-muted">{d.loadAu ? Math.round(d.loadAu) : ""}</span>}
                <div className="grow-y rounded-t-md bg-gradient-to-t from-tracking/25 to-tracking" style={{ height: `${((d.loadAu ?? 0) / max) * 82}%`, ["--i" as string]: i }} />
              </div>
            )}
            <p className="mt-1 text-[11px] text-muted">{weekday.format(new Date(`${d.date}T00:00:00Z`))}</p>
            <p className="num text-xs text-text" title="Check-in average (1–5, higher is better)">{d.wellnessMean?.toFixed(1) ?? "·"}</p>
          </div>
        ))}
      </div>
      <p className="mt-2 text-xs text-muted">Bars: how much you trained. Numbers: your check-in average that morning (1–5, higher is better).</p>
      {performance && week.thisWeekAu !== null && week.lastWeekAu !== null && (
        <dl className="mt-5 space-y-2">
          {weeks.map((w, i) => (
            <div key={w.label} className="grid grid-cols-[6.5rem_1fr] items-center gap-3 text-sm">
              <dt className="text-muted">{w.label}</dt>
              <dd className="flex items-center gap-2">
                <span aria-hidden="true" className={`grow-x h-3 rounded-full ${i ? "bg-white/30" : "bg-tracking"}`} style={{ width: `${((w.au ?? 0) / biggest) * 100}%`, ["--i" as string]: i * 4 }} />
                <span className={science ? "num shrink-0 text-xs text-muted" : "sr-only"}>{Math.round(w.au ?? 0)} AU</span>
              </dd>
            </div>
          ))}
        </dl>
      )}
      {performance && <p className="mt-3 text-xs text-muted">Training is counted as minutes × how hard you said it felt. If you didn't rate a session, it's estimated from your team-mates' ratings.</p>}
    </Panel>
  );
}

/** The athlete's card, and their newest run at its fastest: things worth opening the app for. */
function Highlights() {
  const card = useMyCard();
  const run = useLatestRun();
  const [playing, setPlaying] = useState(false);
  return (
    <>
      <Panel title="Fastest five seconds, last run added">
        {run.data ? (
          playing ? <Suspense fallback={<Loading label="Turning on the floodlights" />}><Replay run={run.data} highlight /></Suspense> : (
            <button type="button" onClick={() => setPlaying(true)} className="group block w-full text-left">
              <span className="display block text-7xl leading-none font-extrabold">{run.data.fastestKmh?.toFixed(1) ?? "–"}<span className="ml-1.5 text-2xl text-muted">km/h</span></span>
              <span className="mt-1 block text-sm text-muted">{run.data.name}</span>
              <span className="btn mt-4">Watch it in the stadium</span>
            </button>
          )
        ) : (
          <>
            <p className="text-sm text-muted">Add a run from your watch or phone and see yourself do it again in the stadium. Only you can see it.</p>
            <Link to="/run" className="btn mt-4">Add a run</Link>
          </>
        )}
      </Panel>
      {card.data?.minted && (
        <section aria-labelledby="my-card">
          <h2 id="my-card" className="mb-3 text-base font-medium">My card</h2>
          <Suspense fallback={<Loading />}><AthleteCardView card={card.data} animate={false} /></Suspense>
        </section>
      )}
    </>
  );
}

/**
 * The athlete's own return to play: the stage in plain words and the staff's guides against their own level before the
 * injury. Worded so a guide is never a test to pass, and the decision is made with the player, not by the numbers.
 */
function RtpPanel({ rtp }: { rtp: MyRtp }) {
  const reached = rtp.guides.filter((g) => g.reached === true).length;
  const signOffs = (rtp.physioSignedOff ? 1 : 0) + (rtp.performanceSignedOff ? 1 : 0);
  // Early on (injured, rehab) a target reads as something to chase: say it's what staff look for before full training.
  const early = rtp.stage === "Injured" || rtp.stage === "RehabControl";
  const view = (key: string | null) => (key === "Ready" ? "ready" : key === "NotSure" ? "not sure yet" : null);
  return (
    <Panel title="My return to play">
      <p className="display text-4xl leading-tight font-semibold">{rtp.stageTitle}{rtp.bodyRegion && <span className="font-sans text-sm font-normal text-muted"> · {rtp.bodyRegion.toLowerCase()}</span>}</p>
      <p className="text-sm text-muted">{rtp.stageText}{!rtp.closed && ` Day ${rtp.daysInStage + 1} of this stage.`}</p>
      {rtp.dataAvailability === "NotConsented" ? (
        <p className="mt-3 text-sm text-muted">Your health & medical consent is off, so your return-to-play details aren't shown here. You can change that in My privacy.</p>
      ) : rtp.guides.length > 0 && (
        <>
          <p className="mt-3 text-sm text-muted">
            The staff's guides, each against your own level before the injury ({reached} of {rtp.guides.length} reached so far). They help you and the
            staff decide together; they never move you on by themselves.
          </p>
          <ul className="mt-3 space-y-3">
            {rtp.guides.map((g) => (
              <li key={g.title} className="glass rounded-2xl p-4 text-sm">
                <div className="mb-1 flex items-start justify-between gap-3">
                  <span className="font-medium">{g.title}</span>
                  <span className={`display text-3xl leading-none ${g.reached ? "text-ready" : "text-text"}`}>{g.valuePct !== null ? `${g.valuePct}%` : "–"}</span>
                </div>
                <p className="text-xs text-muted">
                  {g.valuePct === null ? g.missing
                    : early ? `of your level before the injury · before full training the staff look for about ${g.targetPct}%`
                    : `of your level before the injury · the staff are aiming for ${g.targetPct}%`}
                </p>
              </li>
            ))}
          </ul>
          <p className="mt-2 text-sm">Don't chase these numbers on your own: each step is planned with the medical team.</p>
        </>
      )}
      {rtp.stage === "ReturnToSport" && (
        <p className="mt-3 text-sm text-muted">
          Back to playing needs the physio and the head of performance to sign off, after asking how you feel about it ({signOffs} of 2 so far).
          {view(rtp.physioPlayerView) && ` You told the physio: ${view(rtp.physioPlayerView)}.`}
          {view(rtp.performancePlayerView) && ` You told the head of performance: ${view(rtp.performancePlayerView)}.`}
          {" "}If you don't feel ready, say so: they won't sign you off until you've talked it through.
        </p>
      )}
    </Panel>
  );
}

/** /me: the athlete app (brief §4.6). Morning check-in, session ratings, the athlete's own week and return to play. */
export default function MePage() {
  const me = useMe();
  if (me.isPending) return <Loading label="Loading your day" />;
  if (me.isError) return <QueryError error={me.error} />;
  const data = me.data;
  return (
    <div className="mx-auto max-w-6xl space-y-5 pb-10">
      <MyLine me={data} />
      <div className="grid items-start gap-5 lg:grid-cols-2">
        <div className="space-y-5">
          {data.rtp && <RtpPanel rtp={data.rtp} />}
          <CheckInPanel me={data} />
          <SessionsPanel me={data} />
        </div>
        <div className="space-y-5">
          <WeekPanel week={data.week} performance={data.performanceAllowed} />
          <Highlights />
        </div>
      </div>
    </div>
  );
}
