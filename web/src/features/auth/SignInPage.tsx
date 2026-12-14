import { useState, type FormEvent } from "react";
import { Navigate, useLocation } from "react-router";
import { useMeta } from "../../api/hooks";
import { isSignedIn, useSession } from "../../state/session";
import { useAuthOptions, useDemoLogin, useLogin } from "./api";

/** /login: email + password, and on a local demo stack a one-click "sign in as a role". */
export default function SignInPage() {
  const session = useSession();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from;
  const meta = useMeta();
  const options = useAuthOptions();
  const login = useLogin(from);
  const demo = useDemoLogin(from);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [athleteId, setAthleteId] = useState<number | null>(null);

  if (isSignedIn(session)) {
    return <Navigate to={session.role === "Athlete" ? "/me" : (from ?? "/")} replace />;
  }

  const submit = (e: FormEvent) => {
    e.preventDefault();
    login.mutate({ email, password });
  };
  const pickedAthlete = athleteId ?? options.data?.athletes[0]?.id ?? null;

  return (
    <div className="flex min-h-screen flex-col bg-bg">
      <main className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-10">
        <h1 className="display text-5xl font-bold uppercase tracking-wider text-volt">Redline</h1>
        <p className="mt-1 text-muted">{meta.data ? `${meta.data.clubName} · ${meta.data.squadName}` : "Athlete intelligence"}</p>

        <form onSubmit={submit} className="mt-8 space-y-4 rounded-2xl border border-line bg-surface p-5" aria-labelledby="signin-title">
          <h2 id="signin-title" className="text-lg font-semibold">Sign in</h2>
          <div>
            <label htmlFor="email" className="block text-sm text-muted">Email</label>
            <input id="email" type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)}
              className="mt-1 w-full rounded-lg border border-line bg-raised px-3 py-2.5 text-base" />
          </div>
          <div>
            <label htmlFor="password" className="block text-sm text-muted">Password</label>
            <input id="password" type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)}
              className="mt-1 w-full rounded-lg border border-line bg-raised px-3 py-2.5 text-base" />
          </div>
          {login.error && <p role="alert" className="rounded-lg border border-flag/40 bg-flag/10 px-3 py-2 text-sm">{login.error.message}</p>}
          <button type="submit" disabled={login.isPending} className="w-full rounded-xl bg-volt px-4 py-3 text-base font-semibold text-bg hover:brightness-110 disabled:opacity-50">
            {login.isPending ? "Signing in…" : "Sign in"}
          </button>
          <p className="text-xs text-muted">Players: use the login you set up at the end of onboarding. No login yet? Ask staff for your invite link.</p>
        </form>

        {options.data?.demoSignIn && (
          <section className="mt-6 rounded-2xl border border-dashed border-line p-5" aria-labelledby="demo-title">
            <h2 id="demo-title" className="text-lg font-semibold">Demo sign-in</h2>
            <p className="mt-1 text-sm text-muted">This demo stack lets you sign in as any role without a password. The API still checks the role on every request.</p>
            <div className="mt-4 grid gap-2">
              {options.data.roles.filter((r) => r.key !== "Athlete").map((r) => (
                <button key={r.key} type="button" disabled={demo.isPending} onClick={() => demo.mutate({ role: r.key })}
                  className="rounded-lg border border-line px-3 py-2.5 text-left hover:border-muted disabled:opacity-50">
                  <span className="block font-medium">{r.label}</span>
                  <span className="block text-xs text-muted">{r.sees}</span>
                </button>
              ))}
              <div className="flex gap-2">
                <label htmlFor="demo-athlete" className="sr-only">Athlete to sign in as</label>
                <select id="demo-athlete" value={pickedAthlete ?? ""} onChange={(e) => setAthleteId(Number(e.target.value))}
                  className="min-w-0 flex-1 rounded-lg border border-line bg-raised px-2 py-2.5 text-sm">
                  {options.data.athletes.map((a) => (
                    <option key={a.id} value={a.id}>#{a.shirtNumber} {a.name}</option>
                  ))}
                </select>
                <button type="button" disabled={demo.isPending || pickedAthlete === null} onClick={() => demo.mutate({ role: "Athlete", athleteId: pickedAthlete })}
                  className="shrink-0 rounded-lg border border-line px-3 py-2.5 text-sm hover:border-muted disabled:opacity-50">
                  Sign in as athlete
                </button>
              </div>
            </div>
            {demo.error && <p role="alert" className="mt-3 text-sm text-flag">{demo.error.message}</p>}
          </section>
        )}
      </main>
      <footer className="border-t border-line px-5 py-4 text-xs leading-relaxed text-muted">
        {meta.data?.credits.map((c) => <p key={c}>{c}</p>)}
        {meta.data && <p>{meta.data.hostingNotice}</p>}
      </footer>
    </div>
  );
}
