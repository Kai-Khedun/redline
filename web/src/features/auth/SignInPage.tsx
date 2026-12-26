import { useState, type FormEvent } from "react";
import { Navigate, useLocation } from "react-router";
import { useMeta } from "../../api/hooks";
import type { AuthOptions } from "../../api/types";
import { Go } from "../../app/transition";
import { isSignedIn, useSession } from "../../state/session";
import { FilmCanvas, useMovement } from "../landing/Film";
import { useAuthOptions, useDemoLogin, useLogin } from "./api";

const FIELD = "field mt-1 w-full text-base";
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
      {login.error && <p role="alert" className="rounded-xl border border-flag/40 bg-flag/10 px-3 py-2 text-sm">{login.error.message}</p>}
      <button type="submit" disabled={login.isPending} className="btn min-h-13 w-full text-base">
        {login.isPending ? "Signing in…" : "Sign in"}
      </button>
      <p className="text-xs text-muted">Players use the login they set up at the end of onboarding. No login yet? Ask staff for your invite link.</p>
      {onDemo && <button type="button" onClick={onDemo} className={LINK_BUTTON}>Pick a demo role instead</button>}
    </form>
  );
}

/** On a local demo stack: one click signs you in as a role, without a password. */
function DemoRoles({ options, demo, onEmail }: { options: AuthOptions; demo: ReturnType<typeof useDemoLogin>; onEmail: (() => void) | null }) {
  const [athleteId, setAthleteId] = useState<number | null>(null);
  const picked = athleteId ?? options.athletes[0]?.id ?? null;
  return (
    <div className="mt-3">
      <p className="text-muted">Pick who you are. Each role sees different data, and the API enforces it.</p>
      <ul className="mt-5 space-y-2.5">
        {options.roles.filter((r) => r.key !== "Athlete").map((r) => (
          <li key={r.key}>
            <button type="button" disabled={demo.isPending} onClick={() => demo.mutate({ role: r.key })}
              className="glass group flex w-full items-center justify-between gap-4 rounded-2xl px-5 py-3.5 text-left transition-colors hover:bg-white/8 disabled:opacity-50">
              <span>
                <span className="display block text-2xl leading-tight font-semibold">{r.label}</span>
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
          className="field min-w-0 flex-1 rounded-full text-sm">
          {options.athletes.map((a) => <option key={a.id} value={a.id}>#{a.shirtNumber} {a.name}</option>)}
        </select>
        <button type="button" disabled={demo.isPending || picked === null} onClick={() => demo.mutate({ role: "Athlete", athleteId: picked })}
          className="btn-quiet shrink-0 px-4">
          Sign in as athlete
        </button>
      </div>
      {demo.error && <p role="alert" className="mt-3 text-sm text-flag">{demo.error.message}</p>}
      {onEmail && <button type="button" onClick={onEmail} className={`mt-4 ${LINK_BUTTON}`}>Use email and password</button>}
    </div>
  );
}

/** /login: pick who you are, with the match playing behind. */
export default function SignInPage() {
  const session = useSession();
  const from = (useLocation().state as { from?: string } | null)?.from;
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
  return (
    <div data-page="/login" className="relative flex min-h-screen flex-col bg-bg">
      <FilmCanvas movement={movement} />
      <header className="relative px-5 py-5 md:px-14"><Go to="/" className="display text-3xl font-extrabold tracking-wider text-volt uppercase">Redline</Go></header>
      <main data-chapter={0} className="relative flex flex-1 items-center justify-center px-5 py-8">
        <section aria-labelledby="signin-title" className="glass rise w-full max-w-lg rounded-3xl bg-bg/70 p-6 backdrop-blur-xl md:p-9">
          <h1 id="signin-title" className="display text-6xl leading-none font-extrabold uppercase md:text-7xl">Sign in</h1>
          {options.isPending ? <div data-loading="" className="h-80" /> : demoRoles && !useEmail
            ? <DemoRoles options={demoRoles} demo={demo} onEmail={demoRoles.publicDemo ? null : () => setUseEmail(true)} />
            : <EmailForm login={login} onDemo={demoRoles ? () => setUseEmail(false) : null} />}
        </section>
      </main>
      <footer className="relative bg-bg/80 px-5 py-5 text-xs leading-relaxed text-muted md:px-14">
        {meta.data?.credits.map((c) => <p key={c}>{c}</p>)}
        {meta.data && <p>{meta.data.hostingNotice}</p>}
      </footer>
    </div>
  );
}
