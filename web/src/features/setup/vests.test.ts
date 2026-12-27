import { describe, expect, it } from "vitest";
import type { VestPlayer, VestRow, VestSession } from "../../api/types";
import { chosenRows, looksWrong, minutesOf, problemOf, signalNotes, type Choice } from "./vests";

const totals = { minutes: 60, breakMin: 0, distanceM: 6000, hsrM: 300, sprintM: 90, sprints: 5, topSpeedKmh: 29, accels: 20, decels: 18, sampleRateHz: 10, quality: "Good", lostPct: 0 };
const row = (key: string, usable = true): VestRow => ({ key, id: usable ? key : "", fileName: `${key}.csv`, vest: key, nameInFile: null, startedUtc: null, athleteId: null, matchedBy: null, totals: usable ? totals : null, problem: usable ? null : "too slow", simulated: false });
const rows = [row("a"), row("b"), row("c", false)];
const session = (part: Partial<VestSession>): VestSession => ({ id: 1, date: "2026-12-09", title: "MD-4", type: "Training", hasNumbers: [], hasMinutes: [], ...part });
const player = (testedTopKmh: number | null): VestPlayer => ({ id: 7, name: "Sipho Ndlovu", shirtNumber: 8, consented: true, agreedToLive: true, vest: null, testedTopKmh });

describe("choosing what to import", () => {
  it("needs a player, one recording each, and nobody who has numbers already", () => {
    const choices: Record<string, Choice> = { a: { athleteId: 7, use: true }, b: { athleteId: 7, use: true }, c: { athleteId: 9, use: true } };
    expect(problemOf(rows[0]!, choices, rows, false)).toBe("This player is on two recordings.");
    choices.b = { athleteId: 7, use: false }; // left out, so it no longer counts
    expect(problemOf(rows[0]!, choices, rows, false)).toBeNull();
    expect(problemOf(rows[0]!, choices, rows, false, session({ hasNumbers: [7] }))).toBe("Already has numbers for this session.");
    expect(problemOf(rows[1]!, { ...choices, b: { athleteId: null, use: true } }, rows, false)).toBe("Choose who wore it.");
  });

  it("never offers a recording that couldn't be read", () => {
    expect(chosenRows(rows, { a: { athleteId: 7, use: true }, b: { athleteId: 8, use: false }, c: { athleteId: 9, use: true } }).map((r) => r.key)).toEqual(["a"]);
  });

  it("never takes the vest's minutes for minutes played", () => {
    const choice: Choice = { athleteId: 7, use: true };
    expect(minutesOf(rows[0]!, choice, false)).toBe("60"); // a training session: a fair guess, and staff can change it
    expect(minutesOf(rows[0]!, choice, true)).toBe(""); // a match: they may have played twenty
    expect(minutesOf({ ...rows[0]!, totals: { ...totals, breakMin: 20 } }, choice, false)).toBe(""); // a break or a lost signal?
    expect(problemOf(rows[0]!, { a: choice }, rows, true)).toBe("Fill in the minutes they played.");
    expect(problemOf(rows[0]!, { a: { ...choice, minutes: "20" } }, rows, true)).toBeNull();
    expect(problemOf(rows[0]!, { a: choice }, rows, true, session({ type: "Match", hasMinutes: [7] }))).toBeNull(); // already known
  });
});

describe("what to say about a recording", () => {
  it("names gaps and long breaks", () => {
    expect(signalNotes(totals)).toEqual([]);
    expect(signalNotes({ ...totals, quality: "Fair", lostPct: 2.2 })).toEqual(["Gaps in the signal: the totals are too low (2.2% lost)."]);
    expect(signalNotes({ ...totals, quality: "Poor", lostPct: 20 })[0]).toContain("too low to rely on");
    expect(signalNotes({ ...totals, quality: "Fair", breakMin: 20 })).toEqual(["No positions for 20 min. If that wasn't a break, these totals are too low."]);
  });

  it("doubts a top speed clearly above the tested one, and says nothing without a test", () => {
    expect(looksWrong(totals, player(28))).toHaveLength(1); // 29 against 28
    expect(looksWrong(totals, player(28.5))).toEqual([]); // half a km/h is within GPS noise
    expect(looksWrong(totals, player(null))).toEqual([]);
    expect(looksWrong(totals, undefined)).toEqual([]);
  });
});
