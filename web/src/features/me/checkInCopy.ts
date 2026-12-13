// Athlete-facing wording for the morning check-in and session ratings.

/**
 * The five wellness items on McLean et al.'s 1–5 scale (2010, IJSPP 5:367–383), higher is better. The anchors are the
 * two ends of each scale; the athlete is only ever compared with their own usual.
 */
export const WELLNESS_ITEMS = [
  { key: "fatigue", label: "Fatigue", short: "Fatigue", low: "Always tired", high: "Very fresh" },
  { key: "sleep", label: "Sleep quality", short: "Sleep", low: "Very poor sleep", high: "Very restful" },
  { key: "soreness", label: "Muscle soreness", short: "Soreness", low: "Very sore", high: "Feeling great" },
  { key: "stress", label: "Stress", short: "Stress", low: "Highly stressed", high: "Very relaxed" },
  { key: "mood", label: "Mood", short: "Mood", low: "Irritable or down", high: "Very positive" },
] as const;

export type WellnessKey = (typeof WELLNESS_ITEMS)[number]["key"];

/** Foster's CR-10 session-RPE scale (Foster et al. 2001, JSCR 15:109–115): rated about 30 minutes after the session. */
export const CR10: Record<number, string> = {
  0: "Rest", 1: "Very, very easy", 2: "Easy", 3: "Moderate", 4: "Somewhat hard", 5: "Hard", 7: "Very hard", 10: "Maximal",
};

export const CHECK_IN_INTRO = "How are you this morning? About 30 seconds. Compared only with your own usual, never with team-mates.";

export const RPE_INTRO = "How hard was the whole session? Rate it about 30 minutes after you finish.";
