import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { RtpBoard, RtpCard } from "../../api/types";
import { useSession } from "../../state/session";
import { useView } from "../../state/view";
import RtpPage from "./RtpPage";

const liam: RtpCard = {
  caseId: 1, athleteId: 8, name: "Liam Petersen", shirtNumber: 2, positionLabel: "RB", dataAvailability: "Available",
  injury: { bodyRegion: "Right posterior thigh", type: "Hamstring strain", severity: "Severe", dateOfInjury: "2026-09-23", daysSinceInjury: 77, expectedReturn: "2026-12-16", returnedOn: null, notes: null },
  stage: "ReturnToSport", stageEnteredOn: "2026-11-26", daysInStage: 13,
  criteria: [
    { id: 11, metric: "MaxSpeedPctOfBaselineMss", label: "Max speed ≥ 90% of baseline MSS", plainLabel: "Top speed", operator: "GreaterOrEqual", targetPct: 90, valuePct: 93, current: 8.57, reference: 9.25, unit: "m/s", currentOn: "2026-12-06", met: true, missing: null, formula: "Best peak speed…", basis: null },
    { id: 12, metric: "CmjPctOfBaseline", label: "CMJ ≥ 95% of pre-injury", plainLabel: "Jump height", operator: "GreaterOrEqual", targetPct: 95, valuePct: 91, current: 37.2, reference: 40.7, unit: "cm", currentOn: "2026-12-07", met: false, missing: null, formula: "Latest jump test…", basis: null },
  ],
  signOff: { physioBy: null, physioUtc: null, performanceBy: null, performanceUtc: null, physioNote: null, performanceNote: null, physioPlayerView: null, performancePlayerView: null },
  chronicCurve: [{ date: "2026-09-09", chronicAu: 350 }, { date: "2026-12-09", chronicAu: 237 }], preInjuryChronicAu: 359, closed: false,
};
const board = (signOffAs: string, canMove: boolean): RtpBoard => ({
  today: "2026-12-09", canMove, signOffAs, criteriaNote: "Staff-set criteria.",
  stages: ["Injured", "RehabControl", "ReturnToParticipation", "ReturnToSport", "ReturnToPerformance"].map((k) => ({ key: k, title: k, description: "", plainTitle: `plain ${k}` })),
  cases: [liam],
});

function renderAs(role: "HeadOfPerformance" | "Physio", data: RtpBoard) {
  useSession.setState({ role, athleteId: null });
  const calls: { url: string; method: string; body: unknown }[] = [];
  vi.stubGlobal("fetch", vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, method: init?.method ?? "GET", body: init?.body ? JSON.parse(String(init.body)) : null });
    return new Response(JSON.stringify(data), { status: 200, headers: { "Content-Type": "application/json" } });
  }));
  render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><RtpPage /></MemoryRouter></QueryClientProvider>);
  return calls;
}

beforeEach(() => useView.setState({ science: true }));
afterEach(() => vi.unstubAllGlobals());

describe("return-to-play board", () => {
  it("shows each criterion as met or not yet, in words as well as colour", async () => {
    renderAs("HeadOfPerformance", board("Performance", false));
    expect(await screen.findByText("Max speed ≥ 90% of baseline MSS")).toBeInTheDocument();
    expect(screen.getByText("met")).toBeInTheDocument();
    expect(screen.getByText("not yet")).toBeInTheDocument();
    expect(screen.getByText(/1 of 2 met/)).toBeInTheDocument();
  });

  it("lets the head of performance sign off, after asking the player and giving a reason for the unmet criterion", async () => {
    const calls = renderAs("HeadOfPerformance", board("Performance", false));
    const signOff = await screen.findByRole("button", { name: "Sign off as head of performance" });
    expect(signOff).toBeDisabled();                                     // the player's view comes first
    fireEvent.click(screen.getByLabelText("Feels ready"));
    expect(signOff).toBeDisabled();                                     // CMJ is not met: a reason is required
    expect(screen.getByText(/Reason for signing off with 1 criterion not met \(required\)/)).toBeInTheDocument();
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "Jump within his noise band; agreed with Liam." } });
    fireEvent.click(signOff);
    await waitFor(() => expect(calls.some((c) => c.url === "/api/rtp/1/sign-off" && c.method === "POST")).toBe(true));
    expect(calls.find((c) => c.url === "/api/rtp/1/sign-off")?.body).toEqual({ playerView: "Ready", note: "Jump within his noise band; agreed with Liam." });
    expect(screen.queryByLabelText("Move to")).not.toBeInTheDocument();
  });

  it("does not let staff sign off a player who doesn't feel ready", async () => {
    renderAs("HeadOfPerformance", board("Performance", false));
    const signOff = await screen.findByRole("button", { name: "Sign off as head of performance" });
    fireEvent.click(screen.getByLabelText("Doesn't feel ready"));
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "Criteria look fine to me, let's go." } });
    expect(signOff).toBeDisabled();
    expect(screen.getByText(/talk with Liam again first/)).toBeInTheDocument();
  });

  it("never offers 'return to performance' as a move: it needs both sign-offs", async () => {
    renderAs("Physio", board("Physio", true));
    const select = await screen.findByLabelText("Move to");
    expect([...select.querySelectorAll("option")].map((o) => o.value)).not.toContain("ReturnToPerformance");
  });
});

describe("return to play in plain words", () => {
  it("says who is on the way back, which step they're on and what has come back, without the jargon", async () => {
    useView.setState({ science: false });
    renderAs("Physio", board("Physio", true));
    expect(await screen.findByRole("heading", { level: 1, name: "Liam is on the way back" })).toBeInTheDocument();
    expect(screen.getByText("plain ReturnToSport", { selector: "li" })).toHaveAttribute("aria-current", "step");
    expect(screen.getByText("Top speed")).toBeInTheDocument();
    expect(screen.getByText("93%")).toBeInTheDocument();
    expect(screen.getByText("✓ reached")).toBeInTheDocument();             // only the one that is met
    expect(screen.queryByText(/MSS|CMJ/)).not.toBeInTheDocument();
    expect([...screen.getByLabelText("Move Liam to").querySelectorAll("option")].map((o) => o.value)).not.toContain("ReturnToPerformance");
  });
});
