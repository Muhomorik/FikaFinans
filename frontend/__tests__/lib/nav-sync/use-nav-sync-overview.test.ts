import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import { loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";
import { NAV_SYNC_REFRESH_MS, useNavSyncOverview } from "@/lib/nav-sync/use-nav-sync-overview";
import type { NavSyncOverviewDto } from "@/lib/types";

vi.mock("@/lib/nav-sync/load-nav-sync-overview", () => ({ loadNavSyncOverview: vi.fn() }));
const loader = vi.mocked(loadNavSyncOverview);

/** The fixture with nobody analysing, so no timed refresh is wanted. */
function settled(): NavSyncOverviewDto {
  const overview = structuredClone(navSyncOverviewFixture) as NavSyncOverviewDto;
  overview.counts = { total: overview.counts.total, waiting: 0, analysing: 0, upToDate: overview.counts.total };
  return overview;
}

async function flush() {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(0);
  });
}

async function advance(ms: number) {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(ms);
  });
}

describe("useNavSyncOverview", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    loader.mockReset();
    loader.mockImplementation(() => Promise.resolve(structuredClone(navSyncOverviewFixture) as NavSyncOverviewDto));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("starts loading, then has the overview", async () => {
    const { result } = renderHook(() => useNavSyncOverview());
    expect(result.current.state).toEqual({ kind: "loading" });

    await flush();

    expect(result.current.state).toEqual({ kind: "ready", overview: navSyncOverviewFixture });
  });

  it("shows the error when the first load fails, and loads again on retry", async () => {
    loader.mockRejectedValueOnce(new Error("Backend offline"));
    const { result } = renderHook(() => useNavSyncOverview());
    await flush();
    expect(result.current.state).toEqual({ kind: "error", message: "Backend offline" });

    act(() => result.current.retry());
    expect(result.current.state).toEqual({ kind: "loading" });
    await flush();

    expect(result.current.state.kind).toBe("ready");
    expect(loader).toHaveBeenCalledTimes(2);
  });

  it("aborts the load when it unmounts", () => {
    loader.mockImplementation(() => new Promise(() => {}));
    const { unmount } = renderHook(() => useNavSyncOverview());
    const signal = loader.mock.calls[0][0] as AbortSignal;

    unmount();

    expect(signal.aborted).toBe(true);
  });

  describe("refreshing quietly once loaded", () => {
    it("loads again when the window gets focus, without going back to loading", async () => {
      const { result } = renderHook(() => useNavSyncOverview());
      await flush();

      act(() => {
        window.dispatchEvent(new Event("focus"));
      });

      expect(result.current.state.kind).toBe("ready");
      expect(loader).toHaveBeenCalledTimes(2);
    });

    it("loads again when the tab becomes visible", async () => {
      renderHook(() => useNavSyncOverview());
      await flush();

      act(() => {
        document.dispatchEvent(new Event("visibilitychange"));
      });

      expect(loader).toHaveBeenCalledTimes(2);
    });

    it("takes the new data when a refresh succeeds", async () => {
      const { result } = renderHook(() => useNavSyncOverview());
      await flush();
      const next = settled();
      loader.mockResolvedValueOnce(next);

      act(() => {
        window.dispatchEvent(new Event("focus"));
      });
      await flush();

      expect(result.current.state).toEqual({ kind: "ready", overview: next });
    });

    it("keeps the last data when a refresh fails", async () => {
      const { result } = renderHook(() => useNavSyncOverview());
      await flush();
      loader.mockRejectedValueOnce(new Error("Backend offline"));

      act(() => {
        window.dispatchEvent(new Event("focus"));
      });
      await flush();

      expect(result.current.state).toEqual({ kind: "ready", overview: navSyncOverviewFixture });
    });

    it("loads every 60 seconds while a fund is analysing", async () => {
      renderHook(() => useNavSyncOverview());
      await flush();
      expect(navSyncOverviewFixture.counts.analysing).toBeGreaterThan(0);

      await advance(NAV_SYNC_REFRESH_MS);
      expect(loader).toHaveBeenCalledTimes(2);

      await advance(NAV_SYNC_REFRESH_MS);
      expect(loader).toHaveBeenCalledTimes(3);
    });

    it("does not poll when nothing is analysing", async () => {
      loader.mockImplementation(() => Promise.resolve(settled()));
      renderHook(() => useNavSyncOverview());
      await flush();

      await advance(NAV_SYNC_REFRESH_MS * 3);

      expect(loader).toHaveBeenCalledTimes(1);
    });

    it("stops polling once the last analysing fund is done", async () => {
      renderHook(() => useNavSyncOverview());
      await flush();
      loader.mockImplementation(() => Promise.resolve(settled()));

      await advance(NAV_SYNC_REFRESH_MS);
      expect(loader).toHaveBeenCalledTimes(2);

      await advance(NAV_SYNC_REFRESH_MS * 3);
      expect(loader).toHaveBeenCalledTimes(2);
    });

    it("stops refreshing when it unmounts", async () => {
      const { unmount } = renderHook(() => useNavSyncOverview());
      await flush();

      unmount();
      window.dispatchEvent(new Event("focus"));
      await advance(NAV_SYNC_REFRESH_MS * 2);

      expect(loader).toHaveBeenCalledTimes(1);
    });
  });
});
