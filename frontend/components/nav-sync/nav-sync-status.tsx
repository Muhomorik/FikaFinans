import { NAV_SYNC_STATUS_META, type NavSyncTone } from "@/lib/nav-sync/format";
import type { NavSyncStatus } from "@/lib/types";
import { cn } from "@/lib/utils";

const TONE: Record<NavSyncTone, string> = {
  outline: "border-primary bg-card text-primary",
  tint: "border-primary/20 bg-primary/10 text-primary",
  muted: "border-transparent bg-muted text-muted-foreground",
};

/**
 * A fund's NAV Sync status as a chip: an icon (or, while analysing, a pulsing pip) plus a plain word.
 * Never colour alone (WCAG 2.2 AA).
 */
export function NavSyncStatusLabel({ status }: { status: NavSyncStatus }) {
  const { label, icon: Icon, tone } = NAV_SYNC_STATUS_META[status];

  return (
    <span
      className={cn(
        "inline-flex items-center gap-1.5 whitespace-nowrap rounded-full border px-2.5 py-0.5 text-[13px] font-medium",
        TONE[tone],
      )}
    >
      {Icon ? (
        <Icon className="size-3.5 shrink-0" aria-hidden="true" />
      ) : (
        <span data-slot="pip" aria-hidden="true" className="size-[7px] shrink-0 rounded-full bg-primary motion-safe:animate-pulse" />
      )}
      <span>{label}</span>
    </span>
  );
}
