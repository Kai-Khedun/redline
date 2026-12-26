import { useState } from "react";
import type { BriefItem, ConstellationPlayer, SquadOverview } from "../../api/types";
import { useSession } from "../../state/session";
import { useView } from "../../state/view";
import { PlayerDot } from "../../ui/PlayerDot";
import { AREAS } from "../../ui/line/areas";
import { YourLine } from "../../ui/line/YourLine";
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
function Why({ item, className = "mt-1.5 text-sm leading-snug text-muted" }: { item: BriefItem; className?: string }) {
  const science = useView((s) => s.science);
  if (science) return <span className={`${className} block`}>{sentence(item.text.split(": ").slice(1).join(": "))}</span>;
  return <span className={`${className} block space-y-1`}>{item.plain.map((p) => <span key={p} className="block">{p}</span>)}</span>;
}

/** The player whose line is on show: why to talk to them, and the way to their page. */
function Reason({ item, firstName }: { item: BriefItem; firstName: string }) {
  return (
    <div>
      <Why item={item} className="max-w-xl text-lg leading-snug" />
      <PlayerLink id={item.athleteId} className="group mt-5 inline-flex min-h-11 items-center gap-2 rounded-full bg-volt px-5 text-sm font-medium text-bg">
        Open {firstName}'s page <span aria-hidden="true" className="transition-transform group-hover:translate-x-1">→</span>
      </PlayerLink>
    </div>
  );
}

/** Choose whose line to look at. Their dot travels to their page from here. */
function Faces({ items, chosen, onChoose, player }: { items: BriefItem[]; chosen: number; onChoose: (id: number) => void; player: (id: number) => ConstellationPlayer | undefined }) {
  return (
    <div role="group" aria-label="Whose line to show" className="-ml-1.5 flex flex-wrap gap-2">
      {items.map((item) => (
        <button key={item.athleteId} type="button" aria-pressed={item.athleteId === chosen} onClick={() => onChoose(item.athleteId)}
          className={`flex items-center gap-3 rounded-full py-1.5 pr-5 pl-1.5 text-left transition-colors ${item.athleteId === chosen ? "glass" : "border border-transparent opacity-70 hover:opacity-100"}`}>
          <PlayerDot id={item.athleteId} number={player(item.athleteId)?.shirtNumber ?? ""} status="Flag" size="sm" />
          {/* A phone has room for first names only. */}
          <span className="font-medium sm:hidden">{player(item.athleteId)?.firstName ?? item.name}</span>
          <span className="font-medium max-sm:hidden">{item.name}</span>
        </button>
      ))}
    </div>
  );
}

/**
 * The first answer: who to talk to today, and why, as one picture. The ribbon is that player's own usual range; choosing
 * another player lets the line flow over to theirs. A Coach sees the reason in words when the numbers are health data.
 */
export function WhoToTalkTo({ brief, players, children }: { brief: SquadOverview["brief"]; players: ConstellationPlayer[]; children: React.ReactNode }) {
  const flagged = brief.items.filter((i) => i.section === "needs-a-look");
  const player = (id: number) => players.find((p) => p.id === id);
  const firstName = (item: BriefItem) => player(item.athleteId)?.firstName ?? item.name;
  const [choice, setChoice] = useState<number | null>(null);
  const role = useSession((s) => s.role);
  const shown = flagged.find((i) => i.athleteId === choice) ?? flagged[0];
  const line = shown?.line ?? null;
  const area = line && AREAS[line.key];
  return (
    <section aria-labelledby="today" className="glass stage relative overflow-hidden rounded-3xl px-6 pt-8 pb-5 md:px-10 md:pt-10">
      <h1 id="today" className="rise display text-6xl leading-[0.92] font-extrabold uppercase lg:text-7xl xl:text-8xl">{headline(flagged.map(firstName))}</h1>
      <div className="relative z-10 mt-5 flex flex-wrap-reverse items-end justify-between gap-x-10 gap-y-6">
        {shown && <Reason key={shown.athleteId} item={shown} firstName={firstName(shown)} />}
        <div className="rise space-y-5 self-start" style={{ ["--i" as string]: 2 }}>
          {flagged.length > 1 && <Faces items={flagged} chosen={shown!.athleteId} onChoose={setChoice} player={player} />}
          {children}
        </div>
      </div>
      {shown && line && area && (
        <figure className="mt-2">
          <YourLine line={line} className="h-60 md:h-72" />
          <figcaption className="mt-2 text-sm text-muted">
            <span className="text-text">{shown.name}, {area.plain.toLowerCase()}.</span> {area.about("their")}
          </figcaption>
        </figure>
      )}
      {shown && !line && (
        <p className="mt-8 border-t border-white/10 pt-4 text-sm text-muted">
          {role === "Coach" ? `The numbers behind this are health data, so only ${firstName(shown)} and the performance and medical staff see the line.` : "Not enough measurements yet to draw a line."}
        </p>
      )}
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
