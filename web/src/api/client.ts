import { request } from "../online/online";
import { useSession } from "../state/session";

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

/** The signed-in user's token as an Authorization header (none when signed out). */
export function authHeaders(): Record<string, string> {
  const token = useSession.getState().token;
  return token ? { Authorization: `Bearer ${token}` } : {};
}

export async function apiGet<T>(path: string): Promise<T> {
  return send<T>(path, { headers: authHeaders() });
}

export async function apiPost<T>(path: string, body: unknown): Promise<T> {
  return send<T>(path, { method: "POST", headers: { ...authHeaders(), "Content-Type": "application/json" }, body: JSON.stringify(body) });
}

/** Sends a file as it is, without loading it into the page first. Its name goes in a header, so it never ends up in an address or a log. */
export async function apiUpload<T>(path: string, file: File): Promise<T> {
  return send<T>(path, { method: "POST", headers: { ...authHeaders(), "Content-Type": "text/csv", "X-File-Name": encodeURIComponent(file.name) }, body: file });
}

export async function apiPatch<T>(path: string, body: unknown): Promise<T> {
  return send<T>(path, { method: "PATCH", headers: { ...authHeaders(), "Content-Type": "application/json" }, body: JSON.stringify(body) });
}

export async function apiPut<T>(path: string, body: unknown): Promise<T> {
  return send<T>(path, { method: "PUT", headers: { ...authHeaders(), "Content-Type": "application/json" }, body: JSON.stringify(body) });
}

export async function apiDelete(path: string): Promise<void> {
  await send<unknown>(path, { method: "DELETE", headers: authHeaders() });
}

async function send<T>(path: string, init: RequestInit): Promise<T> {
  const response = await request(path, init);
  if (!response.ok) {
    // A 401 means the token expired or was refused: the app then shows the front door or the sign-in page.
    if (response.status === 401 && useSession.getState().token) {
      useSession.getState().expire();
    }
    let detail = response.statusText;
    try {
      const body = (await response.json()) as { detail?: string; title?: string };
      detail = body.detail ?? body.title ?? detail;
    } catch {
      // not JSON: keep the status text
    }
    throw new ApiError(response.status, detail);
  }
  return (response.status === 204 ? undefined : await response.json()) as T;
}
