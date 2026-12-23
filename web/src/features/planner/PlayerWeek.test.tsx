import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import type { AthleteProjection, PlannerSetup } from "../../api/types";
import { PlayerWeek } from "./PlayerWeek";

const setup = { bands: { typicalLow: 0.8, typicalHigh: 1.3 }, templates: [] } as unknown as PlannerSetup;
/** A player with these projected ratios for Thursday 10 December and the days after it. */
const player = (ratios: (number | null)[], availability = "Available") => ({
  athleteId: 27, name: "Kayden Moodley", availability, suggestion: null, noSuggestion: null,
  days: ratios.map((acwrEwma, i) => ({ date: `2026-12-${10 + i}`, isPlanned: true, acwrEwma })),
}) as unknown as AthleteProjection;
const show = (athlete: AthleteProjection) => render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><PlayerWeek athlete={athlete} setup={setup} stale={false} onApply={() => {}} /></MemoryRouter></QueryClientProvider>);

describe("a player's week in plain words", () => {
  it("names the days that add up to more than usual", () => {
    show(player([1.35, 1.2, 1.44]));
    expect(screen.getByText(/By the end of/)).toHaveTextContent("By the end of Thursday and Saturday, Kayden's recent training adds up to more than they're used to.");
  });

  it("says it can't compare a new player yet, instead of calling the week fine", () => {
    show(player([null, null, null]));
    expect(screen.getByText(/We can't compare Kayden's week yet/)).toBeInTheDocument();
    expect(screen.queryByText(/stays close/)).not.toBeInTheDocument();
  });

  it("never tells a coach why a player's availability is limited", () => {
    const { container } = show(player([1, 1, 1], "Modified"));
    expect(container).toHaveTextContent("Kayden has limited availability");
    expect(container).not.toHaveTextContent(/injur|return to play/i);
  });
});
