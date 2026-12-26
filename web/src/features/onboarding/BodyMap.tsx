/** Body-map regions (keys match the API) with a front-view position on a 100 × 220 figure. */
export const REGIONS: { key: string; label: string; x: number; y: number }[] = [
  { key: "head-neck", label: "Head / neck", x: 50, y: 18 },
  { key: "shoulder", label: "Shoulder", x: 28, y: 46 },
  { key: "chest", label: "Chest", x: 50, y: 56 },
  { key: "upper-arm", label: "Upper arm", x: 22, y: 66 },
  { key: "upper-back", label: "Upper back", x: 72, y: 50 },
  { key: "abdomen", label: "Abdomen", x: 50, y: 80 },
  { key: "elbow-forearm", label: "Elbow / forearm", x: 18, y: 88 },
  { key: "lower-back", label: "Lower back", x: 72, y: 84 },
  { key: "wrist-hand", label: "Wrist / hand", x: 14, y: 110 },
  { key: "hip-groin", label: "Hip / groin", x: 50, y: 104 },
  { key: "quadriceps", label: "Front of thigh", x: 40, y: 128 },
  { key: "hamstring", label: "Back of thigh (hamstring)", x: 62, y: 130 },
  { key: "knee", label: "Knee", x: 40, y: 152 },
  { key: "shin", label: "Shin", x: 40, y: 172 },
  { key: "calf", label: "Calf", x: 62, y: 172 },
  { key: "ankle", label: "Ankle", x: 42, y: 196 },
  { key: "foot", label: "Foot", x: 60, y: 208 },
];

/** A clickable body map: each region is a real button (keyboard and screen-reader friendly). */
export function BodyMap({ selected, onPick }: { selected: string[]; onPick: (key: string) => void }) {
  return (
    <div className="relative mx-auto aspect-[100/220] w-full max-w-[220px]">
      <svg viewBox="0 0 100 220" className="absolute inset-0 h-full w-full text-white/30" aria-hidden="true">
        <circle cx="50" cy="16" r="11" fill="none" stroke="currentColor" />
        <path d="M30 34 Q50 28 70 34 L76 98 Q66 106 60 104 L62 150 L60 214 L52 214 L50 152 L48 214 L40 214 L38 150 L40 104 Q34 106 24 98 Z" fill="none" stroke="currentColor" />
        <path d="M30 36 L14 112 M70 36 L86 112" stroke="currentColor" fill="none" />
      </svg>
      {REGIONS.map((r) => {
        const on = selected.includes(r.key);
        return (
          <button key={r.key} type="button" onClick={() => onPick(r.key)} aria-pressed={on} aria-label={r.label} title={r.label}
            className={`absolute h-6 w-6 -translate-x-1/2 -translate-y-1/2 rounded-full border text-[10px] ${on ? "border-tracking bg-tracking/40 shadow-[0_0_14px_var(--color-tracking)]" : "border-white/30 bg-white/8 hover:border-tracking"}`}
            style={{ left: `${r.x}%`, top: `${(r.y / 220) * 100}%` }}>
            <span aria-hidden="true">{on ? "●" : "+"}</span>
          </button>
        );
      })}
    </div>
  );
}
