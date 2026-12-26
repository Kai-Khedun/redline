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
  rtp: null,
};

/** No line yet: enough for the page to stand, without a drawing. */
const building = {
  first: "mornings",
  lines: [{ key: "mornings", availability: "BuildingBaseline", numbers: true, level: "NotEnoughData", text: "Building a usual range", reason: null, have: 6, need: 14, points: [] }],
};

/** Training has a line; the mornings are there, unless the player keeps them to themselves. */
const twoLines = (mornings: "Available" | "NotConsented") => {
  const points = [1, 2, 3].map((d) => ({ date: `2026-12-0${d}`, value: 1, low: 0.8, high: 1.3, side: "Inside" }));
  const line = { numbers: true, level: "Green", reason: null, have: 0, need: 0, availability: "Available", points };
  return { first: "mornings", lines: [
    { ...line, key: "mornings", text: mornings === "Available" ? "Morning answers as usual" : "Morning answers: not available", availability: mornings, points: mornings === "Available" ? points : [] },
    { ...line, key: "training", text: "Training as usual" },
  ] };
};

function renderWith(data: Me, lines: object = building) {
  useSession.setState({ role: "Athlete", athleteId: 13 });
  const calls: { url: string; body: unknown }[] = [];
  vi.stubGlobal("fetch", vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, body: init?.body ? JSON.parse(String(init.body)) : null });
    return new Response(JSON.stringify(url.endsWith("/lines") ? lines : data), { status: 200, headers: { "Content-Type": "application/json" } });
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

  it("opens on the player's own line, or on how far along it is", async () => {
    renderWith(me);
    expect(await screen.findByText("Building your line")).toBeInTheDocument();
    expect(screen.getByText("Five quick questions are waiting below. There are no right answers.")).toBeInTheDocument();
  });

  it("keeps yesterday's answers out of sight until today's questions are answered", async () => {
    renderWith(me, twoLines("Available"));
    expect(await screen.findByRole("button", { name: "Training" })).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(screen.getByRole("button", { name: "Mornings" }));
    expect(screen.getByText(/not a bad mark/)).toBeInTheDocument();
  });

  it("never opens on what the player chose not to share, and says it was their choice", async () => {
    renderWith({ ...me, wellnessAllowed: false }, twoLines("NotConsented"));
    expect(await screen.findByRole("button", { name: "Training" })).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(screen.getByRole("button", { name: "Mornings" }));
    expect(screen.getByText(/You've chosen not to share this/)).toBeInTheDocument();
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
  it("shows the athlete their own return to play in plain words, never as a test to pass", async () => {
    renderWith({
      ...me, firstName: "Liam",
      rtp: {
        stage: "ReturnToSport", stageTitle: "Full training", stageText: "Full training with the squad.", daysInStage: 13, bodyRegion: "Right posterior thigh",
        dataAvailability: "Available", physioSignedOff: false, performanceSignedOff: true, physioPlayerView: null, performancePlayerView: "Ready", closed: false,
        guides: [
          { title: "Top speed", targetPct: 90, valuePct: 93, reached: true, missing: null },
          { title: "Jump height", targetPct: 95, valuePct: 91, reached: false, missing: null },
        ],
      },
    });
    expect(await screen.findByText("My return to play")).toBeInTheDocument();
    expect(screen.getByText("Top speed")).toBeInTheDocument();
    expect(screen.getByText(/1 of 2 reached so far/)).toBeInTheDocument();
    expect(screen.getByText(/never move you on by themselves/)).toBeInTheDocument();
    expect(screen.getByText(/1 of 2 so far/)).toBeInTheDocument();
    expect(screen.getByText(/You told the head of performance: ready/)).toBeInTheDocument();
    expect(screen.getByText(/Don't chase these numbers on your own/)).toBeInTheDocument();
    expect(screen.queryByText(/fail/i)).not.toBeInTheDocument();
  });

  it("words rehab targets as what staff look for before full training, not something to chase", async () => {
    renderWith({
      ...me, firstName: "Mandla",
      rtp: {
        stage: "RehabControl", stageTitle: "Rehab", stageText: "Building back strength.", daysInStage: 6, bodyRegion: "Left calf",
        dataAvailability: "Available", physioSignedOff: false, performanceSignedOff: false, physioPlayerView: null, performancePlayerView: null, closed: false,
        guides: [{ title: "Top speed", targetPct: 90, valuePct: 62, reached: false, missing: null }],
      },
    });
    expect(await screen.findByText(/before full training the staff look for about 90%/)).toBeInTheDocument();
    expect(screen.queryByText(/aiming for/)).not.toBeInTheDocument();
  });
});
