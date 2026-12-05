import { NavSyncStatusLabel } from "@/components/nav-sync/nav-sync-status";
import { describeNavSyncFund, formatNavDate } from "@/lib/nav-sync/format";
import type { NavSyncFundDto } from "@/lib/types";

const LABEL = "text-xs uppercase tracking-[0.14em] text-muted-foreground";

function DateRow({ label, date, source }: { label: string; date: string | null; source: string }) {
  return (
    <div className="flex items-baseline justify-between gap-4 py-2">
      <dt className="flex flex-col">
        <span className="text-sm">{label}</span>
        <span className="text-xs text-muted-foreground">{source}</span>
      </dt>
      <dd className={date === null ? "tabular-nums text-muted-foreground" : "font-medium tabular-nums"}>
        {formatNavDate(date)}
      </dd>
    </div>
  );
}

/** The selected fund: its status and why, and both NAV dates. Shows a prompt when nothing is selected. */
export function NavSyncFundPanel({ fund }: { fund: NavSyncFundDto | null }) {
  if (fund === null) {
    return (
      <div className="rounded-xl border border-dashed border-border bg-card p-8 text-center">
        <p className="font-serif text-xl font-bold tracking-tight">Select a fund</p>
        <p className="mt-1 text-sm text-muted-foreground">Pick a row to see why it has its status.</p>
      </div>
    );
  }

  return (
    <section aria-label="Selected fund" className="rounded-xl bg-card p-5 ring-1 ring-foreground/10">
      <p className={LABEL}>Fund</p>
      <h3 className="mt-1 font-serif text-xl font-bold tracking-tight">{fund.name}</h3>
      <p className="mt-1 font-mono text-xs tracking-wide tabular-nums text-muted-foreground">{fund.isin}</p>

      <div className="mt-4 flex flex-wrap items-center gap-x-4 gap-y-1">
        <NavSyncStatusLabel status={fund.status} />
        <span className="text-sm text-muted-foreground">{fund.companyName}</span>
      </div>
      <p className="mt-2 text-sm leading-relaxed">{describeNavSyncFund(fund)}</p>

      <dl className="mt-4 divide-y divide-border/60 border-t border-border/60">
        <DateRow label="Latest NAV" date={fund.latestNavDate} source="YieldRaccoon" />
        <DateRow label="Last processed" date={fund.lastProcessedNavDate} source="Progress table" />
      </dl>
    </section>
  );
}
