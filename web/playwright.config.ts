import { defineConfig } from "@playwright/test";

// End-to-end smoke + accessibility tests (brief §13: one Playwright test per main route) against a running stack:
// the docker compose demo by default (http://localhost:8090), or E2E_BASE_URL. Locally they use the installed Edge
// (no browser download); CI installs Chromium (E2E_BROWSER unset there → Playwright's own Chromium).
export default defineConfig({
  testDir: "e2e",
  testMatch: "**/*.e2e.ts",
  timeout: 60_000,
  retries: process.env.CI ? 1 : 0,
  workers: 1, // two pages of live graphics at once slow each other down enough to time out
  reporter: process.env.CI ? "list" : [["list"]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? "http://localhost:8090",
    channel: process.env.CI ? undefined : (process.env.E2E_BROWSER ?? "msedge"),
    viewport: { width: 1366, height: 900 },
    actionTimeout: 15_000, // a click that can't happen fails quickly instead of using up the whole test timeout
    trace: "retain-on-failure",
    // Draw with the real graphics card, as a visitor's browser does. CI machines have none, so they draw in software.
    launchOptions: { args: process.env.CI ? [] : ["--enable-gpu", "--ignore-gpu-blocklist", "--use-angle=default"] },
  },
});
