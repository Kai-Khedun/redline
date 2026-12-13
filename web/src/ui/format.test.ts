import { describe, expect, it } from "vitest";
import { fmt, formatDate, mdLabel, signed } from "./format";

describe("format", () => {
  it("never turns a missing value into a fake zero", () => {
    expect(fmt(null)).toBe("—");
    expect(fmt(undefined)).toBe("—");
    expect(signed(null)).toBe("—");
  });

  it("uses a real minus sign and fixed decimals", () => {
    expect(fmt(-1.556, 2)).toBe("−1.56");
    expect(fmt(-0.001, 1)).toBe("0.0");
    expect(signed(4.5)).toBe("+4.5");
  });

  it("formats calendar dates without shifting them by time zone", () => {
    expect(formatDate("2026-12-09")).toContain("9 Dec 2026");
    expect(mdLabel("MD-3")).toBe("MD−3");
  });
});
