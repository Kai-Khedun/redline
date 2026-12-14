import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { ReportPlayer, WeeklyReport } from "../../api/types";
import { useSession } from "../../state/session";
import WeeklyReportPage from "./WeeklyReportPage";

const player = (over: Partial<ReportPlayer>): ReportPlayer => ({
  athleteId: 13, name: "Sipho Ndlovu", shirtNumber: 8, positionLabel: "CM", availabilityNow: "Available", statuses: ["Caution", "Caution", "Flag", "", "", "", ""],
  sessions: 3, matchMinutes: 95, loadAvailability: "Available", weekLoadAu: 1380, previousWeekLoadAu: 1010, hsrM: 850, hsrSessions: 3, hsrSessionsExpected: 3,
  acwrEwma: 1.59, acwrAvailability: "Available", checkIns: 3, checkInsExpected: 3, checkInState: "Available", ...over,
});

const report = (showsHealth: boolean): WeeklyReport => ({
  weekStart: "2026-12-07", weekEnd: "2026-12-09", isPartial: true, previousWeek: "2026-11-30", nextWeek: null,
  clubName: "Durban Breakers FC", squadName: "First Team", generatedUtc: "2026-12-14T10:00:00Z", generatedFor: showsHealth ? "HeadOfPerformance" : "Coach",
  availability: { squad: 25, availableAtEnd: 23, newInjuries: 0, returned: 0, basis: "Today's availability." },
  days: [{ date: "2026-12-07", code: "MD-2", sessions: [{ title: "MD-2 Tactical", type: "Training", plannedDurationMin: 65, plannedRpe: 4, plannedAu: 260, medianRpe: 4, medianMinutes: 66, medianAu: 272, rated: showsHealth ? 23 : null }] }],
  players: [
    player({}),
    player({ athleteId: 12, name: "Mandla Mahlangu", shirtNumber: 6, availabilityNow: "Unavailable", hsrSessions: 1, hsrSessionsExpected: 2, statuses: ["NotAssessed", "NotAssessed", "NotAssessed", "", "", "", ""],
      checkIns: showsHealth ? 2 : null, checkInsExpected: showsHealth ? 3 : null, checkInState: showsHealth ? "Available" : null }),
  ].map((p) => (showsHealth ? p : { ...p, checkIns: null, checkInsExpected: null, checkInState: null })),
  showsHealth,
  rtp: showsHealth ? [{ caseId: 2, athleteId: 12, name: "Mandla Mahlangu", bodyRegion: "Left calf", stageNow: "RehabControl", daysInStage: 4, dataAvailability: "Available", closed: false,
    criteria: [{ label: "Chronic load ≥ 80% of pre-injury", targetPct: 80, startPct: 79, endPct: 72, metAtEnd: false }] }] : null,
  notes: ["Readiness statuses start a conversation."],
});

function renderAs(role: "HeadOfPerformance" | "Coach", data: WeeklyReport) {
  useSession.setState({ role, athleteId: null, token: "t", expiresUtc: "2099-01-01T00:00:00Z" });
  vi.stubGlobal("fetch", vi.fn(async () => new Response(JSON.stringify(data), { status: 200, headers: { "Content-Type": "application/json" } })));
  render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><WeeklyReportPage /></MemoryRouter></QueryClientProvider>);
}

afterEach(() => vi.unstubAllGlobals());

describe("weekly report", () => {
  it("gives the head of performance check-ins and return-to-play progress", async () => {
    renderAs("HeadOfPerformance", report(true));
    expect(await screen.findByRole("heading", { name: "Return to play" })).toBeInTheDocument();
    expect(screen.getByText("79% → 72%")).toBeInTheDocument();
    expect(screen.getByRole("columnheader", { name: "Check-ins" })).toBeInTheDocument();
    expect(screen.getByText("2/3")).toBeInTheDocument();
    expect(screen.getByText("Same days last wk")).toBeInTheDocument();   // a part week is compared like with like
  });

  it("gives the coach the same week without health data", async () => {
    renderAs("Coach", report(false));
    expect(await screen.findByRole("heading", { name: "Players" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Return to play" })).not.toBeInTheDocument();
    expect(screen.queryByRole("columnheader", { name: "Check-ins" })).not.toBeInTheDocument();
    expect(screen.queryByRole("columnheader", { name: "Rated by" })).not.toBeInTheDocument();
    expect(screen.getByText(/This copy has no health data/)).toBeInTheDocument();
  });

  it("writes each day's status in words for screen readers and as a letter on paper", async () => {
    renderAs("HeadOfPerformance", report(true));
    expect(await screen.findByText("Wed, 09 Dec 2026: Flag")).toBeInTheDocument();
    expect(screen.getAllByText("Mon, 07 Dec 2026: Not assessed (out injured)")).toHaveLength(1);
    expect(screen.getByText(/1 player flagged on at least one day/)).toBeInTheDocument();
    expect(screen.getByTitle("Unavailable today")).toHaveTextContent("out");     // today's availability next to the name
    expect(screen.getByText("1 of 2 sessions")).toBeInTheDocument();             // HSR from part of the sessions, said so
  });
});
