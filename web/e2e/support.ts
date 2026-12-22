import AxeBuilder from "@axe-core/playwright";
import { expect, type Page } from "@playwright/test";

/** Signs in through the demo endpoint and puts the session where the web app keeps it (localStorage). */
export async function signIn(page: Page, role: string, athleteId?: number) {
  const response = await page.request.post("/api/auth/demo", { data: { role, athleteId } });
  expect(response.ok()).toBe(true);
  const s = (await response.json()) as { accessToken: string; expiresUtc: string; role: string; athleteId: number | null; displayName: string; isDemo: boolean };
  const stored = JSON.stringify({
    state: { token: s.accessToken, expiresUtc: s.expiresUtc, role: s.role, athleteId: s.athleteId ?? null, displayName: s.displayName, isDemo: s.isDemo },
    version: 2,
  });
  await page.addInitScript((value) => window.localStorage.setItem("redline.session", value), stored);
  return s.accessToken;
}

/** An API call with a token (for looking up ids the pages need). */
export async function apiGet<T>(page: Page, token: string, path: string): Promise<T> {
  const response = await page.request.get(path, { headers: { Authorization: `Bearer ${token}` } });
  expect(response.ok(), `${path}: ${response.status()}`).toBe(true);
  return (await response.json()) as T;
}

/** Collects console errors and failed requests while a page is open. */
export function watchErrors(page: Page) {
  const errors: string[] = [];
  page.on("console", (m) => {
    if (m.type() === "error") errors.push(m.text());
  });
  page.on("pageerror", (e) => errors.push(e.message));
  return errors;
}

/**
 * Runs axe (WCAG 2.0/2.1 A and AA rules) on the page and fails on any violation, listing each with its elements.
 * The 3D pitch canvas is excluded: WebGL content can't be checked by axe (its 2D view and the meters table can).
 */
export async function expectAccessible(page: Page) {
  // Let entrance animations finish first: a half-faded element would fail the contrast check for the wrong reason.
  await page.waitForFunction(() =>
    document.getAnimations().every((a) => a.playState !== "running" || a.effect?.getComputedTiming().iterations === Infinity));
  const results = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).exclude("canvas").analyze();
  const summary = results.violations.map((v) => `${v.id} (${v.impact}): ${v.help}\n  ${v.nodes.slice(0, 5).map((n) => n.target.join(" ")).join("\n  ")}`);
  expect(summary, summary.join("\n")).toEqual([]);
}
