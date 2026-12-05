import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import { NAV_SYNC_FAKE_DELAY_MS, loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";

describe("loadNavSyncOverview", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("resolves the sample overview after the fake delay", async () => {
    const promise = loadNavSyncOverview();
    let settled = false;
    void promise.then(() => (settled = true));

    await vi.advanceTimersByTimeAsync(NAV_SYNC_FAKE_DELAY_MS - 1);
    expect(settled).toBe(false);

    await vi.advanceTimersByTimeAsync(1);
    expect(settled).toBe(true);
    expect(await promise).toEqual(navSyncOverviewFixture);
  });

  it("hands out a copy, so a caller can't change the shared sample", async () => {
    const promise = loadNavSyncOverview();
    await vi.advanceTimersByTimeAsync(NAV_SYNC_FAKE_DELAY_MS);
    const overview = await promise;

    expect(overview).not.toBe(navSyncOverviewFixture);
    expect(overview.funds).not.toBe(navSyncOverviewFixture.funds);
  });

  it("rejects with the abort reason when aborted while waiting", async () => {
    const controller = new AbortController();
    const promise = loadNavSyncOverview(controller.signal);
    const assertion = expect(promise).rejects.toBe("unmounted");

    controller.abort("unmounted");

    await assertion;
  });

  it("rejects straight away when the signal is already aborted", async () => {
    const controller = new AbortController();
    controller.abort("unmounted");

    await expect(loadNavSyncOverview(controller.signal)).rejects.toBe("unmounted");
  });
});
