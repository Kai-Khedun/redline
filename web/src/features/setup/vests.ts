import type { VestRow } from "../../api/types";

/** What staff decided about one recording. */
export interface Choice { athleteId: number | null; use: boolean }

/** Recordings that can be saved and that staff want to. */
export const chosenRows = (rows: VestRow[], choices: Record<string, Choice>) => rows.filter((r) => r.totals && choices[r.key]?.use);

/** Why a recording can't be imported as it stands, or null. The server checks all of it again. */
export function problemOf(row: VestRow, choices: Record<string, Choice>, rows: VestRow[], hasNumbers: number[]): string | null {
  const who = choices[row.key]?.athleteId;
  if (!who) return "Choose who wore it.";
  if (hasNumbers.includes(who)) return "Already has numbers for this session.";
  if (chosenRows(rows, choices).some((r) => r.key !== row.key && choices[r.key]!.athleteId === who)) return "This player is on two recordings.";
  return null;
}
