import { useState } from "react";
import { NavLink, Outlet, useLocation } from "react-router";
import { useMeta } from "../api/hooks";
import { useAuthOptions, useDemoLogin, useSignOut } from "../features/auth/api";
import { ONLINE } from "../online/online";
import { useSession } from "../state/session";
import { useView } from "../state/view";
import { NavIcon, type IconName } from "../ui/Icons";
import { formatDate } from "../ui/format";

interface NavItem { to: string; label: string; icon: IconName; coach?: false }

/** The staff pages. `coach: false` marks the ones the API doesn't open for a coach, so the menu doesn't lead there. */
const NAV: NavItem[] = [
  { to: "/", label: "Today", icon: "squad" },
  { to: "/planner", label: "Week planner", icon: "planner" },
  { to: "/rtp", label: "Return to play", icon: "rtp", coach: false },
  { to: "/pulse", label: "Match replay", icon: "pulse" },
  { to: "/live", label: "Live", icon: "live" },
  { to: "/run", label: "Your run", icon: "run" },
  { to: "/reports/weekly", label: "Weekly report", icon: "report" },
  { to: "/data-trust", label: "Data trust", icon: "trust", coach: false },
  { to: "/setup", label: "Setup", icon: "setup" },
];

/** Live needs a server for phones to connect to, and the online copy has none. */
const staffPages = (role: string) => NAV.filter((n) => (role !== "Coach" || n.coach !== false) && !(ONLINE && n.to === "/live"));

/** The athlete app's own pages (the staff pages are role-gated in the API anyway). */
const athletePages = (athleteId: number | null): NavItem[] => [
  { to: "/me", label: "My day", icon: "day" },
  { to: `/players/${athleteId}`, label: "My lines", icon: "line" },
  { to: "/run", label: "My runs", icon: "run" },
  { to: "/me/privacy", label: "My privacy", icon: "privacy" },
];

/** Pages where a visitor can type or change something. On the public demo they say up front that nothing is saved. */
const FORM_PAGES = ["/me", "/me/privacy", "/rtp", "/setup"];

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
            className={`field min-h-9 min-w-0 truncate rounded-full px-3 py-1 text-sm sm:max-w-[13rem] ${role === "Athlete" ? "w-28" : "flex-auto"}`}>
            {options.data.roles.map((r) => (
              <option key={r.key} value={r.key} title={r.sees}>{r.label}</option>
            ))}
          </select>
          {role === "Athlete" && (
            <>
              <label className="sr-only" htmlFor="athlete">Signed in as</label>
              <select id="athlete" value={athleteId ?? ""} disabled={demo.isPending} onChange={(e) => switchTo("Athlete", Number(e.target.value))}
                className="field min-h-9 min-w-0 flex-auto truncate rounded-full px-3 py-1 text-sm sm:max-w-[13rem]">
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
      <button type="button" onClick={signOut} className="btn-quiet min-h-9 shrink-0 px-3.5 py-1 text-sm whitespace-nowrap">Sign out</button>
    </div>
  );
}

/** Everyday words, or the same findings with their numbers and methods. */
function WordsSwitch({ className }: { className: string }) {
  const { science, setScience } = useView();
  const side = (on: boolean) => `rounded-full px-3 py-1 text-sm ${on ? "bg-white/14 text-text" : "text-muted hover:text-text"}`;
  return (
    <div role="group" aria-label="How findings are explained" className={`${className} shrink-0 rounded-full border border-white/13 bg-white/5 p-0.5`}>
      <button type="button" aria-pressed={!science} onClick={() => setScience(false)} className={side(!science)}>Plain</button>
      <button type="button" aria-pressed={science} onClick={() => setScience(true)} className={side(science)}>Science</button>
    </div>
  );
}

/** On a staff member's phone these four sit under your thumb; the rest open from More. */
const PHONE_TABS = ["/", "/planner", "/pulse", ONLINE ? "/run" : "/live"];

/** The phone's menu: a bar along the bottom of the screen, with `first` on it and the other pages behind More. */
function PhoneNav({ pages, first }: { pages: NavItem[]; first: string[] }) {
  const [open, setOpen] = useState(false);
  const { pathname } = useLocation();
  const tab = (active: boolean) => `flex min-h-14 flex-1 flex-col items-center justify-center gap-1 text-[11px] ${active ? "text-text [&_svg]:text-volt" : "text-muted"}`;
  const more = pages.filter((n) => !first.includes(n.to));
  return (
    <nav aria-label="Main" className="vt-phone-nav sticky bottom-0 z-40 border-t border-white/10 bg-bg/95 pb-[env(safe-area-inset-bottom)] backdrop-blur md:hidden print:hidden"
      onKeyDown={(e) => { if (e.key === "Escape") setOpen(false); }}>
      {open && (
        <ul id="more-pages" className="rise grid grid-cols-2 gap-1 border-b border-white/10 p-3">
          {more.map((n) => (
            <li key={n.to}>
              <NavLink to={n.to} onClick={() => setOpen(false)} className={({ isActive }) => `flex min-h-12 items-center gap-3 rounded-xl px-3 text-sm ${isActive ? "bg-white/10 text-text [&_svg]:text-volt" : "text-muted"}`}>
                <NavIcon name={n.icon} /><span>{n.label}</span>
              </NavLink>
            </li>
          ))}
        </ul>
      )}
      <div className="flex">
        {pages.filter((n) => first.includes(n.to)).map((n) => (
          <NavLink key={n.to} to={n.to} end={n.to === "/" || n.to === "/me"} className={({ isActive }) => tab(isActive && !open)}><NavIcon name={n.icon} /><span>{n.label.replace("Week planner", "Planner").replace("Match replay", "Replay")}</span></NavLink>
        ))}
        {more.length > 0 && <button type="button" aria-expanded={open} aria-controls="more-pages" onClick={() => setOpen(!open)} className={tab(open || more.some((n) => pathname.startsWith(n.to)))}><NavIcon name="more" /><span>More</span></button>}
      </div>
    </nav>
  );
}

export function Layout() {
  const meta = useMeta();
  const options = useAuthOptions();
  const { role, athleteId } = useSession();
  const { pathname } = useLocation();
  const pages = role === "Athlete" ? athletePages(athleteId) : staffPages(role);
  // The header's contents (club name, demo badge, role menu) come from two tiny requests. Waiting for them before the
  // first paint means the header never changes height and pushes the page down (layout shift).
  if (meta.isPending || options.isPending) {
    return <div className="min-h-screen bg-bg" aria-busy="true" />;
  }
  return (
    <div className="flex min-h-screen">
      <div aria-hidden="true" className="night" />
      <nav aria-label="Main" className="vt-nav sticky top-0 hidden h-screen w-56 shrink-0 flex-col border-r border-white/8 bg-white/[0.02] px-3 py-5 md:flex print:hidden">
        <NavLink to="/" className="display mb-8 px-3 text-3xl font-extrabold uppercase tracking-wider text-volt">Redline</NavLink>
        <ul className="space-y-1">
          {pages.map((n) => (
            <li key={n.to}>
              <NavLink
                to={n.to}
                end
                className={({ isActive }) =>
                  `flex items-center gap-3 rounded-md px-3 py-2 text-sm ${isActive ? "bg-white/8 text-text [&_svg]:text-volt" : "text-muted hover:text-text"}`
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
        <header className="vt-header sticky top-0 z-30 flex flex-wrap items-center gap-x-4 gap-y-2 border-b border-white/8 bg-bg/80 px-5 py-3 backdrop-blur-xl print:hidden">
          <div className="flex min-w-0 flex-1 items-center gap-4">
            <div className="min-w-0">
              {/* A phone has room for the short version only. */}
              <p className="truncate text-sm text-text">
                {meta.data ? <>{meta.data.clubName}<span className="hidden sm:inline"> · {meta.data.squadName}</span></> : "Redline"}
              </p>
              <p className="num truncate text-xs text-muted">
                {meta.data ? <>{formatDate(meta.data.asOf)}<span className="hidden sm:inline"> · end of day</span></> : " "}
              </p>
            </div>
            {meta.data?.isSynthetic && (
              <span className={`shrink-0 rounded border border-line px-2 py-0.5 text-[11px] uppercase tracking-wider text-muted ${role === "Athlete" ? "" : "hidden sm:inline"}`} title={meta.data.credits[0]}>
                {options.data?.publicDemo ? "Public demo" : "Demo data"}
              </span>
            )}
          </div>
          {role !== "Athlete" && <WordsSwitch className="flex sm:hidden" />}
          {/* Phones and tablets: the user menu has its own full-width row, so the club's name is never cut off. */}
          <div className="flex w-full min-w-0 items-center gap-3 lg:ml-auto lg:w-auto">
            {/* On a phone it sits beside the club's name instead. The athlete app is in plain words anyway. */}
            <WordsSwitch className="hidden sm:flex" />
            <UserMenu />
          </div>
        </header>

        {/* At least a screen tall, so the footer starts below the fold and doesn't jump when the page's data arrives. */}
        <main data-page={pathname} className="min-h-screen flex-1 px-5 py-6 print:min-h-0 print:p-0">
          {options.data?.publicDemo && FORM_PAGES.includes(pathname) && (
            <p className="mb-5 max-w-2xl text-sm text-muted">Public demo: look around freely. The players are made up, and saving is switched off.</p>
          )}
          <Outlet />
        </main>

        <footer className="border-t border-white/8 px-5 py-4 text-xs leading-relaxed text-muted print:border-0 print:px-0">
          {meta.data?.credits.map((c) => <p key={c}>{c}</p>)}
          {meta.data && <p>{meta.data.hostingNotice}</p>}
        </footer>
        <PhoneNav key={pathname} pages={pages} first={role === "Athlete" ? pages.map((n) => n.to) : PHONE_TABS} />
      </div>
    </div>
  );
}
