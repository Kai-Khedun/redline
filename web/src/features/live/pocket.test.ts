import { describe, expect, it } from "vitest";
import { Pocket, retryAfterMs, type Fix } from "./pocket";

const at = (second: number): Fix => ({ latitude: -29.8, longitude: 31, accuracyM: 5, timeMs: second * 1000 });

describe("positions without a connection", () => {
  it("come out once, oldest first, also when some come back unsent", () => {
    const pocket = new Pocket();
    pocket.put(at(3));
    pocket.put(at(4));
    const taken = pocket.empty();
    expect(pocket.size).toBe(0);
    pocket.put(at(5));
    pocket.put(...taken); // sending failed
    expect(pocket.empty().map((f) => f.timeMs / 1000)).toEqual([3, 4, 5]);
  });

  it("are kept for two minutes, not longer", () => {
    const pocket = new Pocket();
    for (let s = 0; s <= 200; s++) pocket.put(at(s));
    const kept = pocket.empty();
    expect([kept[0]!.timeMs, kept[kept.length - 1]!.timeMs]).toEqual([80_000, 200_000]);
  });
});

describe("trying again", () => {
  it("is quick at first and stops when the server has stopped waiting", () => {
    expect([0, 1, 2, 3, 4, 9].map((tries) => retryAfterMs(tries, 1000))).toEqual([500, 1000, 2000, 4000, 5000, 5000]);
    expect(retryAfterMs(30, 120_000)).toBeNull();
  });
});
