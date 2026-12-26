import { PlayerDot } from "./PlayerDot";

export interface Face {
  id: number; name: string; firstName: string; number: number | string;
  /** Today's readiness status, or null where the choice isn't about readiness. */
  status: string | null;
  /** A word under the name, such as "more than usual". */
  note?: string;
}

/** Choose whose line to look at. A player's dot travels to their page from here. */
export function Faces({ people, chosen, onChoose }: { people: Face[]; chosen: number | null; onChoose: (id: number) => void }) {
  return (
    <div role="group" aria-label="Whose line to show" className="-ml-1.5 flex flex-wrap gap-2">
      {people.map((p) => (
        <button key={p.id} type="button" aria-pressed={p.id === chosen} onClick={() => onChoose(p.id)}
          className={`flex items-center gap-3 rounded-full py-1.5 pr-5 pl-1.5 text-left transition-colors ${p.id === chosen ? "glass" : "border border-transparent opacity-70 hover:opacity-100"}`}>
          <PlayerDot id={p.id} number={p.number} status={p.status} size="sm" />
          <span>
            {/* A phone has room for first names only. */}
            <span className="block font-medium sm:hidden">{p.firstName}</span>
            <span className="block font-medium max-sm:hidden">{p.name}</span>
            {p.note && <span className="block text-xs text-caution">▲ {p.note}</span>}
          </span>
        </button>
      ))}
    </div>
  );
}
