import { Link } from "react-router";
import type { BriefItem, SquadOverview } from "../../api/types";
import { Panel } from "../../ui/Panel";

const SECTIONS: { key: string; title: string }[] = [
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

/**
 * What leads the Command Centre: the day's headline, and one plate per flagged player with the reasons in full. The
 * whole plate opens the player.
 */
export function BriefLead({ brief, players }: { brief: SquadOverview["brief"]; players: SquadOverview["players"] }) {
  const flagged = brief.items.filter((i) => i.section === "needs-a-look");
  const [headline, ...rest] = brief.headline.split("; ");
  return (
    <section aria-labelledby="brief" className="grid gap-x-10 gap-y-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.5fr)] lg:items-end">
      <div>
        <p id="brief" className="display text-6xl leading-[0.9] font-extrabold uppercase xl:text-7xl">{headline!.replace(/\.$/, "")}</p>
        {rest.length > 0 && <p className="mt-3 text-lg text-muted">{sentence(rest.join("; "))}</p>}
      </div>
      <ul className="grid gap-3 sm:grid-cols-2">
        {flagged.map((item) => {
          const [name, ...reasons] = item.text.split(": ");
          const player = players.find((p) => p.id === item.athleteId);
          return (
            <li key={item.athleteId}>
              <Link to={`/players/${item.athleteId}`} className="group flex h-full gap-4 rounded-xl bg-flag/10 p-4 transition-colors hover:bg-flag/15">
                <span className="display text-6xl leading-[0.85] font-extrabold text-flag" aria-hidden="true">{player?.shirtNumber}</span>
                <span className="min-w-0">
                  <span className="block text-lg leading-tight font-medium">{name} <span aria-hidden="true" className="inline-block text-muted transition-transform group-hover:translate-x-1">→</span></span>
                  <span className="mt-1 block text-sm leading-snug text-muted">{sentence(reasons.join(": "))}</span>
                </span>
              </Link>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

const sentence = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);

/** Today's Brief (brief §4.1): plain-English summary from deterministic templates, sorted by severity. Flags start conversations. */
export function TodaysBrief({ brief }: { brief: SquadOverview["brief"] }) {
  return (
    <Panel title="Today's brief" className="h-full">
      <div id="brief-list" className="space-y-4">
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
