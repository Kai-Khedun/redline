import { describe, expect, it } from "vitest";
import type { PlannerSetup } from "../../api/types";
import { applySuggestion, cellTemplate, initialPlan, setCell, setSquadDay, templateValues, toRequest } from "./plan";

const setup = {
  today: "2026-12-09",
  days: [{ date: "2026-12-10", defaultTemplateKey: "md+1-recovery" }, { date: "2026-12-11", defaultTemplateKey: "off" }],
  templates: [
    { key: "md-3-high-intensity", title: "MD-3", matchDayCode: "MD-3", durationMin: 80, rpe: 7, expectedLoadAu: 560, hsrSharePct: 70, isMatch: false, source: "Club template" },
    { key: "md+1-recovery", title: "Recovery", matchDayCode: "MD+1", durationMin: 50, rpe: 2, expectedLoadAu: 100, hsrSharePct: 5, isMatch: false, source: "Club template" },
    { key: "off", title: "Off", matchDayCode: "", durationMin: 0, rpe: 0, expectedLoadAu: 0, hsrSharePct: 0, isMatch: false, source: "Club template" },
  ],
  athletes: [], bands: { typicalLow: 0.8, typicalHigh: 1.3, reviewThreshold: 1.5, weekChangeReviewPct: 15, monotonyCutOff: 2, minChronicHistoryDays: 28 },
  suggestionRule: "",
  defaultOverrides: [{ athleteId: 27, date: "2026-12-10", templateKey: "off", durationMin: 0, rpe: 0 }],
  defaultsRule: "",
} as unknown as PlannerSetup;

describe("plan", () => {
  it("starts from the club's plan and builds the request with template values", () => {
    const plan = initialPlan(setup);
    expect(toRequest(setup, plan)).toEqual({
      squadPlan: [
        { date: "2026-12-10", templateKey: "md+1-recovery", durationMin: 50, rpe: 2 },
        { date: "2026-12-11", templateKey: "off", durationMin: 0, rpe: 0 },
      ],
      overrides: [{ athleteId: 27, date: "2026-12-10", templateKey: "off", durationMin: 0, rpe: 0 }], // from the last match
      templates: [],
    });
  });

  it("a player's change overrides the squad, and choosing the squad's template again removes it", () => {
    let plan = setCell(initialPlan(setup), 13, "2026-12-10", "md-3-high-intensity");
    expect(cellTemplate(plan, 13, "2026-12-10")).toEqual({ key: "md-3-high-intensity", source: "own" });
    expect(cellTemplate(plan, 8, "2026-12-10")).toEqual({ key: "md+1-recovery", source: "squad" });
    expect(cellTemplate(plan, 27, "2026-12-10")).toEqual({ key: "off", source: "last-match" });
    expect(toRequest(setup, plan).overrides).toContainEqual({ athleteId: 13, date: "2026-12-10", templateKey: "md-3-high-intensity", durationMin: 80, rpe: 7 });
    plan = setCell(plan, 13, "2026-12-10", "md+1-recovery");
    expect((toRequest(setup, plan).overrides ?? []).filter((o) => o.athleteId === 13)).toEqual([]);
    // A staff change beats the last-match default; choosing the default again removes the change.
    plan = setCell(plan, 27, "2026-12-10", "md-3-high-intensity");
    expect(cellTemplate(plan, 27, "2026-12-10").source).toBe("own");
    plan = setCell(plan, 27, "2026-12-10", "off");
    expect(cellTemplate(plan, 27, "2026-12-10").source).toBe("last-match");
  });

  it("moving a day sets it for everyone, keeps a change made for one player, and moving it back restores the club's plan", () => {
    const start = setCell(initialPlan(setup), 13, "2026-12-10", "off");
    const moved = setSquadDay(setup, start, "2026-12-10", "md-3-high-intensity");
    expect(cellTemplate(moved, 8, "2026-12-10").key).toBe("md-3-high-intensity");
    expect(cellTemplate(moved, 27, "2026-12-10").key).toBe("md-3-high-intensity"); // was "off" from the last match
    expect(cellTemplate(moved, 13, "2026-12-10")).toEqual({ key: "off", source: "own" });
    expect(setSquadDay(setup, moved, "2026-12-10", "md+1-recovery")).toEqual(start);
  });

  it("edited templates change every day that uses them", () => {
    const plan = { ...initialPlan(setup), edits: { "md+1-recovery": { durationMin: 40, rpe: 3 } } };
    expect(templateValues(setup, plan, "md+1-recovery")).toEqual({ durationMin: 40, rpe: 3, loadAu: 120 });
    expect(toRequest(setup, plan).squadPlan[0]).toMatchObject({ durationMin: 40, rpe: 3 });
    expect(toRequest(setup, plan).templates).toEqual([{ key: "md+1-recovery", durationMin: 40, rpe: 3 }]);
  });

  it("applying a suggestion sets that player's day", () => {
    const plan = applySuggestion(setCell(initialPlan(setup), 13, "2026-12-10", "md-3-high-intensity"), 13, {
      date: "2026-12-10", fromTemplateKey: "md-3-high-intensity", toTemplateKey: "md+1-recovery", fromLoadAu: 560, toLoadAu: 100,
      rapidIncreaseDaysBefore: 2, rapidIncreaseDaysAfter: 0, aboveTypicalDaysBefore: 3, aboveTypicalDaysAfter: 1,
      flaggedDaysBefore: 2, flaggedDaysAfter: 0, peakAcwrBefore: 1.6, peakAcwrAfter: 1.4, text: "",
    });
    expect(cellTemplate(plan, 13, "2026-12-10").key).toBe("md+1-recovery");
  });
});
