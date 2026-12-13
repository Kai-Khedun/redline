import type { ReactNode } from "react";
import { ApiError } from "../api/client";

export function Panel({ title, action, children, className = "" }: { title?: ReactNode; action?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={`rounded-xl border border-line bg-surface p-4 ${className}`}>
      {(title || action) && (
        <header className="mb-3 flex items-center justify-between gap-2">
          {title && <h2 className="display text-lg uppercase tracking-wide text-muted">{title}</h2>}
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
    <div className="relative overflow-hidden rounded-lg border border-dashed border-line px-6 py-10 text-center">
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
  return <p className="animate-pulse text-sm text-muted">{label}…</p>;
}

/** What a failed request means for the person looking: 403 is "not for your role", not an error. */
export function QueryError({ error }: { error: ApiError | null }) {
  if (error?.status === 403) {
    return <EmptyState title="Not available for your role">{error.message}</EmptyState>;
  }
  return <EmptyState title="Couldn't load this">{error?.message ?? "Unknown error"}</EmptyState>;
}
