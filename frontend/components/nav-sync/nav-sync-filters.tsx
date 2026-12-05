import { NAV_SYNC_GROUP_META, type NavSyncGroup } from "@/lib/nav-sync/format";
import type { NavSyncCountsDto } from "@/lib/types";

interface NavSyncFiltersProps {
  counts: NavSyncCountsDto;
  /** The chosen group, or `null` for all funds. */
  group: NavSyncGroup | null;
  onGroupChange: (group: NavSyncGroup | null) => void;
  search: string;
  onSearchChange: (search: string) => void;
}

const CHIP =
  "inline-flex h-8 items-center gap-2 rounded-lg border px-3 text-sm transition-colors " +
  "border-border bg-card text-foreground hover:bg-muted/50 " +
  "aria-pressed:border-primary aria-pressed:bg-primary/10 aria-pressed:font-medium";

/** Group chips with their counts, plus a search box over ISIN and fund name. */
export function NavSyncFilters({ counts, group, onGroupChange, search, onSearchChange }: NavSyncFiltersProps) {
  const chips: { group: NavSyncGroup | null; label: string; count: number; hint?: string }[] = [
    { group: null, label: "All", count: counts.total },
    { group: "waiting", label: NAV_SYNC_GROUP_META.waiting.label, count: counts.waiting, hint: NAV_SYNC_GROUP_META.waiting.hint },
    { group: "analysing", label: NAV_SYNC_GROUP_META.analysing.label, count: counts.analysing, hint: NAV_SYNC_GROUP_META.analysing.hint },
    { group: "upToDate", label: NAV_SYNC_GROUP_META.upToDate.label, count: counts.upToDate, hint: NAV_SYNC_GROUP_META.upToDate.hint },
  ];

  return (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Filter by group">
        {chips.map((chip) => (
          <button
            key={chip.group ?? "all"}
            type="button"
            title={chip.hint}
            aria-pressed={chip.group === group}
            onClick={() => onGroupChange(chip.group)}
            className={CHIP}
          >
            {chip.label}{" "}
            <span className="tabular-nums text-muted-foreground">{chip.count}</span>
          </button>
        ))}
      </div>

      <input
        type="search"
        aria-label="Search ISIN or name"
        placeholder="Search ISIN or name…"
        value={search}
        onChange={(event) => onSearchChange(event.target.value)}
        className="h-8 w-full rounded-lg border border-input bg-background px-3 text-sm placeholder:text-muted-foreground sm:w-60"
      />
    </div>
  );
}
