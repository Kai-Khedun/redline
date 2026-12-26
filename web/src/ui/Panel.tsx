import { useEffect, useRef, useState, type ReactNode } from "react";
import { ApiError } from "../api/client";

export function Panel({ title, action, children, className = "" }: { title?: ReactNode; action?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={`glass rounded-2xl p-5 ${className}`}>
      {(title || action) && (
        <header className="mb-3 flex items-center justify-between gap-2">
          {title && <h2 className="text-base font-medium text-text">{title}</h2>}
          {action}
        </header>
      )}
      {children}
    </section>
  );
}

/** Insufficient data is a designed state, never a zero (brief §9, §14.3). Faint pitch-line motif behind the message. */
export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="relative overflow-hidden rounded-2xl border border-dashed border-white/20 px-6 py-10 text-center">
      <svg aria-hidden="true" className="absolute inset-0 h-full w-full opacity-[0.07]" viewBox="0 0 400 200" preserveAspectRatio="none">
        <rect x="10" y="10" width="380" height="180" fill="none" stroke="currentColor" />
        <line x1="200" y1="10" x2="200" y2="190" stroke="currentColor" />
        <circle cx="200" cy="100" r="30" fill="none" stroke="currentColor" />
      </svg>
      <p className="relative text-base text-text">{title}</p>
      {children && <div className="relative mt-1 text-sm text-muted">{children}</div>}
    </div>
  );
}

export function Loading({ label = "Loading" }: { label?: string }) {
  return <p data-loading="" className="animate-pulse text-sm text-muted">{label}…</p>;
}

/** What a failed request means for the person looking: 403 is "not for your role", not an error. `page` names the page when the whole page is missing. */
export function QueryError({ error, page }: { error: ApiError | null; page?: string }) {
  const message = error?.status === 403
    ? <EmptyState title="Not available for your role">{error.message}</EmptyState>
    : <EmptyState title="Couldn't load this">{error?.message ?? "Unknown error"}</EmptyState>;
  if (!page) return message;
  return (
    <div className="space-y-6">
      <h1 className="display text-5xl leading-none font-extrabold uppercase">{page}</h1>
      {message}
    </div>
  );
}

/**
 * A table or chart wider than a phone, in a strip that scrolls sideways. A side with more behind it fades out. It can be
 * focused, so arrow keys scroll it too. `fromEnd` starts at the right, where a chart has its newest day.
 */
export function ScrollStrip({ label, fromEnd = false, children }: { label: string; fromEnd?: boolean; children: ReactNode }) {
  const strip = useRef<HTMLDivElement>(null);
  const [more, setMore] = useState({ left: false, right: false });
  const look = () => {
    const el = strip.current;
    if (!el) return;
    const left = el.scrollLeft > 1;
    const right = el.scrollLeft + el.clientWidth < el.scrollWidth - 1;
    setMore((m) => (m.left === left && m.right === right ? m : { left, right }));
  };
  useEffect(() => {
    if (fromEnd && strip.current) strip.current.scrollLeft = strip.current.scrollWidth;
    look();
    window.addEventListener("resize", look);
    return () => window.removeEventListener("resize", look);
  }, [fromEnd]);
  const edge = (fades: boolean) => (fades ? "transparent" : "#000");
  const fade = `linear-gradient(to right, ${edge(more.left)}, #000 2rem, #000 calc(100% - 2rem), ${edge(more.right)})`;
  return (
    <div ref={strip} role="region" aria-label={label} tabIndex={0} onScroll={look} className="relative overflow-x-auto"
      style={more.left || more.right ? { maskImage: fade } : undefined}>
      {children}
    </div>
  );
}
