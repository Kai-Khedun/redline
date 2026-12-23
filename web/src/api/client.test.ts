import { afterEach, describe, expect, it, vi } from "vitest";
import { useSession } from "../state/session";
import { ApiError, apiGet, authHeaders } from "./client";

const session = { accessToken: "abc.def.ghi", expiresUtc: "2099-01-01T00:00:00Z", role: "Coach", displayName: "Coach (demo)", isDemo: true };

describe("auth header", () => {
  afterEach(() => useSession.getState().signOut());

  it("sends the signed-in user's token, and nothing when signed out", () => {
    expect(authHeaders()).toEqual({});
    useSession.getState().signIn(session);
    expect(authHeaders()).toEqual({ Authorization: "Bearer abc.def.ghi" });
  });
});

describe("apiGet", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    useSession.getState().signOut();
  });

  it("turns a 403 into an ApiError with the server's explanation", async () => {
    useSession.getState().signIn(session);
    vi.stubGlobal("fetch", vi.fn(async () => new Response(JSON.stringify({ title: "Not available for your role", detail: "Coach sees the status only." }), { status: 403 })));
    const error = await apiGet("/api/athletes/1/wellness").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(403);
    expect((error as ApiError).message).toBe("Coach sees the status only.");
    expect(useSession.getState().token).toBe("abc.def.ghi"); // a 403 keeps you signed in
  });

  it("signs out when the API says the token is no good (401)", async () => {
    useSession.getState().signIn(session);
    vi.stubGlobal("fetch", vi.fn(async () => new Response(JSON.stringify({ title: "Not signed in" }), { status: 401 })));
    await apiGet("/api/squad/overview").catch(() => undefined);
    expect(useSession.getState().token).toBeNull();
    expect(useSession.getState().isDemo).toBe(true); // so a demo player goes back to the front door, not the sign-in page
  });
});
