import { statusMeta } from "./Status";

/**
 * A player as a dot of light, with their shirt number: the thread through the whole app. Bright only when there is a
 * reason to talk to them. `data-dot` lets the dot travel between screens (see app/transition.tsx).
 */
export function PlayerDot({ id, number, status, size }: { id: number; number: number | string; status: string | null; size: "sm" | "md" | "lg" }) {
  const { color } = statusMeta(status ?? "Unavailable"); // null: a dot that says nothing about readiness
  const lit = status === "Flag" ? 2 : status === "Caution" ? 1 : 0;
  return (
    <span aria-hidden="true" data-dot={id} className={`display flex shrink-0 items-center justify-center rounded-full leading-none font-extrabold ${{ sm: "size-10 text-2xl", md: "size-14 text-3xl", lg: "size-28 text-6xl" }[size]} ${lit === 2 ? "text-bg" : "text-text"}`}
      style={{
        background: `color-mix(in srgb, ${color} ${lit === 2 ? 92 : lit ? 28 : 10}%, var(--color-surface))`,
        border: `2px solid color-mix(in srgb, ${color} ${lit ? 100 : 50}%, var(--color-surface))`,
        boxShadow: lit ? `0 0 ${{ sm: 18, md: 34, lg: 70 }[size]}px color-mix(in srgb, ${color} ${lit === 2 ? 65 : 35}%, transparent)` : undefined,
      }}>
      {number}
    </span>
  );
}
