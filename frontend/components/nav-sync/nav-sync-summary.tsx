import { formatReadTime } from "@/lib/nav-sync/format";

interface NavSyncSummaryProps {
  /** `readAt` of the overview (ISO 8601). Shown as local HH:MM, so render this only after mount. */
  readAt: string;
  /** The company the funds are filtered to, or `null` for all. */
  companyFilter: string | null;
  /** Number of funds in the overview. */
  total: number;
  /** Show the "sample data" note while the backend isn't connected. */
  isSample?: boolean;
}

/** Where the funds come from: company filter, when they were read, how many, and the sample-data note. */
export function NavSyncSummary({ readAt, companyFilter, total, isSample = false }: NavSyncSummaryProps) {
  return (
    <div className="flex flex-wrap items-center gap-x-6 gap-y-1.5 text-sm">
      <p className="flex items-baseline gap-2">
        <span className="text-xs uppercase tracking-[0.14em] text-muted-foreground">Company filter</span>
        <span className="font-medium">{companyFilter ?? "All companies"}</span>
      </p>
      <p className="flex items-baseline gap-2">
        <span className="text-xs uppercase tracking-[0.14em] text-muted-foreground">Read</span>
        <span className="font-mono tabular-nums">{formatReadTime(readAt)}</span>
      </p>
      <p className="tabular-nums text-muted-foreground">
        {total} {total === 1 ? "fund" : "funds"}
      </p>
      {isSample && (
        <p className="rounded-md border border-dashed border-border px-2 py-0.5 text-xs text-muted-foreground">
          Sample data, backend not connected
        </p>
      )}
    </div>
  );
}
