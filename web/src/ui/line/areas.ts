import type { UsualPoint } from "../../api/types";

type Format = (value: number, digits: number) => string;

interface Area {
  /** Its name in everyday words, and in the staff's. */
  plain: string;
  science: string;
  /** The side of the usual range that is worth a conversation. */
  badSide: "Below" | "Above";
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

/** The four areas "your line" can show. The numbers and the ranges come from the API; this is only how they are named. */
export const AREAS: Record<string, Area> = {
  mornings: {
    plain: "Morning answers", science: "Wellness", badSide: "Below", each: "day",
    about: (whose) => `The ribbon is where ${whose} mornings usually are. The line is the last four weeks.`,
    method: "Line: wellness z per day. Ribbon: this athlete's own variation over the previous 28 days, out to the amber line.",
    read: (p) => against(p, "lower than usual", "better than usual"),
  },
  heart: {
    plain: "Heart-rate variability", science: "HRV", badSide: "Below", each: "day",
    about: (whose) => `The ribbon is ${whose} normal range. The line is a seven-day average, because single mornings jump around.`,
    method: "Line: 7-day mean lnRMSSD. Ribbon: 60-day mean ± half the 60-day SD (the smallest worthwhile change).",
    read: (p) => against(p, "below normal", "above normal"),
  },
  jump: {
    plain: "Jump tests", science: "Jump (CMJ)", badSide: "Below", each: "test",
    about: (whose) => `The ribbon is ${whose} recent tests, give or take what a jump test always varies. The line is up to ten of the latest tests.`,
    method: "Line: jump height per test. Ribbon: mean of the previous tests ± the larger of the typical error and the amber line.",
    read: (p, format) => `${format(p.value!, 1)} cm, ${against(p, "lower than recent tests", "higher than recent tests")}`,
  },
  training: {
    plain: "Training", science: "Load", badSide: "Above", each: "day",
    about: (whose) => `The ribbon is about what ${whose === "your" ? "you're" : "they're"} used to over a month. The line is recent training, where the past week counts most.`,
    method: "Line: acute load (EWMA). Ribbon: the typical range around chronic load (EWMA). It describes training, it doesn't predict injury.",
    read: (p) => against(p, "less than usual", "more than usual"),
  },
};
