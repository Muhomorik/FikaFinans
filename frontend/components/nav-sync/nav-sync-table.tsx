import { NavSyncRunDots } from "@/components/nav-sync/nav-sync-run-dots";
import { NavSyncStatusLabel } from "@/components/nav-sync/nav-sync-status";
import { formatNavDate } from "@/lib/nav-sync/format";
import type { NavSyncFundDto, NavSyncStepDto } from "@/lib/types";
import { cn } from "@/lib/utils";

const HEADER = "px-4 py-2.5 text-left text-xs font-medium uppercase tracking-[0.14em] text-muted-foreground";

/** The NAV Sync fund table. Read-only: nothing on it starts a run. */
export function NavSyncTable({ funds, steps }: { funds: NavSyncFundDto[]; steps: NavSyncStepDto[] }) {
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
            <th scope="col" className={HEADER}>Last analysed</th>
            <th scope="col" className={HEADER}>Run</th>
          </tr>
        </thead>
        <tbody>
          {funds.map((fund) => (
            <tr key={fund.isin} className="border-b border-border/60 last:border-b-0">
              <td className="px-4 py-2.5 whitespace-nowrap">
                <NavSyncStatusLabel status={fund.status} />
              </td>
              <td className="px-4 py-2.5 whitespace-nowrap font-mono text-xs tracking-wide tabular-nums">{fund.isin}</td>
              <td className="max-w-xs px-4 py-2.5">
                <span className="block truncate" title={fund.companyName}>
                  {fund.name}
                </span>
              </td>
              <td className="px-4 py-2.5 whitespace-nowrap font-mono text-sm tabular-nums">{formatNavDate(fund.latestNavDate)}</td>
              <td
                className={cn(
                  "px-4 py-2.5 whitespace-nowrap font-mono text-sm tabular-nums",
                  fund.lastAnalysedNavDate === null && "text-muted-foreground",
                )}
              >
                {formatNavDate(fund.lastAnalysedNavDate)}
              </td>
              <td className="px-4 py-2.5 whitespace-nowrap">
                <NavSyncRunDots steps={fund.steps} stepNames={steps} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
