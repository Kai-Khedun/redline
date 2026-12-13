import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { AthleteTrust, DataTrust } from "../../api/types";
import { useSession } from "../../state/session";
import DataTrustPage from "./DataTrustPage";

const athlete = (over: Partial<AthleteTrust>): AthleteTrust => ({
  athleteId: 1, name: "Themba Nkosi", shirtNumber: 23, positionLabel: "CB", score: 81, historyDays: 140,
  checkIns: { state: "Available", pct: 79, done: 22, expected: 28, low: true },
  rpe: { state: "Available", pct: 90, done: 18, expected: 20, low: false },
  gps: { state: "Available", pct: 75, done: 15, expected: 20, low: true },
  suppressed: [], gpsIssues: [{ date: "2026-12-02", title: "MD-3 High-intensity", quality: "Poor" }], ...over,
});
const trust: DataTrust = {
  from: "2026-11-12", to: "2026-12-09", windowDays: 28, squadScore: 92, lowCutoffPct: 80, scoreFormula: "Each athlete: the mean…",
  athletes: [athlete({}), athlete({
    athleteId: 2, name: "Dylan September", score: 98, checkIns: { state: "NotConsented", pct: null, done: 0, expected: 0, low: false },
    suppressed: [{ metric: "Wellness", state: "NotConsented", detail: "consent is off" }, { metric: "CMJ", state: "BuildingBaseline", detail: "1 of 2 tests" }], gpsIssues: [],
  })],
};

afterEach(() => vi.unstubAllGlobals());

describe("data trust", () => {
  it("marks low shares in words, shows consent off instead of 0 %, and explains suppressed metrics", async () => {
    useSession.setState({ role: "HeadOfPerformance", athleteId: null });
    vi.stubGlobal("fetch", vi.fn(async () => new Response(JSON.stringify(trust), { status: 200, headers: { "Content-Type": "application/json" } })));
    render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><DataTrustPage /></MemoryRouter></QueryClientProvider>);
    expect(await screen.findByLabelText("Check-ins: 79%, 22 of 28, low")).toBeInTheDocument();
    expect(screen.getAllByText("consent off")).toHaveLength(2); // the check-in share and the Wellness chip
    expect(screen.getByText("building baseline: 1 of 2 tests")).toBeInTheDocument();
    expect(screen.queryByText(/consent off: consent is off/)).not.toBeInTheDocument();
    expect(screen.getByText("major dropout")).toBeInTheDocument();
  });
});
