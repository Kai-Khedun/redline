import { describe, expect, it } from "vitest";
import type { VestRow } from "../../api/types";
import { chosenRows, problemOf, type Choice } from "./vests";

const totals = { minutes: 60, distanceM: 6000, hsrM: 300, sprintM: 90, sprints: 5, topSpeedKmh: 29, accels: 20, decels: 18, sampleRateHz: 10, quality: "Good", lostPct: 0 };
const row = (key: string, usable = true): VestRow => ({ key, id: key, fileName: `${key}.csv`, vest: key, nameInFile: null, startedUtc: null, athleteId: null, matchedBy: null, totals: usable ? totals : null, problem: usable ? null : "too slow", simulated: false });
const rows = [row("a"), row("b"), row("c", false)];

describe("choosing what to import", () => {
  it("needs a player, one recording each, and nobody who has numbers already", () => {
    const choices: Record<string, Choice> = { a: { athleteId: 7, use: true }, b: { athleteId: 7, use: true }, c: { athleteId: 9, use: true } };
    expect(problemOf(rows[0]!, choices, rows, [])).toBe("This player is on two recordings.");
    choices.b = { athleteId: 7, use: false }; // left out, so it no longer counts
    expect(problemOf(rows[0]!, choices, rows, [])).toBeNull();
    expect(problemOf(rows[0]!, choices, rows, [7])).toBe("Already has numbers for this session.");
    expect(problemOf(rows[1]!, { ...choices, b: { athleteId: null, use: true } }, rows, [])).toBe("Choose who wore it.");
  });

  it("never offers a recording that couldn't be read", () => {
    expect(chosenRows(rows, { a: { athleteId: 7, use: true }, b: { athleteId: 8, use: false }, c: { athleteId: 9, use: true } }).map((r) => r.key)).toEqual(["a"]);
  });
});
