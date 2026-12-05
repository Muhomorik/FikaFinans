import { NAV_SYNC_STATUS_META } from "@/lib/nav-sync/format";
import type { NavSyncStatus } from "@/lib/types";
import { cn } from "@/lib/utils";

/** A fund's NAV Sync status as an icon plus a word. Never colour alone (WCAG 2.2 AA). */
export function NavSyncStatusLabel({ status }: { status: NavSyncStatus }) {
  const { label, icon: Icon, tone } = NAV_SYNC_STATUS_META[status];

  return (
    <span
      className={cn(
        "inline-flex items-center gap-1.5 text-sm font-medium",
        tone === "primary" ? "text-primary" : "text-muted-foreground",
      )}
    >
      <Icon className="size-3.5 shrink-0" aria-hidden="true" />
      <span>{label}</span>
    </span>
  );
}
