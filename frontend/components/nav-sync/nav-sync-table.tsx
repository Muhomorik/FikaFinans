import { NavSyncStatusLabel } from "@/components/nav-sync/nav-sync-status";
import { formatNavDate, isNavNewer } from "@/lib/nav-sync/format";
import type { NavSyncFundDto } from "@/lib/types";
import { cn } from "@/lib/utils";

interface NavSyncTableProps {
  funds: NavSyncFundDto[];
  /** ISIN of the selected fund, or `null` when none is selected. */
  selectedIsin: string | null;
  onSelect: (isin: string) => void;
}

const HEADER = "px-4 py-2.5 text-left text-xs font-medium uppercase tracking-[0.14em] text-muted-foreground";

/**
 * The NAV Sync fund table. Clicking anywhere on a row selects it; the ISIN is a real button, so the
 * keyboard and screen readers can select too.
 */
export function NavSyncTable({ funds, selectedIsin, onSelect }: NavSyncTableProps) {
  if (funds.length === 0) {
    return (
      <div className="rounded-xl border border-dashed border-border bg-card p-8 text-center">
        <p className="font-serif text-xl font-bold tracking-tight">No funds match</p>
        <p className="mt-1 text-sm text-muted-foreground">Try another filter or clear the search.</p>
      </div>
    );
  }

  return (
    <div className="overflow-x-auto rounded-xl bg-card ring-1 ring-foreground/10">
      <table className="w-full min-w-[40rem] text-sm">
        <caption className="sr-only">NAV Sync funds</caption>
        <thead className="border-b border-border/60">
          <tr>
            <th scope="col" className={HEADER}>Status</th>
            <th scope="col" className={HEADER}>ISIN</th>
            <th scope="col" className={HEADER}>Fund</th>
            <th scope="col" className={HEADER}>Latest NAV</th>
            <th scope="col" className={HEADER}>Last processed</th>
          </tr>
        </thead>
        <tbody>
          {funds.map((fund) => {
            const selected = fund.isin === selectedIsin;
            const newer = isNavNewer(fund);
            return (
              <tr
                key={fund.isin}
                onClick={() => onSelect(fund.isin)}
                data-selected={selected}
                className={cn(
                  "cursor-pointer border-b border-border/60 last:border-b-0 transition-colors hover:bg-muted/50",
                  selected && "bg-primary/5",
                )}
              >
                <td className="px-4 py-2.5 whitespace-nowrap">
                  <NavSyncStatusLabel status={fund.status} />
                </td>
                <td className="px-4 py-2.5 whitespace-nowrap">
                  <button
                    type="button"
                    aria-pressed={selected}
                    onClick={(event) => {
                      event.stopPropagation();
                      onSelect(fund.isin);
                    }}
                    className="rounded-sm font-mono text-xs tracking-wide tabular-nums hover:underline"
                  >
                    {fund.isin}
                  </button>
                </td>
                <td className="max-w-xs px-4 py-2.5">
                  <span className="block truncate" title={fund.companyName}>
                    {fund.name}
                  </span>
                </td>
                <td className="px-4 py-2.5 whitespace-nowrap">
                  <span className={cn("tabular-nums", newer && "font-semibold text-primary")}>
                    {formatNavDate(fund.latestNavDate)}
                  </span>
                </td>
                <td className="px-4 py-2.5 whitespace-nowrap">
                  <span className={cn("tabular-nums", fund.lastProcessedNavDate === null && "text-muted-foreground")}>
                    {formatNavDate(fund.lastProcessedNavDate)}
                  </span>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
