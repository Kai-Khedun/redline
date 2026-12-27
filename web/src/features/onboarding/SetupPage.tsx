import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import QRCode from "qrcode";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router";
import { ApiError, apiGet, apiPost } from "../../api/client";
import type { HealthScreenView, InviteLink, TrackerRow } from "../../api/types";
import { ONLINE, pageAddress } from "../../online/online";
import { useSession } from "../../state/session";
import { Loading, Panel, QueryError, ScrollStrip } from "../../ui/Panel";
import { Stage } from "../../ui/Stage";
import { RosterImport } from "../setup/RosterImport";
import { Thresholds } from "../setup/Thresholds";
import { Trackers } from "../setup/Trackers";
import { VestImport } from "../setup/VestImport";
import { QUESTIONS } from "./Steps";
import { REGIONS } from "./BodyMap";

const STEP_LABEL: Record<string, string> = {
  Welcome: "Welcome", Consent: "Consent", GuardianConsent: "Guardian", Profile: "Profile", HealthScreen: "Health",
  BaselineTests: "Tests", DevicePairing: "Vest", CheckinSetup: "Check-in", CardMint: "Card",
};

const DOT: Record<string, { glyph: string; className: string; label: string }> = {
  Complete: { glyph: "●", className: "text-ready", label: "done" },
  NotRequired: { glyph: "–", className: "text-nodata", label: "not applicable (18+)" },
  InProgress: { glyph: "◐", className: "text-caution", label: "in progress" },
  WaitingForGuardian: { glyph: "◷", className: "text-caution", label: "waiting for guardian" },
  NotStarted: { glyph: "○", className: "text-muted", label: "not started" },
};

/** The magic link as a QR code (rendered locally: the link never leaves the browser). */
function InviteQr({ invite }: { invite: InviteLink }) {
  const url = pageAddress(invite.link);
  const [svg, setSvg] = useState<string | null>(null);
  useEffect(() => {
    let live = true;
    void QRCode.toString(url, { type: "svg", margin: 1, color: { dark: "#e8edf2", light: "#00000000" } }).then((s) => { if (live) setSvg(s); });
    return () => { live = false; };
  }, [url]);
  return (
    <div className="mt-3 flex flex-wrap items-center gap-5 rounded-2xl border border-white/12 p-4">
      {svg && <img src={`data:image/svg+xml;utf8,${encodeURIComponent(svg)}`} alt="QR code of the invite link" className="h-32 w-32" />}
      <div className="min-w-0 text-sm">
        <p className="text-muted">Demo: links work locally without email. Valid until {new Date(invite.expiresUtc).toLocaleDateString("en-ZA")}; a new link replaces this one.</p>
        <a href={invite.link} target="_blank" rel="noreferrer" className="mt-1 block break-all text-tracking underline">{url}</a>
      </div>
    </div>
  );
}

const QUESTION_TEXT = Object.fromEntries(QUESTIONS);
const QUESTION_ORDER = QUESTIONS.map(([key]) => key);

/** The medical team's view of one health screen, with the doctor's clearance after a heart "yes". */
function HealthScreenPanel({ row, onClose }: { row: TrackerRow; onClose: () => void }) {
  const { role, athleteId } = useSession();
  const client = useQueryClient();
  const key = [role, athleteId, "health-screen", row.athleteId];
  const screen = useQuery<HealthScreenView, ApiError>({ queryKey: key, queryFn: () => apiGet(`/api/onboarding/health-screen/${row.athleteId}`), retry: false });
  const clear = useMutation<HealthScreenView, ApiError>({
    mutationFn: () => apiPost(`/api/onboarding/health-screen/${row.athleteId}/clear`, {}),
    onSuccess: (view) => {
      client.setQueryData(key, view);
      void client.invalidateQueries({ queryKey: [role, athleteId, "tracker"] });
    },
  });
  const v = screen.data;
  return (
    <Panel title={`Health screen: ${row.name}`} action={<button type="button" onClick={onClose} className="text-xs text-muted underline">Close</button>}>
      {screen.isPending && <Loading label="Loading the health screen" />}
      {screen.isError && <QueryError error={screen.error} />}
      {v && (
        <div className="space-y-3 text-sm">
          {v.medicalReview === "Needed" && (
            <div className="rounded-2xl border border-caution/50 bg-caution/10 p-4">
              <p className="text-text">A heart question was answered "yes". Maximal tests (sprints, 30-15 IFT, Yo-Yo) are on hold until a doctor has seen {row.name.split(" ")[0]}.</p>
              <button type="button" disabled={clear.isPending} onClick={() => clear.mutate()}
                className="btn-quiet mt-3">Record the doctor's clearance</button>
              {clear.error && <p role="alert" className="mt-1 text-xs text-flag">{clear.error.message}</p>}
            </div>
          )}
          {v.medicalReview === "Cleared" && <p className="text-xs text-ready">Doctor's clearance recorded: maximal tests are open.</p>}
          {v.availability === "NotConsented" && <p className="text-muted">Health & medical consent is not active, so the answers aren't shown.</p>}
          {v.availability === "NoScreen" && <p className="text-muted">No health screen yet.</p>}
          {v.availability === "Available" && (
            <>
              <p className="text-xs text-muted">Completed {v.completedUtc ? new Date(v.completedUtc).toLocaleDateString("en-ZA") : ""}. This view is logged.</p>
              <ul className="space-y-1">
                {[...v.answers].sort((a, b) => QUESTION_ORDER.indexOf(a.question) - QUESTION_ORDER.indexOf(b.question)).map((a) => (
                  <li key={a.question} className="flex justify-between gap-3 border-t border-white/8 py-1.5">
                    <span className={a.cardiac ? "text-text" : "text-muted"}>{QUESTION_TEXT[a.question] ?? a.question}</span>
                    <span className={a.answer ? (a.cardiac ? "text-caution" : "text-text") : "text-muted"}>{a.answer ? "Yes" : "No"}</span>
                  </li>
                ))}
              </ul>
              {v.injuries.length > 0 && (
                <p className="text-xs text-muted">Earlier injuries: {v.injuries.map((i) => `${REGIONS.find((r) => r.key === i.bodyRegion)?.label ?? i.bodyRegion} (${i.side.toLowerCase()}, ${i.kind.toLowerCase()}, ${i.year})`).join("; ")}</p>
              )}
            </>
          )}
        </div>
      )}
    </Panel>
  );
}

const useTracker = (enabled = true) => {
  const { role, athleteId } = useSession();
  return useQuery<TrackerRow[], ApiError>({ queryKey: [role, athleteId, "tracker"], queryFn: () => apiGet("/api/onboarding/tracker"), retry: false, enabled });
};

/** /setup: staff onboarding (brief §4.5): who has done which step, and invite links. */
function Tracker() {
  const role = useSession((s) => s.role);
  const [screenFor, setScreenFor] = useState<TrackerRow | null>(null);
  const medical = role === "Physio";
  const tracker = useTracker();
  const invite = useMutation<InviteLink, ApiError, number>({ mutationFn: (id) => apiPost("/api/onboarding/invite", { athleteId: id }) });
  if (tracker.isPending) return <Loading label="Loading the onboarding tracker" />;
  if (tracker.isError) return <QueryError error={tracker.error} />;
  const rows = tracker.data;
  const steps = rows[0]?.steps.map((s) => s.step) ?? [];

  return (
    <div className="space-y-6">
      <Panel title="Who has done what">
        <ScrollStrip label="Onboarding by player">
          <table className="w-full text-sm">
            <thead className="text-xs text-muted">
              <tr>
                <th scope="col" className="py-1 text-left font-normal">Athlete</th>
                {steps.map((s) => <th key={s} scope="col" className="px-1 py-1 font-normal">{STEP_LABEL[s] ?? s}</th>)}
                <th scope="col" className="py-1 pl-2 text-left font-normal">Missing</th>
                {medical ? <th scope="col" className="py-1 pl-2 text-left font-normal">Medical</th> : <th scope="col" className="sr-only">Invite</th>}
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.athleteId} className="border-t border-white/8">
                  <td className="py-1.5 pr-2 whitespace-nowrap"><span className="num mr-1 text-muted">{r.shirtNumber}</span>{r.name}{r.isMinor && <span className="ml-1 rounded bg-raised px-1 text-[10px] text-tracking">U18</span>}</td>
                  {r.steps.map((s) => {
                    const dot = DOT[s.state] ?? { glyph: "○", className: "text-muted", label: s.state };
                    return <td key={s.step} className={`px-1 py-1.5 text-center ${dot.className}`} title={`${STEP_LABEL[s.step]}: ${dot.label}`}><span aria-label={`${STEP_LABEL[s.step]}: ${dot.label}`}>{dot.glyph}</span></td>;
                  })}
                  <td className="py-1.5 pl-2 text-xs text-muted">{r.missing ?? "–"}</td>
                  <td className="py-1.5 pl-2">
                    {medical ? (
                      <button type="button" onClick={() => setScreenFor(r)}
                        className={`btn-quiet min-h-8 px-3.5 py-1 text-xs whitespace-nowrap ${r.medicalReview === "Needed" ? "border-caution/60 text-caution" : ""}`}>
                        {r.medicalReview === "Needed" ? "Review needed" : r.medicalReview === "Cleared" ? "Cleared" : "Health screen"}
                      </button>
                    ) : (
                      <button type="button" onClick={() => invite.mutate(r.athleteId)} disabled={invite.isPending}
                        className="btn-quiet min-h-8 px-3.5 py-1 text-xs whitespace-nowrap">Invite link</button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </ScrollStrip>
        <p className="mt-2 text-xs text-muted">● done · ◐ in progress · ◷ waiting for guardian · ○ not started · – not applicable (18+)</p>
        {invite.error && <p role="alert" className="mt-2 text-sm text-flag">{invite.error.message}</p>}
        {invite.data && (
          <div>
            <p className="mt-3 text-sm">Invite for <span className="text-text">{rows.find((r) => r.athleteId === invite.data.athleteId)?.name}</span>:</p>
            <InviteQr invite={invite.data} />
          </div>
        )}
      </Panel>
      {screenFor && <HealthScreenPanel key={screenFor.athleteId} row={screenFor} onClose={() => setScreenFor(null)} />}
    </div>
  );
}

const TABS = [
  { key: "tracker", label: "Players", roles: ["HeadOfPerformance", "Physio"] },
  { key: "roster", label: "Add a squad", roles: ["HeadOfPerformance"] },
  { key: "vests", label: "Vest files", roles: ["HeadOfPerformance"] },
  { key: "trackers", label: "Live trackers", roles: ["HeadOfPerformance"] },
  { key: "thresholds", label: "Thresholds", roles: ["HeadOfPerformance", "Physio", "Coach"] },
] as const;

/** What the open tab is for. Only the Head of Performance can invite a player. */
function leadOf(tab: string | undefined, role: string): string | undefined {
  if (tab === "tracker" && role === "Physio") return "Who has done which step. Health screens open for the medical team only.";
  if (tab === "tracker") return "Send a player a link to do their part on their own phone, in about ten minutes. Under 18, a parent or guardian has to confirm too.";
  if (tab === "roster") return "Drop in a spreadsheet of players. Every row is checked before anything is saved.";
  if (tab === "vests") return "Drop in what the vests recorded. You see every player's numbers first, and nothing is saved until you say so.";
  if (tab === "trackers") return "Any tracker that can send its position over the internet can show up on the live screen. Each one gets a key, and each key belongs to one player.";
  if (tab === "thresholds") return "The lines Redline compares with. Many come from published studies. The others are our own starting choices, and the club can change them.";
  return undefined;
}

/** /setup: staff setup (brief §4.5): onboarding tracker and invite links, roster import, thresholds. */
export default function SetupPage() {
  const role = useSession((s) => s.role);
  const tabs = TABS.filter((t) => (t.roles as readonly string[]).includes(role) && !(ONLINE && (t.key === "vests" || t.key === "trackers"))); // the online copy has no server for them
  const [params, setParams] = useSearchParams();
  const picked = params.get("tab");
  const tab = tabs.find((t) => t.key === picked) ?? tabs[0];
  const rows = useTracker(tabs.some((t) => t.key === "tracker")).data;
  const waiting = rows?.filter((r) => !r.complete).length;
  return (
    <div className="mx-auto max-w-7xl space-y-6 pb-10">
      <Stage title={tab?.key === "vests" ? "Who ran what" : tab?.key === "trackers" ? "A key for every tracker" : waiting === undefined ? "Setup" : waiting === 0 ? "Everyone is set up" : `${waiting} player${waiting === 1 ? "" : "s"} still to set up`}
        lead={leadOf(tab?.key, role)}>
        {tabs.length > 1 && (
          <div aria-label="Setup" className="mt-7 flex flex-wrap gap-2" role="tablist">
            {tabs.map((t) => (
              <button key={t.key} type="button" role="tab" aria-selected={t.key === tab?.key} onClick={() => setParams({ tab: t.key }, { replace: true })}
                className={`min-h-11 rounded-full px-5 text-sm ${t.key === tab?.key ? "glass-lit" : "glass text-muted hover:text-text"}`}>{t.label}</button>
            ))}
          </div>
        )}
      </Stage>
      {tab?.key === "tracker" && <Tracker />}
      {tab?.key === "roster" && <RosterImport />}
      {tab?.key === "vests" && <VestImport />}
      {tab?.key === "trackers" && <Trackers />}
      {tab?.key === "thresholds" && <Thresholds />}
      {!tab && <QueryError error={new ApiError(403, "Setup is a staff area.")} />}
    </div>
  );
}
