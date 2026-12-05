import { ArrowUp, Check, RefreshCw, Sparkles, type LucideIcon } from "lucide-react";
import type { NavSyncStatus } from "@/lib/types";

/**
 * Formats a backend `DateOnly` (`yyyy-MM-dd`) for display. The design shows the digits as the API sends them,
 * in a mono font so columns line up, so only a missing date changes: `null` (never analysed) shows a dash.
 */
export function formatNavDate(value: string | null): string {
  return value ?? "—";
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

/** The filter pills. A group is a set of statuses: `waiting` = `new` + `changed`. Not part of the API. */
export type NavSyncGroup = "waiting" | "analysing" | "upToDate";

/** The filter group a status belongs to. */
export function groupOf(status: NavSyncStatus): NavSyncGroup {
  switch (status) {
    case "new":
    case "changed":
      return "waiting";
    case "processing":
      return "analysing";
    case "upToDate":
      return "upToDate";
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

/** Plain-word label, icon and tone per status, as in the "NAV Sync View" design. */
export const NAV_SYNC_STATUS_META: Record<NavSyncStatus, NavSyncStatusMeta> = {
  new: { label: "Not analysed yet", icon: Sparkles, tone: "primary" },
  changed: { label: "New NAV", icon: ArrowUp, tone: "primary" },
  processing: { label: "Analysing", icon: RefreshCw, tone: "neutral" },
  upToDate: { label: "Up to date", icon: Check, tone: "neutral" },
};

export interface NavSyncGroupMeta {
  label: string;
  /** Tooltip text for the filter pill. */
  hint: string;
}

/** Label and hint per filter group. */
export const NAV_SYNC_GROUP_META: Record<NavSyncGroup, NavSyncGroupMeta> = {
  waiting: { label: "Waiting", hint: "New NAV, or never analysed" },
  analysing: { label: "Analysing", hint: "A run is going for the fund" },
  upToDate: { label: "Up to date", hint: "The latest NAV is analysed" },
};
