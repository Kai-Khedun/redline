import { FilmStadium } from "../features/landing/filmStadium";
import { LineLight } from "../ui/line/light";
import type { Shape } from "../ui/line/shape";

/** What the page needs from something that draws with the graphics chip, whichever thread it lives on. */
type Painter<T> = Omit<T, "ready"> & {
  /** Null when it turned out this browser can't draw it. */
  readonly ready: boolean | null;
};
export type LinePainter = Painter<LineLight>;
export type StadiumPainter = Painter<FilmStadium>;

export type ToGraphics = { id: number } & (
  | { do: "start"; kind: "line"; canvas: OffscreenCanvas }
  | { do: "start"; kind: "stadium"; canvas: OffscreenCanvas; pitchM: [length: number, width: number] }
  | { do: "load"; shape: Shape }
  | { do: "draw"; args: unknown[] }
  | { do: "stop" }
);
export interface FromGraphics { id: number; state: "ready" | "none" }

let worker: Worker | null = null;
let nextId = 1;
const ready = new Map<number, boolean | null>();

const canMoveAway = () => typeof Worker !== "undefined" && "transferControlToOffscreen" in HTMLCanvasElement.prototype;

function graphics(): Worker {
  if (worker) return worker;
  worker = new Worker(new URL("./graphics.worker.ts", import.meta.url), { type: "module" });
  worker.onmessage = ({ data }: MessageEvent<FromGraphics>) => {
    if (ready.has(data.id)) ready.set(data.id, data.state === "ready" ? true : null);
  };
  worker.onerror = () => {
    for (const id of ready.keys()) ready.set(id, null);
    worker?.terminate();
    worker = null;
  };
  return worker;
}

/** Hands a canvas to the second thread for good: a canvas can be given away only once, so every painter gets a new one. */
function away(canvas: HTMLCanvasElement, start: { kind: "line" } | { kind: "stadium"; pitchM: [number, number] }) {
  const id = nextId++;
  ready.set(id, false);
  const offscreen = canvas.transferControlToOffscreen();
  graphics().postMessage({ id, do: "start", canvas: offscreen, ...start } satisfies ToGraphics, [offscreen]);
  const send = (message: ToGraphics) => worker?.postMessage(message);
  return {
    get ready() { return ready.get(id) ?? null; },
    load: (shape: Shape) => send({ id, do: "load", shape }),
    draw: (...args: unknown[]) => send({ id, do: "draw", args }),
    stop: () => {
      ready.delete(id);
      send({ id, do: "stop" });
    },
  };
}

/** The glowing line. Null when this browser can't draw it: the plain line stays. */
export const lineOn = (canvas: HTMLCanvasElement): LinePainter | null =>
  canMoveAway() ? away(canvas, { kind: "line" }) : LineLight.create(canvas);

/** The stadium behind the landing page. Null when this browser can't draw it: the dots play on plain dark. */
export const stadiumOn = (canvas: HTMLCanvasElement, lengthM: number, widthM: number): StadiumPainter | null =>
  canMoveAway() ? away(canvas, { kind: "stadium", pitchM: [lengthM, widthM] }) : FilmStadium.create(canvas, lengthM, widthM);
