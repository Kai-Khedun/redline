import { DndContext, KeyboardSensor, PointerSensor, useDraggable, useDroppable, useSensor, useSensors, type DragEndEvent } from "@dnd-kit/core";
import type { PlannerSetup } from "../../api/types";
import { formatShortDate } from "../../ui/format";
import { cellTemplate, templateValues, type PlanState } from "./plan";

const DAY = new Intl.DateTimeFormat("en-ZA", { weekday: "short", timeZone: "UTC" });

/** A template chip you can drag onto a day. */
function TemplateChip({ id, title, detail, isMatch, source }: { id: string; title: string; detail: string; isMatch: boolean; source: string }) {
  const { attributes, listeners, setNodeRef, transform, isDragging } = useDraggable({ id: `template:${id}` });
  const style = transform ? { transform: `translate3d(${transform.x}px, ${transform.y}px, 0)` } : undefined;
  return (
    <button ref={setNodeRef} type="button" style={style} {...listeners} {...attributes}
      title={source}
      className={`cursor-grab rounded-md border px-2 py-1.5 text-left text-xs ${isDragging ? "z-10 border-volt bg-raised shadow-lg" : "border-line bg-surface hover:border-muted"} ${isMatch ? "border-l-2 border-l-tracking" : ""}`}>
      <span className="block text-text">{title}</span>
      <span className="num text-muted">{detail}</span>
      <span className="sr-only">. Drag onto a day.</span>
    </button>
  );
}

/** One day for one row: a drop target with a dropdown for keyboard and precise use. */
function DayCell({ setup, plan, athleteId, date, onChange }: {
  setup: PlannerSetup; plan: PlanState; athleteId: number | null; date: string; onChange: (athleteId: number | null, date: string, key: string) => void;
}) {
  const { setNodeRef, isOver } = useDroppable({ id: `cell:${athleteId ?? "squad"}:${date}` });
  const { key, source } = cellTemplate(plan, athleteId, date);
  const inherited = source !== "own";
  const { loadAu } = templateValues(setup, plan, key);
  const row = athleteId === null ? "squad" : (setup.athletes.find((a) => a.athleteId === athleteId)?.name ?? "athlete");
  return (
    <td ref={setNodeRef} className={`border border-line p-1 align-top ${isOver ? "bg-volt/10" : ""} ${inherited ? "opacity-55" : ""}`}>
      <select value={key} onChange={(e) => onChange(athleteId, date, e.target.value)}
        aria-label={`${row}, ${formatShortDate(date)}`}
        className="w-full rounded bg-transparent text-xs text-text focus:bg-raised">
        {setup.templates.map((t) => <option key={t.key} value={t.key}>{t.title}</option>)}
      </select>
      <span className="num block px-1 text-[11px] text-muted">{loadAu} AU{source === "squad" ? " · as squad" : source === "last-match" ? " · last match" : ""}</span>
    </td>
  );
}

/** The week: template palette, the squad row and one row per athlete with changes (brief §4.4). */
export function WeekGrid({ setup, plan, rows, onChange, onEditTemplate }: {
  setup: PlannerSetup;
  plan: PlanState;
  rows: number[];
  onChange: (athleteId: number | null, date: string, key: string) => void;
  onEditTemplate: (key: string, durationMin: number, rpe: number) => void;
}) {
  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 4 } }), useSensor(KeyboardSensor));
  const onDragEnd = (event: DragEndEvent) => {
    const template = String(event.active.id).replace(/^template:/, "");
    const target = event.over ? String(event.over.id) : "";
    const match = /^cell:(squad|\d+):(.+)$/.exec(target);
    if (!match) return;
    onChange(match[1] === "squad" ? null : Number(match[1]), match[2] ?? "", template);
  };

  return (
    <DndContext sensors={sensors} onDragEnd={onDragEnd}>
      <div className="mb-3 flex flex-wrap gap-1.5" role="group" aria-label="Session templates">
        {setup.templates.map((t) => {
          const v = templateValues(setup, plan, t.key);
          return <TemplateChip key={t.key} id={t.key} title={t.title} isMatch={t.isMatch} source={t.source}
            detail={t.key === "off" ? "rest day · 0 AU" : `${v.durationMin}′ × RPE ${v.rpe} = ${v.loadAu} AU · HSR ~${t.hsrSharePct}% of match`} />;
        })}
      </div>
      <details className="mb-3 text-xs text-muted">
        <summary className="cursor-pointer hover:text-text">Edit template duration and RPE</summary>
        <div className="mt-2 grid grid-cols-1 gap-2 sm:grid-cols-2 lg:grid-cols-3">
          {setup.templates.filter((t) => t.key !== "off").map((t) => {
            const v = templateValues(setup, plan, t.key);
            return (
              <fieldset key={t.key} className="flex min-w-0 items-center gap-2 rounded-md border border-line px-2 py-1">
                <legend className="sr-only">{t.title}</legend>
                <span className="min-w-0 flex-1 truncate text-text">{t.title}</span>
                <label className="flex items-center gap-1">min
                  <input type="number" min={1} max={240} value={v.durationMin} onChange={(e) => onEditTemplate(t.key, Number(e.target.value), v.rpe)}
                    className="num w-14 rounded border border-line bg-bg px-1 text-text" />
                </label>
                <label className="flex items-center gap-1">RPE
                  <input type="number" min={1} max={10} value={v.rpe} onChange={(e) => onEditTemplate(t.key, v.durationMin, Number(e.target.value))}
                    className="num w-12 rounded border border-line bg-bg px-1 text-text" />
                </label>
              </fieldset>
            );
          })}
        </div>
      </details>
      <div className="relative overflow-x-auto">
        <table className="w-full min-w-[46rem] table-fixed border-collapse text-sm">
          <thead>
            <tr className="text-xs text-muted">
              <th scope="col" className="w-36 p-1 text-left font-normal">Plan</th>
              {setup.days.map((d) => (
                <th key={d.date} scope="col" className="p-1 text-left font-normal">
                  <span className="text-text">{DAY.format(new Date(`${d.date}T00:00:00Z`))}</span> {formatShortDate(d.date)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            <tr>
              <th scope="row" className="p-1 text-left font-normal text-text">Squad</th>
              {setup.days.map((d) => <DayCell key={d.date} setup={setup} plan={plan} athleteId={null} date={d.date} onChange={onChange} />)}
            </tr>
            {rows.map((id) => (
              <tr key={id}>
                <th scope="row" className="truncate p-1 text-left font-normal text-text">{setup.athletes.find((a) => a.athleteId === id)?.name}</th>
                {setup.days.map((d) => <DayCell key={d.date} setup={setup} plan={plan} athleteId={id} date={d.date} onChange={onChange} />)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </DndContext>
  );
}
