import type { ReactNode } from "react";

/** The first answer of a page, as big as it matters: a dark pane with the headline on it, and what it rests on below. */
export function Stage({ title, lead, aside, children, className = "" }: {
  title: ReactNode;
  /** One sentence under the headline. */
  lead?: ReactNode;
  /** Beside the lead on a wide screen: a choice or a number that belongs to the headline. */
  aside?: ReactNode;
  children?: ReactNode;
  className?: string;
}) {
  return (
    <section aria-labelledby="answer" className={`glass stage relative overflow-hidden rounded-3xl px-6 pt-8 pb-6 md:px-10 md:pt-10 md:pb-8 ${className}`}>
      <h1 id="answer" aria-live="polite" className="rise display text-6xl leading-[0.92] font-extrabold text-balance uppercase lg:text-7xl xl:text-8xl">{title}</h1>
      {(lead || aside) && (
        <div className="relative z-10 mt-5 flex flex-wrap items-end justify-between gap-x-10 gap-y-6">
          {lead && <div className="max-w-xl text-lg leading-snug text-muted">{lead}</div>}
          {aside && <div className="rise" style={{ ["--i" as string]: 2 }}>{aside}</div>}
        </div>
      )}
      {children}
    </section>
  );
}
