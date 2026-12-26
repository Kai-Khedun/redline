/** Status is never colour-only: every status has a shape and a text label (brief §9). */
export const STATUS = {
  Ready: { glyph: "●", label: "Ready", color: "var(--color-ready)" },
  Caution: { glyph: "▲", label: "Caution", color: "var(--color-caution)" },
  Flag: { glyph: "◆", label: "Flag", color: "var(--color-flag)" },
  InsufficientData: { glyph: "○", label: "No status today", color: "var(--color-nodata)" },
  Unavailable: { glyph: "✕", label: "Unavailable", color: "var(--color-muted)" },
} as const;

export type StatusKey = keyof typeof STATUS;

export function statusMeta(status: string) {
  return STATUS[(status in STATUS ? status : "InsufficientData") as StatusKey];
}

export function StatusBadge({ status, size = "md" }: { status: string; size?: "sm" | "md" }) {
  const meta = statusMeta(status);
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full border border-white/15 bg-white/5 ${size === "sm" ? "px-2 py-0.5 text-xs" : "px-3 py-1 text-sm"}`}
      style={{ color: meta.color }}
    >
      <span aria-hidden="true">{meta.glyph}</span>
      <span className="text-text">{meta.label}</span>
    </span>
  );
}

const LEVEL = {
  Green: { glyph: "●", label: "Not below usual", color: "var(--color-ready)" },
  Amber: { glyph: "▲", label: "Below usual", color: "var(--color-caution)" },
  Red: { glyph: "◆", label: "Well below usual", color: "var(--color-flag)" },
  Context: { glyph: "◇", label: "Check context", color: "var(--color-tracking)" },
  Unavailable: { glyph: "○", label: "Not available", color: "var(--color-nodata)" },
} as const;

/** Domain level. An unavailable domain says why: still building its baseline, or simply not available. */
export function LevelBadge({ level, availability }: { level: string; availability?: string }) {
  const base = LEVEL[(level in LEVEL ? level : "Unavailable") as keyof typeof LEVEL];
  const meta = level === "Unavailable" && availability === "BuildingBaseline" ? { ...base, label: "Building baseline" } : base;
  return (
    <span className="inline-flex items-center gap-1 text-xs" style={{ color: meta.color }}>
      <span aria-hidden="true">{meta.glyph}</span>
      <span className="text-muted">{meta.label}</span>
    </span>
  );
}
