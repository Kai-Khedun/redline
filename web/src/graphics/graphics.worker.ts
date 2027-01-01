import { FilmStadium } from "../features/landing/filmStadium";
import { LineLight } from "../ui/line/light";
import type { FromGraphics, ToGraphics } from "./graphics";

/**
 * The second thread that talks to the graphics chip. Starting the chip takes about 0.3 seconds on a first visit, and
 * here nobody waits for it: the page can already be read and tapped.
 */
const painters = new Map<number, { painter: LineLight | FilmStadium; next: unknown[] | null }>();
const answer = (message: FromGraphics) => postMessage(message);

/** Says when a painter can draw. The chip prepares its program by itself, so this only looks once per frame. */
function whenReady(id: number) {
  const entry = painters.get(id);
  if (!entry) return;
  if (entry.painter.ready) answer({ id, state: "ready" });
  else requestAnimationFrame(() => whenReady(id));
}

/** If the page asks faster than this thread can draw, only the newest picture is drawn. */
function drawNewest(id: number) {
  const entry = painters.get(id);
  if (!entry?.next) return;
  (entry.painter.draw as (...args: unknown[]) => void)(...entry.next);
  entry.next = null;
}

onmessage = ({ data }: MessageEvent<ToGraphics>) => {
  if (data.do === "start") {
    const painter = data.kind === "line" ? LineLight.create(data.canvas) : FilmStadium.create(data.canvas, ...data.pitchM);
    if (!painter) return answer({ id: data.id, state: "none" });
    painters.set(data.id, { painter, next: null });
    data.canvas.addEventListener("webglcontextlost", () => answer({ id: data.id, state: "none" })); // the chip was reset
    return whenReady(data.id);
  }
  const entry = painters.get(data.id);
  if (!entry) return;
  if (data.do === "load") (entry.painter as LineLight).load(data.shape);
  if (data.do === "draw") {
    if (!entry.next) requestAnimationFrame(() => drawNewest(data.id));
    entry.next = data.args;
  }
  if (data.do === "stop") {
    entry.painter.stop();
    painters.delete(data.id);
  }
};
