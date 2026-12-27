// Films a two-minute tour, from the running demo, for a portfolio: node scripts/record-video.mjs [out.mp4] [only]
//
// 1. A real browser is driven through the app while Chrome's screencast saves every frame with its time.
// 2. A second page puts the frames on a canvas with captions and encodes them to H.264 (WebCodecs), so no video
//    software is needed.
// `only` films just the scenes whose name contains it. Everything shown is the real app; the squad is fictional.

import { chromium } from "@playwright/test";
import { createServer } from "node:http";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";

const BASE = process.env.SHOT_BASE_URL ?? "http://localhost:8090";
const OUT = process.argv[2] ?? "../docs/video/redline-demo.mp4";
const ONLY = process.argv[3];
// The live page shows its own address for phones to scan. "redline.example" is reserved for examples and exists nowhere;
// inside this browser it points at the stack's https port.
const LIVE_BASE = "https://redline.example";
const LIVE_HOST = `--host-resolver-rules=MAP redline.example:443 127.0.0.1:${process.env.SHOT_LIVE_PORT ?? 8443}`;
const FPS = 60;
const BITRATE = 9_000_000;
const DESKTOP = { width: 1440, height: 810, scale: 4 / 3 }; // drawn at 1920 × 1080
const WIDE = { width: 1680, height: 945, scale: 8 / 7 }; // the same size, zoomed out: room for the squad above the caption
const PHONE = { width: 390, height: 844, scale: 1.1 };
// A real window records two to three times as many frames a second as a headless one. It sits off the edge of the screen,
// so it isn't in the way, and is told to keep drawing there.
const OFF_SCREEN = ["--window-position=-4000,0", "--disable-features=CalculateNativeWinOcclusion", "--disable-backgrounding-occluded-windows", "--disable-renderer-backgrounding", "--hide-scrollbars"];
const frames = mkdtempSync(join(tmpdir(), "redline-video-"));

const browser = await chromium.launch({ channel: process.env.SHOT_BROWSER ?? "msedge", headless: false, args: ["--enable-gpu", "--ignore-gpu-blocklist", "--use-angle=default", ...OFF_SCREEN, LIVE_HOST] });
const wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const json = (r) => r.json();
const { athletes } = await fetch(`${BASE}/api/auth/options`).then(json);
const id = (name) => athletes.find((a) => a.name === name).id;

async function open(role, url, view = DESKTOP, athleteId = null, base = BASE) {
  const context = await browser.newContext({ viewport: { width: view.width, height: view.height }, deviceScaleFactor: view.scale, ignoreHTTPSErrors: base === LIVE_BASE });
  const page = await context.newPage();
  if (role) {
    const s = await fetch(`${BASE}/api/auth/demo`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ role, athleteId }) }).then(json);
    const state = { token: s.accessToken, expiresUtc: s.expiresUtc, role: s.role, athleteId: s.athleteId ?? null, displayName: s.displayName, isDemo: s.isDemo };
    await page.addInitScript((v) => { if (!localStorage.getItem("redline.session")) localStorage.setItem("redline.session", v); }, JSON.stringify({ state, version: 2 }));
  }
  await page.goto(`${base}${url}`);
  return page;
}

// A pointer the viewer can follow (headless browsers draw none). It only shows on its way to a click.
async function showPointer(page) {
  await page.evaluate(() => {
    const dot = document.createElement("div");
    dot.id = "video-pointer";
    dot.style.cssText = "position:fixed;left:0;top:0;z-index:99999;width:26px;height:26px;margin:-13px;border-radius:50%;pointer-events:none;background:rgba(255,255,255,.28);border:2px solid rgba(255,255,255,.9);transform:translate(720px,560px);opacity:0;transition:transform .75s cubic-bezier(.5,0,.15,1),scale .15s,opacity .3s";
    document.body.append(dot);
  });
}
async function click(page, target, pauseMs = 250) {
  const box = await target.boundingBox();
  const [x, y] = [box.x + Math.min(box.width / 2, 220), box.y + box.height / 2];
  await page.evaluate(([px, py]) => { const p = document.getElementById("video-pointer"); p.style.opacity = "1"; p.style.transform = `translate(${px}px,${py}px)`; }, [x, y]);
  await wait(800);
  await page.evaluate(() => { const p = document.getElementById("video-pointer"); p.style.scale = ".7"; setTimeout(() => { p.style.scale = "1"; }, 160); setTimeout(() => { p.style.opacity = "0"; }, 900); });
  await wait(pauseMs);
  await page.mouse.click(x, y);
}

/** Takes hold of a planner day near the top of its bar and pulls it down, so the day gets easier. */
async function pullDown(page, day, ms) {
  const box = await day.boundingBox();
  const [x, top, bottom] = [box.x + box.width / 2, box.y + box.height * 0.2, box.y + box.height * 0.85];
  const point = (y, travel) => page.evaluate(([px, py, t]) => { const p = document.getElementById("video-pointer"); p.style.opacity = "1"; if (t) p.style.transitionDuration = t; p.style.transform = `translate(${px}px,${py}px)`; }, [x, y, travel]);
  await point(top);
  await wait(900);
  await page.mouse.move(x, top);
  await page.mouse.down();
  const steps = 30;
  for (let i = 1; i <= steps; i++) {
    const y = top + (bottom - top) * (i / steps);
    await Promise.all([page.mouse.move(x, y), point(y, "0s"), wait(ms / steps)]);
  }
  await page.mouse.up();
  await page.evaluate(() => { const p = document.getElementById("video-pointer"); p.style.transitionDuration = ""; p.style.opacity = "0"; });
}

/** Scrolls so that a landing scene sits in the middle of the screen, over `ms`. */
const scrollToScene = (page, scene, ms) => page.evaluate(([n, duration]) => new Promise((done) => {
  const box = document.querySelector(`[data-chapter="${n}"]`).getBoundingClientRect();
  const from = scrollY;
  const to = scrollY + box.top + box.height / 2 - innerHeight / 2;
  const started = performance.now();
  const step = (now) => {
    const t = Math.min(1, (now - started) / duration);
    scrollTo(0, from + (to - from) * (t < 0.5 ? 4 * t ** 3 : 1 - (-2 * t + 2) ** 3 / 2));
    if (t < 1) requestAnimationFrame(step); else done();
  };
  requestAnimationFrame(step);
}), [scene, ms]);

const scenes = [
  { name: "story", url: "/", role: null, act: async (page, say) => {
    await wait(3800);
    for (const [scene, travelMs, holdMs] of [[1, 1900, 6200], [2, 1900, 2600], [3, 1900, 3600], [4, 1900, 3200], [5, 1900, 1500]]) {
      await scrollToScene(page, scene, travelMs);
      if (scene === 5) { await wait(900); await click(page, page.getByRole("button", { name: "Physio" })); await wait(1100); await click(page, page.getByRole("button", { name: "Player" })); }
      await wait(holdMs);
    }
    await scrollToScene(page, 6, 1900);
    await wait(2200);
    await click(page, page.getByRole("button", { name: "Open the demo" }).last());
    await wait(1600);
    say("The morning screen: who to talk to, and why");
    await wait(3600);
    await click(page, page.getByRole("link", { name: /Sipho Ndlovu/ }).first());
    await wait(1500);
    say("Each player is compared with their own normal");
    await wait(3400);
    await click(page, page.getByRole("button", { name: "Science" }));
    await wait(500);
    say("The science is one switch away");
    await wait(3400);
  } },
  { name: "planner", role: "HeadOfPerformance", url: "/planner", view: WIDE, ready: (page) => page.getByRole("button", { name: "Play the week" }).waitFor(), act: async (page, say) => {
    say("Plan the week, and the whole squad moves with it");
    await wait(600);
    await click(page, page.getByRole("button", { name: "Play the week" }));
    await page.getByRole("button", { name: "Pause" }).waitFor({ state: "detached" });
    await wait(900);
    say("Make one day easier, and see who it helps");
    await pullDown(page, page.getByRole("slider", { name: "Wednesday's session" }), 1100);
    await wait(4200);
  } },
  { name: "replay", role: "Coach", url: "/pulse", act: async (page, say) => {
    // Pressed from inside the page, so it doesn't scroll away from the pitch to reach the cards.
    const watch = async (name) => {
      await page.getByRole("button", { name }).evaluate((b) => b.click());
      await wait(8400); // three seconds in, slow motion through the hardest point, and out again
    };
    say("A real match, and the moments that hit hardest");
    await watch(/^Hard stop .*Neo/);
    await watch(/^Burst .*Musa/);
    say("Every metre, split by how fast it was run");
    await page.locator("[aria-labelledby=effort]").evaluate((e) => window.scrollTo({ top: e.getBoundingClientRect().top + scrollY - 80, behavior: "smooth" }));
    await wait(5200);
  } },
  { name: "run", role: null, url: "/run", ready: async (page) => {
    await page.getByRole("button", { name: "Try the sample run" }).click();
    await page.getByRole("button", { name: "Your fastest 5 seconds" }).waitFor();
    await wait(1500);
  }, act: async (page, say) => {
    say("Drop in a run from your own watch or phone");
    await wait(2600);
    await click(page, page.getByRole("button", { name: "Your fastest 5 seconds" }));
    await wait(6200);
  } },
  { name: "live", role: "Coach", url: "/live", base: LIVE_BASE, ready: async (page) => {
    await page.getByRole("button", { name: "Start a live session" }).click();
    await wait(800);
  }, act: async (page, say) => {
    say("Then the whole squad, live (simulated vests shown)");
    await wait(1500);
    await click(page, page.getByRole("switch", { name: /Ten simulated vests/ }));
    await wait(8000);
  }, after: (page) => page.getByRole("button", { name: "End session" }).click() },
  { name: "player app", role: "Athlete", athlete: "Sipho Ndlovu", url: "/me", view: PHONE, act: async (page, say) => {
    say("Players get their own week, in plain words");
    await wait(2400);
    await page.evaluate(() => new Promise((done) => {
      const end = Math.min(1500, document.documentElement.scrollHeight - innerHeight);
      const started = performance.now();
      const step = (now) => { const t = Math.min(1, (now - started) / 5200); scrollTo(0, end * (1 - Math.cos(Math.PI * t)) / 2); if (t < 1) requestAnimationFrame(step); else done(); };
      requestAnimationFrame(step);
    }));
    await wait(1200);
  } },
];

async function film({ name, role, athlete, url, view = DESKTOP, base, ready, act, after }) {
  if (url === "/pulse") {
    const s = await fetch(`${BASE}/api/auth/demo`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ role }) }).then(json);
    url = `/pulse/${(await fetch(`${BASE}/api/pulse`, { headers: { Authorization: `Bearer ${s.accessToken}` } }).then(json))[0].sessionId}`;
  }
  const page = await open(role, url, view, athlete ? id(athlete) : null, base);
  await wait(name === "story" ? 900 : 2800);
  if (ready) await ready(page);
  await showPointer(page);

  const cdp = await page.context().newCDPSession(page);
  const shots = [];
  const captions = [];
  cdp.on("Page.screencastFrame", ({ data, metadata, sessionId }) => {
    void cdp.send("Page.screencastFrameAck", { sessionId }).catch(() => undefined);
    const file = `${name.replace(/\W/g, "-")}-${shots.length}.jpg`;
    writeFileSync(join(frames, file), Buffer.from(data, "base64"));
    shots.push({ file, s: metadata.timestamp });
  });
  await cdp.send("Page.startScreencast", { format: "jpeg", quality: 92, maxWidth: 1920, maxHeight: 1920, everyNthFrame: 1 });
  await act(page, (text) => captions.push({ text, s: Date.now() / 1000 }));
  await cdp.send("Page.stopScreencast");
  if (after) await after(page);
  await page.context().close();
  const start = shots[0].s;
  const lengthS = shots[shots.length - 1].s - start;
  const gaps = shots.slice(1).map((f, i) => f.s - shots[i].s).sort((a, b) => a - b); // still pictures send no frames, so the middle gap says how smooth the motion is
  console.log(`${name}: ${lengthS.toFixed(1)} s, ${Math.round(1 / gaps[Math.floor(gaps.length / 2)])} frames a second while moving`);
  return { name, phone: view === PHONE, lengthS, shots: shots.map((f) => ({ file: f.file, s: f.s - start })), captions: captions.map((c) => ({ text: c.text, s: Math.max(0, c.s - start) })) };
}

const cut = [];
for (const scene of scenes.filter((s) => !ONLY || s.name.includes(ONLY))) cut.push(await film(scene));

// ---------------------------------------------------------------- the edit
const font = (family, weight) => `/node_modules/@fontsource/${family}/files/${family}-latin-${weight}-normal.woff2`;
const server = createServer((request, response) => {
  const path = decodeURIComponent(new URL(request.url, "http://localhost").pathname);
  if (path === "/") { response.setHeader("Content-Type", "text/html"); response.end("<!doctype html><canvas></canvas>"); return; }
  if (path.includes("..")) { response.statusCode = 400; response.end(); return; }
  try {
    const file = path.startsWith("/node_modules/") ? `.${path}` : join(frames, path);
    response.setHeader("Content-Type", path.endsWith(".mjs") ? "text/javascript" : "application/octet-stream");
    response.end(readFileSync(file));
  } catch { response.statusCode = 404; response.end(); }
});
await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
const editor = await (await browser.newContext()).newPage();
editor.on("console", (m) => console.log(m.text()));
await editor.goto(`http://localhost:${server.address().port}/`);
const video = await editor.evaluate(async ({ cut, FPS, BITRATE, fonts }) => {
  const { Muxer, ArrayBufferTarget } = await import("/node_modules/mp4-muxer/build/mp4-muxer.mjs");
  for (const [family, url, weight] of fonts) document.fonts.add(await new FontFace(family, `url(${url})`, { weight }).load());
  const [W, H] = [1920, 1080];
  const canvas = new OffscreenCanvas(W, H);
  const ctx = canvas.getContext("2d");
  const target = new ArrayBufferTarget();
  const muxer = new Muxer({ target, video: { codec: "avc", width: W, height: H, frameRate: FPS }, fastStart: "in-memory" });
  let failed = null;
  const encoder = new VideoEncoder({ output: (chunk, meta) => muxer.addVideoChunk(chunk, meta), error: (e) => { failed = e; } });
  encoder.configure({ codec: "avc1.640028", width: W, height: H, bitrate: BITRATE, framerate: FPS, latencyMode: "quality" });

  const FADE_S = 0.35;
  const END_S = 3.6;
  const clamp = (v) => Math.max(0, Math.min(1, v));
  let n = 0;
  const push = async () => {
    const frame = new VideoFrame(canvas, { timestamp: (n * 1e6) / FPS, duration: 1e6 / FPS });
    encoder.encode(frame, { keyFrame: n % (FPS * 2) === 0 });
    frame.close();
    n++;
    while (encoder.encodeQueueSize > 8) await new Promise((r) => setTimeout(r, 4));
    if (failed) throw failed;
  };
  const caption = (text, alpha, phone) => {
    ctx.globalAlpha = alpha;
    ctx.font = "800 64px Shoulders";
    if (phone) {
      const words = text.toUpperCase().split(" ");
      const lines = [""];
      for (const w of words) { const next = `${lines.at(-1)} ${w}`.trim(); if (ctx.measureText(next).width * 1.9 > 760) lines.push(w); else lines[lines.length - 1] = next; }
      ctx.font = "800 122px Shoulders";
      ctx.fillStyle = "#e8edf2";
      lines.forEach((line, i) => ctx.fillText(line, 190, 540 + (i - (lines.length - 1) / 2) * 118 + 42));
    } else {
      const shade = ctx.createLinearGradient(0, H - 260, 0, H);
      shade.addColorStop(0, "rgba(7,9,11,0)");
      shade.addColorStop(0.6, "rgba(7,9,11,.88)");
      shade.addColorStop(1, "rgba(7,9,11,.97)");
      ctx.fillStyle = shade;
      ctx.fillRect(0, H - 260, W, 260);
      ctx.fillStyle = "#e8edf2";
      ctx.fillText(text.toUpperCase(), 76, H - 58);
    }
    ctx.globalAlpha = 1;
  };

  for (const scene of cut) {
    let shown = -1;
    let picture = null;
    for (let i = 0; i < scene.lengthS * FPS; i++) {
      const s = i / FPS;
      let next = Math.max(0, shown);
      while (next + 1 < scene.shots.length && scene.shots[next + 1].s <= s) next++;
      if (next !== shown) { picture?.close(); picture = await createImageBitmap(await (await fetch(scene.shots[next].file)).blob()); shown = next; }
      ctx.fillStyle = "#07090b";
      ctx.fillRect(0, 0, W, H);
      if (scene.phone) {
        const h = 960; const w = (h * picture.width) / picture.height; const x = 1240; const y = 60;
        ctx.save();
        ctx.beginPath(); ctx.roundRect(x - 12, y - 12, w + 24, h + 24, 62); ctx.fillStyle = "#1b2127"; ctx.fill();
        ctx.beginPath(); ctx.roundRect(x, y, w, h, 50); ctx.clip();
        ctx.drawImage(picture, x, y, w, h);
        ctx.restore();
      } else ctx.drawImage(picture, 0, 0, W, H);
      scene.captions.forEach((c, k) => {
        const until = scene.captions[k + 1]?.s ?? scene.lengthS;
        const alpha = clamp((s - c.s) / 0.3) * clamp((until - s) / 0.3);
        if (alpha > 0) caption(c.text, alpha, scene.phone);
      });
      const dark = 1 - clamp(s / FADE_S) * clamp((scene.lengthS - s) / FADE_S);
      if (dark > 0) { ctx.fillStyle = `rgba(7,9,11,${dark})`; ctx.fillRect(0, 0, W, H); }
      await push();
    }
    picture?.close();
  }
  for (let i = 0; i < END_S * FPS; i++) {
    const s = i / FPS;
    const alpha = clamp(s / 0.5) * clamp((END_S - s) / 0.4);
    ctx.fillStyle = "#07090b"; ctx.fillRect(0, 0, W, H);
    ctx.globalAlpha = alpha;
    ctx.fillStyle = "#d4ff3a"; ctx.font = "800 250px Shoulders"; ctx.fillText("REDLINE", 190, 590);
    ctx.fillStyle = "#e8edf2"; ctx.font = "500 44px Geist"; ctx.fillText("Know who to talk to.", 196, 680);
    ctx.fillStyle = "#93a0ab"; ctx.font = "400 26px Geist"; ctx.fillText("The squad is fictional. Match movement: SkillCorner open data (MIT).", 196, 950);
    ctx.globalAlpha = 1;
    await push();
  }
  await encoder.flush();
  muxer.finalize();
  // Hand the file over in pieces: one huge string would be too much for the bridge between browser and script.
  window.videoBytes = new Uint8Array(target.buffer);
  return { bytes: window.videoBytes.length, seconds: n / FPS };
}, { cut, FPS, BITRATE, fonts: [["Shoulders", font("big-shoulders-display", 800), "800"], ["Geist", font("geist-sans", 500), "500"], ["Geist", font("geist-sans", 400), "400"]] });

const PIECE = 3 * 1024 * 1024;
const pieces = [];
for (let at = 0; at < video.bytes; at += PIECE) {
  pieces.push(Buffer.from(await editor.evaluate(([from, size]) => {
    let text = "";
    const part = window.videoBytes.subarray(from, from + size);
    for (let i = 0; i < part.length; i += 32768) text += String.fromCharCode(...part.subarray(i, i + 32768));
    return btoa(text);
  }, [at, PIECE]), "base64"));
}
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, Buffer.concat(pieces));
await browser.close();
server.close();
rmSync(frames, { recursive: true, force: true });
console.log(`saved ${OUT}: ${video.seconds.toFixed(0)} s, ${(video.bytes / 1024 / 1024).toFixed(1)} MB`);
