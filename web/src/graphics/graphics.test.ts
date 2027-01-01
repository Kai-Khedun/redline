import { afterEach, beforeEach, expect, it, vi } from "vitest";
import type { FromGraphics, ToGraphics } from "./graphics";

/** Stands in for the second thread: remembers what it was sent, and answers when told to. */
class FakeWorker {
  static last: FakeWorker;
  sent: ToGraphics[] = [];
  onmessage: ((event: { data: FromGraphics }) => void) | null = null;
  onerror: (() => void) | null = null;
  constructor() { FakeWorker.last = this; }
  postMessage(message: ToGraphics) { this.sent.push(message); }
  terminate() {}
}

beforeEach(() => {
  vi.resetModules();
  vi.stubGlobal("Worker", FakeWorker);
  Object.assign(HTMLCanvasElement.prototype, { transferControlToOffscreen: () => ({}) });
});
afterEach(() => {
  vi.unstubAllGlobals();
  delete (HTMLCanvasElement.prototype as Partial<HTMLCanvasElement>).transferControlToOffscreen;
});
const canvas = () => document.createElement("canvas");

it("hands the canvas to the second thread and is ready only when that says so", async () => {
  const { lineOn } = await import("./graphics");
  const line = lineOn(canvas())!;
  const { id } = FakeWorker.last.sent[0]!;
  expect(FakeWorker.last.sent.map((m) => m.do)).toEqual(["start"]);
  expect(line.ready).toBe(false);
  FakeWorker.last.onmessage!({ data: { id, state: "ready" } });
  expect(line.ready).toBe(true);
  line.stop();
  expect(FakeWorker.last.sent.at(-1)).toEqual({ id, do: "stop" });
});

it("gives up for good when the browser can't draw there, so the plain picture stays", async () => {
  const { lineOn, stadiumOn } = await import("./graphics");
  const line = lineOn(canvas())!;
  const stadium = stadiumOn(canvas(), 105, 68)!;
  FakeWorker.last.onmessage!({ data: { id: FakeWorker.last.sent[0]!.id, state: "none" } });
  expect([line.ready, stadium.ready]).toEqual([null, false]);
  FakeWorker.last.onerror!();
  expect(stadium.ready).toBeNull();

  const crashed = FakeWorker.last;
  expect(lineOn(canvas())!.ready).toBe(false); // the next line gets a new thread
  expect(FakeWorker.last).not.toBe(crashed);
});

it("draws on the page itself when a canvas can't be handed over", async () => {
  delete (HTMLCanvasElement.prototype as Partial<HTMLCanvasElement>).transferControlToOffscreen;
  const { lineOn } = await import("./graphics");
  expect(lineOn(canvas())).toBeNull(); // the test browser has no graphics chip at all
});
