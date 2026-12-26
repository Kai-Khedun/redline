import { Outlet, useLocation } from "react-router";
import { useMeta } from "../api/hooks";
import { Go } from "./transition";

/** The frame around pages anyone can open without signing in. */
export function PublicShell() {
  const meta = useMeta();
  const { pathname } = useLocation();
  return (
    <div className="flex min-h-screen flex-col">
      <div aria-hidden="true" className="night" />
      <header className="flex items-center justify-between px-5 py-5 md:px-10">
        <Go to="/" className="display text-3xl font-extrabold tracking-wider text-volt uppercase">Redline</Go>
        <Go to="/login" className="btn-quiet">Sign in</Go>
      </header>
      <main data-page={pathname} className="flex-1 px-5 py-8 md:px-10"><Outlet /></main>
      <footer className="px-5 py-6 text-xs leading-relaxed text-muted md:px-10">{meta.data?.credits.map((c) => <p key={c}>{c}</p>)}</footer>
    </div>
  );
}
