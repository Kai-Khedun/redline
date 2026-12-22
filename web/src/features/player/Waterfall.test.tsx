import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { ReadinessIndex } from "../../api/types";
import { Waterfall, waterfallRows } from "./Waterfall";

// Sipho on the demo day: 100 − 15.5 (wellness) − 0 (HRV) − 13.4 (CMJ) − 12 (load: 2 flags) = 59.1.
const sipho: ReadinessIndex = {
  start: 100,
  index: 59.1,
  label: "Summary of today's signals, not a prediction",
  steps: [
    { key: "wellness", label: "Wellness", weight: 10, deviationUsed: 1.55, unit: "SD", penalty: 15.5, evidence: "wellness z -1.55 (below usual)", metricKey: "wellness-z" },
    { key: "hrv", label: "HRV", weight: 10, deviationUsed: 0, unit: "SWC", penalty: 0, evidence: "HRV 7-day average within normal range", metricKey: "hrv-trend" },
    { key: "cmj", label: "CMJ", weight: 8, deviationUsed: 1.68, unit: "SD", penalty: 13.4, evidence: "decrease in CMJ (-4.5%)", metricKey: "cmj-change" },
    { key: "load", label: "Load context", weight: 6, deviationUsed: 2, unit: "flags", penalty: 12, evidence: "acute load is 1.6× chronic (EWMA)", metricKey: "acwr-ewma" },
  ],
};

describe("Waterfall", () => {
  it("bars sum exactly to the index", () => {
    const { rows, end } = waterfallRows(sipho);
    expect(end).toBe(59.1);
    expect(rows.map((r) => r.to)).toEqual([84.5, 84.5, 71.1, 59.1]);
  });

  it("shows every bar's evidence and labels the index as a summary, not a prediction", () => {
    render(<Waterfall index={sipho} colour="var(--color-flag)" />);
    expect(screen.getByText("−15.5")).toBeInTheDocument();
    expect(screen.getByText(/acute load is 1.6× chronic/)).toBeInTheDocument();
    expect(screen.getByText(/not a prediction/)).toBeInTheDocument();
  });
});
