import { expect, test } from "@playwright/test";

// The public demo (docker-compose.public.yml), as a stranger sees it. Runs only when E2E_BASE_URL points at one:
//   E2E_PUBLIC=1 E2E_BASE_URL=https://localhost:9443 npx playwright test public
test.skip(!process.env.E2E_PUBLIC, "needs the public demo stack");
test.use({ ignoreHTTPSErrors: true }); // on this computer the certificate is Caddy's own

/** Anything the page complains about, such as a file its own security rules blocked. */
function complaints(page: import("@playwright/test").Page): string[] {
  const seen: string[] = [];
  page.on("console", (m) => { if (m.type() === "error" && !/403|WebGL|GPU|SSL certificate/i.test(m.text())) seen.push(m.text()); });
  page.on("pageerror", (e) => seen.push(e.message));
  return seen;
}

test("a stranger can open the demo and look around", async ({ page }) => {
  const seen = complaints(page);
  await page.goto("/");
  await page.getByRole("button", { name: "Open the demo" }).first().click();
  await expect(page.getByRole("heading", { level: 1, name: /Talk to/ })).toBeVisible();
  await expect(page.getByText("Public demo", { exact: true })).toBeVisible();
  for (const path of ["/planner", "/rtp", "/pulse", "/reports/weekly", "/data-trust", "/setup", "/players/13"]) {
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await expect(page.locator("[data-loading]")).toHaveCount(0);
  }
  expect(seen).toEqual([]);
});

test("their own run plays, and the live stage opens", async ({ page }) => {
  const seen = complaints(page);
  await page.goto("/run");
  await page.getByRole("button", { name: "Try the sample run" }).click();
  await expect(page.getByRole("heading", { name: "Sample run" })).toBeVisible();
  await page.goto("/login");
  await page.getByRole("button", { name: /Coach/ }).click();
  await expect(page).toHaveURL(/\/$/);
  await page.goto("/live");
  await page.getByRole("button", { name: /Start/ }).click();
  await expect(page.getByText(/^[A-Z2-9]{6}$/)).toBeVisible();
  expect(seen).toEqual([]);
});

test("what a stranger enters is not saved, and the page says so", async ({ page }) => {
  await page.goto("/login");
  await page.getByRole("button", { name: "Sign in as athlete" }).click();
  await expect(page).toHaveURL(/\/me$/);
  await expect(page.getByText(/saving is switched off/)).toBeVisible();
  const answer = await page.evaluate(async () => {
    const token = JSON.parse(localStorage["redline.session"]).state.token as string;
    const response = await fetch("/api/checkins/wellness", { method: "POST", headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" }, body: "{}" });
    return response.status;
  });
  expect(answer).toBe(403);
});
