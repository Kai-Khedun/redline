import { NavLink, Outlet, useLocation } from "react-router";
import { useMeta } from "../api/hooks";
import { useAuthOptions, useDemoLogin, useSignOut } from "../features/auth/api";
import { useSession } from "../state/session";
import { useView } from "../state/view";
import { NavIcon, type IconName } from "../ui/Icons";
import { formatDate } from "../ui/format";

interface NavItem { to: string; label: string; icon: IconName }

const NAV: NavItem[] = [
  { to: "/", label: "Today", icon: "squad" },
  { to: "/planner", label: "Week planner", icon: "planner" },
  { to: "/rtp", label: "Return to play", icon: "rtp" },
  { to: "/pulse", label: "Match replay", icon: "pulse" },
  { to: "/live", label: "Live", icon: "live" },
  { to: "/run", label: "Your run", icon: "run" },
  { to: "/reports/weekly", label: "Weekly report", icon: "report" },
  { to: "/data-trust", label: "Data trust", icon: "trust" },
  { to: "/setup", label: "Setup", icon: "setup" },
];

/** The athlete app's own pages (the staff pages are role-gated in the API anyway). */
const ATHLETE_NAV: NavItem[] = [
  { to: "/me", label: "My day", icon: "day" },
  { to: "/run", label: "My runs", icon: "run" },
  { to: "/me/privacy", label: "My privacy", icon: "privacy" },
];

/**
 * Who is signed in, and Sign out. On a demo stack the presenter can also switch role in one click (a new demo sign-in:
 * the API sees a different token, so health data really disappears for the Coach).
 */
function UserMenu() {
  const { role, athleteId, displayName } = useSession();
  const options = useAuthOptions();
  const demo = useDemoLogin();
  const signOut = useSignOut();
  const switchTo = (next: string, id: number | null) => demo.mutate({ role: next, athleteId: next === "Athlete" ? id : null });

  return (
    // One row that never wraps: the selects shrink instead. Wrapping would make the header's height depend on the web
    // fonts (a wider font wraps sooner), and the page would jump when they arrive.
    <div className="flex min-w-0 flex-1 flex-nowrap items-center justify-end gap-2">
      {options.data?.demoSignIn ? (
        <>
          <label className="sr-only" htmlFor="role">Demo role</label>
          <select id="role" value={role} disabled={demo.isPending} title="Demo role"
            onChange={(e) => switchTo(e.target.value, athleteId ?? options.data.athletes[0]?.id ?? null)}
            className="min-w-0 max-w-[13rem] flex-1 truncate rounded-md border border-line bg-raised px-2 py-1.5 text-sm">
            {options.data.roles.map((r) => (
              <option key={r.key} value={r.key} title={r.sees}>{r.label}</option>
            ))}
          </select>
          {role === "Athlete" && (
            <>
              <label className="sr-only" htmlFor="athlete">Signed in as</label>
              <select id="athlete" value={athleteId ?? ""} disabled={demo.isPending} onChange={(e) => switchTo("Athlete", Number(e.target.value))}
                className="min-w-0 max-w-[13rem] flex-1 truncate rounded-md border border-line bg-raised px-2 py-1.5 text-sm">
                {options.data.athletes.map((a) => (
                  <option key={a.id} value={a.id}>#{a.shirtNumber} {a.name}</option>
                ))}
              </select>
            </>
          )}
        </>
      ) : (
        <span className="min-w-0 truncate text-sm">{displayName}</span>
      )}
      <button type="button" onClick={signOut} className="shrink-0 whitespace-nowrap rounded-md border border-line px-2 py-1.5 text-sm text-muted hover:text-text">Sign out</button>
    </div>
  );
}

/** Everyday words, or the same findings with their numbers and methods. */
function WordsSwitch({ className }: { className: string }) {
  const { science, setScience } = useView();
  const side = (on: boolean) => `rounded-full px-3 py-1 text-sm ${on ? "bg-raised text-text" : "text-muted hover:text-text"}`;
  return (
    <div role="group" aria-label="How findings are explained" className={`${className} shrink-0 rounded-full border border-line p-0.5`}>
      <button type="button" aria-pressed={!science} onClick={() => setScience(false)} className={side(!science)}>Plain</button>
      <button type="button" aria-pressed={science} onClick={() => setScience(true)} className={side(science)}>Science</button>
    </div>
  );
}

export function Layout() {
  const meta = useMeta();
  const options = useAuthOptions();
  const role = useSession((s) => s.role);
  const { pathname } = useLocation();
  // The header's contents (club name, demo badge, role menu) come from two tiny requests. Waiting for them before the
  // first paint means the header never changes height and pushes the page down (layout shift).
  if (meta.isPending || options.isPending) {
    return <div className="min-h-screen bg-bg" aria-busy="true" />;
  }
  return (
    <div className="flex min-h-screen">
      <nav aria-label="Main" className="vt-nav sticky top-0 hidden h-screen w-56 shrink-0 flex-col border-r border-line bg-bg px-3 py-5 md:flex print:hidden">
        <NavLink to="/" className="display mb-8 px-3 text-3xl font-extrabold uppercase tracking-wider text-volt">Redline</NavLink>
        <ul className="space-y-1">
          {(role === "Athlete" ? ATHLETE_NAV : NAV).map((n) => (
            <li key={n.to}>
              <NavLink
                to={n.to}
                end
                className={({ isActive }) =>
                  `flex items-center gap-3 rounded-md px-3 py-2 text-sm ${isActive ? "text-text [&_svg]:text-volt" : "text-muted hover:text-text"}`
                }
              >
                <NavIcon name={n.icon} />
                <span>{n.label}</span>
              </NavLink>
            </li>
          ))}
        </ul>
      </nav>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="vt-header sticky top-0 z-30 flex flex-wrap items-center gap-x-4 gap-y-2 border-b border-line bg-bg/90 px-5 py-3 backdrop-blur print:hidden">
          <div className="flex min-w-0 flex-1 items-center gap-4">
            <div className="min-w-0">
              <p className="truncate text-sm text-text">{meta.data ? `${meta.data.clubName} · ${meta.data.squadName}` : "Redline"}</p>
              <p className="num truncate text-xs text-muted">{meta.data ? `${formatDate(meta.data.asOf)} · end of day` : " "}</p>
            </div>
            {meta.data?.isSynthetic && (
              <span className="shrink-0 rounded border border-line px-2 py-0.5 text-[11px] uppercase tracking-wider text-muted" title={meta.data.credits[0]}>
                Demo data
              </span>
            )}
          </div>
          {/* Phones: the user menu has its own full-width row, so the header is always two rows tall. */}
          <div className="flex w-full min-w-0 items-center gap-3 sm:ml-auto sm:w-auto">
            {/* On a phone the athlete app has no room for it, and is in plain words anyway. */}
            <WordsSwitch className={role === "Athlete" ? "hidden sm:flex" : "flex"} />
            <UserMenu />
          </div>
        </header>

        {/* At least a screen tall, so the footer starts below the fold and doesn't jump when the page's data arrives. */}
        <main data-page={pathname} className="min-h-screen flex-1 px-5 py-6 print:min-h-0 print:p-0">
          <Outlet />
        </main>

        <footer className="border-t border-line px-5 py-4 text-xs leading-relaxed text-muted print:border-0 print:px-0">
          {meta.data?.credits.map((c) => <p key={c}>{c}</p>)}
          {meta.data && <p>{meta.data.hostingNotice}</p>}
        </footer>
      </div>
    </div>
  );
}
