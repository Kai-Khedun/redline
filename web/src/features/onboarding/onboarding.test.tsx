import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { MintCard } from "../../api/types";
import { AthleteCardView, roughPercentile } from "./CardMint";
import { CONSENT_ORDER, CONSENT_TEXT, NOTICE, WHO_SEES } from "./consentCopy";

const card: MintCard = {
  name: "Kayden Moodley", shirtNumber: 27, positionLabel: "LW", clubName: "Durban Breakers FC", overall: 67, minted: true,
  referenceNote: "Compared with senior professional players.",
  qualities: [
    { quality: "Speed", rating: 59, test: "MaxSpeed", value: 8.74, unit: "m/s", percentile: 32.4, reference: "Haugen", verified: false, missing: null },
    { quality: "Acceleration", rating: 72, test: "Sprint10", value: 1.69, unit: "s", percentile: 55, reference: "assumed", verified: false, missing: null },
    { quality: "RepeatSprint", rating: null, test: null, value: null, unit: null, percentile: null, reference: null, verified: null, missing: "needs a Yo-Yo IR1" },
    { quality: "Aerobic", rating: 58, test: "Ift3015", value: 19.5, unit: "km/h", percentile: 31, reference: "notes", verified: false, missing: null },
    { quality: "Power", rating: 78, test: "Cmj", value: 41.3, unit: "cm", percentile: 64, reference: "Haugen", verified: true, missing: null },
    { quality: "Robustness", rating: null, test: null, value: null, unit: null, percentile: null, reference: null, verified: null, missing: "needs a strength screen" },
  ],
};

describe("consent copy", () => {
  it("covers every consent type with what it means and what happens if you say no", () => {
    expect(CONSENT_ORDER).toHaveLength(5);
    for (const type of CONSENT_ORDER) {
      expect(CONSENT_TEXT[type].what.length).toBeGreaterThan(20);
      expect(CONSENT_TEXT[type].ifNo.length).toBeGreaterThan(10);
    }
    expect(NOTICE.selection).toBe("Your choices here will not affect selection.");
    expect(WHO_SEES.map((w) => w.role)).toEqual(["You", "Coach", "Head of Performance", "Physio / medical"]);
  });
});

describe("Athlete Card", () => {
  it("draws unrated qualities as not tested, never as a zero", () => {
    render(<AthleteCardView card={card} animate={false} />);
    const radar = screen.getByRole("img");
    expect(radar.getAttribute("aria-label")).toContain("Robustness not tested");
    expect(radar.getAttribute("aria-label")).toContain("Power 78");
    expect(screen.getByText("Kayden Moodley")).toBeInTheDocument();
  });

  it("shows no overall before three qualities are rated", () => {
    render(<AthleteCardView card={{ ...card, overall: null }} animate={false} />);
    expect(screen.getByText("overall after 3 tests")).toBeInTheDocument();
  });
});

describe("rough percentiles", () => {
  it("round to the nearest 5 and cap the tails, so an assumed SD doesn't look precise", () => {
    expect(roughPercentile(32.4)).toBe("about the 30th percentile");
    expect(roughPercentile(64)).toBe("about the 65th percentile");
    expect(roughPercentile(51)).toBe("about the 50th percentile");
    expect(roughPercentile(21)).toBe("about the 20th percentile");
    expect(roughPercentile(1.2)).toBe("below the 5th percentile");
    expect(roughPercentile(99.1)).toBe("above the 95th percentile");
  });
});
