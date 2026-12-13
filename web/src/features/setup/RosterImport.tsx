import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, apiPost } from "../../api/client";
import type { RosterImportReport } from "../../api/types";
import { useSession } from "../../state/session";
import { Panel } from "../../ui/Panel";

/** A small example file, so the import can be tried without one (fictional athletes). */
const SAMPLE = `First name,Surname,DOB,Position,No,Foot,Height,Weight
Sizwe,Khumalo,14/03/2008,LB,31,L,176.5,68
Bheki,Shabalala,2006-02-30,CM,32,R,180,74
Ayabonga,Ndlela,2007-11-02,GK,6,R,188,79
`;

interface Request { csv: string; mapping: Record<string, string> | null; dryRun: boolean }

const STATUS: Record<string, { text: string; className: string }> = {
  Ready: { text: "ready", className: "text-ready" },
  Imported: { text: "imported", className: "text-ready" },
  AlreadyInSquad: { text: "already in squad", className: "text-muted" },
  Error: { text: "fix", className: "text-flag" },
};

/** Roster import (brief §4.5 staff step 2): drop a CSV, check the column mapping and every row, then import. */
export function RosterImport() {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const [csv, setCsv] = useState<string | null>(null);
  const [fileName, setFileName] = useState("");
  const [mapping, setMapping] = useState<Record<string, string> | null>(null);
  const [dragging, setDragging] = useState(false);
  const check = useMutation<RosterImportReport, ApiError, Request>({ mutationFn: (body) => apiPost("/api/roster/import", body, role, athleteId) });
  const commit = useMutation<RosterImportReport, ApiError, Request>({
    mutationFn: (body) => apiPost("/api/roster/import", body, role, athleteId),
    onSuccess: () => void client.invalidateQueries(), // new athletes appear everywhere (meta, tracker, squad)
  });

  const load = (text: string, name: string) => {
    setCsv(text);
    setFileName(name);
    setMapping(null);
    commit.reset();
    check.mutate({ csv: text, mapping: null, dryRun: true });
  };
  const remap = (field: string, header: string) => {
    if (!csv || !check.data) return;
    const next = { ...(mapping ?? Object.fromEntries(Object.entries(check.data.mapping).map(([f, h]) => [f, h ?? ""]))), [field]: header };
    setMapping(next);
    check.mutate({ csv, mapping: next, dryRun: true });
  };
  const onFiles = async (files: FileList | null) => {
    const file = files?.[0];
    if (file) load(await file.text(), file.name);
  };

  const report = commit.data ?? check.data;
  const canImport = !!report && !commit.data && report.fileErrors.length === 0 && report.withErrors === 0 && report.ready > 0;
  return (
    <Panel title="Roster import">
      <label
        onDragOver={(e) => { e.preventDefault(); setDragging(true); }}
        onDragLeave={() => setDragging(false)}
        onDrop={(e) => { e.preventDefault(); setDragging(false); void onFiles(e.dataTransfer.files); }}
        className={`flex cursor-pointer flex-col items-center justify-center rounded-lg border border-dashed px-4 py-8 text-center text-sm ${dragging ? "border-volt bg-volt/5" : "border-line"}`}>
        <span className="text-text">Drop a CSV here, or click to choose one</span>
        <span className="mt-1 text-xs text-muted">One row per athlete: first name, last name, date of birth, position, shirt number, height and body mass (foot optional).</span>
        <input type="file" accept=".csv,text/csv" className="sr-only" onChange={(e) => void onFiles(e.target.files)} />
      </label>
      <button type="button" onClick={() => load(SAMPLE, "sample.csv")} className="mt-2 text-xs text-tracking underline">Try the sample file</button>

      {check.error && <p role="alert" className="mt-3 text-sm text-flag">{check.error.message}</p>}
      {report && (
        <div className="mt-4 space-y-3">
          <p className="text-sm">
            <span className="text-text">{fileName}</span>: <span className="text-ready">{report.ready} ready</span> · <span className={report.withErrors ? "text-flag" : "text-muted"}>{report.withErrors} to fix</span> · <span className="text-muted">{report.alreadyInSquad} already in the squad</span>
          </p>
          {report.fileErrors.map((e) => <p key={e} role="alert" className="text-sm text-flag">{e}</p>)}
          <div>
            <h3 className="text-xs uppercase tracking-wider text-muted">Column mapping</h3>
            <div className="mt-1 grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
              {report.fields.map((f) => (
                <label key={f.key} className="text-xs text-muted first-letter:uppercase">{f.label}{f.required && " *"}
                  <select value={report.mapping[f.key] ?? ""} disabled={!!commit.data} onChange={(e) => remap(f.key, e.target.value)}
                    className={`mt-0.5 w-full rounded border bg-bg px-1.5 py-1 text-sm text-text ${f.required && !report.mapping[f.key] ? "border-flag" : "border-line"}`}>
                    <option value="">(no column)</option>
                    {report.headers.map((h) => <option key={h} value={h}>{h}</option>)}
                  </select>
                </label>
              ))}
            </div>
          </div>
          {report.rows.length > 0 && (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="text-xs text-muted">
                  <tr>
                    <th scope="col" className="py-1 text-left font-normal">Row</th>
                    {report.fields.map((f) => <th key={f.key} scope="col" className="px-1.5 py-1 text-left font-normal first-letter:uppercase">{f.label}</th>)}
                    <th scope="col" className="py-1 text-left font-normal">Status</th>
                  </tr>
                </thead>
                <tbody>
                  {report.rows.map((r) => {
                    const status = STATUS[r.status] ?? { text: r.status, className: "" };
                    return (
                      <tr key={r.row} className="border-t border-line align-top">
                        <td className="num py-1 text-muted">{r.row}</td>
                        {report.fields.map((f) => {
                          const issue = r.issues.find((i) => i.field === f.key);
                          return (
                            <td key={f.key} className={`px-1.5 py-1 ${issue ? "text-flag" : ""}`}>
                              {r.values[f.key] || <span className="text-nodata">–</span>}
                              {issue && <span className="block text-[11px]">{issue.message}</span>}
                            </td>
                          );
                        })}
                        <td className={`py-1 text-xs ${status.className}`}>{status.text}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
          {commit.error && <p role="alert" className="text-sm text-flag">{commit.error.message}</p>}
          {commit.data ? (
            <p className="text-sm text-ready">Imported {commit.data.ready} athletes. Nothing is collected until each one is onboarded: create their invite links in the tracker.</p>
          ) : (
            <button type="button" disabled={!canImport || commit.isPending} onClick={() => csv && commit.mutate({ csv, mapping, dryRun: false })}
              className="rounded-lg bg-volt px-4 py-2 text-sm font-semibold text-bg disabled:opacity-40">
              {canImport ? `Import ${report.ready} athlete${report.ready === 1 ? "" : "s"}` : "Fix the rows marked in red to import"}
            </button>
          )}
        </div>
      )}
    </Panel>
  );
}
