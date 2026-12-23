/** Where a dot sits: `x` in pixels from the left, `row` rows above (negative) or below (positive) the middle line. */
export interface Placed { id: number; x: number; row: number }

/** The part of the scale that is drawn. A ratio outside it sits at the edge. */
export const LOWEST = 0.55;
export const HIGHEST = 1.55;

/** A ratio's place on the line, 0 (left edge) to 1 (right edge). */
export const along = (ratio: number) => (Math.min(HIGHEST, Math.max(LOWEST, ratio)) - LOWEST) / (HIGHEST - LOWEST);

/**
 * Places dots along a line so that none overlap: each keeps its true position from left to right, and moves up or down
 * a row only when its place is taken. The middle row fills first, then the rows either side of it.
 */
export function swarm(dots: { id: number; ratio: number }[], width: number, size: number): Placed[] {
  const placed: Placed[] = [];
  const inside = Math.max(0, width - size);
  for (const dot of [...dots].sort((a, b) => a.ratio - b.ratio || a.id - b.id)) {
    const x = size / 2 + along(dot.ratio) * inside;
    let row = 0;
    for (let step = 1; placed.some((p) => p.row === row && Math.abs(p.x - x) < size); step++) {
      row = step % 2 === 1 ? -(step + 1) / 2 : step / 2; // -1, 1, -2, 2, …
    }
    placed.push({ id: dot.id, x, row });
  }
  return placed;
}
