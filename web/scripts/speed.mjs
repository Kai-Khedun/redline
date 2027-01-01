// How fast the moving screens are drawn: frames a second, the script time and the number of drawings per frame.
//
//   node scripts/speed.mjs [baseUrl] [screen…]      default http://localhost:8090, every screen
//   SPEED_SLOWDOWN=4   pretend the processor is four times slower
//   SPEED_GPU=low      use the power-saving graphics chip of a laptop that has two (high: the fast one)
//   SPEED_CHECK=1      fail when a screen goes over its limits (used by the automatic tests)
//
// "fps" is the page. The line and the landing stadium have a thread of their own, counted as secondThreadPicturesPerSecond.
// The frame rate is uncapped, so a number above the screen's own rate means there is time to spare. In the automatic
// tests there is no graphics chip: only the drawings per frame are checked there, because those don't depend on speed.
import { chromium } from "@playwright/test";

const [base = "http://localhost:8090", ...wanted] = process.argv.slice(2);
const BASE = base.replace(/\/$/, "");
const SLOWDOWN = Number(process.env.SPEED_SLOWDOWN ?? 1);
const CHECK = process.env.SPEED_CHECK === "1";
const MEASURE_MS = 3000;
/** Most drawings per frame allowed. The replay needed 157 before every player was drawn in one go; now it is 14. */
const MOST_DRAWINGS = { landing: 4, today: 2, player: 2, replay: 20, run: 30 };
const SCREEN_LIMIT_MS = 90_000;

const gpu = { low: ["--force_low_power_gpu"], high: ["--force_high_performance_gpu"] }[process.env.SPEED_GPU] ?? [];
const browser = await chromium.launch({
  channel: process.env.CI ? undefined : "msedge",
  args: ["--enable-gpu", "--ignore-gpu-blocklist", "--disable-frame-rate-limit", "--disable-gpu-vsync", ...gpu, ...(CHECK ? ["--enable-unsafe-swiftshader"] : [])],
});

/** Closes the browser, but never waits long for it: a busy computer can take a minute over that. */
async function stop(code) {
  await Promise.race([browser.close(), new Promise((done) => setTimeout(done, 5000))]);
  process.exit(code);
}

/** Counts drawings and script time from inside the page. */
function watch() {
  const counts = (window.speed = { drawings: 0, scriptMs: 0, chip: "" });
  const context = WebGL2RenderingContext.prototype;
  for (const name of ["drawArrays", "drawElements", "drawArraysInstanced", "drawElementsInstanced"]) {
    const original = context[name];
    context[name] = function (...args) {
      counts.drawings++;
      if (!counts.chip) counts.chip = String(this.getParameter(this.getExtension("WEBGL_debug_renderer_info")?.UNMASKED_RENDERER_WEBGL ?? this.RENDERER));
      return original.apply(this, args);
    };
  }
  const request = window.requestAnimationFrame.bind(window);
  window.plainRequest = request;
  window.requestAnimationFrame = (draw) => request((time) => {
    const start = performance.now();
    draw(time);
    counts.scriptMs += performance.now() - start;
  });
}

/** The glowing line and the landing stadium are drawn on a second thread. Counts there: drawings, and finished pictures. */
function watchThread() {
  const counts = (self.speed = { drawings: 0, pictures: 0 });
  const original = WebGL2RenderingContext.prototype.drawArrays;
  WebGL2RenderingContext.prototype.drawArrays = function (...args) {
    counts.drawings++;
    return original.apply(this, args);
  };
  const request = self.requestAnimationFrame.bind(self);
  self.requestAnimationFrame = (draw) => request((time) => {
    const before = counts.drawings;
    draw(time);
    if (counts.drawings > before) counts.pictures++;
  });
}

function countFrames(ms) {
  return new Promise((done) => {
    const counts = window.speed;
    counts.drawings = 0;
    counts.scriptMs = 0;
    const gaps = [];
    let last = performance.now();
    const end = last + ms;
    const next = () => {
      const now = performance.now();
      gaps.push(now - last);
      last = now;
      if (now < end) return window.plainRequest(next);
      gaps.sort((a, b) => a - b);
      done({
        fps: Math.round(gaps.length / (ms / 1000)), slowest1pctMs: +gaps[Math.floor(gaps.length * 0.99)].toFixed(1), longestMs: Math.round(gaps.at(-1)),
        scriptMs: +(counts.scriptMs / gaps.length).toFixed(2), drawings: Math.round(counts.drawings / gaps.length), chip: counts.chip,
      });
    };
    window.plainRequest(next);
  });
}

const openDemo = async (page) => {
  await page.goto(`${BASE}/`);
  await page.getByRole("button", { name: "Open the demo" }).first().click();
  await page.getByRole("heading", { level: 1, name: /Talk to/ }).waitFor();
};
const scrollDown = async (page) => {
  for (let i = 0; i < 28; i++) {
    await page.mouse.wheel(0, 220);
    await page.waitForTimeout(90);
  }
};
const SCREENS = {
  landing: { open: async (page) => { await page.goto(`${BASE}/`); await page.waitForTimeout(2500); } },
  scroll: { open: async (page) => { await page.goto(`${BASE}/`); await page.waitForTimeout(2500); }, during: scrollDown },
  today: { open: async (page) => { await openDemo(page); await page.goto(`${BASE}/`); await page.getByRole("heading", { level: 1, name: /Talk to/ }).waitFor(); await page.waitForTimeout(2500); } },
  player: { open: async (page) => { await openDemo(page); await page.goto(`${BASE}/players/13`); await page.locator("#line").waitFor(); await page.waitForTimeout(2500); } },
  replay: { open: async (page) => { await openDemo(page); await page.goto(`${BASE}/pulse`); await page.getByRole("button", { name: "Pause", exact: true }).waitFor(); await page.waitForTimeout(5500); } },
  run: { open: async (page) => { await page.goto(`${BASE}/run`); await page.getByRole("button", { name: /sample/i }).first().click(); await page.waitForTimeout(5000); } },
};

let failed = false;
for (const [name, screen] of Object.entries(SCREENS).filter(([n]) => (wanted.length ? wanted.includes(n) : !CHECK || n in MOST_DRAWINGS))) {
  const limit = setTimeout(() => {
    console.error(`${name}: took too long`);
    void stop(1);
  }, SCREEN_LIMIT_MS);
  // A fresh browser window each time, with as many pixels as a full-screen window on a sharp laptop screen.
  const context = await browser.newContext({ viewport: { width: 1536, height: 864 }, deviceScaleFactor: CHECK ? 0.5 : 1.25 });
  await context.addInitScript(watch);
  const page = await context.newPage();
  page.on("crash", () => {
    console.error(`${name}: the page crashed at ${page.url()}`);
    void stop(1);
  });
  const tools = await context.newCDPSession(page);
  await screen.open(page);
  await tools.send("Emulation.setCPUThrottlingRate", { rate: SLOWDOWN });
  const during = screen.during?.(page);
  const thread = page.workers().find((worker) => worker.url().includes("graphics.worker"));
  await thread?.evaluate(watchThread);
  const { chip, ...result } = await page.evaluate(countFrames, MEASURE_MS);
  if (thread) {
    const { drawings, pictures } = await thread.evaluate(() => self.speed);
    result.drawings += Math.round(drawings / Math.max(1, pictures)); // for one picture, like the page's own
    result.secondThreadPicturesPerSecond = Math.round(pictures / (MEASURE_MS / 1000));
  }
  await during;
  console.log(name.padEnd(8), JSON.stringify(result), chip.replace(/^ANGLE \(|Direct3D.*$/g, "").slice(0, 60));
  if (CHECK && result.drawings > (MOST_DRAWINGS[name] ?? Infinity)) {
    console.error(`${name}: ${result.drawings} drawings a frame, at most ${MOST_DRAWINGS[name]} allowed`);
    failed = true;
  }
  clearTimeout(limit);
  await Promise.race([context.close(), new Promise((done) => setTimeout(done, 5000))]);
}
await stop(failed ? 1 : 0);
