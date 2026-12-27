import { expect, test, type Page } from "@playwright/test";

// The 3-minute demo (docs/DEMO_SCRIPT.md, brief §15) walked through click by click, as a presenter would do it.
// It proves every step works on the running stack and reports how long each one took without pauses for talking.
// Note: step 6 mints Kayden's card, so on a second run his card is already minted (the step accepts both).

test.setTimeout(process.env.CI ? 240_000 : 90_000); // software graphics on CI are several times slower

const timings: { step: string; seconds: number }[] = [];
let stepStarted = 0;

function step(name: string) {
  const now = Date.now();
  const previous = timings[timings.length - 1];
  if (previous) {
    previous.seconds = (now - stepStarted) / 1000;
    console.log(`${previous.step.padEnd(36)} ${previous.seconds.toFixed(1)} s`);
  }
  timings.push({ step: name, seconds: 0 });
  stepStarted = now;
}

async function openPlayer(page: Page, name: RegExp) {
  await page.getByRole("navigation", { name: "Main" }).getByRole("link", { name: "Today" }).click();
  await page.getByRole("link", { name }).click();
}

test("the demo script runs end to end", async ({ page, browser }) => {
  // 1. Landing page, then Today (30 s): "Open the demo" signs in; the headline names Thabo and Sipho.
  step("1. Landing page and Today");
  await page.goto("/");
  await page.getByRole("button", { name: "Open the demo" }).first().click();
  await expect(page.getByRole("heading", { level: 1, name: /^Talk to/ })).toBeVisible();
  for (const name of ["Sipho", "Thabo", "Liam"]) await expect(page.getByRole("main").getByText(new RegExp(name)).first()).toBeVisible();

  // 2. The Why (40 s): Sipho's waterfall, his load spike, and the ⓘ drawer on acute vs chronic load.
  step("2. The Why (Sipho)");
  await page.getByRole("link", { name: /Sipho Ndlovu, CM: Flag/ }).click();
  await expect(page.getByRole("heading", { name: "Sipho Ndlovu" })).toBeVisible();
  await expect(page.getByText(/readiness index/i).first()).toBeVisible();
  await page.getByRole("button", { name: "Science" }).click();
  await page.getByRole("tab", { name: "Load" }).click();
  await page.getByRole("button", { name: "How is this calculated?" }).first().click();
  const drawer = page.getByRole("dialog");
  await expect(drawer.getByText("What this doesn't mean")).toBeVisible();
  await drawer.getByRole("button", { name: "Close" }).click();

  // 3. Wellness matters (20 s): Thabo's load is fine, his wellness and HRV are not.
  step("3. Wellness matters (Thabo)");
  await openPlayer(page, /Thabo Mkhize, ST: Flag/);
  await expect(page.getByRole("heading", { name: "Thabo Mkhize" })).toBeVisible();
  await page.getByRole("tab", { name: "Wellness & HRV" }).click();
  await expect(page.getByRole("tabpanel").or(page.locator("main")).getByText(/below/i).first()).toBeVisible();

  // 4. What-If Planner (30 s): the suggested lighter session for Sipho brings his projection back.
  step("4. What-If Planner");
  await page.getByRole("button", { name: "Plain" }).click();
  await page.getByRole("navigation", { name: "Main" }).getByRole("link", { name: "Week planner" }).click();
  await expect(page.getByRole("heading", { level: 1, name: /^More than usual for Sipho/ })).toBeVisible({ timeout: 15_000 });
  const apply = page.getByRole("button", { name: "Try it for Sipho" });
  await expect(apply).toBeEnabled({ timeout: 15_000 });
  await expect(page.getByText("Thursday, Saturday and Wednesday")).toBeVisible();
  await apply.click();
  await expect(page.getByText("Thursday, Saturday and Wednesday")).toHaveCount(0, { timeout: 10_000 }); // one step-up day fewer

  // 5. The Pulse (40 s): the match plays by itself; 4×, watch a hard stop, rank by fast running, follow a player.
  step("5. Match replay");
  await page.getByRole("navigation", { name: "Main" }).getByRole("link", { name: "Match replay" }).click();
  await expect(page.getByRole("button", { name: "Pause", exact: true })).toBeEnabled({ timeout: 20_000 });
  await page.getByRole("button", { name: "4×" }).click();
  await page.getByRole("button", { name: /^Hard stop minute/ }).first().click();
  await expect(page.getByRole("heading", { name: /so far$/ })).toBeVisible(); // that player's distance, zones and bursts
  await page.getByRole("button", { name: "Most fast running" }).click();
  const race = page.getByRole("region", { name: "Who has run the most" });
  await race.getByRole("listitem").first().getByRole("button").click();
  await expect(race.getByRole("listitem").getByRole("button", { pressed: true })).toHaveCount(1); // followed by the camera

  // 6. Onboarding (20 s): Kayden's invite on a phone, his last baseline test, then the Card Mint.
  step("6. Onboarding + Card Mint (Kayden)");
  await page.getByRole("navigation", { name: "Main" }).getByRole("link", { name: "Setup" }).click();
  const kaydenRow = page.getByRole("row", { name: /Kayden Moodley/ });
  await kaydenRow.getByRole("button", { name: "Invite link" }).click();
  const link = await page.getByRole("link", { name: /\/join\// }).first().getAttribute("href");
  const phone = await browser.newPage({ viewport: { width: 390, height: 844 }, baseURL: test.info().project.use.baseURL });
  await phone.goto(link!);
  await expect(phone.getByRole("navigation", { name: "Onboarding steps" })).toBeVisible();
  const mint = phone.getByRole("button", { name: "Mint my card" });
  const card = phone.getByRole("heading", { name: "Your Athlete Card" });
  const ift = phone.getByLabel(/Result \(km\/h\)/);
  // First run: one test is still open. Later runs: the card is ready to mint, or already minted.
  await expect(ift.or(mint).or(card).first()).toBeVisible();
  if (await ift.isVisible()) {
    await ift.fill("19.5");
    await phone.getByRole("button", { name: "Save tests" }).click();
    await expect(mint.or(card).first()).toBeVisible();
  }
  if (await mint.isVisible()) await mint.click();
  await expect(card).toBeVisible();
  await phone.close();

  // 7. Privacy flip (10 s): switch to Coach; the medical tab is gone and the API says 403.
  step("7. Privacy flip");
  await page.getByLabel("Demo role").selectOption("Coach");
  await expect(page.getByRole("heading", { level: 1, name: /^Talk to/ })).toBeVisible();
  await openPlayer(page, /Liam Petersen, RB/);
  await expect(page.getByRole("heading", { name: "Liam Petersen" })).toBeVisible();
  await expect(page.getByRole("tab", { name: "Medical" })).toHaveCount(0);
  const status = await page.evaluate(async () => {
    const s = JSON.parse(localStorage.getItem("redline.session") ?? "{}").state;
    const liam = location.pathname.split("/").pop();
    return (await fetch(`/api/athletes/${liam}/medical`, { headers: { Authorization: `Bearer ${s.token}` } })).status;
  });
  expect(status).toBe(403);
  step("end");
  timings.pop();

  const total = timings.reduce((sum, t) => sum + t.seconds, 0);
  console.log(`${"Total (clicks only, no talking)".padEnd(36)} ${total.toFixed(1)} s`);
  expect(total).toBeLessThan(180);
});
