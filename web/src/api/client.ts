import type { Role } from "../state/session";

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

/** The demo headers the API uses to decide what the caller may see (enforced server-side). */
export function demoHeaders(role: Role, athleteId: number | null): Record<string, string> {
  const headers: Record<string, string> = { "X-Demo-Role": role };
  if (role === "Athlete" && athleteId) {
    headers["X-Demo-Athlete-Id"] = String(athleteId);
  }
  return headers;
}

export async function apiGet<T>(path: string, role: Role, athleteId: number | null): Promise<T> {
  return send<T>(path, { headers: demoHeaders(role, athleteId) });
}

export async function apiPost<T>(path: string, body: unknown, role: Role, athleteId: number | null): Promise<T> {
  return send<T>(path, { method: "POST", headers: { ...demoHeaders(role, athleteId), "Content-Type": "application/json" }, body: JSON.stringify(body) });
}

export async function apiPatch<T>(path: string, body: unknown, role: Role, athleteId: number | null): Promise<T> {
  return send<T>(path, { method: "PATCH", headers: { ...demoHeaders(role, athleteId), "Content-Type": "application/json" }, body: JSON.stringify(body) });
}

export async function apiPut<T>(path: string, body: unknown, role: Role, athleteId: number | null): Promise<T> {
  return send<T>(path, { method: "PUT", headers: { ...demoHeaders(role, athleteId), "Content-Type": "application/json" }, body: JSON.stringify(body) });
}

async function send<T>(path: string, init: RequestInit): Promise<T> {
  const response = await fetch(path, init);
  if (!response.ok) {
    let detail = response.statusText;
    try {
      const body = (await response.json()) as { detail?: string; title?: string };
      detail = body.detail ?? body.title ?? detail;
    } catch {
      // not JSON: keep the status text
    }
    throw new ApiError(response.status, detail);
  }
  return (await response.json()) as T;
}
