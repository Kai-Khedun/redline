import type { VestPlayer, VestRow, VestSession, VestTotals } from "../../api/types";

/** What staff decided about one recording. `minutes` is what they typed, once they have. */
export interface Choice { athleteId: number | null; use: boolean; minutes?: string }

/** Recordings that can be saved and that staff want to. */
export const chosenRows = (rows: VestRow[], choices: Record<string, Choice>) => rows.filter((r) => r.id && choices[r.key]?.use);

/**
 * Minutes played or trained, as shown in the box. The recording is only a fair guess for a training session without a long
 * gap: in a match a substitute wears the vest much longer than they play, so there staff have to say.
 */
export function minutesOf(row: VestRow, choice: Choice, match: boolean): string {
  if (choice.minutes !== undefined) return choice.minutes;
  return match || !row.totals || row.totals.breakMin > 0 ? "" : String(row.totals.minutes);
}

/** What was missing from the signal, in words. */
export function signalNotes(t: VestTotals): string[] {
  const notes: string[] = [];
  if (t.quality === "Poor") notes.push(`Large gaps in the signal: too low to rely on (${t.lostPct}% lost).`);
  else if (t.lostPct >= 1) notes.push(`Gaps in the signal: the totals are too low (${t.lostPct}% lost).`);
  if (t.breakMin > 0) notes.push(`No positions for ${t.breakMin} min. If that wasn't a break, these totals are too low.`);
  return notes;
}

/** Ordinary GPS noise adds about this much to a top speed (0.2 m/s), so less than that above the test means nothing. */
const GPS_NOISE_KMH = 0.7;

/** Clearly faster than the player has ever tested: somebody else's vest, or the signal jumped. */
export const looksWrong = (t: VestTotals, player: VestPlayer | undefined): string[] =>
  player?.testedTopKmh && t.topSpeedKmh > player.testedTopKmh + GPS_NOISE_KMH ? ["Faster than their tested top speed: another player's vest, or a jump in the signal."] : [];

/** The day a recording began where the reader is, as 2026-12-09, or null when the file doesn't say. */
export const dayOf = (startedUtc: string | null | undefined) => (startedUtc ? new Date(startedUtc).toLocaleDateString("en-CA") : null);

/** Why a recording can't be imported as it stands, or null. The server checks all of it again. */
export function problemOf(row: VestRow, choices: Record<string, Choice>, rows: VestRow[], match: boolean, session?: VestSession): string | null {
  const choice = choices[row.key];
  const who = choice?.athleteId;
  if (!choice || !who) return "Choose who wore it.";
  if (session?.hasNumbers.includes(who)) return "Already has numbers for this session.";
  if (chosenRows(rows, choices).some((r) => r.key !== row.key && choices[r.key]!.athleteId === who)) return "This player is on two recordings.";
  const minutes = Number(minutesOf(row, choice, match));
  if (!session?.hasMinutes.includes(who) && !(minutes >= 1 && minutes <= 240)) return match ? "Fill in the minutes they played." : "Fill in the minutes they trained.";
  return null;
}
