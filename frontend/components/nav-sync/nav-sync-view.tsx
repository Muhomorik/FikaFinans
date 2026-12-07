"use client";

import { useState } from "react";
import { RefreshCw } from "lucide-react";
import { NavSyncFilters } from "@/components/nav-sync/nav-sync-filters";
import { NavSyncList } from "@/components/nav-sync/nav-sync-list";
import { NavSyncScope } from "@/components/nav-sync/nav-sync-scope";
import { NavSyncSkeleton } from "@/components/nav-sync/nav-sync-skeleton";
import { SampleDataBanner } from "@/components/sample-data-banner";
import { Button } from "@/components/ui/button";
import { filterNavSyncFunds } from "@/lib/nav-sync/filter";
import type { NavSyncGroup } from "@/lib/nav-sync/format";
import { NAV_SYNC_IS_SAMPLE } from "@/lib/nav-sync/load-nav-sync-overview";
import { useNavSyncOverview } from "@/lib/nav-sync/use-nav-sync-overview";

/**
 * The NAV Sync page body: loading, error, or the overview with filters and search. Read-only, nothing here
 * starts a run. Keeps itself fresh (see `useNavSyncOverview`), so there is no Refresh button.
 */
export function NavSyncView() {
  const { state, retry } = useNavSyncOverview();
  const [group, setGroup] = useState<NavSyncGroup | null>(null);
  const [search, setSearch] = useState("");

  if (state.kind === "loading") {
    return (
      <div className="space-y-4">
        <p role="status" className="sr-only">Loading NAV Sync…</p>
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
        <Button variant="outline" size="sm" onClick={retry}>
          <RefreshCw data-icon="inline-start" />
          Retry
        </Button>
      </div>
    );
  }

  const { overview } = state;
  const visibleFunds = filterNavSyncFunds(overview.funds, group, search);

  return (
    <div className="space-y-4">
      {NAV_SYNC_IS_SAMPLE && <SampleDataBanner reason="backend not connected" />}
      <NavSyncScope company={overview.company} />
      <NavSyncFilters
        counts={overview.counts}
        group={group}
        onGroupChange={setGroup}
        search={search}
        onSearchChange={setSearch}
        navCheckedAt={NAV_SYNC_IS_SAMPLE ? undefined : overview.navCheckedAt}
      />
      <NavSyncList funds={visibleFunds} steps={overview.steps} />
    </div>
  );
}
