import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import type { NavSyncOverviewDto } from "@/lib/types";

/**
 * `true` while `loadNavSyncOverview` returns the sample fixture. The page then shows the "Sample data" banner and
 * hides the "Updated" time, so fake data is never mistaken for real. Set it to `false` (or delete it, with the
 * banner) when the loader calls `GET /api/nav-sync`.
 */
export const NAV_SYNC_IS_SAMPLE = true;

/** How long the fake backend "takes", so the loading state is visible. */
export const NAV_SYNC_FAKE_DELAY_MS = 400;

/**
 * Loads the NAV Sync overview (C# `NavSyncOverviewDto`).
 *
 * **Fake for now:** resolves the sample fixture after a short delay, because `GET /api/nav-sync` isn't
 * connected yet. When it is, replace the body with `fetch(`${API_URL}/api/nav-sync`, { signal, cache: "no-store" })`
 * in `lib/api.ts` style. The signature stays the same, so no caller changes.
 *
 * Aborting rejects with `signal.reason`, like `fetch` does.
 */
export function loadNavSyncOverview(signal?: AbortSignal): Promise<NavSyncOverviewDto> {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) {
      reject(signal.reason);
      return;
    }

    const onAbort = () => {
      clearTimeout(timer);
      reject(signal?.reason);
    };

    const timer = setTimeout(() => {
      signal?.removeEventListener("abort", onAbort);
      resolve(structuredClone(navSyncOverviewFixture));
    }, NAV_SYNC_FAKE_DELAY_MS);

    signal?.addEventListener("abort", onAbort, { once: true });
  });
}
