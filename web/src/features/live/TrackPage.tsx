import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useParams } from "react-router";
import { ApiError, apiGet } from "../../api/client";
import type { LiveInvite } from "../../api/types";
import { RUNNER_COLOURS } from "../stadium/track";
import { usePhone } from "./usePhone";

/** /track/:code: a phone joins a live session. Nothing is shared until Start is pressed. */
export default function TrackPage() {
  const { code = "" } = useParams();
  const invite = useQuery<LiveInvite, ApiError>({ queryKey: ["live", code], queryFn: () => apiGet(`/api/live/${encodeURIComponent(code)}`), retry: false });
  const phone = usePhone(code);
  const [name, setName] = useState("");
  /** Stop was pressed without a connection, so the server hasn't heard about it. */
  const [stoppedOffline, setStoppedOffline] = useState(false);
  const [age, setAge] = useState<"adult" | "minor" | null>(null);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    void phone.start(name, age === "minor" ? "Guardian" : "Adult");
  };

  return (
    <main className="mx-auto flex min-h-dvh max-w-md flex-col px-5 pt-6 pb-8">
      <div aria-hidden="true" className="night" />
      <p className="display text-3xl font-extrabold tracking-wider text-volt uppercase">Redline</p>
      {invite.isError && <div className="my-auto"><h1 className="display text-5xl font-extrabold uppercase">Session not found</h1><p className="mt-3 text-muted">{invite.error.message}</p></div>}

      {invite.data && (phone.phase === "ready" || phone.phase === "starting") && (
        <form onSubmit={submit} className="glass stage my-auto rounded-3xl p-6">
          <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase">You're the dot</h1>
          <p className="mt-4 text-lg">Press start, walk or run around outside, and watch yourself move on the big screen.</p>
          <ul className="mt-6 space-y-2.5 text-sm text-muted">
            <li>Anyone with this session's code may be able to watch. They see the name you type, how you move, how far and how fast, not where you are in the world.</li>
            <li>Your phone sends its position to this Redline server about once a second. Nothing is kept once the session ends.</li>
            <li>If the connection drops, your phone keeps your last two minutes and sends them when it's back. Your dot waits just as long, then it's deleted.</li>
            <li>Stop any time. Closing this page stops it too.</li>
          </ul>
          <label htmlFor="runner-name" className="mt-8 block text-sm text-muted">Name on the screen</label>
          <input id="runner-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={20} autoComplete="off" placeholder="First name or nickname" className="field mt-1.5 min-h-13 w-full text-lg" />
          <fieldset className="mt-6">
            <legend className="text-sm text-muted">How old are you?</legend>
            <div className="mt-2 grid grid-cols-2 gap-2">
              {([["adult", "18 or older"], ["minor", "Under 18"]] as const).map(([key, label]) => (
                <label key={key} className={`flex min-h-12 items-center gap-3 rounded-2xl px-4 ${age === key ? "glass-lit" : "glass"}`}>
                  <input type="radio" name="age" required checked={age === key} onChange={() => setAge(key)} className="size-4 accent-tracking" />{label}
                </label>
              ))}
            </div>
          </fieldset>
          {/* Keyed by age, so a yes given for one never counts for the other. */}
          {age === "minor" && (
            <div className="mt-4 rounded-2xl border border-tracking/40 bg-tracking/5 p-4 text-sm">
              <p>Your parent or guardian has to say yes first. Show them this page.</p>
              <label className="mt-3 flex items-start gap-3">
                <input type="checkbox" required className="mt-0.5 size-5 shrink-0 accent-volt" />
                I'm the parent or guardian, and it's fine for this phone to share its location in this session.
              </label>
            </div>
          )}
          <button type="submit" disabled={phone.phase === "starting"} className="btn mt-5 min-h-14 w-full text-lg">{phone.phase === "starting" ? "Connecting…" : "Share my location and start"}</button>
          {phone.problem && <p role="alert" className="mt-4 text-sm text-flag">{phone.problem}</p>}
        </form>
      )}

      {phone.phase === "running" && phone.me && (
        <div className="my-auto text-center">
          <p className="flex items-center justify-center gap-2.5 text-lg"><span aria-hidden="true" className={`size-3.5 rounded-full ${phone.online ? "live-dot" : "opacity-40"}`} style={{ background: RUNNER_COLOURS[phone.me.colour] }} />{phone.me.name}</p>
          <p className="display mt-4 text-[9rem] leading-none font-extrabold tabular-nums">{phone.me.kmh === null || !phone.online ? "…" : phone.me.kmh.toFixed(1)}</p>
          <p className="text-muted">km/h</p>
          <p className="mt-8 text-lg"><span className="num">{phone.me.distanceM}</span> m so far</p>
          <p className={`mt-1 min-h-10 text-sm ${phone.online ? "text-muted" : "text-caution"}`} role="status">{!phone.online ? "No connection. Keep going: your phone saves your positions and sends them when it's back." : phone.problem ?? (phone.me.accuracyM === null ? "Finding your position. Go outside if you're indoors." : `Your phone is accurate to about ${Math.round(phone.me.accuracyM)} m`)}</p>
          <button type="button" onClick={() => { setStoppedOffline(!phone.online); phone.stop("ended"); }} className="mt-10 min-h-14 w-full rounded-full bg-text px-6 text-lg font-medium text-bg">Stop sharing</button>
          <p className="mt-3 text-sm text-muted">Keep this page open and the screen on.</p>
        </div>
      )}

      {phone.phase === "ended" && (
        <div className="my-auto">
          <h1 className="display text-6xl leading-[0.9] font-extrabold uppercase">{phone.me && phone.me.distanceM > 0 ? `${phone.me.distanceM} metres` : "All done"}</h1>
          <p className="mt-4 text-lg">You've stopped sharing. {stoppedOffline ? "You had no connection, so your dot disappears within about two minutes." : "Your dot and track are deleted."} Nothing is left once the session ends.</p>
          <button type="button" onClick={() => phone.stop("ready")} className="btn-quiet mt-8">Go again</button>
        </div>
      )}
    </main>
  );
}
