import { NavSyncRunDots } from "@/components/nav-sync/nav-sync-run-dots";
import { NavSyncStatusLabel } from "@/components/nav-sync/nav-sync-status";
import { formatNavDate } from "@/lib/nav-sync/format";
import type { NavSyncFundDto, NavSyncStepDto } from "@/lib/types";
import { cn } from "@/lib/utils";

/** Fund | Latest NAV | Last analysed | Run | Status on sm and up; a two-column card on small screens. */
const ROW =
  "grid items-center gap-x-4 gap-y-1.5 px-4 py-3 max-sm:grid-cols-2 sm:grid-cols-[minmax(0,1fr)_96px_110px_150px_150px]";

/** On small screens the column header is gone, so a date cell carries its own label (`data-l`). */
const DATE =
  "whitespace-nowrap font-mono text-[13px] tabular-nums " +
  "max-sm:before:block max-sm:before:font-sans max-sm:before:text-xs max-sm:before:text-muted-foreground " +
  "max-sm:before:content-[attr(data-l)]";

const COLUMNS = ["Fund", "Latest NAV", "Last analysed", "Run", "Status"] as const;

/**
 * The NAV Sync fund list, as an ARIA table so assistive tech still reads rows and columns. Read-only: nothing on
 * it starts a run.
 */
export function NavSyncList({ funds, steps }: { funds: NavSyncFundDto[]; steps: NavSyncStepDto[] }) {
  if (funds.length === 0) {
    return (
      <div className="rounded-xl border border-dashed border-border bg-card p-8 text-center">
        <p className="font-serif text-xl font-bold tracking-tight">No funds match</p>
        <p className="mt-1 text-sm text-muted-foreground">Try another filter or clear the search.</p>
      </div>
    );
  }

  return (
    <div role="table" aria-label="NAV Sync funds" className="rounded-xl bg-card ring-1 ring-foreground/10">
      <div role="row" className={cn(ROW, "py-2.5 text-xs font-medium text-muted-foreground max-sm:sr-only")}>
        {COLUMNS.map((column) => (
          <span key={column} role="columnheader">
            {column}
          </span>
        ))}
      </div>

      {funds.map((fund) => (
        <div key={fund.isin} role="row" className={cn(ROW, "border-t border-border/60")}>
          <div role="cell" className="min-w-0 max-sm:col-span-2">
            <span className="block font-medium [overflow-wrap:anywhere]" title={fund.companyName}>
              {fund.name}
            </span>
            <span className="block font-mono text-xs text-muted-foreground">{fund.isin}</span>
          </div>
          <div role="cell" data-l="Latest NAV" className={DATE}>
            {formatNavDate(fund.latestNavDate)}
          </div>
          <div
            role="cell"
            data-l="Last analysed"
            className={cn(DATE, fund.lastAnalysedNavDate === null && "text-muted-foreground")}
          >
            {formatNavDate(fund.lastAnalysedNavDate)}
          </div>
          <div role="cell">
            <NavSyncRunDots steps={fund.steps} stepNames={steps} />
          </div>
          <div role="cell">
            <NavSyncStatusLabel status={fund.status} />
          </div>
        </div>
      ))}
    </div>
  );
}
