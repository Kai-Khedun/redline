import { useEffect, useRef, useState } from "react";
import { drawOpening, readClip, type Movement, type OpeningClip } from "./openingScene";

/** With reduced motion the match is a still photo from this second of the clip. */
const STILL_S = 9;
/** Below this width the words sit above the drawing instead of beside it. */
const WIDE_PX = 900;
/** If frames take longer than this on average, the machine is struggling: draw less (see `light`). */
const SLOW_FRAME_MS = 32;
const FRAMES_TO_JUDGE = 45;

/** Loads the match clip once (13 kB compressed). The page works without it: it is only the picture behind the words. */
export function useMovement(): Movement | null {
  const [movement, setMovement] = useState<Movement | null>(null);
  useEffect(() => {
    let cancelled = false;
    fetch("/opening-clip.json")
      .then((r) => (r.ok ? (r.json() as Promise<OpeningClip>) : null))
      .then((clip) => {
        if (clip?.players && !cancelled) setMovement(readClip(clip));
      })
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, []);
  return movement;
}

/**
 * The full-screen canvas behind the sign-in page. It reads the scroll position itself: each chapter section marked with
 * data-chapter is one picture, and scrolling from one to the next moves the dots between them. With reduced motion
 * nothing plays and the pictures switch without the journey in between.
 */
export function OpeningCanvas({ movement }: { movement: Movement | null }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext("2d");
    if (!canvas || !ctx || !movement) return;
    const still = window.matchMedia("(prefers-reduced-motion: reduce)");
    const started = performance.now();
    let pointer = 0;
    let shown = 0;
    let request = 0;
    let light = false;
    let frames = 0;
    let averageMs = 16;
    let previous = started;

    /** 0 at the first section, 1 when the second fills the screen, and so on. */
    const chapterNow = () => {
      const sections = [...document.querySelectorAll<HTMLElement>("[data-chapter]")];
      const middle = window.innerHeight / 2;
      const centres = sections.map((s) => { const box = s.getBoundingClientRect(); return box.top + box.height / 2; });
      const next = centres.findIndex((c) => c > middle);
      if (next === 0) return 0;
      if (next === -1) return sections.length - 1;
      return next - 1 + (middle - centres[next - 1]!) / (centres[next]! - centres[next - 1]!);
    };

    const draw = () => {
      const width = canvas.clientWidth;
      const height = canvas.clientHeight;
      const now = performance.now();
      averageMs = averageMs * 0.93 + Math.min(200, now - previous) * 0.07;
      previous = now;
      if (++frames > FRAMES_TO_JUDGE && averageMs > SLOW_FRAME_MS) light = true; // stays light: no flicker back and forth
      const ratio = light ? 1 : Math.min(2, window.devicePixelRatio || 1);
      if (canvas.width !== Math.round(width * ratio) || canvas.height !== Math.round(height * ratio)) {
        canvas.width = Math.round(width * ratio);
        canvas.height = Math.round(height * ratio);
      }
      ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
      const target = chapterNow();
      // Glide to the scroll position, so a mouse wheel's jumps don't show.
      shown = still.matches ? Math.round(target) : shown + (target - shown) * 0.14;
      if (Math.abs(target - shown) < 0.001) shown = target;
      drawOpening(ctx, movement, { width, height, wide: width >= WIDE_PX, light }, shown, still.matches ? STILL_S : STILL_S + (performance.now() - started) / 1000, still.matches ? 0 : pointer);
      if (!still.matches) request = requestAnimationFrame(draw);
    };
    const redraw = () => {
      cancelAnimationFrame(request);
      request = requestAnimationFrame(draw);
    };
    const onPointer = (e: PointerEvent) => { pointer = (e.clientX / window.innerWidth) * 2 - 1; };

    redraw();
    window.addEventListener("pointermove", onPointer);
    window.addEventListener("resize", redraw);
    window.addEventListener("scroll", redraw, { passive: true });
    still.addEventListener("change", redraw);
    return () => {
      cancelAnimationFrame(request);
      window.removeEventListener("pointermove", onPointer);
      window.removeEventListener("resize", redraw);
      window.removeEventListener("scroll", redraw);
      still.removeEventListener("change", redraw);
    };
  }, [movement]);

  return <canvas ref={canvasRef} aria-hidden="true" className="pointer-events-none fixed inset-0 h-full w-full" />;
}
