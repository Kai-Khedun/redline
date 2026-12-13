import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, apiGet, demoHeaders } from "./client";

describe("demo headers", () => {
  it("sends the role, and the athlete id only for the Athlete role", () => {
    expect(demoHeaders("Coach", 7)).toEqual({ "X-Demo-Role": "Coach" });
    expect(demoHeaders("Athlete", 7)).toEqual({ "X-Demo-Role": "Athlete", "X-Demo-Athlete-Id": "7" });
  });
});

describe("apiGet", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("turns a 403 into an ApiError with the server's explanation", async () => {
    vi.stubGlobal("fetch", vi.fn(async () => new Response(JSON.stringify({ title: "Not available for your role", detail: "Coach sees the status only." }), { status: 403 })));
    const error = await apiGet("/api/athletes/1/wellness", "Coach", null).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(403);
    expect((error as ApiError).message).toBe("Coach sees the status only.");
  });
});
