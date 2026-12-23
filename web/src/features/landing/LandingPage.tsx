import { useState, type ReactNode } from "react";
import { useMeta } from "../../api/hooks";
import { Go } from "../../app/transition";
import { PlayerDot } from "../../ui/PlayerDot";
import { useAuthOptions, useDemoLogin } from "../auth/api";
import { FilmCanvas, useMovement } from "./Film";

/** The player the story is about. On a demo stack his dot leaves this page and lands on the Today screen. */
const HERO = "Sipho Ndlovu";

const AUTHOR = { name: "Kai Khedun", github: "https://github.com/Kai-Khedun" };

const PRIMARY = "inline-block rounded-full bg-volt px-7 py-4 text-base font-medium text-bg transition-transform hover:scale-[1.03] active:scale-[0.98] disabled:opacity-60";
const SECONDARY = "inline-block rounded-full bg-text/10 px-7 py-4 text-base text-text backdrop-blur-sm transition-colors hover:bg-text/20";

/** One picture of the film. The words hold still while the dots move, then make way for the next. */
function Scene({ index, id, title, children }: { index: number; id: string; title: ReactNode; children: ReactNode }) {
  return (
    <section data-chapter={index} id={id} className="film-scene mx-auto min-h-[170vh] max-w-[100rem] px-5 md:px-14">
      <div className="film-words sticky top-[11vh] max-w-xl md:top-[24vh] md:w-[38%] md:max-w-none">
        <h2 className="display text-5xl leading-[0.9] font-extrabold uppercase md:text-7xl xl:text-8xl">{title}</h2>
        <div className="mt-4 max-w-md space-y-3 text-base text-text/85 md:mt-6 md:text-lg">{children}</div>
      </div>
    </section>
  );
}

const VIEWS = [
  { key: "coach", label: "Coach", sees: [true, true, false, false, false], says: "The coach gets the reasons in plain words. Nobody's private answers." },
  { key: "performance", label: "Performance", sees: [true, true, true, false, false], says: "The head of performance also gets the answers and injury status, but not medical notes." },
  { key: "physio", label: "Physio", sees: [true, true, true, true, false], says: "Medical staff also get the answers and notes behind the reasons." },
  { key: "player", label: "Player", sees: [true, true, true, true, true], says: "Sipho sees his own answers, notes and runs, and nothing about anyone else." },
] as const;

const FACTS = ["Worth a chat today", "Why, in plain words", "His answers each morning", "Medical notes", "Runs he records himself"];

/** The same player through three pairs of eyes. The server enforces this in the real app; here it is a picture of it. */
function WhoSeesWhat() {
  const [key, setKey] = useState<(typeof VIEWS)[number]["key"]>("coach");
  const view = VIEWS.find((v) => v.key === key)!;
  return (
    <div className="mt-8 md:absolute md:top-0 md:left-[125%] md:mt-0 md:w-[min(34rem,95%)]">
      <div role="group" aria-label="See Sipho as" className="flex flex-wrap gap-1.5">
        {VIEWS.map((v) => (
          <button key={v.key} type="button" aria-pressed={v.key === key} onClick={() => setKey(v.key)}
            className={`rounded-full px-4 py-2.5 text-base transition-colors md:px-5 ${v.key === key ? "bg-text text-bg" : "bg-text/10 hover:bg-text/20"}`}>{v.label}</button>
        ))}
      </div>
      <div className="mt-6 flex items-center gap-4">
        <PlayerDot id={0} number={8} status="Flag" size="md" />
        <p className="text-xl font-medium">{HERO}</p>
      </div>
      <ul className="mt-4">
        {FACTS.map((fact, i) => (
          <li key={fact} className="flex items-baseline justify-between gap-4 border-t border-text/15 py-3 text-lg">
            <span className={`transition-all duration-500 ${view.sees[i] ? "" : "opacity-60 blur-[5px]"}`} aria-hidden={!view.sees[i]}>{fact}</span>
            <span className={`text-sm transition-colors duration-500 ${view.sees[i] ? "text-ready" : "text-muted"}`}>{view.sees[i] ? "visible" : <>private<span className="sr-only">: {fact}</span></>}</span>
          </li>
        ))}
      </ul>
      <p className="mt-4 min-h-12 text-muted" aria-live="polite">{view.says}</p>
    </div>
  );
}

/** A thin line down the edge of the screen; the dot on it is where you are in the film. Opening the demo sends it to `playerId`. */
function Rail({ playerId }: { playerId: number | undefined }) {
  return <div aria-hidden="true" className="film-rail pointer-events-none fixed top-[12vh] right-6 bottom-[12vh] hidden w-px bg-text/15 md:block"><span data-dot={playerId} className="film-rail-dot absolute -left-[5px] size-[11px] rounded-full bg-volt shadow-[0_0_18px_var(--color-volt)]" /></div>;
}

/** `/` when signed out: what Redline does, told by one real passage of play. */
export default function LandingPage() {
  const meta = useMeta();
  const options = useAuthOptions();
  const demo = useDemoLogin();
  const movement = useMovement();
  const canDemo = options.data?.demoSignIn !== false; // offered from the first moment, before the server has answered
  const hero = options.data?.athletes.find((a) => a.name === HERO);
  const openDemo = () => demo.mutate({ role: "HeadOfPerformance", dot: hero?.id });
  const total = movement ? (Math.round(movement.totalM / 10) * 10).toLocaleString("en-ZA") : null;
  const peak = movement ? Math.round(movement.star.peakKmh) : null;

  const start = canDemo
    ? <button type="button" disabled={demo.isPending} onClick={openDemo} className={PRIMARY}>{demo.isPending ? "Opening…" : "Open the demo"}</button>
    : <Go to="/login" className={PRIMARY}>Sign in</Go>;

  return (
    <div data-page="/" className="relative bg-bg">
      <FilmCanvas movement={movement} />
      <Rail playerId={hero?.id} />
      <header className="fixed inset-x-0 top-0 z-20 flex items-center justify-between bg-linear-to-b from-bg/90 to-transparent px-5 py-5 md:px-14">
        <p className="display text-3xl font-extrabold tracking-wider text-volt uppercase">Redline</p>
        <nav aria-label="Main" className="flex items-center gap-2 text-sm">
          <Go to="/run" className="hidden rounded-full px-4 py-2.5 hover:bg-text/10 sm:block">Your run</Go>
          <Go to="/login" className="rounded-full bg-text/10 px-5 py-2.5 backdrop-blur-sm hover:bg-text/20">Sign in</Go>
        </nav>
      </header>
      <main className="relative">
        <section data-chapter={0} className="mx-auto flex min-h-screen max-w-[100rem] flex-col justify-end px-5 pt-28 pb-[7vh] md:px-14">
          <h1 className="display text-[21vw] leading-[0.82] font-extrabold uppercase md:text-[11.5vw] xl:text-[10.5rem] 2xl:text-[13rem]">
            <span className="film-line"><span>Know who</span></span>{" "}
            <span className="film-line"><span style={{ ["--i" as string]: 2 }}>to talk to</span></span>
          </h1>
          <div className="rise mt-6 flex flex-col gap-6 md:flex-row md:items-end md:justify-between" style={{ ["--i" as string]: 9 }}>
            <p className="max-w-lg text-lg text-text/90">Redline follows how each footballer trains, sleeps and moves, then tells the coach in plain words who needs a conversation today.</p>
            <div className="flex flex-wrap gap-3">{start}<Go to="/run" className={SECONDARY}>Watch your own run</Go></div>
          </div>
          {demo.error && <p role="alert" className="mt-4 text-sm text-flag">{demo.error.message}</p>}
        </section>

        <Scene index={1} id="one" title="Every dot is a person">
          <p>This is a real match, from open tracking data. The number is this player's speed.{peak ? ` They reach ${peak} km/h.` : ""}</p>
          <p>Follow one player for long enough and you learn what's normal for them. That's what the morning check compares with, never the rest of the team.</p>
        </Scene>

        <Scene index={2} id="metres" title={total ? <><span className="text-volt">{total} m</span> in 36 seconds</> : "Every metre counted"}>
          <p>The same 22 players, lined up by how far each one ran. Orange is the fast part.</p>
          <p className="text-sm text-muted">About 40% of these positions were off camera, so they're estimates. In the app, those are marked.</p>
        </Scene>

        <Scene index={3} id="usual" title="A lot, for him?">
          <p>Twenty-two days of one midfielder. Each dot is his recent training. The grey line is what he's used to.</p>
          <p>He'd been on the bench for weeks, then played twice in five days. For a teammate that's an ordinary week. For him it's a jump.</p>
        </Scene>

        <Scene index={4} id="talk" title={<>Two people to <span className="whitespace-nowrap text-flag">talk to</span></>}>
          <p>That's the whole morning screen: who needs a conversation, and why, in words anyone can read.</p>
          <p>Redline doesn't predict injuries and never gives a risk score. The staff decide, with the player.</p>
        </Scene>

        <Scene index={5} id="private" title="Some things stay private">
          <p>A player will only answer honestly if they know who's reading. So each person sees only what's theirs to see.</p>
          <WhoSeesWhat />
        </Scene>

        <section data-chapter={6} id="you" className="film-scene mx-auto flex min-h-screen max-w-[100rem] flex-col justify-start px-5 pt-[14vh] pb-[10vh] md:justify-center md:px-14 md:pt-0">
          <div className="md:w-[44%]">
            <h2 className="display text-6xl leading-[0.86] font-extrabold uppercase md:text-8xl xl:text-9xl">Now be<br />the dot</h2>
            <p className="mt-5 max-w-md text-lg text-text/90">Drop in a run from your watch or phone and see yourself do it again in the stadium. No account, and nothing is saved.</p>
            <div className="mt-7 flex flex-wrap gap-3">
              <Go to="/run" className={PRIMARY}>Watch your own run</Go>
              {canDemo ? <button type="button" disabled={demo.isPending} onClick={openDemo} className={SECONDARY}>Open the demo</button> : <Go to="/login" className={SECONDARY}>Sign in</Go>}
            </div>
          </div>
        </section>
      </main>
      <footer className="relative bg-linear-to-b from-transparent via-bg/75 via-55% to-bg/90 px-5 pt-10 pb-6 text-xs leading-relaxed text-muted md:px-14">
        <div className="mb-10 flex flex-wrap items-end justify-between gap-x-8 gap-y-5">
          <p className="text-base text-text/85">
            Built by <span className="display block text-5xl leading-none font-extrabold text-text uppercase md:text-6xl">{AUTHOR.name}</span>
          </p>
          <a href={AUTHOR.github} target="_blank" rel="noreferrer" className={SECONDARY}>Kai-Khedun on GitHub</a>
        </div>
        {meta.data?.credits.map((c) => <p key={c}>{c}</p>)}
        {meta.data && <p>{meta.data.hostingNotice}</p>}
      </footer>
    </div>
  );
}
