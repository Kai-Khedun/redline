import type { AuthSession } from "../state/session";
import { publicFile } from "./online";
import { project, readRun, warmUp } from "./engine";

interface Recorded { status: number; body: unknown }
type Answers = Record<string, Recorded> & { session: AuthSession; refused: Recorded; standardWeek?: Recorded & { request: unknown } };

const files = new Map<string, Promise<Answers>>();

/** Everything the API answered to one person: a staff role, a player, or ("open") someone who isn't signed in. */
function answersFor(who: string): Promise<Answers> {
  let file = files.get(who);
  if (!file) {
    file = fetch(publicFile(`data/${who}.json`)).then((r) => {
      if (!r.ok) throw new TypeError(`data/${who}.json: ${r.status}`);
      return r.json() as Promise<Answers>;
    });
    file.catch(() => files.delete(who)); // try again next time instead of remembering the failure
    files.set(who, file);
  }
  return file;
}

function reply({ status, body }: Recorded): Response {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}

const problem = (status: number, detail: string): Recorded => ({ status, body: { detail } });

/** Answers a request the way the API did for this person. The sign-in token of the online copy is that person's name. */
export async function answer(path: string, init: RequestInit = {}): Promise<Response> {
  const method = init.method ?? "GET";
  const body = typeof init.body === "string" ? init.body : "{}";
  const who = new Headers(init.headers).get("Authorization")?.replace("Bearer ", "") ?? "open";
  const answers = await answersFor(who);

  if (method === "GET") return reply(answers[path] ?? (await answersFor("open"))[path] ?? problem(404, "That isn't part of the online demo."));
  if (path === "/api/auth/demo") {
    const { role, athleteId } = JSON.parse(body) as { role: string; athleteId?: number | null };
    const { session } = await answersFor(role === "Athlete" ? `Athlete-${athleteId}` : role);
    if (role !== "Athlete") warmUp();
    return reply({ status: 200, body: session });
  }
  if (path === "/api/planner/project") {
    // The week the planner opens with is recorded, so it shows at once. The engine works out every change to it.
    if (answers.standardWeek && JSON.stringify(answers.standardWeek.request) === body) {
      warmUp();
      return reply(answers.standardWeek);
    }
    const page = answers["/api/planner"];
    return reply(page?.status === 200 ? await project(who, body) : page ?? problem(401, "Sign in first."));
  }
  if (path === "/api/runs/preview") return reply(await readRun(body));
  return reply((await answersFor("open")).refused);
}
