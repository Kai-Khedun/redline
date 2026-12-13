import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, apiGet, apiPut } from "../../api/client";
import type { Threshold, Thresholds as ThresholdsView } from "../../api/types";
import { useSession } from "../../state/session";
import { Loading, Panel, QueryError } from "../../ui/Panel";

/**
 * The squad's thresholds (brief §4.5 staff step 3). The Head of Performance edits; everyone else reads. The API checks
 * the whole set with the engine's own rules before saving, and every metric is recomputed straight away.
 */
export function Thresholds() {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const key = [role, athleteId, "/api/thresholds"];
  const view = useQuery<ThresholdsView, ApiError>({ queryKey: key, queryFn: () => apiGet("/api/thresholds", role, athleteId), retry: false });
  const [edits, setEdits] = useState<Record<string, string>>({});
  const save = useMutation<ThresholdsView, ApiError, Record<string, number>>({
    mutationFn: (values) => apiPut("/api/thresholds", { values }, role, athleteId),
    onSuccess: (fresh) => {
      setEdits({});
      void client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== "meta" });
      client.setQueryData(key, fresh);
    },
  });
  if (view.isPending) return <Loading label="Loading thresholds" />;
  if (view.isError) return <QueryError error={view.error} />;
  const { groups, canEdit } = view.data;
  const changed = Object.entries(edits).filter(([k, v]) => v !== "" && Number(v) !== groups.flatMap((g) => g.items).find((t) => t.key === k)?.value);
  const shown = (t: Threshold) => edits[t.key] ?? String(t.value);

  return (
    <div className="space-y-4">
      <p className="text-sm text-muted">
        Every metric reads these values; the defaults and their sources are in the research notes. {canEdit ? "Changes are checked as a set before they're saved, and every view is recomputed at once." : "Only the Head of Performance can change them."}
      </p>
      {save.error && <p role="alert" className="rounded-lg border border-flag/40 bg-flag/10 px-3 py-2 text-sm">{save.error.message}</p>}
      {canEdit && (
        <div className="sticky top-16 z-10 flex items-center gap-3 rounded-lg border border-line bg-bg/95 px-3 py-2 text-sm backdrop-blur">
          <span className="text-muted">{changed.length === 0 ? "No changes" : `${changed.length} change${changed.length === 1 ? "" : "s"}`}</span>
          <button type="button" disabled={changed.length === 0 || save.isPending} onClick={() => save.mutate(Object.fromEntries(changed.map(([k, v]) => [k, Number(v)])))}
            className="rounded-md bg-volt px-3 py-1.5 font-semibold text-bg disabled:opacity-40">Save changes</button>
          {changed.length > 0 && <button type="button" onClick={() => setEdits({})} className="text-xs text-muted underline">Discard</button>}
        </div>
      )}
      <div className="grid gap-4 lg:grid-cols-2">
        {groups.map((g) => (
          <Panel key={g.key} title={g.title}>
            <ul className="divide-y divide-line">
              {g.items.map((t) => {
                const isDefault = Number(shown(t)) === t.default;
                return (
                  <li key={t.key} className="flex items-center justify-between gap-3 py-2 text-sm">
                    <div className="min-w-0">
                      <p className="text-text">{t.description}</p>
                      <p className="num text-[11px] text-muted">
                        {t.key} · default {t.default}
                        {!t.applied && <span className="ml-1 rounded bg-raised px-1 text-caution">not applied in this demo</span>}
                        {t.scope && <span className="ml-1 text-tracking">{t.scope}</span>}
                      </p>
                    </div>
                    {canEdit ? (
                      <div className="flex shrink-0 items-center gap-1">
                        <input type="number" step={t.isWhole ? 1 : "any"} value={shown(t)} aria-label={t.description}
                          onChange={(e) => setEdits((x) => ({ ...x, [t.key]: e.target.value }))}
                          className={`num w-24 rounded border bg-bg px-2 py-1 text-right ${edits[t.key] !== undefined && Number(edits[t.key]) !== t.value ? "border-volt" : "border-line"}`} />
                        {!isDefault && (
                          <button type="button" title="Back to the default" onClick={() => setEdits((x) => ({ ...x, [t.key]: String(t.default) }))}
                            className="text-xs text-muted underline">default</button>
                        )}
                      </div>
                    ) : <span className="num shrink-0">{t.value}</span>}
                  </li>
                );
              })}
            </ul>
          </Panel>
        ))}
      </div>
    </div>
  );
}
