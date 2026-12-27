import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { ApiError, apiDelete, apiGet, apiPost } from "../../api/client";
import type { Tracker, TrackerKey, VestDesk } from "../../api/types";
import { useSession } from "../../state/session";
import { Loading, Panel, QueryError } from "../../ui/Panel";

/** How often the list asks again, so a new tracker's first message shows while you're looking. */
const REFRESH_MS = 3000;

function heard(utc: string | null | undefined) {
  if (!utc) return "Not heard from yet";
  const seconds = Math.max(0, Math.round((Date.now() - new Date(utc).getTime()) / 1000));
  return seconds < 60 ? `Heard ${seconds} s ago` : `Heard at ${new Date(utc).toLocaleTimeString("en-ZA", { hour: "2-digit", minute: "2-digit" })}`;
}

/** The new key, this once, with a message that proves it works. */
function NewKey({ made }: { made: TrackerKey }) {
  const address = `${window.location.origin}${made.path}`;
  const example = `curl.exe -X POST ${address} -H "X-Tracker-Key: ${made.key}" -H "Content-Type: application/json" -d '{\\"fixes\\":[{\\"t\\":1797000000000,\\"lat\\":-29.8285,\\"lon\\":31.0304,\\"acc\\":2}]}'`;
  const [copied, setCopied] = useState(false);
  return (
    <div className="glass-lit rounded-2xl p-5" role="status">
      <p>The key for <span className="font-medium">{made.tracker.name}</span>, worn by {made.tracker.player}. Copy it now: it isn't shown again.</p>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <code className="num min-w-0 flex-1 rounded-xl bg-bg/70 px-4 py-3 text-sm break-all">{made.key}</code>
        <button type="button" onClick={() => void navigator.clipboard.writeText(made.key).then(() => setCopied(true))} className="btn-quiet">{copied ? "Copied" : "Copy"}</button>
      </div>
      <details className="mt-4 text-sm">
        <summary className="cursor-pointer text-tracking">What the tracker sends</summary>
        <p className="mt-2 text-muted">About once a second, everything it measured since the last time, to <span className="num break-all text-text">{address}</span>: the satellites' time in milliseconds, latitude, longitude, and its own estimate of its error in metres. Outside this building the address has to start with https. This sends one position from PowerShell:</p>
        <pre className="num mt-3 overflow-x-auto rounded-xl bg-bg/70 p-4 text-xs whitespace-pre-wrap break-all" tabIndex={0} aria-label="Example message">{example}</pre>
      </details>
    </div>
  );
}

/** Setup → Live trackers: make a key for each tracker, see whether it is heard, take the key away. */
export function Trackers() {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const key = [role, athleteId, "trackers"];
  const trackers = useQuery<Tracker[], ApiError>({ queryKey: key, queryFn: () => apiGet("/api/trackers"), retry: false, refetchInterval: REFRESH_MS });
  const desk = useQuery<VestDesk, ApiError>({ queryKey: [role, athleteId, "vests"], queryFn: () => apiGet("/api/vests"), retry: false });
  const [name, setName] = useState("");
  const [player, setPlayer] = useState("");
  const make = useMutation<TrackerKey, ApiError>({
    mutationFn: () => apiPost("/api/trackers", { name, athleteId: Number(player) }),
    onSuccess: () => { setName(""); setPlayer(""); void client.invalidateQueries({ queryKey: key }); },
  });
  const remove = useMutation<void, ApiError, number>({
    mutationFn: (id) => apiDelete(`/api/trackers/${id}`),
    onSuccess: (_, id) => { if (make.data?.tracker.id === id) make.reset(); void client.invalidateQueries({ queryKey: key }); },
  });
  if (trackers.isPending || desk.isPending) return <Loading label="Loading the trackers" />;
  if (trackers.isError || desk.isError) return <QueryError error={trackers.error ?? desk.error} />;
  const submit = (e: FormEvent) => {
    e.preventDefault();
    make.mutate();
  };
  return (
    <div className="space-y-6">
      <Panel title="Add a tracker">
        <form onSubmit={submit} className="flex flex-wrap items-end gap-4">
          <label className="min-w-48 flex-1 text-sm text-muted">What does its sticker say?
            <input value={name} onChange={(e) => setName(e.target.value)} required maxLength={32} autoComplete="off" placeholder="Tracker 7" className="field mt-1.5 w-full text-base" />
          </label>
          <label className="min-w-48 flex-1 text-sm text-muted">Who wears it?
            <select value={player} onChange={(e) => setPlayer(e.target.value)} required className="field mt-1.5 w-full text-base">
              <option value="">Choose a player</option>
              {desk.data.players.map((p) => <option key={p.id} value={p.id} disabled={!p.agreedToLive}>{p.name}{p.agreedToLive ? "" : " (hasn't agreed to live tracking)"}</option>)}
            </select>
          </label>
          <button type="submit" disabled={make.isPending} className="btn">Make its key</button>
        </form>
        {make.error && <p role="alert" className="mt-3 text-sm text-flag">{make.error.message}</p>}
        {make.data && <div className="mt-5"><NewKey key={make.data.tracker.id} made={make.data} /></div>}
      </Panel>
      {trackers.data.length > 0 && (
        <Panel title="The club's trackers">
          <ul className="divide-y divide-white/8" aria-label="Trackers">
            {trackers.data.map((t) => (
              <li key={t.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3">
                <span className="min-w-0 flex-1">{t.name}<span className="block text-xs text-muted">{t.player ?? "Nobody"}{!t.consented && ": hasn't agreed to live tracking, so nothing is shown"}</span></span>
                <span className={`text-sm ${t.heardUtc ? "text-text" : "text-muted"}`}>{heard(t.heardUtc)}</span>
                <button type="button" disabled={remove.isPending} onClick={() => remove.mutate(t.id)} className="btn-quiet">Take its key away<span className="sr-only"> from {t.name}</span></button>
              </li>
            ))}
          </ul>
          {remove.error && <p role="alert" className="mt-2 text-sm text-flag">{remove.error.message}</p>}
        </Panel>
      )}
      <p className="max-w-3xl text-sm text-muted">Positions show on the live screen while staff have a session open and let the club's trackers in. The rest of the time they are thrown away as they arrive, and nothing is ever stored. Distance and speed here are for watching: until a tracker has been checked on a measured course, its numbers don't go into anyone's load.</p>
    </div>
  );
}
