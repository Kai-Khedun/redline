import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { Me } from "../../api/types";
import { useSession } from "../../state/session";
import MePage from "./MePage";

const days = Array.from({ length: 7 }, (_, i) => ({ date: `2026-12-0${i + 3}`, loadAu: i === 6 ? 420 : 300, wellnessMean: i === 6 ? null : 3.8 }));
const me: Me = {
  athleteId: 13, firstName: "Sipho", isMinor: false, today: "2026-12-09", wellnessAllowed: true, performanceAllowed: true, checkIn: null, reminder: "07:30",
  sessions: [{ sessionId: 501, date: "2026-12-09", title: "MD-3 strength & speed", durationMin: 80, rpe: null }],
  week: { days, thisWeekAu: 2220, lastWeekAu: 2050, sessions: 6, checkIns: 6 },
};

function renderWith(data: Me) {
  useSession.setState({ role: "Athlete", athleteId: 13 });
  const calls: { url: string; body: unknown }[] = [];
  vi.stubGlobal("fetch", vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, body: init?.body ? JSON.parse(String(init.body)) : null });
    return new Response(JSON.stringify(data), { status: 200, headers: { "Content-Type": "application/json" } });
  }));
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter><MePage /></MemoryRouter>
    </QueryClientProvider>,
  );
  return calls;
}

afterEach(() => vi.unstubAllGlobals());

describe("athlete app", () => {
  it("saves a check-in only when all five answers are given", async () => {
    const calls = renderWith(me);
    const save = await screen.findByRole("button", { name: "Answer all five" });
    expect(save).toBeDisabled();
    for (const label of ["Fatigue 4 of 5", "Sleep quality 3 of 5", "Muscle soreness 2 of 5", "Stress 5 of 5: Very relaxed", "Mood 4 of 5"]) {
      fireEvent.click(screen.getByRole("button", { name: label }));
    }
    fireEvent.click(screen.getByRole("button", { name: "Save check-in" }));
    await waitFor(() => expect(calls.some((c) => c.url === "/api/checkins/wellness")).toBe(true));
    expect(calls.find((c) => c.url === "/api/checkins/wellness")!.body).toEqual({
      fatigue: 4, sleep: 3, soreness: 2, stress: 5, mood: 4, sleepHours: null, rmssdMs: null, restingHr: null,
    });
  });

  it("asks for nothing the athlete's consent doesn't cover", async () => {
    renderWith({ ...me, wellnessAllowed: false, performanceAllowed: false, sessions: [], week: { ...me.week, thisWeekAu: null, lastWeekAu: null } });
    expect(await screen.findByText(/Check-ins are off because HRV & wellness consent is off/)).toBeInTheDocument();
    expect(screen.getByText(/Session ratings are part of GPS & performance consent, which is off/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Save check-in|Answer all five/ })).not.toBeInTheDocument();
  });

  it("rates a session on the CR-10 scale", async () => {
    const calls = renderWith(me);
    fireEvent.click(await screen.findByRole("button", { name: "7: Very hard" }));
    await waitFor(() => expect(calls.find((c) => c.url === "/api/checkins/rpe")?.body).toEqual({ sessionId: 501, rpe: 7 }));
  });
});
