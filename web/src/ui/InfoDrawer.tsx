import { AnimatePresence, motion } from "motion/react";
import { createContext, useContext, useEffect, useState, type ReactNode } from "react";
import { useMetrics } from "../api/hooks";

const DrawerContext = createContext<(key: string) => void>(() => {});

/** Every chart has an ⓘ that opens the formula, the citation and "what this does NOT mean" (brief §4.2). */
export function InfoDrawerProvider({ children }: { children: ReactNode }) {
  const [key, setKey] = useState<string | null>(null);
  const metrics = useMetrics();
  const metric = metrics.data?.find((m) => m.key === key);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setKey(null);
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  return (
    <DrawerContext.Provider value={setKey}>
      {children}
      <AnimatePresence>
        {key && (
          <motion.div className="fixed inset-0 z-40 flex justify-end bg-black/50" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} onClick={() => setKey(null)}>
            <motion.aside
              role="dialog"
              aria-modal="true"
              aria-labelledby="drawer-title"
              className="h-full w-full max-w-md overflow-y-auto border-l border-line bg-raised p-6"
              initial={{ x: 40 }}
              animate={{ x: 0 }}
              exit={{ x: 40 }}
              onClick={(e) => e.stopPropagation()}
            >
              <div className="flex items-start justify-between gap-4">
                <h2 id="drawer-title" className="display text-2xl uppercase">{metric?.name ?? "Loading…"}</h2>
                <button className="rounded-md border border-line px-2 py-1 text-sm text-muted hover:text-text" onClick={() => setKey(null)} autoFocus>
                  Close
                </button>
              </div>
              {metric && (
                <dl className="mt-6 space-y-5 text-sm leading-relaxed">
                  <div>
                    <dt className="text-xs uppercase tracking-wider text-muted">Formula</dt>
                    <dd className="mt-1">{metric.formula}</dd>
                  </div>
                  <div>
                    <dt className="text-xs uppercase tracking-wider text-muted">Source</dt>
                    <dd className="mt-1 text-muted">{metric.citation}</dd>
                  </div>
                  <div className="rounded-lg border border-line bg-surface p-3">
                    <dt className="text-xs uppercase tracking-wider text-volt">What this doesn't mean</dt>
                    <dd className="mt-1">{metric.whatItDoesNotMean}</dd>
                  </div>
                </dl>
              )}
            </motion.aside>
          </motion.div>
        )}
      </AnimatePresence>
    </DrawerContext.Provider>
  );
}

export function InfoChip({ metricKey, label = "How is this calculated?" }: { metricKey: string; label?: string }) {
  const open = useContext(DrawerContext);
  return (
    <button
      type="button"
      onClick={() => open(metricKey)}
      aria-label={label}
      title={label}
      className="inline-flex h-5 w-5 items-center justify-center rounded-full border border-line text-[11px] text-muted hover:border-volt hover:text-volt"
    >
      i
    </button>
  );
}
