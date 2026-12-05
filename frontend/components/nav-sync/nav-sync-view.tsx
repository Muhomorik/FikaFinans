"use client";

import { useEffect, useState } from "react";
import { RefreshCw } from "lucide-react";
import { NavSyncFilters } from "@/components/nav-sync/nav-sync-filters";
import { NavSyncFundPanel } from "@/components/nav-sync/nav-sync-fund-panel";
import { NavSyncSkeleton } from "@/components/nav-sync/nav-sync-skeleton";
import { NavSyncSummary } from "@/components/nav-sync/nav-sync-summary";
import { NavSyncTable } from "@/components/nav-sync/nav-sync-table";
import { Button } from "@/components/ui/button";
import { filterNavSyncFunds } from "@/lib/nav-sync/filter";
import { loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";
import type { NavSyncGroup, NavSyncOverviewDto } from "@/lib/types";

type LoadState =
  | { kind: "loading" }
  | { kind: "ready"; overview: NavSyncOverviewDto }
  | { kind: "error"; message: string };

/**
 * The NAV Sync page body. Loads the overview after mount (the site is a static export, there's no server),
 * then lets you filter by group, search, pick a fund and refresh.
 */
export function NavSyncView() {
  const [state, setState] = useState<LoadState>({ kind: "loading" });
  const [attempt, setAttempt] = useState(0);
  const [group, setGroup] = useState<NavSyncGroup | null>(null);
  const [search, setSearch] = useState("");
  const [selectedIsin, setSelectedIsin] = useState<string | null>(null);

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

  const reload = () => {
    setState({ kind: "loading" });
    setAttempt((n) => n + 1);
  };

  if (state.kind === "loading") {
    return (
      <div className="space-y-4">
        <div className="flex items-center justify-between gap-3">
          <p role="status" className="text-sm text-muted-foreground">Loading NAV Sync…</p>
          <ReloadButton onClick={reload} disabled />
        </div>
        <NavSyncSkeleton />
      </div>
    );
  }

  if (state.kind === "error") {
    return (
      <div className="flex items-center justify-between gap-4 rounded-xl border border-dashed border-border bg-card p-6">
        <div>
          <p className="font-serif text-xl font-bold tracking-tight">Couldn&apos;t load NAV Sync</p>
          <p className="mt-1 font-mono text-xs text-muted-foreground">{state.message}</p>
        </div>
        <Button variant="outline" size="sm" onClick={reload}>
          <RefreshCw data-icon="inline-start" />
          Retry
        </Button>
      </div>
    );
  }

  const { overview } = state;
  const visibleFunds = filterNavSyncFunds(overview.funds, group, search);
  const selectedFund = overview.funds.find((fund) => fund.isin === selectedIsin) ?? null;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <NavSyncSummary
          readAt={overview.readAt}
          companyFilter={overview.companyFilter}
          total={overview.counts.total}
          isSample
        />
        <ReloadButton onClick={reload} />
      </div>

      <NavSyncFilters
        counts={overview.counts}
        group={group}
        onGroupChange={setGroup}
        search={search}
        onSearchChange={setSearch}
      />

      <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_22rem]">
        <NavSyncTable funds={visibleFunds} selectedIsin={selectedIsin} onSelect={setSelectedIsin} />
        <NavSyncFundPanel fund={selectedFund} />
      </div>
    </div>
  );
}

function ReloadButton({ onClick, disabled = false }: { onClick: () => void; disabled?: boolean }) {
  return (
    <Button variant="outline" size="sm" onClick={onClick} disabled={disabled}>
      <RefreshCw data-icon="inline-start" />
      Refresh
    </Button>
  );
}
