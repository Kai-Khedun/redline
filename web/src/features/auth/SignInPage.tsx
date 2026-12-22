import { useState, type FormEvent, type ReactNode } from "react";
import { Navigate, useLocation } from "react-router";
import { useMeta } from "../../api/hooks";
import type { AuthOptions } from "../../api/types";
import { isSignedIn, useSession } from "../../state/session";
import { OpeningCanvas, useMovement } from "./Opening";
import { useAuthOptions, useDemoLogin, useLogin } from "./api";

const FIELD = "mt-1 w-full rounded-lg border border-line bg-bg/70 px-3 py-2.5 text-base";
const LINK_BUTTON = "text-sm text-muted underline decoration-line underline-offset-4 hover:text-text";

function EmailForm({ login, onDemo }: { login: ReturnType<typeof useLogin>; onDemo: (() => void) | null }) {
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const submit = (e: FormEvent) => {
    e.preventDefault();
    login.mutate({ email, password });
  };
  return (
    <form onSubmit={submit} className="mt-4 space-y-4" aria-labelledby="signin-title">
      <div>
        <label htmlFor="email" className="block text-sm text-muted">Email</label>
        <input id="email" type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} className={FIELD} />
      </div>
      <div>
        <label htmlFor="password" className="block text-sm text-muted">Password</label>
        <input id="password" type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} className={FIELD} />
      </div>
      {login.error && <p role="alert" className="rounded-lg border border-flag/40 bg-flag/10 px-3 py-2 text-sm">{login.error.message}</p>}
      <button type="submit" disabled={login.isPending} className="w-full rounded-lg bg-volt px-4 py-3 text-base font-medium text-bg hover:brightness-110 disabled:opacity-50">
        {login.isPending ? "Signing in…" : "Sign in"}
      </button>
      <p className="text-xs text-muted">Players use the login they set up at the end of onboarding. No login yet? Ask staff for your invite link.</p>
      {onDemo && <button type="button" onClick={onDemo} className={LINK_BUTTON}>Pick a demo role instead</button>}
    </form>
  );
}

/** On a local demo stack: one click signs you in as a role, without a password. */
function DemoRoles({ options, demo, onEmail }: { options: AuthOptions; demo: ReturnType<typeof useDemoLogin>; onEmail: () => void }) {
  const [athleteId, setAthleteId] = useState<number | null>(null);
  const picked = athleteId ?? options.athletes[0]?.id ?? null;
  return (
    <div className="mt-3">
      <p className="text-sm text-muted">Pick who you are. Each role sees different data, and the API enforces it.</p>
      <ul className="mt-3 divide-y divide-line border-y border-line">
        {options.roles.filter((r) => r.key !== "Athlete").map((r) => (
          <li key={r.key}>
            <button type="button" disabled={demo.isPending} onClick={() => demo.mutate({ role: r.key })}
              className="group flex w-full items-center justify-between gap-4 py-3 text-left disabled:opacity-50">
              <span>
                <span className="block font-medium group-hover:text-volt">{r.label}</span>
                <span className="block text-xs text-muted">{r.sees}</span>
              </span>
              <span aria-hidden="true" className="text-muted transition-transform group-hover:translate-x-1 group-hover:text-volt">→</span>
            </button>
          </li>
        ))}
      </ul>
      <div className="mt-3 flex gap-2">
        <label htmlFor="demo-athlete" className="sr-only">Athlete to sign in as</label>
        <select id="demo-athlete" value={picked ?? ""} onChange={(e) => setAthleteId(Number(e.target.value))}
          className="min-w-0 flex-1 rounded-lg border border-line bg-bg/70 px-2 py-2.5 text-sm">
          {options.athletes.map((a) => <option key={a.id} value={a.id}>#{a.shirtNumber} {a.name}</option>)}
        </select>
        <button type="button" disabled={demo.isPending || picked === null} onClick={() => demo.mutate({ role: "Athlete", athleteId: picked })}
          className="shrink-0 rounded-lg border border-line px-3 py-2.5 text-sm hover:border-muted disabled:opacity-50">
          Sign in as athlete
        </button>
      </div>
      {demo.error && <p role="alert" className="mt-3 text-sm text-flag">{demo.error.message}</p>}
      <button type="button" onClick={onEmail} className={`mt-4 ${LINK_BUTTON}`}>Use email and password</button>
    </div>
  );
}

/** One scroll chapter: words on the left, the canvas picture fills the rest. */
function Chapter({ index, title, children }: { index: number; title: ReactNode; children: ReactNode }) {
  return (
    <section data-chapter={index} className="mx-auto flex min-h-[130vh] max-w-7xl items-start px-5 pt-[25vh] md:items-center md:px-10 md:pt-0">
      <div className="max-w-md">
        <h2 className="display text-5xl leading-[0.95] font-extrabold uppercase md:text-6xl">{title}</h2>
        <div className="mt-5 space-y-3 text-base leading-relaxed text-muted">{children}</div>
      </div>
    </section>
  );
}

/** /login: the opening. A real match plays behind the sign-in; scrolling tells what Redline does with it. */
export default function SignInPage() {
  const session = useSession();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from;
  const meta = useMeta();
  const options = useAuthOptions();
  const login = useLogin(from);
  const demo = useDemoLogin(from);
  const movement = useMovement();
  const [useEmail, setUseEmail] = useState(false);

  if (isSignedIn(session)) {
    return <Navigate to={session.role === "Athlete" ? "/me" : (from ?? "/")} replace />;
  }

  const demoRoles = options.data?.demoSignIn ? options.data : null;
  const total = movement ? Math.round(movement.totalM / 10) * 10 : null;
  const fast = movement ? Math.round(movement.fastM / 10) * 10 : null;

  return (
    <div className="relative bg-bg">
      <OpeningCanvas movement={movement} />
      <main className="relative">
        <section data-chapter={0} className="mx-auto flex min-h-screen max-w-7xl flex-col px-5 pt-6 pb-10 md:px-10">
          <p className="display text-3xl font-extrabold tracking-wider text-volt uppercase">Redline</p>
          <div className="flex flex-1 flex-col justify-between gap-[34vh] pt-8 lg:flex-row lg:items-center lg:gap-10 lg:pt-0">
            <div className="max-w-xl lg:self-start lg:pt-[7vh]">
              <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase md:text-8xl">Know who's on the edge</h1>
              <p className="mt-4 max-w-md text-lg text-text/90">Readiness, load and recovery for a football squad, with the maths behind every number.</p>
            </div>
            <section aria-labelledby="signin-title" className="w-full shrink-0 rounded-2xl border border-line bg-surface/85 p-6 backdrop-blur-md lg:w-[25rem]">
              <h2 id="signin-title" className="text-lg font-medium">Sign in</h2>
              {options.isPending ? <div className="h-80" /> : demoRoles && !useEmail
                ? <DemoRoles options={demoRoles} demo={demo} onEmail={() => setUseEmail(true)} />
                : <EmailForm login={login} onDemo={demoRoles ? () => setUseEmail(false) : null} />}
            </section>
          </div>
          <p className="mt-8 text-sm text-muted">Behind this: 36 fast seconds of a real match, from open tracking data. Scroll to see what we do with it.</p>
        </section>

        <Chapter index={1} title={total ? <><span className="text-volt">{total.toLocaleString("en-ZA")} metres</span> in 36 seconds</> : "Every metre counted"}>
          <p>The same 22 players, lined up by how far each one ran in that clip.{fast ? ` Together they covered about ${fast} m faster than 19.8 km/h.` : ""}</p>
          <p>Redline measures this from raw positions whenever the broadcast shows play. About 40% of the positions in this clip were off camera, so they're estimates. In the app, those are marked.</p>
        </Chapter>

        <Chapter index={2} title="A lot, for him?">
          <p>One midfielder from our demo season, day by day. The grey line is what he's used to: a 28-day average that counts recent days more. Each dot is the same over seven days.</p>
          <p>He'd been on the bench for weeks, then started twice in five days. The same week would be ordinary for a teammate. For him it's a jump.</p>
        </Chapter>

        <Chapter index={3} title={<>Two people to <span className="whitespace-nowrap text-flag">talk to</span></>}>
          <p>That's what the morning screen comes down to: who needs a conversation today, and the numbers behind it.</p>
          <p>Redline doesn't predict injuries and won't give you a risk score. The staff decide, with the player.</p>
          {demoRoles && (
            <button type="button" disabled={demo.isPending} onClick={() => demo.mutate({ role: "HeadOfPerformance" })}
              className="mt-3 rounded-lg bg-volt px-6 py-3.5 text-base font-medium text-bg hover:brightness-110 disabled:opacity-50">
              Open the command centre
            </button>
          )}
        </Chapter>
      </main>
      <footer className="relative border-t border-line bg-bg px-5 py-6 text-xs leading-relaxed text-muted md:px-10">
        {meta.data?.credits.map((c) => <p key={c}>{c}</p>)}
        {meta.data && <p>{meta.data.hostingNotice}</p>}
      </footer>
    </div>
  );
}
