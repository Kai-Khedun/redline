import { useState, type FormEvent } from "react";
import { useMutation } from "@tanstack/react-query";
import { MotionConfig, motion, useReducedMotion } from "motion/react";
import { Link } from "react-router";
import { ApiError, apiPost } from "../../api/client";
import type { MintCard } from "../../api/types";
import type { AuthSession } from "../../state/session";
import { CountUp } from "../../ui/CountUp";
import { useAuthOptions, useStartSession } from "../auth/api";
import { Big } from "./ConsentForm";
import { useCard, useMint } from "./api";

const LABEL: Record<string, string> = {
  Speed: "Speed", Acceleration: "Accel", RepeatSprint: "Repeat sprint", Aerobic: "Aerobic", Power: "Power", Robustness: "Robustness",
};
const TEST_NAME: Record<string, string> = {
  MaxSpeed: "maximal sprint speed", Sprint10: "10 m sprint", Cmj: "countermovement jump", Ift3015: "30-15 IFT", YoYoIr1: "Yo-Yo IR1",
};
const SIZE = 220;
/** Room around the radar for the axis labels. */
const PAD = 34;
const CENTRE = SIZE / 2;
const RADIUS = 78;
const MIN = 40;
const MAX = 99;

/** What every rating is compared with (shown on the card face too: screenshots travel without the notes). */
export const REFERENCE_LEGEND = "70 = senior pro reference average";

const ordinal = (n: number) => `${n}${n % 10 === 1 && n !== 11 ? "st" : n % 10 === 2 && n !== 12 ? "nd" : n % 10 === 3 && n !== 13 ? "rd" : "th"}`;

/**
 * A percentile to the nearest 5: with assumed reference SDs, "percentile 32" would claim more precision than there is
 * (science review). The tails are capped.
 */
export function roughPercentile(p: number): string {
  if (p < 2.5) return "below the 5th percentile";
  if (p > 97.5) return "above the 95th percentile";
  return `about the ${ordinal(Math.round(p / 5) * 5)} percentile`;
}

/** Point on axis i (of n) at a rating (40 at the centre, 99 at the rim). */
function point(i: number, n: number, rating: number) {
  const angle = -Math.PI / 2 + (2 * Math.PI * i) / n;
  const r = (RADIUS * (Math.max(MIN, rating) - MIN)) / (MAX - MIN);
  return [CENTRE + r * Math.cos(angle), CENTRE + r * Math.sin(angle)] as const;
}

/**
 * Six qualities as a radar. Unrated axes are dashed and labelled "not tested", never drawn as zero, and no line or
 * fill crosses them: only neighbouring rated axes are joined (a chord across an unrated axis would imply a value).
 */
function Radar({ card, animate }: { card: MintCard; animate: boolean }) {
  const n = card.qualities.length;
  const rated = card.qualities.map((q, i) => ({ q, i })).filter((x) => x.q.rating !== null);
  const neighbours = rated.flatMap(({ q, i }) => {
    const next = card.qualities[(i + 1) % n];
    return next && next.rating !== null ? [[point(i, n, q.rating ?? MIN), point((i + 1) % n, n, next.rating)] as const] : [];
  });
  return (
    <svg viewBox={`${-PAD} ${-PAD / 2} ${SIZE + 2 * PAD} ${SIZE + PAD}`} className="mx-auto w-full max-w-[280px]" role="img"
      aria-label={`Qualities: ${card.qualities.map((q) => `${LABEL[q.quality]} ${q.rating ?? "not tested"}`).join(", ")}`}>
      {[55, 70, 85, 99].map((ring) => (
        <polygon key={ring} points={card.qualities.map((_, i) => point(i, n, ring).join(",")).join(" ")} fill="none" stroke="rgba(232,237,242,0.12)" />
      ))}
      {card.qualities.map((q, i) => {
        const [x, y] = point(i, n, MAX);
        const [lx, ly] = point(i, n, MAX + 14);
        return (
          <g key={q.quality}>
            <line x1={CENTRE} y1={CENTRE} x2={x} y2={y} stroke="rgba(232,237,242,0.18)" strokeDasharray={q.rating === null ? "3 3" : undefined} />
            <text x={lx} y={ly} textAnchor="middle" dominantBaseline="middle" fontSize={9} fill={q.rating === null ? "var(--color-nodata)" : "var(--color-muted)"}>
              <tspan x={lx}>{LABEL[q.quality]}</tspan>
              {q.rating === null && <tspan x={lx} dy={10} fontSize={8}>not tested</tspan>}
            </text>
          </g>
        );
      })}
      <motion.g initial={animate ? { opacity: 0, scale: 0.2 } : false} animate={{ opacity: 1, scale: 1 }} style={{ transformOrigin: "50% 50%" }}
        transition={{ duration: 0.9, ease: "easeOut", delay: 0.4 }}>
        {neighbours.map(([a, b]) => (
          <g key={`${a.join()}-${b.join()}`}>
            <polygon points={`${CENTRE},${CENTRE} ${a.join(",")} ${b.join(",")}`} fill="rgba(212,255,58,0.16)" />
            <line x1={a[0]} y1={a[1]} x2={b[0]} y2={b[1]} stroke="var(--color-volt)" strokeWidth={1.5} />
          </g>
        ))}
      </motion.g>
      {rated.map(({ q, i }) => {
        const [x, y] = point(i, n, q.rating ?? MIN);
        return <circle key={q.quality} cx={x} cy={y} r={2.5} fill="var(--color-volt)" />;
      })}
    </svg>
  );
}

/** The holographic Athlete Card (brief §4.5 step 8). Original design. */
export function AthleteCardView({ card, animate }: { card: MintCard; animate: boolean }) {
  return (
    <motion.div
      initial={animate ? { rotateY: 80, opacity: 0, scale: 0.9 } : false}
      animate={{ rotateY: 0, opacity: 1, scale: 1 }}
      transition={{ duration: 1.1, ease: [0.2, 0.8, 0.2, 1] }}
      className="card-holo relative mx-auto w-full max-w-[320px] rounded-[22px] p-[2px]">
      <div className="rounded-[20px] bg-surface/95 p-5">
        <div className="flex items-start justify-between">
          <div>
            <p className="display text-6xl leading-none text-volt">{card.overall === null ? "–" : <CountUp value={card.overall} />}</p>
            <p className="text-xs uppercase tracking-widest text-muted">{card.overall === null ? "overall after 3 tests" : "overall"}</p>
            <p className="mt-0.5 text-[10px] text-muted">vs senior pro reference</p>
          </div>
          <div className="text-right">
            <p className="display text-3xl">{card.shirtNumber}</p>
            <p className="text-xs text-muted">{card.positionLabel}</p>
          </div>
        </div>
        <Radar card={card} animate={animate} />
        <p className="display text-center text-2xl uppercase leading-tight">{card.name}</p>
        <p className="text-center text-xs text-muted">{card.clubName}</p>
        <p className="mt-2 text-center text-[10px] text-nodata">{REFERENCE_LEGEND} · scale 40–99</p>
      </div>
    </motion.div>
  );
}

export function CardMintStep({ token }: { token: string }) {
  const card = useCard(token, true);
  const mint = useMint(token);
  const reduced = useReducedMotion() ?? false;
  if (card.isPending) return <p className="text-muted">Getting your results…</p>;
  if (card.isError) return <p className="text-flag">{card.error.message}</p>;
  const data = card.data;
  const rated = data.qualities.filter((q) => q.rating !== null).length;
  return (
    <MotionConfig reducedMotion="user">
    <div className="space-y-5">
      <h2 className="display text-3xl uppercase">{data.minted ? "Your Athlete Card" : "Mint your card"}</h2>
      {data.minted ? <AthleteCardView card={data} animate={!reduced && mint.isSuccess} /> : (
        <p className="text-sm text-muted">Your baseline tests become your card: {rated} of 6 qualities can be rated from the tests you've done.</p>
      )}
      <p className="text-xs text-muted">{data.referenceNote} {REFERENCE_LEGEND}.</p>
      <ul className="space-y-2 text-sm">
        {data.qualities.map((q) => (
          <li key={q.quality} className="rounded-xl border border-line p-3">
            <div className="flex items-baseline justify-between">
              <span className="font-semibold">{LABEL[q.quality]}</span>
              <span className="num text-lg">{q.rating ?? "–"}</span>
            </div>
            {q.rating !== null ? (
              <p className="text-xs text-muted">
                From your {TEST_NAME[q.test ?? ""] ?? q.test}: <span className="num text-text">{q.value} {q.unit}</span> ({q.percentile === null ? "" : roughPercentile(q.percentile)} of the reference). {q.reference}
                {q.verified === false && <span className="ml-1 rounded bg-raised px-1 text-[10px] uppercase text-caution">reference assumed</span>}
              </p>
            ) : <p className="text-xs text-muted">Not rated: {q.missing}.</p>}
          </li>
        ))}
      </ul>
      {!data.minted && (
        <>
          {mint.error && <p role="alert" className="text-sm text-flag">{mint.error.message}</p>}
          <Big disabled={mint.isPending || rated < 3} onClick={() => mint.mutate()}>{rated < 3 ? "Do at least 3 tests first" : "Mint my card"}</Big>
        </>
      )}
      {data.minted && <CreateLogin token={token} />}
    </div>
    </MotionConfig>
  );
}

/** The last step: the athlete picks an email and password for the Redline app, then it opens signed in. */
function CreateLogin({ token }: { token: string }) {
  const options = useAuthOptions();
  const start = useStartSession();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const create = useMutation<AuthSession, ApiError, void>({
    mutationFn: () => apiPost(`/api/onboarding/${token}/account`, { email, password }),
    onSuccess: (session) => start(session),
  });
  const minLength = options.data?.minPasswordLength ?? 12;
  const submit = (e: FormEvent) => {
    e.preventDefault();
    create.mutate();
  };

  return (
    <form onSubmit={submit} className="space-y-3 rounded-2xl border border-line bg-surface p-4" aria-labelledby="login-title">
      <h3 id="login-title" className="text-lg font-semibold">Set up your login</h3>
      <p className="text-sm text-muted">You'll use it to open the Redline app for your daily check-in and to see your own data.</p>
      <div>
        <label htmlFor="new-email" className="block text-sm text-muted">Email</label>
        <input id="new-email" type="email" autoComplete="email" required value={email} onChange={(e) => setEmail(e.target.value)}
          className="mt-1 w-full rounded-lg border border-line bg-raised px-3 py-2.5 text-base" />
      </div>
      <div>
        <label htmlFor="new-password" className="block text-sm text-muted">Password</label>
        <input id="new-password" type="password" autoComplete="new-password" required minLength={minLength} value={password}
          onChange={(e) => setPassword(e.target.value)} aria-describedby="password-rule"
          className="mt-1 w-full rounded-lg border border-line bg-raised px-3 py-2.5 text-base" />
        <p id="password-rule" className="mt-1 text-xs text-muted">At least {minLength} characters. A short sentence works well.</p>
      </div>
      {create.error && (
        <p role="alert" className="rounded-lg border border-flag/40 bg-flag/10 px-3 py-2 text-sm">
          {create.error.message} {create.error.status === 409 && <Link to="/login" className="text-tracking underline">Go to sign-in</Link>}
        </p>
      )}
      <button type="submit" disabled={create.isPending} className="w-full rounded-xl bg-volt px-4 py-3.5 text-base font-semibold text-bg hover:brightness-110 disabled:opacity-50">
        {create.isPending ? "Setting up…" : "Create my login and open the app"}
      </button>
    </form>
  );
}
