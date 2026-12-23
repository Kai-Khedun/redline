import type { ReplayConnection } from "./online";

/** The engine runs in a worker (a second thread), so the page stays smooth while it calculates. */
let worker: Worker | null = null;
let nextId = 1;
const waiting = new Map<number, { resolve: (value: unknown) => void; reject: (error: Error) => void }>();
let onFrames: ((batch: never) => void) | null = null;

export type FromWorker = { id: number; result?: unknown; error?: string } | { frames: unknown };
export interface ToWorker { id: number; call: string; args: unknown[] }

function engine(): Worker {
  if (worker) return worker;
  worker = new Worker(new URL("./engine.worker.ts", import.meta.url), { type: "module" });
  worker.onmessage = ({ data }: MessageEvent<FromWorker>) => {
    if ("frames" in data) return onFrames?.(data.frames as never);
    const call = waiting.get(data.id);
    waiting.delete(data.id);
    if (data.error === undefined) call?.resolve(data.result);
    else call?.reject(new Error(data.error));
  };
  worker.onerror = () => {
    for (const call of waiting.values()) call.reject(new Error("The engine couldn't start."));
    waiting.clear();
    worker = null;
  };
  return worker;
}

function call<T>(name: string, ...args: unknown[]): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const id = nextId++;
    waiting.set(id, { resolve: resolve as (value: unknown) => void, reject });
    engine().postMessage({ id, call: name, args } satisfies ToWorker);
  });
}

interface EngineAnswer { body: unknown; problem: string | null }
const recorded = ({ body, problem }: EngineAnswer) => (problem === null ? { status: 200, body } : { status: 400, body: { detail: problem } });

export const project = async (role: string, request: string) => recorded(await call<EngineAnswer>("project", role, request));
export const readRun = async (request: string) => recorded(await call<EngineAnswer>("readRun", request));

/** Starts the engine while the visitor reads the first page, so the planner opens without a wait. */
const WARM_UP_AFTER_MS = 2500;
let warming = false;
export function warmUp() {
  if (warming) return;
  warming = true;
  setTimeout(() => void call("warmUp").catch(() => { warming = false; }), WARM_UP_AFTER_MS);
}

/** The match replay's connection, answered by the engine instead of the server. */
export function connectReplay(): ReplayConnection {
  let handler: ((batch: never) => void) | null = null;
  return {
    on: (_, h) => { handler = h; },
    onreconnected: () => undefined, // nothing to lose the connection to
    start: async () => { onFrames = handler; },
    invoke: (method, ...args) => call(method, ...args),
    stop: async () => {
      // Another page may have opened a replay already: only stop our own.
      if (onFrames !== handler) return;
      onFrames = null;
      await call("LeaveSession");
    },
  };
}
