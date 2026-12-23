import { describe, expect, it } from "vitest";
import type { ConstellationPlayer } from "../../api/types";
import { layout, phoneLayout } from "./Constellation";
import { zColour } from "../player/WellnessTab";

const player = (id: number, positionGroup: string, positionLabel: string): ConstellationPlayer => ({
  id, firstName: "A", lastName: `P${id}`, shirtNumber: id, positionGroup, positionLabel, displayStatus: "Ready",
  readinessStatus: "Ready", availability: "Available", readinessIndex: 100, acuteRing: 0.5, loadFlags: [], isMinor: false,
});

describe("constellation layout", () => {
  it("places everyone on the pitch in formation rows, left side first", () => {
    const players = [player(1, "GK", "GK"), player(2, "FB", "RB"), player(3, "FB", "LB"), player(4, "CB", "CB"), player(9, "FW", "ST"), player(7, "W", "RW")];
    const placed = layout(players);
    expect(placed).toHaveLength(players.length);
    placed.forEach((p) => {
      expect(p.x).toBeGreaterThanOrEqual(0);
      expect(p.x).toBeLessThanOrEqual(100);
    });
    const gk = placed.find((p) => p.player.positionLabel === "GK")!;
    const st = placed.find((p) => p.player.positionLabel === "ST")!;
    expect(gk.y).toBeGreaterThan(st.y); // defence at the bottom, attack at the top
    const lb = placed.find((p) => p.player.positionLabel === "LB")!;
    const rb = placed.find((p) => p.player.positionLabel === "RB")!;
    expect(lb.x).toBeLessThan(rb.x);
  });
});

describe("wellness heatmap colour", () => {
  it("is near-neutral within ±1 SD and uses the flag hue when worse than usual", () => {
    expect(zColour(null)).toBe("transparent");
    expect(zColour(-0.5)).toContain("12%");
    expect(zColour(-2.5)).toContain("--color-flag");
    expect(zColour(2.5)).toContain("--color-tracking");
  });
});

describe("phone layout", () => {
  it("gives every player a place of their own, with at most four on a line and attackers at the top", () => {
    const players = Array.from({ length: 25 }, (_, i) => ({ id: i, shirtNumber: i + 1, positionLabel: "", positionGroup: i < 3 ? "GK" : i < 11 ? "CB" : i < 17 ? "CM" : "FW" })) as never;
    const places = phoneLayout(players);
    expect(places.size).toBe(25);
    for (const { y } of places.values()) expect([...places.values()].filter((p) => p.y === y).length).toBeLessThanOrEqual(4);
    expect(new Set([...places.values()].map((p) => `${p.x},${p.y}`)).size).toBe(25);
    expect(places.get(0)!.y).toBeGreaterThan(places.get(20)!.y); // the goalkeeper is below a forward
  });
});
