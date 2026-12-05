import { ArrowUp, Check, RefreshCw, Sparkles, type LucideIcon } from "lucide-react";
import type { NavSyncFundDto, NavSyncGroup, NavSyncStatus } from "@/lib/types";

const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"] as const;

const DATE_ONLY = /^(\d{4})-(\d{2})-(\d{2})$/;

/**
 * Formats a backend `DateOnly` (`yyyy-MM-dd`) as "Nov 27, 2026". The string is split, never passed to
 * `Date`, so the day can't shift with the viewer's time zone. `null` (no date yet) shows a dash.
 * Anything that isn't `yyyy-MM-dd` comes back unchanged.
 */
export function formatNavDate(value: string | null): string {
  if (value === null) return "—";
  const match = DATE_ONLY.exec(value);
  const month = match ? MONTHS[Number(match[2]) - 1] : undefined;
  if (!match || !month) return value;
  return `${month} ${Number(match[3])}, ${match[1]}`;
}

/**
 * Formats a `DateTimeOffset` ISO string as 24-hour `HH:MM` in the viewer's time zone, e.g. "08:15".
 * Time-dependent, so only call it after mount (the page is a static export), never while pre-rendering.
 * Anything that isn't a valid date comes back unchanged.
 */
export function formatReadTime(timestamp: string): string {
  const readAt = new Date(timestamp);
  if (Number.isNaN(readAt.getTime())) return timestamp;
  return readAt.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
}

/**
 * True when YieldRaccoon's latest NAV is later than what the pipeline last finished, or the fund was never
 * processed. The table highlights the latest NAV date in that case (like the WPF "YR NAV" column).
 * `yyyy-MM-dd` strings compare correctly as text.
 */
export function isNavNewer(fund: NavSyncFundDto): boolean {
  return fund.lastProcessedNavDate === null || fund.latestNavDate > fund.lastProcessedNavDate;
}

/** Why a fund has its status, as a sentence. The status word itself is shown next to it, not repeated here. */
export function describeNavSyncFund(fund: NavSyncFundDto): string {
  const latest = formatNavDate(fund.latestNavDate);
  switch (fund.status) {
    case "new":
      return `The pipeline has never processed this fund. YieldRaccoon has ${latest}.`;
    case "changed":
      return `YieldRaccoon has ${latest}; the pipeline last finished ${formatNavDate(fund.lastProcessedNavDate)}.`;
    case "processing":
      return `A run is going for the NAV of ${latest}.`;
    case "upToDate":
      return `The pipeline has finished the latest NAV, ${latest}.`;
  }
}

/**
 * How a status looks. `primary` is the brand tint (needs attention), `neutral` is plain text.
 * No green, red or amber: those are reserved for market state in DESIGN.md.
 */
export type NavSyncTone = "primary" | "neutral";

export interface NavSyncStatusMeta {
  label: string;
  icon: LucideIcon;
  tone: NavSyncTone;
}

/** Label, icon and tone per status. Mirrors the WPF pips: ✱ New, ↑ Changed, ⟳ Processing, ✓ Up to date. */
export const NAV_SYNC_STATUS_META: Record<NavSyncStatus, NavSyncStatusMeta> = {
  new: { label: "New", icon: Sparkles, tone: "primary" },
  changed: { label: "Changed", icon: ArrowUp, tone: "primary" },
  processing: { label: "Processing", icon: RefreshCw, tone: "neutral" },
  upToDate: { label: "Up to date", icon: Check, tone: "neutral" },
};

export interface NavSyncGroupMeta {
  label: string;
  /** Tooltip text, taken from the WPF filter buttons. */
  hint: string;
}

/** Label and hint per filter group. */
export const NAV_SYNC_GROUP_META: Record<NavSyncGroup, NavSyncGroupMeta> = {
  willRaise: { label: "Will raise", hint: "New and Changed: Raise sends a signal for each" },
  inRun: { label: "In run", hint: "A run is going for the fund" },
  upToDate: { label: "Up to date", hint: "The pipeline has finished the fund's latest NAV" },
};
