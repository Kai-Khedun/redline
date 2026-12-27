import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, apiDelete, apiGet, apiPost, apiUpload, authHeaders } from "../../api/client";
import type { VestDesk, VestPlayer, VestRow, VestSave, VestSaved, VestTotals } from "../../api/types";
import { useSession } from "../../state/session";
import { fmt, formatDate, list } from "../../ui/format";
import { Loading, Panel, QueryError } from "../../ui/Panel";
import { PlayerDot } from "../../ui/PlayerDot";
import { chosenRows, dayOf, looksWrong, minutesOf, problemOf, signalNotes, type Choice } from "./vests";

const NEW_SESSION = "new";

/** One recording: who wore the vest and what it measured. */
function Recording({ row, choice, problem, players, match, day, minutesKnown, onChange }: {
  row: VestRow; choice: Choice; problem: string | null; players: VestPlayer[]; match: boolean; day: string; minutesKnown: boolean; onChange: (choice: Choice) => void;
}) {
  const player = players.find((p) => p.id === choice.athleteId);
  const t = row.totals;
  const usable = row.id !== "";
  const out = !usable || !choice.use || !!problem;
  const recordedOn = dayOf(row.startedUtc);
  const notes = t ? [...signalNotes(t), ...looksWrong(t, player)] : [];
  return (
    <li className={`glass flex flex-col rounded-2xl p-5 transition-opacity ${out ? "opacity-75" : ""}`}>
      <div className="flex items-start gap-3">
        {player ? <PlayerDot id={-player.id} number={player.shirtNumber} status={null} size="sm" /> : <span aria-hidden="true" className="flex size-10 shrink-0 items-center justify-center rounded-full border-2 border-dashed border-white/30 text-lg">?</span>}
        <div className="min-w-0 flex-1">
          <label className="sr-only" htmlFor={`who-${row.key}`}>Who wore {row.vest ? `vest ${row.vest}` : `the vest in ${row.fileName}`}?</label>
          <select id={`who-${row.key}`} value={choice.athleteId ?? ""} disabled={!usable} onChange={(e) => onChange({ ...choice, athleteId: e.target.value ? Number(e.target.value) : null })} className="field w-full py-1.5 text-base">
            <option value="">Who wore this vest?</option>
            {players.map((p) => <option key={p.id} value={p.id} disabled={!p.consented}>{p.name}{p.consented ? "" : " (no GPS consent)"}</option>)}
          </select>
          <p className="mt-1.5 truncate text-xs text-muted">{[row.vest && `Vest ${row.vest}`, row.nameInFile && `“${row.nameInFile}” in the file`, !row.vest && !row.nameInFile && row.fileName, recordedOn && `Recorded ${formatDate(recordedOn)}`].filter(Boolean).join(" · ")}</p>
        </div>
      </div>
      {t ? (
        <>
          <p className="display mt-5 text-5xl leading-none font-semibold tabular-nums">{fmt(t.distanceM / 1000, 2)}<span className="ml-1.5 text-lg text-muted">km in {t.minutes} min</span></p>
          <dl className="mt-4 grid grid-cols-3 gap-3 text-sm">
            <div><dt className="text-xs text-muted">Fast running</dt><dd className="num mt-0.5 text-base">{fmt(t.hsrM)} m</dd></div>
            <div><dt className="text-xs text-muted">Sprinting</dt><dd className="num mt-0.5 text-base">{fmt(t.sprintM)} m <span className="text-xs text-muted">in {t.sprints}</span></dd></div>
            <div><dt className="text-xs text-muted">Top speed</dt><dd className="num mt-0.5 text-base">{t.topSpeedKmh.toFixed(1)} <span className="text-xs text-muted">km/h</span></dd></div>
          </dl>
          {player?.testedTopKmh && <p className="mt-2 text-xs text-muted">{player.name.split(" ")[0]}'s tested top speed is {player.testedTopKmh.toFixed(1)} km/h.</p>}
          {notes.map((n) => <p key={n} className="mt-2 text-xs text-caution">{n}</p>)}
        </>
      ) : <p className={`mt-4 text-sm ${usable ? "text-muted" : "text-caution"}`}>{row.problem ?? "What it measured shows once you say who wore it."}</p>}
      {recordedOn && recordedOn !== day && <p className="mt-2 text-xs text-caution">Not recorded on the day of the session you chose.</p>}
      {usable && (
        <div className="mt-auto pt-4">
          {t && !minutesKnown && (
            <label className="mb-3 flex items-center gap-3 text-sm">{match ? "Minutes played" : "Minutes trained"}
              <input type="number" inputMode="numeric" min={1} max={240} value={minutesOf(row, choice, match)} onChange={(e) => onChange({ ...choice, minutes: e.target.value })} className="field num w-24 py-1.5 text-base" />
            </label>
          )}
          {problem && choice.use && <p className="mb-2 text-xs text-caution">{problem}</p>}
          <label className="flex min-h-8 items-center gap-2.5 text-sm"><input type="checkbox" checked={choice.use} onChange={(e) => onChange({ ...choice, use: e.target.checked })} className="size-4.5 accent-tracking" />Import this one</label>
        </div>
      )}
    </li>
  );
}

/** Imports that can still be undone. */
function Earlier({ desk, onUndone }: { desk: VestDesk; onUndone: () => void }) {
  const [asking, setAsking] = useState<number | null>(null);
  const undo = useMutation<void, ApiError, number>({ mutationFn: (id) => apiDelete(`/api/vests/imports/${id}`), onSuccess: () => { setAsking(null); onUndone(); } });
  if (desk.imports.length === 0) return null;
  return (
    <Panel title="Earlier imports">
      <ul className="divide-y divide-white/8">
        {desk.imports.map((i) => (
          <li key={i.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3">
            <span className="min-w-0 flex-1">{formatDate(i.sessionDate)} · {i.sessionTitle}<span className="block text-xs text-muted">{i.players} player{i.players === 1 ? "" : "s"}, by {i.importedBy}</span></span>
            {asking === i.id ? (
              <span className="flex flex-wrap items-center gap-2 text-sm">Take these numbers out again?
                <button type="button" disabled={undo.isPending} onClick={() => undo.mutate(i.id)} className="btn-quiet border-flag/60 text-flag">Yes, undo it</button>
                <button type="button" onClick={() => setAsking(null)} className="btn-quiet">Keep them</button>
              </span>
            ) : <button type="button" onClick={() => setAsking(i.id)} className="btn-quiet">Undo<span className="sr-only"> the import of {formatDate(i.sessionDate)}</span></button>}
          </li>
        ))}
      </ul>
      {undo.error && <p role="alert" className="mt-2 text-sm text-flag">{undo.error.message}</p>}
    </Panel>
  );
}

/** Setup → Vest files: read what the vests recorded, check who wore which, and add it to a session. */
export function VestImport() {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const desk = useQuery<VestDesk, ApiError>({ queryKey: [role, athleteId, "vests"], queryFn: () => apiGet("/api/vests"), retry: false });
  const [rows, setRows] = useState<VestRow[]>([]);
  const [choices, setChoices] = useState<Record<string, Choice>>({});
  const [refused, setRefused] = useState<string[]>([]);
  const [reading, setReading] = useState<{ done: number; of: number } | null>(null);
  const [dragging, setDragging] = useState(false);
  const [sessionKey, setSessionKey] = useState(NEW_SESSION);
  const [newSession, setNewSession] = useState<{ date: string; type: string } | null>(null);
  const [remember, setRemember] = useState(true);
  const save = useMutation<VestSaved, ApiError, VestSave>({
    mutationFn: (body) => apiPost("/api/vests/imports", body),
    onSuccess: () => { setRows([]); setChoices({}); void client.invalidateQueries(); }, // the new numbers show up everywhere
  });

  if (desk.isPending) return <Loading label="Loading the sessions" />;
  if (desk.isError) return <QueryError error={desk.error} />;
  const { players, sessions, today } = desk.data;

  /** One file at a time: a whole squad's is large, and one that can't be read shouldn't stop the others. */
  const read = async (files: File[]) => {
    save.reset();
    setRefused([]);
    for (const [i, file] of files.entries()) {
      setReading({ done: i, of: files.length });
      try {
        const found = (await apiUpload<Omit<VestRow, "key">[]>("/api/vests/files", file)).map((r) => ({ ...r, key: crypto.randomUUID() }));
        setRows((all) => [...all, ...found]);
        // A recording that looks wrong starts unticked: importing it should be a decision.
        setChoices((all) => ({ ...all, ...Object.fromEntries(found.map((r) => [r.key, {
          athleteId: r.athleteId ?? null, use: r.id !== "" && r.totals?.quality !== "Poor" && !(r.totals && looksWrong(r.totals, players.find((p) => p.id === r.athleteId)).length > 0),
        }])) }));
      } catch (e) {
        setRefused((all) => [...all, `${file.name}: ${e instanceof ApiError ? e.message : "that didn't arrive. Try again."}`]);
      }
    }
    setReading(null);
  };
  const readExample = async () => {
    const response = await fetch("/api/vests/example", { headers: authHeaders() });
    if (response.ok) await read([new File([await response.blob()], "simulated-squad.csv")]);
  };

  /** Whose recording it is decides whether anybody may see it: the server checks their consent before it sends the numbers. */
  const choose = async (row: VestRow, choice: Choice) => {
    setChoices((all) => ({ ...all, [row.key]: choice }));
    if (row.totals || !choice.athleteId) return;
    try {
      const totals = await apiGet<VestTotals>(`/api/vests/files/${row.id}?athleteId=${choice.athleteId}`);
      setRows((all) => all.map((r) => (r.key === row.key ? { ...r, totals } : r)));
    } catch (e) {
      setRows((all) => all.map((r) => (r.key === row.key ? { ...r, id: "", problem: e instanceof ApiError ? e.message : "That didn't arrive. Choose the file again." } : r)));
    }
  };

  const simulated = rows.some((r) => r.simulated);
  const session = simulated ? undefined : sessions.find((s) => String(s.id) === sessionKey);
  const wanted = newSession ?? { date: today, type: "Training" };
  const match = (session?.type ?? wanted.type) === "Match";
  const problems = Object.fromEntries(rows.map((r) => [r.key, problemOf(r, choices, rows, match, session)]));
  const ready = chosenRows(rows, choices).filter((r) => !problems[r.key]);
  const unclear = rows.filter((r) => r.id && choices[r.key]?.use && problems[r.key]);
  const submit = () => save.mutate({
    sessionId: session?.id ?? null, newSession: session ? null : wanted, rememberVests: remember,
    rows: ready.map((r) => ({ id: r.id, athleteId: choices[r.key]!.athleteId!, minutes: Number(minutesOf(r, choices[r.key]!, match)) || null })),
  });

  return (
    <div className="space-y-6">
      {save.data && (
        <p role="status" className="glass-lit rounded-2xl px-5 py-4">
          {save.data.players} player{save.data.players === 1 ? "" : "s"} added to {save.data.sessionTitle}, {formatDate(save.data.sessionDate)}. Their distance and speed are in now. How hard it felt is missing until they rate it: until then their load is estimated from team-mates' ratings, if there are any.
        </p>
      )}
      <Panel title="What the vests recorded">
        <label
          onDragOver={(e) => { e.preventDefault(); setDragging(true); }}
          onDragLeave={() => setDragging(false)}
          onDrop={(e) => { e.preventDefault(); setDragging(false); if (!reading) void read([...e.dataTransfer.files]); }}
          className={`flex cursor-pointer flex-col items-center justify-center rounded-2xl border border-dashed px-4 py-12 text-center transition-colors focus-within:border-tracking ${dragging ? "border-tracking bg-tracking/10" : "border-white/20 hover:border-white/40"}`}>
          <span className="text-lg">{reading ? `Reading file ${reading.done + 1} of ${reading.of}…` : "Drop the files here, or click to choose them"}</span>
          <span className="mt-1.5 max-w-xl text-sm text-muted">The 10 Hz export (CSV) of your vest system: one file per player, or the whole squad in one. Not the summary report. Positions are turned into totals and then forgotten.</span>
          <input type="file" accept=".csv,text/csv" multiple disabled={!!reading} className="sr-only" onChange={(e) => { void read([...(e.target.files ?? [])]); e.target.value = ""; }} />
        </label>
        <button type="button" disabled={!!reading} onClick={() => void readExample()} className="btn-quiet mt-4">Try it with a simulated squad</button>
        {refused.map((r) => <p key={r} role="alert" className="mt-3 text-sm text-flag">{r}</p>)}
      </Panel>

      {rows.length > 0 && (
        <>
          <section aria-label="Session" className="glass flex flex-wrap items-end gap-4 rounded-3xl p-6">
            <label className="min-w-64 flex-1 text-sm text-muted">Which session was it?
              <select value={session ? sessionKey : NEW_SESSION} onChange={(e) => setSessionKey(e.target.value)} className="field mt-1.5 w-full text-base">
                <option value={NEW_SESSION}>A session that isn't in Redline yet</option>
                {sessions.map((s) => <option key={s.id} value={s.id} disabled={simulated}>{formatDate(s.date)} · {s.title}</option>)}
              </select>
            </label>
            {!session && (
              <>
                <label className="text-sm text-muted">Day<input type="date" max={today} value={wanted.date} onChange={(e) => setNewSession({ ...wanted, date: e.target.value })} className="field mt-1.5 block text-base" /></label>
                <label className="text-sm text-muted">What was it?
                  <select value={wanted.type} onChange={(e) => setNewSession({ ...wanted, type: e.target.value })} className="field mt-1.5 block text-base">
                    <option>Training</option><option>Match</option><option>Recovery</option>
                  </select>
                </label>
              </>
            )}
          </section>
          {simulated && <p className="text-sm text-caution">These recordings are simulated, so they go into a session of their own, labelled that way.</p>}
          {match && <p className="text-sm text-muted">The totals cover everything a vest recorded, warm-up included. For numbers per match, export only the match from your vest system.</p>}
          <ul aria-label="Recordings" className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
            {rows.map((r) => <Recording key={r.key} row={r} choice={choices[r.key]!} problem={problems[r.key] ?? null} players={players} match={match} day={session?.date ?? wanted.date}
              minutesKnown={session?.hasMinutes.includes(choices[r.key]!.athleteId ?? 0) ?? false} onChange={(c) => void choose(r, c)} />)}
          </ul>
          <div className="glass flex flex-wrap items-center gap-x-6 gap-y-4 rounded-3xl p-6">
            <label className="flex min-w-60 flex-1 items-center gap-3 text-sm"><input type="checkbox" checked={remember} onChange={(e) => setRemember(e.target.checked)} className="size-5 accent-tracking" />Remember who wears which vest</label>
            {unclear.length > 0 && <p className="text-sm text-caution">{unclear.length} {unclear.length === 1 ? "recording needs" : "recordings need"} a look, and won't be imported.</p>}
            <button type="button" onClick={() => { setRows([]); setChoices({}); }} className="btn-quiet">Start over</button>
            <button type="button" disabled={ready.length === 0 || save.isPending || !!reading} onClick={submit} className="btn">{save.isPending ? "Saving…" : `Import ${ready.length} player${ready.length === 1 ? "" : "s"}`}</button>
            {save.error && <p role="alert" className="w-full text-sm text-flag">{save.error.message}</p>}
          </div>
          <p className="text-xs text-muted">Worked out from the positions with your club's speed zones. Distance should be close to your vest system's own. Sprints, top speed and accelerations can differ more, because Redline doesn't use the vest's own speed reading.
            {rows.some((r) => !r.id) && ` Left out: ${list(rows.filter((r) => !r.id).map((r) => r.nameInFile || r.vest || r.fileName))}.`}</p>
        </>
      )}
      <Earlier desk={desk.data} onUndone={() => { save.reset(); void client.invalidateQueries(); }} />
    </div>
  );
}
