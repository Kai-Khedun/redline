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
  await expect(page.getByRole("contentinfo")).toContainText("Built by Kai Khedun");
  await expect(page.getByRole("link", { name: "Kai-Khedun on GitHub" })).toHaveAttribute("href", "https://github.com/Kai-Khedun");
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
  await page.getByRole("link", { name: "Weekly report" }).click();
  await expect(page).toHaveURL(/weekly$/);
  await expect.poll(() => page.evaluate(() => scrollY)).toBe(0);
});

test("a page that needs a sign-in asks for one, then opens", async ({ page }) => {
  await page.goto("/planner");
  await expect(page).toHaveURL(/\/login$/);
  await page.getByRole("button", { name: /Head of Performance/ }).click();
  await expect(page).toHaveURL(/\/planner$/);
});

test("a demo player whose sign-in has ended is back at the front door, not stuck at the sign-in page", async ({ page }) => {
  await page.goto("/login");
  await page.evaluate(() => {
    const state = { token: "no longer good", expiresUtc: "2099-01-01T00:00:00Z", role: "Athlete", athleteId: 8, displayName: "Liam", isDemo: true };
    localStorage["redline.session"] = JSON.stringify({ state, version: 2 });
  });
  await page.goto("/");
  await expect(page.getByRole("button", { name: "Open the demo" }).first()).toBeVisible();
  await expect(page).toHaveURL(/\/$/);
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
  // Under 18, the parent or guardian says yes on the phone first; a yes for one age never counts for the other.
  await phone.getByRole("radio", { name: "Under 18" }).check();
  await expect(phone.getByRole("checkbox", { name: /parent or guardian/ })).not.toBeChecked();
  await expectAccessible(phone);
  await phone.getByRole("radio", { name: "18 or older" }).check();
  await phone.getByRole("button", { name: /Share my location/ }).click();
  for (let i = 1; i <= 6; i++) {
    await phone.waitForTimeout(700);
    await context.setGeolocation({ latitude: -29.8285 + i * 0.00003, longitude: 31.0304, accuracy: 5 });
  }
  const row = page.getByRole("list", { name: "Runners" }).getByRole("button", { name: /Kai/ });
  await expect(row).toContainText("±5 m");
  await expect(row).toContainText(/[1-9]\d* m/);
  await expectAccessible(page);

  // The signal drops: both screens say so, and the same dot carries on when it is back.
  await context.setOffline(true);
  await expect(phone.getByText(/^No connection/)).toBeVisible({ timeout: 20_000 });
  await context.setGeolocation({ latitude: -29.8285 + 7 * 0.00003, longitude: 31.0304, accuracy: 5 });
  await expect(row).toContainText("no signal", { timeout: 20_000 });
  await context.setOffline(false);
  await expect(phone.getByText(/^No connection/)).toHaveCount(0, { timeout: 20_000 });
  await expect(row).toContainText("±5 m");
  await expect(row).toHaveCount(1);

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

test("your line: one picture per player, and words instead of health numbers for a coach", async ({ page }) => {
  await signIn(page, "HeadOfPerformance");
  await page.goto("/");
  // Today opens with the line of the first player to talk to; choosing the other one shows theirs.
  await expect(page.getByRole("img", { name: /below the usual range/ })).toBeVisible();
  await page.getByRole("group", { name: "Whose line to show" }).getByRole("button", { name: /Sipho Ndlovu/ }).click();
  await expect(page.getByText(/^Sipho Ndlovu, /)).toBeVisible();
  await page.getByRole("link", { name: "Open Sipho's page" }).click();
  // On the player's page each area has its own line, and choosing one opens its charts too.
  const picture = page.getByRole("img", { name: /usual range/ });
  await page.getByRole("button", { name: /Training about 1\.\d times the usual amount/ }).click();
  await expect(picture).toHaveAccessibleName(/^Training about/);
  await expect(page.getByRole("tab", { name: "Training" })).toHaveAttribute("aria-selected", "true");
  await expectAccessible(page);

  await signIn(page, "Coach");
  await page.goto("/");
  await expect(page.getByRole("img", { name: /^Jumping/ })).toBeVisible(); // jumps are performance data
  await page.getByRole("link", { name: "Open Thabo's page" }).click();
  await page.getByRole("button", { name: /Morning answers lower than usual/ }).click();
  await expect(page.getByText(/only the player and the performance and medical staff can see one/)).toBeVisible();
  await expect(page.getByRole("img", { name: /usual range/ })).toHaveCount(0);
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
  await expect(page.getByRole("button", { name: "Pause", exact: true })).toBeEnabled({ timeout: 20_000 }); // connected, and playing by itself
  await expect(page.getByRole("list").getByRole("button", { name: /Sipho|Thabo|Ricardo/ }).first()).toBeVisible(); // the race has started
  await page.getByRole("button", { name: "Pause", exact: true }).click();
  await expect(page.getByRole("button", { name: "Play", exact: true })).toBeVisible();
  await expectAccessible(page);
  expect(errors.filter((e) => !/WebGL|GPU/i.test(e))).toEqual([]);
});

test("what-if planner", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/planner");
  await expect(page.getByRole("heading", { level: 1, name: "More than usual for Sipho, Dylan and Pieter" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Play the week" })).toBeVisible({ timeout: 15_000 }); // the week has played through once
  await expectAccessible(page);

  // An easier Tuesday and Wednesday for everyone, set from the keyboard: the headline answers.
  for (const day of [/^Tue/, /^Wed/]) {
    const bar = page.getByRole("slider", { name: day });
    await bar.focus();
    for (let i = 0; i < 9; i++) await page.keyboard.press("ArrowDown");
  }
  await expect(page.getByRole("heading", { level: 1 })).not.toHaveText("More than usual for Sipho, Dylan and Pieter", { timeout: 10_000 });
  await page.getByRole("button", { name: "Science" }).click();
  await expect(page.getByRole("heading", { name: "Projections" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("return-to-play board (physio)", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "Physio");
  await page.goto("/rtp");
  await expect(page.getByRole("heading", { level: 1, name: /on the way back/ })).toBeVisible();
  await expect(page.getByRole("heading", { name: "Liam Petersen" })).toBeVisible();
  await expectAccessible(page);
  await page.getByRole("button", { name: "Science" }).click();
  await expect(page.getByRole("heading", { name: "Return to play" })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("data trust", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/data-trust");
  await expect(page.getByRole("heading", { level: 1, name: /gaps/ })).toBeVisible();
  await expectAccessible(page);
  await page.getByRole("button", { name: "Science" }).click();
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
  await expect(page.getByRole("heading", { level: 1, name: /set up/i })).toBeVisible();
  await expectAccessible(page);
  expect(errors).toEqual([]);
});

test("setup: a squad's vest file is read, checked, imported and undone", async ({ page }) => {
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/setup?tab=vests");
  await page.getByRole("button", { name: "Try it with a simulated squad" }).click();
  const recordings = page.getByRole("list", { name: "Recordings" }).getByRole("listitem");
  await expect(recordings).toHaveCount(8, { timeout: 20_000 });
  await expect(page.getByText(/These recordings are simulated/)).toBeVisible();
  await expect(recordings.getByText(/Short gaps in the signal/)).toHaveCount(1);
  // Seven vests are known; the last one isn't, so it waits until somebody says who wore it.
  await expect(page.getByRole("button", { name: "Import 7 players" })).toBeEnabled();
  await expect(recordings.nth(7)).toContainText("Choose who wore it.");
  const first = await recordings.nth(0).getByRole("combobox").inputValue();
  await recordings.nth(7).getByRole("combobox").selectOption(first);
  await expect(recordings.nth(7)).toContainText("This player is on two recordings.");
  await recordings.nth(0).getByRole("checkbox").uncheck();
  await expect(recordings.nth(7)).not.toContainText("This player is on two recordings.");
  await recordings.nth(7).getByRole("checkbox").uncheck();
  await page.getByRole("checkbox", { name: "Remember who wears which vest" }).uncheck(); // the demo's own vests stay as they are
  await expectAccessible(page);

  await page.getByRole("button", { name: "Import 6 players" }).click();
  await expect(page.getByRole("status").filter({ hasText: "6 players added to Training (simulated vests)" })).toBeVisible();
  await page.getByRole("button", { name: /^Undo/ }).first().click();
  await expectAccessible(page);
  await page.getByRole("button", { name: "Yes, undo it" }).click();
  await expect(page.getByText("Training (simulated vests)")).toHaveCount(0);
  expect(errors).toEqual([]);
});

test("live trackers: a key is made, its tracker shows up live, simulated vests join, the key is taken away", async ({ page, request }) => {
  test.slow(); // a whole live session, with the stadium drawn twice
  const errors = watchErrors(page);
  await signIn(page, "HeadOfPerformance");
  await page.goto("/setup?tab=trackers");
  const name = `Test ${Date.now()}`; // a stopped run may have left an older one behind
  await page.getByLabel("What does its sticker say?").fill(name);
  const wearer = page.getByLabel("Who wears it?");
  await wearer.selectOption({ index: 1 });
  const player = (await wearer.locator("option:checked").textContent())!;
  await page.getByRole("button", { name: "Make its key" }).click();
  const made = page.getByRole("status").filter({ hasText: "it isn't shown again" });
  const key = (await made.locator("code").first().textContent())!;
  expect(key).toMatch(/^rlt_[0-9a-f]{64}$/);
  await expectAccessible(page);

  await page.goto("/live");
  await page.getByRole("button", { name: "Start a live session" }).click();
  const send = (second: number) => request.post("/api/track", {
    headers: { "X-Tracker-Key": key },
    data: { fixes: Array.from({ length: 10 }, (_, i) => ({ t: second * 1000 + i * 100, lat: -29.8285 + (0.3 * (second * 10 + i)) / 111_195, lon: 31.0304, acc: 1.5 })) },
  });
  const runners = page.getByRole("list", { name: "Runners" }).getByRole("listitem");
  expect((await send(0)).status()).toBe(200);
  await page.waitForTimeout(500);
  await expect(runners).toHaveCount(0); // not until staff let trackers in
  await page.getByRole("switch", { name: /The club's trackers/ }).check();
  await expect.poll(async () => (await (await send(1)).json()).shown).toBe(true);
  for (let second = 2; second <= 12; second++) await send(second);
  await expect(runners.filter({ hasText: player })).toContainText(/3\d m/); // eleven seconds at 3 m/s
  await expect(runners.filter({ hasText: player })).toContainText(/1[01]\.\dkm\/h/);

  await page.getByRole("switch", { name: /Ten simulated vests/ }).check();
  await expect(runners).toHaveCount(11);
  await expect(runners.filter({ hasText: "Simulated" })).toHaveCount(10);
  await expectAccessible(page);
  await page.getByRole("switch", { name: /Ten simulated vests/ }).uncheck();
  await expect(runners).toHaveCount(1);
  await page.getByRole("button", { name: "End session" }).click();

  await page.goto("/setup?tab=trackers");
  await expect(page.getByText(key)).toHaveCount(0); // shown once
  await page.getByRole("button", { name: `Take its key away from ${name}` }).click();
  await expect(page.getByText(name)).toHaveCount(0);
  expect((await send(20)).status()).toBe(401);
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

test("planner on a phone: tapping a dot chooses that player, whoever's name is next to it", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await signIn(page, "HeadOfPerformance");
  await page.goto("/planner");
  await expect(page.getByRole("button", { name: "Play the week" })).toBeVisible({ timeout: 20_000 }); // the dots have settled
  const wrong = await page.evaluate(async () => {
    const dots = [...document.querySelectorAll<HTMLButtonElement>('ul[aria-label^="The squad"] button')];
    dots[0]!.scrollIntoView({ block: "center" });
    await Promise.all(document.getAnimations().filter((a) => a.effect?.getComputedTiming().iterations !== Infinity).map((a) => a.finished.catch(() => {})));
    return dots.filter((dot) => {
      const box = dot.getBoundingClientRect();
      return document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2)?.closest("button") !== dot;
    }).map((dot) => dot.textContent);
  });
  expect(wrong).toEqual([]);
});

test("staff can reach every page from a phone", async ({ page }) => {
  const errors = watchErrors(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await signIn(page, "HeadOfPerformance");
  await page.goto("/");
  const menu = page.getByRole("navigation", { name: "Main" });
  await menu.getByRole("link", { name: "Planner" }).click();
  await expect(page).toHaveURL(/planner$/);
  await menu.getByRole("button", { name: "More" }).click();
  await expectAccessible(page);
  await menu.getByRole("link", { name: "Return to play" }).click();
  await expect(page).toHaveURL(/rtp$/);
  await expect(menu.getByRole("link", { name: "Data trust" })).toHaveCount(0); // the menu closed behind us
  // Nothing is wider than the phone on any staff page.
  for (const path of ["/", "/planner", "/rtp", "/pulse", "/live", "/run", "/reports/weekly", "/data-trust", "/setup", "/players/13"]) {
    await page.goto(path);
    await expect(page.locator("main h1").first()).toBeVisible({ timeout: 15_000 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth), path).toBeLessThanOrEqual(0);
  }
  expect(errors.filter((e) => !/WebGL|GPU/i.test(e))).toEqual([]);
});

test("an unknown address says so and leads back", async ({ page }) => {
  await signIn(page, "Coach");
  await page.goto("/no-such-page");
  await expect(page.getByRole("heading", { level: 1, name: "Offside" })).toBeVisible();
  await expectAccessible(page);
  await page.getByRole("link", { name: "Back to Today" }).click();
  await expect(page.getByRole("heading", { level: 1, name: /^Talk to/ })).toBeVisible();
});
