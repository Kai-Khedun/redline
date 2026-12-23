import type { PlanSuggestion, PlannerRequest, PlannerSetup } from "../../api/types";

/**
 * The plan being edited, in three layers (the later one wins): the squad's template per day, each player's default
 * match-day role from the last match, and changes staff make for one player. Template edits apply everywhere.
 */
export interface PlanState {
  squad: Record<string, string>;
  defaults: Record<number, Record<string, string>>;
  overrides: Record<number, Record<string, string>>;
  edits: Record<string, { durationMin: number; rpe: number }>;
}

export function initialPlan(setup: PlannerSetup): PlanState {
  const defaults: PlanState["defaults"] = {};
  for (const d of setup.defaultOverrides) {
    defaults[d.athleteId] = { ...defaults[d.athleteId], [d.date]: d.templateKey };
  }
  return { squad: Object.fromEntries(setup.days.map((d) => [d.date, d.defaultTemplateKey])), defaults, overrides: {}, edits: {} };
}

/** A template's duration and RPE after any edits in the planner. */
export function templateValues(setup: PlannerSetup, plan: PlanState, key: string) {
  const template = setup.templates.find((t) => t.key === key);
  const edit = plan.edits[key];
  const durationMin = edit?.durationMin ?? template?.durationMin ?? 0;
  const rpe = edit?.rpe ?? template?.rpe ?? 0;
  return { durationMin, rpe, loadAu: durationMin * rpe };
}

export type CellSource = "squad" | "last-match" | "own";

/** What a player (or the squad row, athleteId null) has on a day, and where it comes from. */
export function cellTemplate(plan: PlanState, athleteId: number | null, date: string): { key: string; source: CellSource } {
  if (athleteId === null) return { key: plan.squad[date] ?? "off", source: "own" };
  const own = plan.overrides[athleteId]?.[date];
  if (own) return { key: own, source: "own" };
  const fromLastMatch = plan.defaults[athleteId]?.[date];
  if (fromLastMatch) return { key: fromLastMatch, source: "last-match" };
  return { key: plan.squad[date] ?? "off", source: "squad" };
}

export function setCell(plan: PlanState, athleteId: number | null, date: string, key: string): PlanState {
  if (athleteId === null) return { ...plan, squad: { ...plan.squad, [date]: key } };
  const mine = { ...plan.overrides[athleteId] };
  const inherited = plan.defaults[athleteId]?.[date] ?? plan.squad[date];
  if (key === inherited) delete mine[date]; // same as what they'd have anyway: no change needed
  else mine[date] = key;
  return { ...plan, overrides: { ...plan.overrides, [athleteId]: mine } };
}

/**
 * One session for the whole squad on a day, as the week's bars set it: it replaces what players had from their last
 * match, but not a change staff made for one player. Back at the club's own session, the last-match plans return too.
 */
export function setSquadDay(setup: PlannerSetup, plan: PlanState, date: string, key: string): PlanState {
  const club = initialPlan(setup);
  const defaults: PlanState["defaults"] = {};
  for (const [id, days] of Object.entries(club.defaults)) {
    const others = Object.fromEntries(Object.entries(plan.defaults[Number(id)] ?? {}).filter(([d]) => d !== date));
    const fromLastMatch = days[date];
    defaults[Number(id)] = key === club.squad[date] && fromLastMatch ? { ...others, [date]: fromLastMatch } : others;
  }
  return { ...plan, defaults, squad: { ...plan.squad, [date]: key } };
}

export function applySuggestion(plan: PlanState, athleteId: number, suggestion: PlanSuggestion): PlanState {
  return setCell(plan, athleteId, suggestion.date, suggestion.toTemplateKey);
}

/** Players with changes made by staff (they get their own row in the week). */
export function changedPlayers(plan: PlanState): number[] {
  return Object.entries(plan.overrides).filter(([, days]) => Object.keys(days).length > 0).map(([id]) => Number(id));
}

/** The request body for POST /api/planner/project: defaults and staff changes merged per player and day. */
export function toRequest(setup: PlannerSetup, plan: PlanState): PlannerRequest {
  const session = (date: string, key: string) => {
    const { durationMin, rpe } = templateValues(setup, plan, key);
    return { date, templateKey: key, durationMin, rpe };
  };
  const ids = [...new Set([...Object.keys(plan.defaults), ...Object.keys(plan.overrides)].map(Number))].sort((a, b) => a - b);
  return {
    squadPlan: setup.days.map((d) => session(d.date, plan.squad[d.date] ?? "off")),
    overrides: ids.flatMap((id) => {
      const days = { ...plan.defaults[id], ...plan.overrides[id] };
      return Object.entries(days).sort(([a], [b]) => a.localeCompare(b)).map(([date, key]) => ({ athleteId: id, ...session(date, key) }));
    }),
    // Suggestions are built from the values the planner shows, so "Apply" gives exactly what the text says.
    templates: Object.entries(plan.edits).map(([key, e]) => ({ key, durationMin: e.durationMin, rpe: e.rpe })),
  };
}
