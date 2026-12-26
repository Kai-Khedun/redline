import type { UsualLine } from "../../api/types";
import { YourLine } from "./YourLine";

/** One area as "your line", or, until there is a usual range to compare with, how far along it is. */
export function LinePicture({ line, mine, className }: { line: UsualLine; mine: boolean; className: string }) {
  const drawable = line.points.filter((p) => p.value !== null && p.low !== null).length > 1;
  return drawable
    ? <YourLine line={line} className={className} />
    : <div className={`grid place-items-center ${className}`}><NoLineYet line={line} mine={mine} /></div>;
}

/** A usual range takes some history. Until then: how far along it is, or that this role can't see it. */
function NoLineYet({ line, mine }: { line: UsualLine; mine: boolean }) {
  if (!line.numbers) return <p className="max-w-sm text-center text-muted">{line.text}. A line here would show health data, so only the player and the performance and medical staff can see one.</p>;
  if (line.availability !== "BuildingBaseline") return <p className="text-muted">{line.text}.</p>;
  const unit = { mornings: "mornings", heart: "morning readings", jump: "earlier tests", training: "days" }[line.key];
  return (
    <div className="w-72 max-w-full text-center">
      <p className="display text-3xl font-semibold">Building {mine ? "your" : "their"} line</p>
      <div className="mt-4 h-2 overflow-hidden rounded-full bg-white/10"><div className="grow-x h-full rounded-full bg-tracking" style={{ width: `${Math.min(100, (line.have / Math.max(1, line.need)) * 100)}%` }} /></div>
      <p className="mt-3 text-sm text-muted"><span className="num text-text">{line.have}</span> of <span className="num text-text">{line.need}</span> {unit}. After that there's enough to compare with.</p>
    </div>
  );
}
