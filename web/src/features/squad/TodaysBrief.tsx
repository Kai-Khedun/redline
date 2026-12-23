import type { BriefItem, ConstellationPlayer, SquadOverview } from "../../api/types";
import { useView } from "../../state/view";
import { PlayerDot } from "../../ui/PlayerDot";
import { PlayerLink } from "../player/PlayerLink";

/** With more names than this the headline gives a number instead. */
const NAMES_IN_HEADLINE = 3;

const GLYPH: Record<string, { glyph: string; color: string }> = {
  flag: { glyph: "◆", color: "var(--color-flag)" },
  caution: { glyph: "▲", color: "var(--color-caution)" },
  load: { glyph: "▴", color: "var(--color-caution)" },
  availability: { glyph: "✕", color: "var(--color-muted)" },
};

const sentence = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
const list = (names: string[]) => (names.length < 2 ? names.join("") : `${names.slice(0, -1).join(", ")} and ${names[names.length - 1]}`);

/** The day in one line: who to talk to. */
export function headline(names: string[]): string {
  if (names.length === 0) return "Nobody stands out today";
  return names.length <= NAMES_IN_HEADLINE ? `Talk to ${list(names)}` : `Talk to ${names.length} players today`;
}

/** What to say about a player: everyday sentences, or the finding with its numbers. */
function Why({ item }: { item: BriefItem }) {
  const science = useView((s) => s.science);
  if (science) return <span className="mt-1.5 block text-sm leading-snug text-muted">{sentence(item.text.split(": ").slice(1).join(": "))}</span>;
  return <span className="mt-1.5 block space-y-1 text-sm leading-snug text-muted">{item.plain.map((p) => <span key={p} className="block">{p}</span>)}</span>;
}

/** The first answer: who to talk to today. Each plate opens the player, and their dot travels there. */
export function WhoToTalkTo({ brief, players, children }: { brief: SquadOverview["brief"]; players: ConstellationPlayer[]; children: React.ReactNode }) {
  const flagged = brief.items.filter((i) => i.section === "needs-a-look");
  const player = (id: number) => players.find((p) => p.id === id);
  return (
    <section aria-labelledby="today" className="grid gap-x-12 gap-y-8 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.25fr)] lg:items-center">
      <div>
        <h1 id="today" className="rise display text-6xl leading-[0.88] font-extrabold uppercase md:text-8xl">{headline(flagged.map((i) => player(i.athleteId)?.firstName ?? i.name))}</h1>
        <div className="rise mt-6" style={{ ["--i" as string]: 2 }}>{children}</div>
      </div>
      <ul className="grid gap-3 sm:grid-cols-2">
        {flagged.map((item, i) => (
          <li key={item.athleteId} className="rise" style={{ ["--i" as string]: i + 2 }}>
            <PlayerLink id={item.athleteId} className="group flex h-full flex-col gap-4 rounded-2xl bg-surface p-5 transition-colors hover:bg-raised">
              <PlayerDot id={item.athleteId} number={player(item.athleteId)?.shirtNumber ?? ""} status="Flag" size="md" />
              <span className="min-w-0">
                <span className="block text-xl leading-tight font-medium">{item.name} <span aria-hidden="true" className="inline-block text-muted transition-transform group-hover:translate-x-1">→</span></span>
                <Why item={item} />
              </span>
            </PlayerLink>
          </li>
        ))}
      </ul>
    </section>
  );
}

function Rows({ title, items }: { title: string; items: BriefItem[] }) {
  if (items.length === 0) return null;
  return (
    <div>
      <h3 className="text-base font-medium">{title}</h3>
      <ul className="mt-2 divide-y divide-line">
        {items.map((item) => {
          const g = GLYPH[item.severity] ?? GLYPH.caution!;
          return (
            <li key={`${item.athleteId}-${item.section}`}>
              <PlayerLink id={item.athleteId} className="group flex gap-3 py-2.5">
                <span aria-hidden="true" className="mt-0.5 text-xs" style={{ color: g.color }}>{g.glyph}</span>
                <span className="min-w-0"><span className="block text-sm font-medium group-hover:underline">{item.name}</span><Why item={item} /></span>
              </PlayerLink>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

/** Everyone else worth a glance (brief §4.1): plain sentences from fixed templates, worst first. Flags start conversations. */
export function AlsoToday({ brief }: { brief: SquadOverview["brief"] }) {
  return (
    <div className="space-y-6">
      <Rows title="Keep an eye on" items={brief.items.filter((i) => i.section === "keep-an-eye-on")} />
      <Rows title="Not at full availability" items={brief.items.filter((i) => i.section === "availability")} />
      <p className="text-xs text-muted">A flag means "talk to the player", never "do not train". Nothing here predicts injury.</p>
    </div>
  );
}
