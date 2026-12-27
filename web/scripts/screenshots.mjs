// Screenshots (and the match replay GIF) for the README and docs, taken from the running demo stack.
//
// Usage: node scripts/screenshots.mjs [outDir] [only]     default outDir ../docs/images
//   node scripts/screenshots.mjs ../docs/images pulse     just the shots whose name contains "pulse"
//
// Uses the installed Edge (or Chrome: SHOT_BROWSER=chrome) with the real GPU, so the 3D pitch draws as it does live.

import { chromium } from "@playwright/test";
import gifenc from "gifenc";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import pngjs from "pngjs";

const { GIFEncoder, applyPalette, quantize } = gifenc;
const BASE = process.env.SHOT_BASE_URL ?? "http://localhost:8090";
// The live page shows its own address for phones to scan. "redline.example" is reserved for examples and exists nowhere;
// inside this browser it points at the stack's https port.
const LIVE_BASE = "https://redline.example";
const LIVE_HOST = "--host-resolver-rules=MAP redline.example:443 127.0.0.1:8443";
const OUT = process.argv[2] ?? "../docs/images";
const ONLY = process.argv[3];
mkdirSync(OUT, { recursive: true });

async function demoSession(role, athleteId) {
  const response = await fetch(`${BASE}/api/auth/demo`, {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ role, athleteId }),
  });
  if (!response.ok) throw new Error(`demo sign-in ${role}: ${response.status}`);
  return response.json();
}

const hop = await demoSession("HeadOfPerformance");
const headers = { Authorization: `Bearer ${hop.accessToken}`, "Content-Type": "application/json" };
const { athletes } = await fetch(`${BASE}/api/auth/options`).then((r) => r.json());
const id = (name) => athletes.find((a) => a.name === name).id;
const replay = (await fetch(`${BASE}/api/pulse`, { headers }).then((r) => r.json()))[0].sessionId;

const browser = await chromium.launch({
  channel: process.env.SHOT_BROWSER ?? "msedge", headless: true, args: ["--enable-gpu", "--ignore-gpu-blocklist", "--use-angle=default", LIVE_HOST],
});

/** A page signed in as a role (or signed out when role is null). */
async function openPage(role, url, { athleteId, width = 1440, height = 900, scale = 1, base = BASE } = {}) {
  const context = await browser.newContext({ viewport: { width, height }, deviceScaleFactor: scale, ignoreHTTPSErrors: base === LIVE_BASE });
  const page = await context.newPage();
  if (role) {
    const s = await demoSession(role, athleteId);
    const stored = JSON.stringify({
      state: { token: s.accessToken, expiresUtc: s.expiresUtc, role: s.role, athleteId: s.athleteId ?? null, displayName: s.displayName, isDemo: s.isDemo },
      version: 2,
    });
    await page.addInitScript((value) => localStorage.setItem("redline.session", value), stored);
  }
  await page.goto(`${base}${url}`);
  return page;
}

const phone = { width: 390, height: 844, scale: 2 };
const shots = [
  { name: "landing", role: null, url: "/", wait: 5000 },
  { name: "landing-sprint", role: null, url: "/", wait: 2000,
    before: async (page) => {
      // The middle of the second scene, once the camera has settled behind the player.
      await page.evaluate(() => { const b = document.querySelector('[data-chapter="1"]').getBoundingClientRect(); scrollTo(0, scrollY + b.top + b.height / 2 - innerHeight / 2); });
      await page.waitForTimeout(6500);
    } },
  { name: "sign-in", role: null, url: "/login", wait: 3500 },
  { name: "today", role: "HeadOfPerformance", url: "/", wait: 3000 },
  { name: "phone-today", role: "Coach", url: "/", wait: 2500, view: phone },
  { name: "today-science", role: "HeadOfPerformance", url: "/", wait: 2000,
    before: async (page) => { await page.getByRole("button", { name: "Science" }).click(); await page.waitForTimeout(1500); } },
  { name: "your-run", role: null, url: "/run", wait: 1500,
    before: async (page) => {
      await page.getByRole("button", { name: "Try the sample run" }).click();
      await page.getByRole("button", { name: "Your fastest 5 seconds" }).click();
      await page.waitForTimeout(4500);
    } },
  { name: "live", role: "Coach", url: "/live", wait: 1500, view: { base: LIVE_BASE },
    before: async (page) => {
      await page.getByRole("button", { name: "Start a live session" }).click();
      await page.getByRole("button", { name: /test runner/i }).click();
      await page.waitForTimeout(6000);
    } },
  { name: "player-360", role: "HeadOfPerformance", url: `/players/${id("Sipho Ndlovu")}`, wait: 3000 },
  { name: "player-science", role: "HeadOfPerformance", url: `/players/${id("Sipho Ndlovu")}`, wait: 2000,
    before: async (page) => { await page.getByRole("button", { name: "Science" }).click(); await page.waitForTimeout(1500); } },
  { name: "planner", role: "HeadOfPerformance", url: "/planner", wait: 2500,
    before: (page) => page.getByRole("button", { name: "Play the week" }).waitFor() }, // the week has played through
  { name: "return-to-play", role: "Physio", url: "/rtp", wait: 2500 },
  { name: "data-trust", role: "HeadOfPerformance", url: "/data-trust", wait: 2500 },
  { name: "weekly-report", role: "HeadOfPerformance", url: "/reports/weekly", wait: 2500 },
  { name: "athlete-app", role: "Athlete", url: "/me", wait: 2500, view: { ...phone, athleteId: id("Liam Petersen") } },
  { name: "pulse", role: "Coach", url: `/pulse/${replay}`, wait: 4500,
    before: async (page) => {
      await page.getByRole("button", { name: /^Hard stop .*Neo/ }).click();
      await page.getByText("Hard stop", { exact: true }).and(page.locator(".uppercase")).waitFor();
      await page.waitForTimeout(1000); // the light on the grass is at its widest
    } },
  { name: "moments", role: "Coach", url: `/pulse/${replay}`, wait: 3000, before: (page) => page.locator("[aria-labelledby=moments]").evaluate((e) => window.scrollTo(0, e.getBoundingClientRect().top + scrollY - 90)) },
  { name: "effort", role: "Coach", url: `/pulse/${replay}`, wait: 3000,
    before: async (page) => {
      await page.getByRole("button", { name: /^Sprint .*Neo/ }).click();
      await page.waitForTimeout(8000);
      await page.locator("[aria-labelledby=effort]").evaluate((e) => window.scrollTo(0, e.getBoundingClientRect().top + scrollY - 90));
      await page.waitForTimeout(600);
    } },
];

async function takeShot({ name, role, url, wait, view, before }) {
  const page = await openPage(role, url, view);
  await page.waitForTimeout(wait);
  if (before) await before(page);
  await page.screenshot({ path: join(OUT, `${name}.png`) });
  await page.context().close();
  console.log("saved", `${name}.png`);
}

/** Six seconds of the match replay, into a hard stop in slow motion, eight frames a second, at half size to keep the file small. */
async function takeGif() {
  const page = await openPage("Coach", `/pulse/${replay}`);
  await page.getByRole("button", { name: "Pause", exact: true }).waitFor(); // it plays by itself
  await page.waitForTimeout(4500);
  await page.getByRole("button", { name: /^Hard stop .*Neo/ }).click();
  await page.waitForTimeout(1800);
  const box = await page.locator("canvas").first().boundingBox();
  const gif = GIFEncoder();
  const delay = 125;
  for (let frame = 0; frame < 48; frame++) {
    const started = Date.now();
    const png = pngjs.PNG.sync.read(await page.screenshot({ clip: box }));
    const width = Math.floor(png.width / 2);
    const height = Math.floor(png.height / 2);
    const rgba = new Uint8Array(width * height * 4);
    for (let y = 0; y < height; y++) {
      for (let x = 0; x < width; x++) {
        const from = (y * 2 * png.width + x * 2) * 4;
        rgba.set(png.data.subarray(from, from + 4), (y * width + x) * 4);
      }
    }
    const palette = quantize(rgba, 96);
    gif.writeFrame(applyPalette(rgba, palette), width, height, { palette, delay });
    await page.waitForTimeout(Math.max(0, delay - (Date.now() - started)));
  }
  gif.finish();
  writeFileSync(join(OUT, "pulse.gif"), gif.bytes());
  await page.context().close();
  console.log("saved pulse.gif", Math.round(gif.bytes().length / 1024), "kB");
}

// Pages without the 3D pitch are light, so they run side by side; the two Pulse captures need the GPU to themselves.
const wanted = shots.filter((s) => !ONLY || s.name.includes(ONLY));
await Promise.all(wanted.filter((s) => s.name !== "pulse").map(takeShot));
for (const shot of wanted.filter((s) => s.name === "pulse")) await takeShot(shot);
if (!ONLY || ONLY === "gif") await takeGif();
await browser.close();
