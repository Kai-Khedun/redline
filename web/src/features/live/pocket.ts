/** One position as the phone measured it. */
export interface Fix { latitude: number; longitude: number; accuracyM: number; timeMs: number }

/** How long a phone keeps its positions while it has no connection. The server waits for it just as long (LiveSession.WaitForReturn). */
export const WAIT_MS = 120_000;

/**
 * The positions measured while there was no connection, oldest first. Only the last two minutes are kept, only in the
 * page's memory, and they are gone when they have been sent or the page is closed.
 */
export class Pocket {
  private fixes: Fix[] = [];

  get size() { return this.fixes.length; }

  put(...more: Fix[]) {
    const all = [...this.fixes, ...more].sort((a, b) => a.timeMs - b.timeMs);
    const newest = all[all.length - 1]?.timeMs ?? 0;
    this.fixes = all.filter((f) => newest - f.timeMs <= WAIT_MS);
  }

  /** Everything in it. The pocket is empty afterwards. */
  empty(): Fix[] {
    const all = this.fixes;
    this.fixes = [];
    return all;
  }
}

/** When to try again after a dropped connection: soon at first, then every five seconds, and never past the waiting time. */
export function retryAfterMs(tries: number, elapsedMs: number): number | null {
  return elapsedMs < WAIT_MS ? Math.min(5000, 500 * 2 ** tries) : null;
}
