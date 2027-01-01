import { useEffect, useRef, useState } from "react";
import { stadiumOn } from "../../graphics/graphics";
import { publicFile } from "../../online/online";
import { fit } from "../../ui/line/light";
import { ClipClock, drawFilm, readClip, type Moment, type Movement, type OpeningClip } from "./filmScene";

/** The match opens here, and with reduced motion it is a still photo of this second. */
const STILL_S = 9;
/** Within half a chapter of the star, only the seconds around the sprint play. */
const STAR = 1;
/** Below this width the words sit above the drawing instead of beside it. */
const WIDE_PX = 900;
/** If frames take longer than this on average, the machine is struggling: draw fewer pixels. */
const SLOW_FRAME_MS = 32;
const FRAMES_TO_JUDGE = 45;

/** Loads the match clip once (13 kB compressed). The page works without it: it is only the picture behind the words. */
export function useMovement(): Movement | null {
  const [movement, setMovement] = useState<Movement | null>(null);
  useEffect(() => {
    let cancelled = false;
    fetch(publicFile("opening-clip.json"))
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
 * Where each chapter's middle is on the page. Measured when the page changes size, not on every frame: asking the
 * browser for positions while scrolling makes it lay out the page again each time.
 */
function chapterCentres(): number[] {
  return [...document.querySelectorAll<HTMLElement>("[data-chapter]")].map((s) => {
    const box = s.getBoundingClientRect();
    return box.top + window.scrollY + box.height / 2;
  });
}

/** 0 at the first section, 1 when the second fills the screen, and so on. */
export function chapterAt(centres: number[], middle: number): number {
  const next = centres.findIndex((c) => c > middle);
  if (next === 0) return 0;
  if (next === -1) return Math.max(0, centres.length - 1);
  return next - 1 + (middle - centres[next - 1]!) / (centres[next]! - centres[next - 1]!);
}

/**
 * The full-screen film behind the landing and sign-in pages, on two canvases: the stadium underneath, drawn by the
 * graphics chip on a second thread, and the dots, trails and charts on top. It reads the scroll position itself: each chapter section marked with
 * data-chapter is one picture, and scrolling from one to the next moves the dots between them. With reduced motion
 * nothing plays and the pictures switch without the journey in between.
 */
export function FilmCanvas({ movement }: { movement: Movement | null }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const stadiumRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext("2d");
    const under = stadiumRef.current;
    if (!canvas || !ctx || !under || !movement) return;
    const surface = document.createElement("canvas");
    surface.className = "h-full w-full";
    under.replaceChildren(surface);
    const stadium = stadiumOn(surface, movement.lengthM, movement.widthM);
    const still = window.matchMedia("(prefers-reduced-motion: reduce)");
    const started = performance.now();
    let pointer = 0;
    let shown = 0;
    let request = 0;
    let light = false;
    let frames = 0;
    let averageMs = 16;
    let previous = started;
    const clock = new ClipClock(STILL_S, (movement.frames - 1) / movement.fps, movement.star.atS);

    let centres = chapterCentres();

    const draw = () => {
      const width = canvas.clientWidth;
      const height = canvas.clientHeight;
      const now = performance.now();
      const passedMs = now - previous;
      averageMs = averageMs * 0.93 + Math.min(200, passedMs) * 0.07;
      previous = now;
      if (++frames > FRAMES_TO_JUDGE && averageMs > SLOW_FRAME_MS) light = true; // stays light: no flicker back and forth
      const ratio = light ? 1 : Math.min(2, window.devicePixelRatio || 1);
      fit(canvas, Math.round(width * ratio), Math.round(height * ratio));
      ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
      const target = chapterAt(centres, window.scrollY + window.innerHeight / 2);
      // Glide to the scroll position, so a mouse wheel's jumps don't show.
      shown = still.matches ? Math.round(target) : shown + (target - shown) * 0.14;
      if (Math.abs(target - shown) < 0.001) shown = target;
      let moment: Moment = { ambientS: STILL_S, clipS: shown === STAR ? movement.star.atS : STILL_S, veil: 1, pointer: 0 };
      if (!still.matches) {
        clock.advance(Math.min(0.1, passedMs / 1000), Math.abs(shown - STAR) < 0.5);
        moment = { ambientS: STILL_S + (now - started) / 1000, clipS: clock.clipS, veil: clock.veil, pointer };
      }
      const { view, fade } = drawFilm(ctx, movement, { width, height, wide: width >= WIDE_PX }, shown, moment);
      if (stadium?.ready) {
        stadium.draw(view, width, height, ratio, moment.ambientS, fade);
        under.style.opacity = "1";
      } else if (stadium?.ready === null) under.style.opacity = "0";
      if (!still.matches || stadium?.ready === false) request = requestAnimationFrame(draw);
    };
    const redraw = () => {
      cancelAnimationFrame(request);
      request = requestAnimationFrame(draw);
    };
    const onPointer = (e: PointerEvent) => { pointer = (e.clientX / window.innerWidth) * 2 - 1; };

    redraw();
    window.addEventListener("pointermove", onPointer);
    // Any change in the page's height (a new window size, fonts arriving) moves the chapters.
    const page = new ResizeObserver(() => {
      centres = chapterCentres();
      redraw();
    });
    page.observe(document.body);
    window.addEventListener("scroll", redraw, { passive: true });
    still.addEventListener("change", redraw);
    return () => {
      cancelAnimationFrame(request);
      stadium?.stop();
      window.removeEventListener("pointermove", onPointer);
      page.disconnect();
      window.removeEventListener("scroll", redraw);
      still.removeEventListener("change", redraw);
    };
  }, [movement]);

  const layer = "pointer-events-none fixed inset-0 h-full w-full";
  return (
    <>
      <div ref={stadiumRef} aria-hidden="true" className={`${layer} opacity-0 transition-opacity duration-700 motion-reduce:transition-none`} />
      <canvas ref={canvasRef} aria-hidden="true" className={layer} />
    </>
  );
}
