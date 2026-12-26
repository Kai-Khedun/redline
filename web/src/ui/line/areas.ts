import type { UsualPoint } from "../../api/types";
import type { BadSide } from "./shape";

type Format = (value: number, digits: number) => string;

interface Area {
  /** Its name in everyday words, and in the staff's. */
  plain: string;
  /** One word, for a row of buttons on a phone. */
  short: string;
  science: string;
  /** The side of the usual range that is worth a conversation, or null when neither is. */
  badSide: BadSide;
  /** What one point is. */
  each: "day" | "test";
  /** What the ribbon and the line are. `whose` is "Thabo's" or "your". */
  about: (whose: string) => string;
  method: string;
  /** One point in words, for the readout under the pointer. */
  read: (point: UsualPoint, format: Format) => string;
}

const against = (point: UsualPoint, below: string, above: string) =>
  point.side === "Below" ? below : point.side === "Above" ? above : point.side === "Inside" ? "in the usual range" : "no usual range yet";

/**
 * What "your line" can show: the four areas of a player's page, and the way back after an injury. The numbers and the
 * ranges come from the API; this is only how they are named.
 */
export const AREAS: Record<string, Area> = {
  mornings: {
    plain: "Morning answers", short: "Mornings", science: "Wellness", badSide: "Below", each: "day",
    about: (whose) => `The ribbon is where ${whose} mornings usually are. The line is the last four weeks.`,
    method: "Line: wellness z per day. Ribbon: this athlete's own variation over the previous 28 days, out to the amber line.",
    read: (p) => against(p, "lower than usual", "better than usual"),
  },
  heart: {
    plain: "Heart-rate variability", short: "HRV", science: "HRV", badSide: "Below", each: "day",
    about: (whose) => `The ribbon is ${whose} normal range. The line is a seven-day average, because single mornings jump around. It's one sign of recovery, not a check of the heart.`,
    method: "Line: 7-day mean lnRMSSD. Ribbon: 60-day mean ± half the 60-day SD (the smallest worthwhile change).",
    read: (p) => against(p, "below normal", "above normal"),
  },
  jump: {
    plain: "Jump tests", short: "Jumps", science: "Jump (CMJ)", badSide: "Below", each: "test",
    about: (whose) => `The ribbon is ${whose} recent tests, give or take what a jump test always varies. The line is up to ten of the latest tests.`,
    method: "Line: jump height per test. Ribbon: mean of the previous tests ± the larger of the typical error and the amber line.",
    read: (p, format) => `${format(p.value!, 1)} cm, ${against(p, "lower than recent tests", "higher than recent tests")}`,
  },
  training: {
    plain: "Training", short: "Training", science: "Load", badSide: "Above", each: "day",
    about: (whose) => `The ribbon is about what ${whose === "your" ? "you're" : "they're"} used to over a month. The line is recent training, where the past week counts most.`,
    method: "Line: acute load (EWMA). Ribbon: the typical range around chronic load (EWMA). It describes training, it doesn't predict injury.",
    read: (p) => against(p, "less than usual", "more than usual"),
  },
  // Its ribbon runs up to the player's old level, so the line leaves it after an injury and builds back up to it. No side of it is a warning.
  comeback: {
    plain: "The way back", short: "Way back", science: "Chronic load since the injury", badSide: null, each: "day",
    about: (whose) => `The line is how much training ${whose === "your" ? "you're" : "they're"} used to, over about a month. It falls while a player is out, then builds up again. The ribbon runs from the staff's guide up to ${whose} level before the injury. Being in it isn't a green light: it's one of the things weighed up before playing again.`,
    method: "Line: chronic load (28-day EWMA). Ribbon: from the staff-set target up to the pre-injury chronic load.",
    read: (p, format) => `${format((p.value! / p.high!) * 100, 0)}% of before the injury`,
  },
};
