import { useEffect, useState } from "react";
import { loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";
import type { NavSyncOverviewDto } from "@/lib/types";

/** How often to load again while a fund is being analysed. */
export const NAV_SYNC_REFRESH_MS = 60_000;

export type NavSyncLoadState =
  | { kind: "loading" }
  | { kind: "ready"; overview: NavSyncOverviewDto }
  | { kind: "error"; message: string };

/**
 * Loads the NAV Sync overview after mount (the site is a static export, there's no server), and keeps it fresh.
 *
 * - The first load (and `retry`) shows `loading`, and `error` if it fails.
 * - Once loaded it refreshes quietly: when the window or tab gets focus, and every `NAV_SYNC_REFRESH_MS` while a
 *   fund is analysing. A quiet refresh never goes back to `loading`, and if it fails the last data stays.
 */
export function useNavSyncOverview(): { state: NavSyncLoadState; retry: () => void } {
  const [state, setState] = useState<NavSyncLoadState>({ kind: "loading" });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const controller = new AbortController();

    loadNavSyncOverview(controller.signal)
      .then((overview) => setState({ kind: "ready", overview }))
      .catch((error: unknown) => {
        if (controller.signal.aborted) return;
        setState({ kind: "error", message: error instanceof Error ? error.message : String(error) });
      });

    return () => controller.abort("unmounted");
  }, [attempt]);

  const ready = state.kind === "ready";
  const analysing = state.kind === "ready" && state.overview.counts.analysing > 0;

  useEffect(() => {
    if (!ready) return;

    let controller: AbortController | null = null;
    const refresh = () => {
      controller?.abort("superseded");
      const current = new AbortController();
      controller = current;
      loadNavSyncOverview(current.signal)
        .then((overview) => setState({ kind: "ready", overview }))
        .catch(() => {
          // Keep showing the last data. A failed quiet refresh isn't worth an error card.
        });
    };
    const refreshWhenVisible = () => {
      if (document.visibilityState === "visible") refresh();
    };

    window.addEventListener("focus", refreshWhenVisible);
    document.addEventListener("visibilitychange", refreshWhenVisible);
    const timer = analysing ? setInterval(refresh, NAV_SYNC_REFRESH_MS) : undefined;

    return () => {
      window.removeEventListener("focus", refreshWhenVisible);
      document.removeEventListener("visibilitychange", refreshWhenVisible);
      clearInterval(timer);
      controller?.abort("unmounted");
    };
  }, [ready, analysing]);

  const retry = () => {
    setState({ kind: "loading" });
    setAttempt((n) => n + 1);
  };

  return { state, retry };
}
