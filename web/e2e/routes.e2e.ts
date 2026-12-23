import { expect, test } from "@playwright/test";
import { apiGet, expectAccessible, signIn, watchErrors } from "./support";

// One smoke test per main route: the page loads signed in as the right role, shows its main heading, logs no errors,
// and passes axe's WCAG 2.1 A/AA checks. Ids come from the API, never hard-coded.

const SIPHO = "Sipho Ndlovu";

test("landing page: every scene, and the way in", async ({ page }) => {
  const errors = watchErrors(page);
  await page.emulateMedia({ reducedMotion: "reduce" }); // words fade with the scroll otherwise, which axe reads as low contrast
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1, name: /know who to talk to/i })).toBeVisible();
  for (const scene of [/every dot is a person/i, /metres|m in 36 seconds/i, /a lot, for him/i, /two people to talk to/i, /some things stay private/i, /now be the dot/i]) {
    const heading = page.getByRole("heading", { level: 2, name: scene });
    await heading.scrollIntoViewIfNeeded();
    await expect(heading).toBeVisible();
  }
  // Who sees what: the coach never gets the morning answers, the physio does.
  const answers = page.getByRole("listitem").filter({ hasText: "His answers each morning" });
  await expect(answers).toContainText("private");
  await page.getByRole("button", { name: "Physio" }).click();
  await expect(answers).toContainText("visible");
  await expectAccessible(page);
  await page.getByRole("link", { name: "Sign in" }).first().click();
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("the demo opens at the top of Today, even from the end of the landing page", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("heading", { name: /now be the dot/i }).scrollIntoViewIfNeeded();
  await page.getByRole("button", { name: "Open the demo" }).last().click();
  await expect(page.getByRole("heading", { level: 1, name: /^Talk to/ })).toBeInViewport();
  expect(await page.evaluate(() => scrollY)).toBe(0);
  // Going to another page starts at its top as well.
  await page.evaluate(() => scrollTo(0, 600));
  await page.getByRole("link", { name: "Data trust" }).click();
  await expect(page).toHaveURL(/data-trust$/);
  await expect.poll(() => page.evaluate(() => scrollY)).toBe(0);
});

test("a page that needs a sign-in asks for one, then opens", async ({ page }) => {
  await page.goto("/planner");
  await expect(page).toHaveURL(/\/login$/);
  await page.getByRole("button", { name: /Head of Performance/ }).click();
  await expect(page).toHaveURL(/\/planner$/);
});

test("your run: the sample plays in the stadium without an account", async ({ page }) => {
  const errors = watchErrors(page);
  await page.goto("/run");
  await expectAccessible(page);
  await page.getByRole("button", { name: "Try the sample run" }).click();
  await expect(page.getByRole("heading", { name: "Sample run" })).toBeVisible();
  await page.getByRole("button", { name: "Your fastest 5 seconds" }).click();
  await expect(page.getByRole("button", { name: "Follow" })).toHaveAttribute("aria-pressed", "true");
  await expectAccessible(page);
  expect(errors.filter((e) => !/WebGL|GPU/i.test(e))).toEqual([]);
});

test("live: a phone scans in, moves, and shows up on the big screen", async ({ page, browser }) => {
  await signIn(page, "Coach");
  await page.goto("/live");
  await expectAccessible(page);
  await page.getByRole("button", { name: "Start a live session" }).click();
  const link = await page.getByText(/\/track\/[A-Z0-9]{6}/).textContent();
  const code = link!.match(/track\/([A-Z0-9]{6})/)![1]!;

  const context = await browser.newContext({
    viewport: { width: 390, height: 844 }, permissions: ["geolocation"], geolocation: { latitude: -29.8285, longitude: 31.0304, accuracy: 5 },
    ...(test.info().project.use.baseURL ? { baseURL: test.info().project.use.baseURL } : {}),
  });
  const phone = await context.newPage();
  await phone.goto(`/track/${code}`);
  await phone.getByLabel("Name on the screen").fill("Kai");
  await expectAccessible(phone);
  await expect(page.getByText("Kai")).toHaveCount(0); // nothing is shared before Start
  await phone.getByRole("checkbox", { name: /18 or older/ }).check();
  await phone.getByRole("button", { name: /Share my location/ }).click();
  for (let i = 1; i <= 6; i++) {
    await phone.waitForTimeout(700);
    await context.setGeolocation({ latitude: -29.8285 + i * 0.00003, longitude: 31.0304, accuracy: 5 });
  }
  const row = page.getByRole("list", { name: "Runners" }).getByRole("button", { name: /Kai/ });
  await expect(row).toContainText("±5 m");
  await expect(row).toContainText(/[1-9]\d* m/);
  await expectAccessible(page);
  await phone.getByRole("button", { name: "Stop sharing" }).click();
  await expect(row).toHaveCount(0); // gone from the screen at once
  await expect(phone.getByText(/Your dot and track are deleted/)).toBeVisible();
  await context.close();
  await page.getByRole("button", { name: "End session" }).click();
  await expect(page.getByRole("button", { name: "Start a live session" })).toBeVisible();
});

test("plain words first, science one switch away", async ({ page }) => {
  await signIn(page, "HeadOfPerformance");
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1, name: "Talk to Thabo and Sipho" })).toBeVisible();
  await expect(page.getByRole("main")).not.toContainText(/EWMA|AU\b|z-score/);
  await page.getByRole("button", { name: "Science" }).click();
  await expect(page.getByRole("main")).toContainText("EWMA");
  await expectAccessible(page);
  await page.getByRole("button", { name: "Plain" }).click();
  // The player's dot carries over to their page.
  await page.getByRole("link", { name: /Sipho Ndlovu/ }).first().click();
  await expect(page.getByRole("heading", { name: "Sipho Ndlovu" })).toBeVisible();
  await expect(page.getByText("Talk to Sipho today")).toBeVisible();
  await page.getByRole("button", { name: /Jumping 4.5% lower than in recent tests/ }).click();
  await expect(page.getByRole("tab", { name: "Jump tests" })).toHaveAttribute("aria-selected", "true");
});

test("today (head of performance)", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1, name: /^Talk to/ })).toBeVisible();
  await expect(page.getByRole("link", { name: /Sipho Ndlovu, CM: Flag/ })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("today (coach) shows no readiness index", async ({ page }) => {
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

test("match replay", async ({ page }) => {
  const errors = watchErrors(page);
  const token = await signIn(page, "Coach");
  const replays = await apiGet<{ sessionId: number }[]>(page, token, "/api/pulse");
  await page.goto(`/pulse/${replays[0]!.sessionId}`);
  await expect(page.getByRole("heading", { name: "Match replay" })).toBeVisible();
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
  await expect(page.getByRole("heading", { level: 1, name: /^Talk to/ })).toBeVisible();
  // The KPI shows its real value at once (no count-up from 0).
  await page.getByRole("button", { name: "Science" }).click();
  await expect(page.getByText("23 of 25 available")).toBeVisible();
  const availability = page.locator("dl > div", { hasText: "23 of 25 available" });
  await expect(availability).toContainText("92%", { timeout: 500 });
  // No endless animation (the flagged orbs' pulse, the card's sheen) runs.
  const endless = await page.evaluate(() =>
    document.getAnimations().filter((a) => a.playState === "running" && a.effect?.getComputedTiming().iterations === Infinity).length);
  expect(endless).toBe(0);
});
