import { NAV_SYNC_GROUP_META, formatUpdatedAt, type NavSyncGroup } from "@/lib/nav-sync/format";
import type { NavSyncCountsDto } from "@/lib/types";

interface NavSyncFiltersProps {
  counts: NavSyncCountsDto;
  /** The chosen group, or `null` for all funds. */
  group: NavSyncGroup | null;
  onGroupChange: (group: NavSyncGroup | null) => void;
  search: string;
  onSearchChange: (search: string) => void;
  /**
   * When the daily NAV check last read YieldRaccoon (ISO 8601): `null` before the first check,
   * `undefined` to say nothing (sample data has no real check).
   */
  navCheckedAt?: string | null;
}

const PILL =
  "group inline-flex min-h-9 items-center gap-1.5 rounded-full border px-3 text-[13px] transition-colors " +
  "border-border bg-card text-muted-foreground hover:bg-muted/50 " +
  "aria-pressed:border-primary aria-pressed:bg-primary/10 aria-pressed:text-primary";

const CHECK_HINT = "When the daily NAV check last read YieldRaccoon";

/** The toolbar: group pills with counts, a search box over ISIN and fund name, and when YieldRaccoon was last checked. */
export function NavSyncFilters({ counts, group, onGroupChange, search, onSearchChange, navCheckedAt }: NavSyncFiltersProps) {
  const pills: { group: NavSyncGroup | null; label: string; count: number; hint?: string }[] = [
    { group: null, label: "All", count: counts.total },
    { group: "waiting", label: NAV_SYNC_GROUP_META.waiting.label, count: counts.waiting, hint: NAV_SYNC_GROUP_META.waiting.hint },
    { group: "analysing", label: NAV_SYNC_GROUP_META.analysing.label, count: counts.analysing, hint: NAV_SYNC_GROUP_META.analysing.hint },
    { group: "upToDate", label: NAV_SYNC_GROUP_META.upToDate.label, count: counts.upToDate, hint: NAV_SYNC_GROUP_META.upToDate.hint },
  ];

  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-2.5">
      <div className="flex flex-wrap items-center gap-1.5" role="group" aria-label="Filter by group">
        {pills.map((pill) => (
          <button
            key={pill.group ?? "all"}
            type="button"
            title={pill.hint}
            aria-pressed={pill.group === group}
            onClick={() => onGroupChange(pill.group)}
            className={PILL}
          >
            {pill.label}{" "}
            <span className="font-mono text-foreground group-aria-pressed:text-primary">{pill.count}</span>
          </button>
        ))}
      </div>

      {/* 16px text: smaller makes iOS zoom the page on focus. */}
      <input
        type="search"
        aria-label="Search fund or ISIN"
        placeholder="Search fund or ISIN"
        value={search}
        onChange={(event) => onSearchChange(event.target.value)}
        className="min-h-9 max-w-[280px] flex-1 basis-[200px] rounded-lg border border-input bg-card px-3 py-1.5 text-base placeholder:text-muted-foreground"
      />

      {navCheckedAt !== undefined && (
        <span title={CHECK_HINT} className="ml-auto text-[13px] tabular-nums text-muted-foreground">
          {navCheckedAt === null ? "No YR check yet" : `YR checked ${formatUpdatedAt(navCheckedAt)}`}
        </span>
      )}
    </div>
  );
}
