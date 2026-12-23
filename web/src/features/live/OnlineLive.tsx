/** /live and /track on the online copy: phones need a server to meet on, and there isn't one. */
export function OnlineLive() {
  return (
    <div className="mx-auto max-w-3xl px-5 py-[8vh]">
      <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase md:text-8xl">Live runs on a server</h1>
      <p className="mt-5 max-w-xl text-lg text-muted">Players scan a code with their phones and appear as moving dots. The phones need a server to meet on, and this online demo is only a set of files, so this page is left out.</p>
      <p className="mt-4 max-w-xl text-lg text-muted">Almost everything else is here. To try Live, run the full version on your own computer: <a className="text-text underline underline-offset-4" href="https://github.com/Kai-Khedun/redline#run-it-yourself">how to do that</a>.</p>
    </div>
  );
}

/** A phone's link opens outside the staff layout, so it brings its own page around the message. */
export const OnlineTrack = () => <main className="min-h-screen bg-bg"><OnlineLive /></main>;
