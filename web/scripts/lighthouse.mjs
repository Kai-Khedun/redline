// Lighthouse performance + accessibility scores for Redline's main views (brief §12 Phase 6 DoD: ≥ 90 on both).
//
// Usage (against the docker compose demo, a production build behind nginx):
//   node scripts/lighthouse.mjs [baseUrl]            default http://localhost:8090
//
// Pages need a sign-in, so the script opens Edge (or Chrome: set LH_BROWSER=chrome) with a debugging port, signs in
// through the demo endpoint, stores the session where the app keeps it, and then runs Lighthouse in the same browser
// with storage reset off. Staff views are measured as desktop pages, the athlete app and onboarding as mobile pages.
// Each view runs three times in a fresh browser and the median counts. Exits 1 if any score is below 90.

import lighthouse from "lighthouse";
import { chromium } from "@playwright/test";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

const BASE = (process.argv[2] ?? "http://localhost:8090").replace(/\/$/, "");
const PORT = 9333;
const MIN_SCORE = 90;

const DESKTOP = {
  formFactor: "desktop",
  screenEmulation: { mobile: false, width: 1350, height: 940, deviceScaleFactor: 1, disabled: false },
  throttling: { rttMs: 40, throughputKbps: 10240, cpuSlowdownMultiplier: 1, requestLatencyMs: 0, downloadThroughputKbps: 0, uploadThroughputKbps: 0 },
};
const MOBILE = { formFactor: "mobile", screenEmulation: { mobile: true, width: 390, height: 844, deviceScaleFactor: 2, disabled: false } };

async function demoSession(role, athleteId) {
  const response = await fetch(`${BASE}/api/auth/demo`, {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ role, athleteId }),
  });
  if (!response.ok) throw new Error(`demo sign-in ${role}: ${response.status}`);
  return response.json();
}

async function api(token, path) {
  const response = await fetch(`${BASE}${path}`, { headers: { Authorization: `Bearer ${token}` } });
  if (!response.ok) throw new Error(`${path}: ${response.status}`);
  return response.json();
}

// Each view gets its own fresh browser profile, so one page's cache or service worker never changes another's score.
let context;
let page;
let profile;
async function freshBrowser() {
  if (context) {
    await context.close();
    rmSync(profile, { recursive: true, force: true });
  }
  profile = mkdtempSync(join(tmpdir(), "redline-lh-"));
  context = await chromium.launchPersistentContext(profile, {
    channel: process.env.LH_BROWSER === "chrome" ? "chrome" : "msedge",
    headless: true,
    // Use the real GPU: headless browsers otherwise draw WebGL in software, which makes The Pulse's 3D pitch look far
    // more expensive than it is on a staff laptop.
    args: [`--remote-debugging-port=${PORT}`, "--enable-gpu", "--ignore-gpu-blocklist", "--use-angle=default"],
  });
  page = context.pages()[0] ?? (await context.newPage());
}

async function signInAs(role, athleteId) {
  const s = await demoSession(role, athleteId);
  const stored = JSON.stringify({
    state: { token: s.accessToken, expiresUtc: s.expiresUtc, role: s.role, athleteId: s.athleteId ?? null, displayName: s.displayName, isDemo: s.isDemo },
    version: 2,
  });
  await page.goto(`${BASE}/login`);
  await page.evaluate((value) => localStorage.setItem("redline.session", value), stored);
  return s.accessToken;
}

await freshBrowser();
const hop = await signInAs("HeadOfPerformance");
const athletes = (await api(hop, "/api/auth/options")).athletes;
const id = (name) => athletes.find((a) => a.name === name).id;
const replay = (await api(hop, "/api/pulse"))[0].sessionId;
const invite = await fetch(`${BASE}/api/onboarding/invite`, {
  method: "POST", headers: { Authorization: `Bearer ${hop}`, "Content-Type": "application/json" }, body: JSON.stringify({ athleteId: id("Kayden Moodley") }),
}).then((r) => r.json());

const views = [
  { name: "Landing page", role: null, path: "/", device: DESKTOP },
  { name: "Landing page (phone)", role: null, path: "/", device: MOBILE },
  { name: "Sign-in", role: null, path: "/login", device: DESKTOP },
  { name: "Your run", role: null, path: "/run", device: DESKTOP },
  { name: "Today", role: "HeadOfPerformance", path: "/", device: DESKTOP },
  { name: "Player 360 (Sipho)", role: "HeadOfPerformance", path: `/players/${id("Sipho Ndlovu")}`, device: DESKTOP },
  { name: "Match replay", role: "Coach", path: `/pulse/${replay}`, device: DESKTOP },
  { name: "Planner", role: "HeadOfPerformance", path: "/planner", device: DESKTOP },
  { name: "Return to play", role: "Physio", path: "/rtp", device: DESKTOP },
  { name: "Weekly report", role: "HeadOfPerformance", path: "/reports/weekly", device: DESKTOP },
  { name: "Athlete app (Liam)", role: "Athlete", athleteId: id("Liam Petersen"), path: "/me", device: MOBILE },
  { name: "Onboarding (Kayden)", role: null, path: invite.link, device: MOBILE },
];

// LH_ONLY="Athlete app" measures just the views whose name contains it and prints what costs the most.
const only = process.env.LH_ONLY;
const rows = [];
// Lab scores vary from run to run (CPU load, timers), so each view runs LH_RUNS times (default 3) and the median run
// counts, as Lighthouse's own guidance recommends.
const RUNS = Number(process.env.LH_RUNS ?? 3);
for (const view of views.filter((v) => !only || v.name.includes(only))) {
  const runs = [];
  for (let run = 0; run < RUNS; run++) {
    await freshBrowser();
    if (view.role) await signInAs(view.role, view.athleteId);
    const result = await lighthouse(`${BASE}${view.path}`, {
      port: PORT, output: "json", logLevel: "error", onlyCategories: ["performance", "accessibility"], disableStorageReset: true, ...view.device,
    });
    runs.push(result.lhr);
  }
  runs.sort((a, b) => a.categories.performance.score - b.categories.performance.score);
  const lhr = runs[Math.floor(runs.length / 2)];
  const score = (key) => Math.round((lhr.categories[key].score ?? 0) * 100);
  const failing = lhr.categories.accessibility.auditRefs
    .filter((ref) => ref.weight > 0 && lhr.audits[ref.id].score !== null && lhr.audits[ref.id].score < 1).map((ref) => ref.id);
  if (only) {
    const items = (id) => lhr.audits[id]?.details?.items ?? [];
    console.log(`\n${view.name}: layout shifts`, items("layout-shifts").map((i) => ({ score: i.score?.toFixed?.(3), node: i.node?.snippet?.slice(0, 120) })));
    console.log(`${view.name}: script time (ms)`, items("bootup-time").slice(0, 6).map((i) => ({ url: String(i.url).split("/").pop(), total: Math.round(i.total), scripting: Math.round(i.scripting) })));
    const lcpEl = items("largest-contentful-paint-element");
    console.log(`${view.name}: LCP element`, JSON.stringify(lcpEl).slice(0, 400));
    console.log(`${view.name}: requests`, items("network-requests").filter((r) => r.resourceType !== "Other").slice(0, 25).map((r) => ({ url: String(r.url).replace(BASE, "").slice(0, 60), kB: Math.round((r.transferSize ?? 0) / 1024), end: Math.round(r.networkEndTime ?? r.endTime ?? 0) })));
    console.log(`${view.name}: long tasks`, items("long-tasks").slice(0, 8).map((i) => ({ url: String(i.url).split("/").pop(), start: Math.round(i.startTime), ms: Math.round(i.duration) })));
  }
  rows.push({
    view: view.name, device: view.device.formFactor, performance: score("performance"), accessibility: score("accessibility"),
    runs: runs.map((r) => Math.round(r.categories.performance.score * 100)).join("/"),
    lcp: lhr.audits["largest-contentful-paint"].displayValue, tbt: lhr.audits["total-blocking-time"].displayValue, cls: lhr.audits["cumulative-layout-shift"].displayValue,
    a11yIssues: failing.join(", "),
  });
}

await context.close();
rmSync(profile, { recursive: true, force: true });


console.table(rows);
const low = rows.filter((r) => r.performance < MIN_SCORE || r.accessibility < MIN_SCORE);
if (low.length > 0) {
  console.error(`Below ${MIN_SCORE}: ${low.map((r) => r.view).join(", ")}`);
  process.exit(1);
}
