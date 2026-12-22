import { expect, test } from "@playwright/test";
import { apiGet, expectAccessible, signIn, watchErrors } from "./support";

// One smoke test per main route: the page loads signed in as the right role, shows its main heading, logs no errors,
// and passes axe's WCAG 2.1 A/AA checks. Ids come from the API, never hard-coded.

const SIPHO = "Sipho Ndlovu";

test("sign-in page", async ({ page }) => {
  const errors = watchErrors(page);
  await page.goto("/");
  await expect(page).toHaveURL(/\/login$/);
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("command centre (head of performance)", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Command centre" })).toBeVisible();
  await expect(page.getByRole("link", { name: /Sipho Ndlovu, CM: Flag/ })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("command centre (coach) shows no readiness index", async ({ page }) => {
  await signIn(page, "Coach");
  await page.goto("/");
  await expect(page.getByRole("link", { name: /Sipho Ndlovu, CM: Flag/ })).toBeVisible();
  await expect(page.getByRole("link", { name: /index \d+/ })).toHaveCount(0);
  await expectAccessible(page);
});

test("player 360", async ({ page }) => {
  const errors = watchErrors(page);
  const token = await signIn(page, "HeadOfPerformance");
  const options = await apiGet<{ athletes: { id: number; name: string }[] }>(page, token, "/api/auth/options");
  const sipho = options.athletes.find((a) => a.name === SIPHO)!;
  await page.goto(`/players/${sipho.id}`);
  await expect(page.getByRole("heading", { name: SIPHO })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("the pulse", async ({ page }) => {
  const errors = watchErrors(page);
  const token = await signIn(page, "Coach");
  const replays = await apiGet<{ sessionId: number }[]>(page, token, "/api/pulse");
  await page.goto(`/pulse/${replays[0]!.sessionId}`);
  await expect(page.getByRole("heading", { name: "The Pulse" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Play", exact: true })).toBeEnabled({ timeout: 20_000 }); // the hub connected with the token
  await expectAccessible(page);
  expect(errors.filter((e) => !/WebGL|GPU/i.test(e))).toEqual([]);
});

test("what-if planner", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/planner");
  await expect(page.getByRole("heading", { name: /planner/i }).first()).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("return-to-play board (physio)", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "Physio");
  await page.goto("/rtp");
  await expect(page.getByRole("heading", { name: "Return to play" })).toBeVisible();
  await expect(page.getByText("Liam Petersen").first()).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("data trust", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/data-trust");
  await expect(page.getByRole("heading", { name: /data trust/i })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("weekly report", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/reports/weekly");
  await expect(page.getByRole("heading", { name: "Weekly report" })).toBeVisible();
  await expect(page.getByRole("heading", { name: "Return to play" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("staff setup", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/setup");
  await expect(page.getByRole("heading", { name: /setup/i }).first()).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("athlete app and privacy page (phone size)", async ({ page }) => {
  const errors = watchErrors(page);
  await page.setViewportSize({ width: 390, height: 844 });
  const token = await signIn(page, "HeadOfPerformance");
  const options = await apiGet<{ athletes: { id: number; name: string }[] }>(page, token, "/api/auth/options");
  const liam = options.athletes.find((a) => a.name === "Liam Petersen")!;
  await page.context().clearCookies();
  await signIn(page, "Athlete", liam.id);
  await page.goto("/me");
  await expect(page.getByRole("heading", { name: "Hi Liam" })).toBeVisible();
  await expect(page.getByText("My return to play")).toBeVisible();
  await expectAccessible(page);
  await page.goto("/me/privacy");
  await expect(page.getByRole("heading", { name: "My privacy" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("onboarding link (phone size)", async ({ page }) => {
  const errors = watchErrors(page);
  await page.setViewportSize({ width: 390, height: 844 });
  const token = await signIn(page, "HeadOfPerformance");
  const options = await apiGet<{ athletes: { id: number; name: string }[] }>(page, token, "/api/auth/options");
  const kayden = options.athletes.find((a) => a.name === "Kayden Moodley")!;
  const invite = await page.request.post("/api/onboarding/invite", { headers: { Authorization: `Bearer ${token}` }, data: { athleteId: kayden.id } });
  expect(invite.ok()).toBe(true);
  const { link } = (await invite.json()) as { link: string };
  await page.goto(link);
  await expect(page.getByRole("navigation", { name: "Onboarding steps" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("reduced motion: nothing keeps moving and numbers show straight away", async ({ page }) => {
  await page.emulateMedia({ reducedMotion: "reduce" });
  await signIn(page, "HeadOfPerformance");
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Command centre" })).toBeVisible();
  // The KPI shows its real value at once (no count-up from 0).
  await expect(page.getByText("23 of 25 available")).toBeVisible();
  const availability = page.locator("div.rounded-xl", { hasText: "23 of 25 available" });
  await expect(availability).toContainText("92%", { timeout: 500 });
  // No endless animation (the flagged orbs' pulse, the card's sheen) runs.
  const endless = await page.evaluate(() =>
    document.getAnimations().filter((a) => a.playState === "running" && a.effect?.getComputedTiming().iterations === Infinity).length);
  expect(endless).toBe(0);
});
