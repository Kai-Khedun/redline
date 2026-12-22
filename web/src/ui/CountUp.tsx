import { animate, useReducedMotion } from "motion/react";
import { useEffect, useState } from "react";
import { fmt } from "./format";

/**
 * Counts up once on load (tabular numbers so digits don't jitter). With reduced motion, or when the page isn't visible
 * (browsers pause animation frames in background tabs), it shows the real value straight away: a number on screen
 * must never be a half-finished animation.
 */
export function CountUp({ value, digits = 0, suffix = "", className = "num" }: { value: number | null | undefined; digits?: number; suffix?: string; className?: string }) {
  const reduce = useReducedMotion();
  // Start from 0 only if an animation will actually run, so a visible page doesn't flash the final value first.
  const [animated, setAnimated] = useState<number | null>(() =>
    value !== null && value !== undefined && !reduce && document.visibilityState === "visible" ? 0 : null);
  useEffect(() => {
    if (value === null || value === undefined || reduce || document.visibilityState === "hidden") return;
    const controls = animate(0, value, { duration: 0.9, ease: "easeOut", onUpdate: setAnimated, onComplete: () => setAnimated(null) });
    // Safety net: some hosts pause animation frames without reporting the page as hidden. Timers still fire.
    const timer = window.setTimeout(() => {
      controls.stop();
      setAnimated(null);
    }, 1200);
    const finish = () => document.visibilityState === "hidden" && controls.complete();
    document.addEventListener("visibilitychange", finish);
    return () => {
      controls.stop();
      window.clearTimeout(timer);
      document.removeEventListener("visibilitychange", finish);
    };
  }, [value, reduce]);
  if (value === null || value === undefined) return <span className={className}>—</span>;
  return <span className={className}>{fmt(animated ?? value, digits)}{suffix}</span>;
}
