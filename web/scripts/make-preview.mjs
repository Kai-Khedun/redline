// Makes the two pictures other apps show for Redline, from the app itself:
//   public/preview.jpg   the card in WhatsApp, LinkedIn and so on when somebody shares the link (1200 × 630)
//   public/icon-180.png  the icon on an iPhone's home screen, which can't show an SVG
// Run it with the demo up: node scripts/make-preview.mjs
import { chromium } from "@playwright/test";

const BASE = process.env.BASE_URL ?? "http://localhost:8090";
/** The moment the attack reaches the box and the fast runners' trails light up (ms after opening). */
const ATTACK_MS = 10_000;

const browser = await chromium.launch({ channel: "msedge", args: ["--enable-gpu", "--ignore-gpu-blocklist", "--use-angle=default"] });
const film = await browser.newPage({ viewport: { width: 1200, height: 630 } });
await film.goto(BASE);
// A picture can't be clicked: leave out everything that looks as if it could.
await film.addStyleTag({ content: "header nav, header a:not(:first-child), main a, main button, .film-rail { visibility: hidden !important }" });
await film.waitForTimeout(ATTACK_MS);
await film.screenshot({ path: "public/preview.jpg", type: "jpeg", quality: 82 });

const icon = await browser.newPage({ viewport: { width: 180, height: 180 } });
await icon.setContent(`<body style="margin:0;background:#07090b"><img src="${BASE}/icon.svg" width="180" height="180" style="display:block"></body>`);
await icon.waitForTimeout(300);
await icon.screenshot({ path: "public/icon-180.png" });
await browser.close();
console.log("saved public/preview.jpg and public/icon-180.png");
