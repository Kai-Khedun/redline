import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

// The online copy (docs/ONLINE.md): plain files, no server. Build it, serve it, then:
//   E2E_ONLINE=1 E2E_BASE_URL=http://localhost:4173/redline/ npx playwright test online
test.skip(!process.env.E2E_ONLINE, "needs the online copy");

/** The engine downloads and starts the first time it is needed. Slow on a test machine. */
const ENGINE_START_MS = 20_000;

/** Anything the page complains about. Nothing is expected to go wrong here, not even a refused request. */
function complaints(page: Page): string[] {
  const seen: string[] = [];
  page.on("console", (m) => { if (m.type() === "error" && !/WebGL|GPU/i.test(m.text())) seen.push(m.text()); });
  page.on("pageerror", (e) => seen.push(e.message));
  page.on("response", (r) => { if (r.status() >= 400) seen.push(`${r.status()} ${r.url()}`); });
  return seen;
}

async function signIn(page: Page, role: RegExp | "athlete") {
  await page.goto("login");
  await page.getByRole("button", role === "athlete" ? { name: "Sign in as athlete" } : { name: role }).click();
  await expect(page).not.toHaveURL(/login/);
}

test("a stranger opens the demo, and every page opens from its own address", async ({ page }) => {
  const seen = complaints(page);
  await page.goto("");
  await page.getByRole("button", { name: "Open the demo" }).first().click();
  await expect(page.getByRole("heading", { level: 1, name: /Talk to/ })).toBeVisible();
  await expect(page.getByText("Public demo", { exact: true })).toBeVisible();
  for (const path of ["planner", "rtp", "pulse", "run", "live", "reports/weekly", "data-trust", "setup", "players/13", "players/8"]) {
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible({ timeout: ENGINE_START_MS });
    await expect(page.locator("[data-loading]")).toHaveCount(0, { timeout: ENGINE_START_MS });
    await expect(page.getByText("Couldn't load this")).toHaveCount(0);
  }
  expect(seen).toEqual([]);
});

test("the planner works a changed week out in the browser", async ({ page }) => {
  const seen = complaints(page);
  await signIn(page, /Head of Performance/);
  await page.goto("planner");
  await expect(page.getByRole("heading", { level: 1, name: /^More than usual for Sipho/ })).toBeVisible({ timeout: ENGINE_START_MS });
  // Three days over the marker, one fewer once the suggested change is applied: a new answer, not a recorded one.
  await expect(page.getByText("Thursday, Saturday and Wednesday")).toBeVisible();
  await page.getByRole("button", { name: "Try it for Sipho" }).click();
  await expect(page.getByText("Thursday, Saturday and Wednesday")).toHaveCount(0, { timeout: ENGINE_START_MS });
  expect(seen).toEqual([]);
});

test("the match plays, jumps and pauses", async ({ page }) => {
  const seen = complaints(page);
  await signIn(page, /Coach/);
  await page.goto("pulse");
  // It starts by itself, like any video you open.
  const pause = page.getByRole("button", { name: "Pause", exact: true });
  await expect(pause).toBeVisible({ timeout: ENGINE_START_MS });
  const clock = page.getByRole("slider", { name: "Replay position" });
  const at = async () => Number(await clock.inputValue());
  const before = await at();
  await expect.poll(at, { timeout: 15_000 }).toBeGreaterThan(before);
  await page.getByRole("button", { name: /^Hard stop minute/ }).last().click();
  await expect.poll(at, { timeout: 15_000 }).toBeGreaterThan(before + 60);
  await pause.click();
  await expect(page.getByRole("button", { name: "Play", exact: true })).toBeVisible();
  expect(seen).toEqual([]);
});

test("a visitor's own run is read on their device", async ({ page }) => {
  const seen = complaints(page);
  await page.goto("run");
  await page.getByRole("button", { name: "Try the sample run" }).click();
  await expect(page.getByRole("heading", { name: "Sample run" })).toBeVisible({ timeout: ENGINE_START_MS });
  expect(seen).toEqual([]);
});

test("a coach still can't read health answers, and nothing is saved", async ({ page }) => {
  await signIn(page, /Coach/);
  await page.goto("rtp");
  await expect(page.getByRole("heading", { level: 1, name: "Return to play" })).toBeVisible();
  await expect(page.getByText("Not available for your role")).toBeVisible();
  await signOutAndIn(page);
  await expect(page.getByText(/saving is switched off/)).toBeVisible();
});

async function signOutAndIn(page: Page) {
  await page.getByRole("button", { name: "Sign out" }).click();
  await signIn(page, "athlete");
  await expect(page).toHaveURL(/\/me$/);
}

test("an address that doesn't exist says so, and the pages stay accessible", async ({ page }) => {
  await signIn(page, /Physio/);
  for (const path of ["live", "nowhere"]) {
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations.map((v) => v.id)).toEqual([]);
  }
});
