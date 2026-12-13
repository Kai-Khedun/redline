import { Link } from "react-router";
import type { BriefItem, SquadOverview } from "../../api/types";
import { Panel } from "../../ui/Panel";

const SECTIONS: { key: string; title: string }[] = [
  { key: "needs-a-look", title: "Needs a look" },
  { key: "keep-an-eye-on", title: "Keep an eye on" },
  { key: "availability", title: "Availability" },
];
const GLYPH: Record<string, { glyph: string; color: string }> = {
  flag: { glyph: "◆", color: "var(--color-flag)" },
  caution: { glyph: "▲", color: "var(--color-caution)" },
  load: { glyph: "▴", color: "var(--color-caution)" },
  availability: { glyph: "✕", color: "var(--color-muted)" },
};

function Item({ item }: { item: BriefItem }) {
  const g = GLYPH[item.severity] ?? GLYPH.caution!;
  const [name, ...rest] = item.text.split(": ");
  return (
    <li className="flex gap-2 text-sm leading-snug">
      <span aria-hidden="true" style={{ color: g.color }}>{g.glyph}</span>
      <span>
        <Link to={`/players/${item.athleteId}`} className="text-text underline-offset-2 hover:underline">{name}</Link>
        <span className="text-muted">: {rest.join(": ")}</span>
      </span>
    </li>
  );
}

/** Today's Brief (brief §4.1): plain-English summary from deterministic templates, sorted by severity. Flags start conversations. */
export function TodaysBrief({ brief }: { brief: SquadOverview["brief"] }) {
  return (
    <Panel title="Today's brief" className="h-full">
      <p id="brief" className="mb-4 text-base text-text">{brief.headline}</p>
      <div className="space-y-4">
        {SECTIONS.map((section) => {
          const items = brief.items.filter((i) => i.section === section.key);
          if (items.length === 0) return null;
          return (
            <div key={section.key}>
              <h3 className="mb-2 text-xs uppercase tracking-wider text-muted">{section.title}</h3>
              <ul className="space-y-2">{items.map((i) => <Item key={`${i.athleteId}-${i.section}`} item={i} />)}</ul>
            </div>
          );
        })}
      </div>
      <p className="mt-5 text-xs text-muted">A flag means "talk to the player", never "do not train". Nothing here predicts injury.</p>
    </Panel>
  );
}
