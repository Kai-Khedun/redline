import type { FromWorker, ToWorker } from "./engine";

/** The C# methods in src/Redline.Browser/Engine.cs. */
interface Engine {
  LoadThresholds(thresholds: string): void;
  LoadSquad(plannerInput: string): void;
  ProjectPlan(role: string, request: string): string;
  ReadRun(request: string): string;
  OpenReplay(file: Uint8Array): string;
  Play(): string | null;
  Pause(): void;
  Seek(replayTimeS: number): string | null;
  SetSpeed(speed: number): void;
  Tick(elapsedS: number): string | null;
}

interface DotnetRuntime {
  getConfig(): { mainAssemblyName: string };
  getAssemblyExports(assembly: string): Promise<{ Redline: { Browser: { Engine: Engine } } }>;
}

/** Ten batches a second, like the server (PulseStream.TickS). After a stall, never jump more than half a second. */
const TICK_MS = 100;
const MAX_ELAPSED_S = 0.5;

const file = (name: string) => new URL(`${import.meta.env.BASE_URL}${name}`, self.location.origin).href;
const send = (message: FromWorker) => self.postMessage(message);

async function text(name: string): Promise<string> {
  const response = await fetch(file(name));
  if (!response.ok) throw new Error(`${name}: ${response.status}`);
  return response.text();
}

let started: Promise<Engine> | null = null;
function engine(): Promise<Engine> {
  started ??= (async () => {
    // Tells .NET that this worker is where it lives. Otherwise it takes itself for a helper thread and waits for a main one.
    Object.assign(self, { dotnetSidecar: true });
    const thresholds = text("data/thresholds.json");
    const { dotnet } = (await import(/* @vite-ignore */ file("engine/_framework/dotnet.js"))) as { dotnet: { create(): Promise<DotnetRuntime> } };
    const runtime = await dotnet.create();
    const e = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Redline.Browser.Engine;
    e.LoadThresholds(await thresholds);
    return e;
  })();
  return started;
}

let squad: Promise<Engine> | null = null;
/** The engine with the squad's load history in it. */
function engineWithSquad(): Promise<Engine> {
  squad ??= Promise.all([engine(), text("data/planner.json")]).then(([e, planner]) => {
    e.LoadSquad(planner);
    return e;
  });
  return squad;
}

let timer = 0;
let joined = 0;

const show = (batch: string | null) => {
  if (batch) send({ frames: JSON.parse(batch) });
};

/** The replay file is gzipped by us, because not every host compresses a binary file. */
async function replayFile(sessionId: number): Promise<Uint8Array> {
  const response = await fetch(file(`data/replay-${sessionId}.bin`));
  if (!response.ok || !response.body) throw new Error(`There is no replay for session ${sessionId}.`);
  return new Uint8Array(await new Response(response.body.pipeThrough(new DecompressionStream("gzip"))).arrayBuffer());
}

function leave() {
  joined += 1;
  clearInterval(timer);
}

const calls: Record<string, (...args: never[]) => Promise<unknown>> = {
  warmUp: async () => void (await engineWithSquad()),
  project: async (role: string, request: string) => JSON.parse((await engineWithSquad()).ProjectPlan(role, request)),
  readRun: async (request: string) => JSON.parse((await engine()).ReadRun(request)),

  // The match replay: the same methods as the server's hub (PulseHub.cs).
  JoinSession: async (sessionId: number) => {
    leave();
    const mine = joined;
    const [e, match] = await Promise.all([engine(), replayFile(sessionId)]);
    if (mine !== joined) return; // left again while it was loading
    show(e.OpenReplay(match));
    let last = performance.now();
    timer = self.setInterval(() => {
      const now = performance.now();
      const elapsedS = Math.min((now - last) / 1000, MAX_ELAPSED_S);
      last = now;
      show(e.Tick(elapsedS));
    }, TICK_MS);
  },
  LeaveSession: async () => leave(),
  Play: async () => show((await engine()).Play()),
  Pause: async () => (await engine()).Pause(),
  Seek: async (replayTimeS: number) => show((await engine()).Seek(replayTimeS)),
  SetSpeed: async (speed: number) => (await engine()).SetSpeed(speed),
};

self.onmessage = async ({ data }: MessageEvent<ToWorker>) => {
  try {
    send({ id: data.id, result: await calls[data.call]!(...(data.args as never[])) });
  } catch (e) {
    send({ id: data.id, error: e instanceof Error ? e.message : String(e) });
  }
};
