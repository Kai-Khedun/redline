import { MotionConfig, motion } from "motion/react";
import { useState } from "react";
import type { ConstellationPlayer } from "../../api/types";
import { PlayerLink } from "../player/PlayerLink";
import { fmt } from "../../ui/format";
import { statusMeta } from "../../ui/Status";

// Rows from defence (bottom) to attack (top); inside a row, left side first.
const ROWS: { y: number; groups: string[] }[] = [
  { y: 88, groups: ["GK"] },
  { y: 66, groups: ["FB", "CB"] },
  { y: 44, groups: ["CM"] },
  { y: 22, groups: ["W", "FW"] },
];
const SIDE: Record<string, number> = { LB: 0, LW: 0, LCB: 1, CB: 2, CDM: 1, CM: 2, GK: 2, ST: 2, CAM: 3, RCB: 3, RB: 4, RW: 4 };

const inRow = (players: ConstellationPlayer[], groups: string[]) => players
  .filter((p) => groups.includes(p.positionGroup))
  .sort((a, b) => (SIDE[a.positionLabel] ?? 2) - (SIDE[b.positionLabel] ?? 2) || a.shirtNumber - b.shirtNumber);

/** x/y in % of the pitch for every player, so the layout reads like a squad sheet in formation. */
export function layout(players: ConstellationPlayer[]) {
  return ROWS.flatMap((row) => inRow(players, row.groups).map((player, i, all) => ({
    player, x: all.length === 1 ? 50 : 8 + (i * 84) / (all.length - 1), y: row.y,
  })));
}

/** On a phone a line holds this many dots with room for their names. */
const PHONE_LINE = 4;

/** The same formation on a phone's tall pitch: a row with too many players becomes two or more lines, one behind the other. */
export function phoneLayout(players: ConstellationPlayer[]) {
  const lines = [...ROWS].reverse().flatMap((row) => {
    const all = inRow(players, row.groups);
    const count = Math.ceil(all.length / PHONE_LINE);
    return Array.from({ length: count }, (_, n) => all.filter((_, i) => i % count === n));
  });
  return new Map(lines.flatMap((line, l) => line.map((player, i) => [player.id, {
    x: ((i + 0.5) / line.length) * 100,
    y: 6 + (l * 86) / Math.max(1, lines.length - 1),
  }] as const)));
}

function Pitch() {
  return (
    <svg aria-hidden="true" viewBox="0 0 100 64" preserveAspectRatio="none" className="absolute inset-0 h-full w-full">
      <g fill="none" stroke="var(--color-line)" strokeWidth="0.25">
        <rect x="1" y="1" width="98" height="62" rx="1" />
        <line x1="1" y1="32" x2="99" y2="32" />
        <ellipse cx="50" cy="32" rx="9" ry="9" />
        <rect x="30" y="1" width="40" height="11" />
        <rect x="30" y="52" width="40" height="11" />
        <rect x="41" y="1" width="18" height="4" />
        <rect x="41" y="59" width="18" height="4" />
      </g>
    </svg>
  );
}

/**
 * Readiness Constellation (brief §4.1): every player as an orb in formation. Colour + shape + label = status;
 * ring thickness = acute load; flagged orbs pulse slowly (not with reduced motion). Hover for a mini card, click for Player 360.
 */
export function Constellation({ players }: { players: ConstellationPlayer[] }) {
  const [hover, setHover] = useState<number | null>(null);
  const placed = layout(players);
  const onPhone = phoneLayout(players);

  return (
    // Respect prefers-reduced-motion for the fade-in (brief §9).
    <MotionConfig reducedMotion="user">
    <div className="relative aspect-[100/152] w-full sm:aspect-[100/64] overflow-visible rounded-2xl bg-[radial-gradient(ellipse_at_50%_30%,rgb(61_220_151/.13),rgb(61_220_151/.03)_72%)]">
      <Pitch />
      {placed.map(({ player, x, y }, i) => {
        const meta = statusMeta(player.displayStatus);
        const ring = 1 + player.acuteRing * 4;
        const modified = player.availability === "Modified";
        // Light goes to the players who need a look; everyone who is fine stays quiet.
        const lit = player.displayStatus === "Flag" ? 2 : player.displayStatus === "Caution" ? 1 : 0;
        // Screen readers hear the visible shirt number and surname first, then the rest (WCAG 2.5.3: the name contains the visible label).
        const rest = `: ${player.firstName} ${player.lastName}, ${player.positionLabel}: ${meta.label}${modified ? ", limited availability" : ""}${player.readinessIndex !== null ? `, index ${fmt(player.readinessIndex)}` : ""}${player.loadFlags.length ? ", load badge" : ""}`;
        return (
          <motion.div
            key={player.id}
            className="absolute top-(--phone-y) left-(--phone-x) -translate-x-1/2 -translate-y-1/2 sm:top-(--y) sm:left-(--x)"
            style={{ ["--x" as string]: `${x}%`, ["--y" as string]: `${y}%`, ["--phone-x" as string]: `${onPhone.get(player.id)?.x ?? 50}%`, ["--phone-y" as string]: `${onPhone.get(player.id)?.y ?? 50}%` }}
            initial={{ opacity: 0, scale: 0.6 }}
            animate={{ opacity: 1, scale: 1 }}
            transition={{ delay: i * 0.025, duration: 0.35 }}
            onMouseEnter={() => setHover(player.id)}
            onMouseLeave={() => setHover(null)}
            onFocus={() => setHover(player.id)}
            onBlur={() => setHover(null)}
          >
            <PlayerLink id={player.id} className="group relative flex flex-col items-center rounded-full">
              <span data-dot={player.id} className={`relative flex items-center justify-center rounded-full ${lit === 2 ? "h-14 w-14" : "h-11 w-11"}`}
                style={{
                  boxShadow: `0 0 0 ${ring}px color-mix(in srgb, var(--color-tracking) ${lit ? 40 : 22}%, transparent)${lit ? `, 0 0 ${lit === 2 ? 46 : 22}px color-mix(in srgb, ${meta.color} ${lit === 2 ? 75 : 45}%, transparent)` : ""}`,
                  background: `color-mix(in srgb, ${meta.color} ${lit === 2 ? 88 : lit ? 26 : 9}%, var(--color-surface))`,
                  border: `1.5px solid color-mix(in srgb, ${meta.color} ${lit ? 100 : 48}%, var(--color-surface))`,
                }}>
                {player.displayStatus === "Flag" && (
                  <span aria-hidden="true" className="orb-pulse absolute inset-[-10px] rounded-full" style={{ border: `2px solid ${meta.color}` }} />
                )}
                <span className={`num ${lit === 2 ? "text-lg font-semibold text-bg" : "text-sm text-text"}`}>{player.shirtNumber}</span>
                <span aria-hidden="true" className="absolute -right-1 -top-1 text-[11px]" style={{ color: meta.color }}>{meta.glyph}</span>
                {player.loadFlags.length > 0 && (
                  <span aria-hidden="true" className="absolute -bottom-1 -right-2 rounded-full bg-[#1a2228] px-1.5 text-[9px] uppercase text-caution">load</span>
                )}
                {modified && (
                  <span aria-hidden="true" className="absolute -bottom-1 -left-2 rounded-full bg-[#1a2228] px-1.5 text-[9px] uppercase text-muted">mod</span>
                )}
              </span>
              <span className={`mt-1 whitespace-nowrap group-hover:text-text ${lit === 2 ? "text-sm font-medium text-text" : lit ? "text-[11px] text-text" : "text-[11px] text-muted"}`}>{player.lastName}</span>
              <span className="sr-only">{rest}</span>
            </PlayerLink>
            {hover === player.id && (
              <div role="tooltip" className="pointer-events-none absolute left-1/2 top-full z-20 mt-2 w-48 -translate-x-1/2 rounded-2xl border border-white/13 bg-[#10151a] p-4 text-left text-xs shadow-xl">
                <p className="text-sm text-text">{player.firstName} {player.lastName}</p>
                <p className="text-muted">#{player.shirtNumber} · {player.positionLabel}{player.isMinor ? " · U18" : ""}</p>
                <p className="mt-2 flex items-center gap-1" style={{ color: meta.color }}><span aria-hidden="true">{meta.glyph}</span><span className="text-text">{meta.label}</span></p>
                {player.readinessIndex !== null && <p className="text-muted">Readiness index <span className="num text-text">{fmt(player.readinessIndex)}</span></p>}
                {player.availability !== "Available" && <p className="text-muted">{player.availability === "Modified" ? "Limited availability" : "Unavailable"}</p>}
              </div>
            )}
          </motion.div>
        );
      })}
    </div>
    </MotionConfig>
  );
}
