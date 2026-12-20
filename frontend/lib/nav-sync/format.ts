import { ArrowUp, Check, Sparkles, type LucideIcon } from "lucide-react";
import type { NavSyncStatus, NavSyncStepState } from "@/lib/types";

/**
 * Formats a backend `DateOnly` (`yyyy-MM-dd`) for display. The design shows the digits as the API sends them,
 * in a mono font so columns line up, so only a missing date changes: `null` (never analysed) shows a dash.
 */
export function formatNavDate(value: string | null): string {
  return value ?? "—";
}

/**
 * Formats a `DateTimeOffset` ISO string as `yyyy-MM-dd HH:mm` (24-hour) in the viewer's time zone,
 * e.g. "2026-12-03 08:04". Time-dependent, so only call it after mount (the page is a static export),
 * never while pre-rendering. Anything that isn't a valid date comes back unchanged.
 */
export function formatUpdatedAt(timestamp: string): string {
  const updated = new Date(timestamp);
  if (Number.isNaN(updated.getTime())) return timestamp;
  const pad = (n: number) => String(n).padStart(2, "0");
  const date = `${updated.getFullYear()}-${pad(updated.getMonth() + 1)}-${pad(updated.getDate())}`;
  return `${date} ${pad(updated.getHours())}:${pad(updated.getMinutes())}`;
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
 * How a status chip looks, using brand tints only (no green, red or amber: those are reserved for market state
 * in DESIGN.md). `outline` = brand border on the card, `tint` = brand text on a light brand wash,
 * `muted` = settled, quiet.
 */
export type NavSyncTone = "outline" | "tint" | "muted";

export interface NavSyncStatusMeta {
  label: string;
  /** `null` for Analysing, which shows a pulsing pip instead. */
  icon: LucideIcon | null;
  tone: NavSyncTone;
}

/** Plain-word label, icon and tone per status, as in the "NAV Sync View" design. */
export const NAV_SYNC_STATUS_META: Record<NavSyncStatus, NavSyncStatusMeta> = {
  new: { label: "Not analysed yet", icon: Sparkles, tone: "outline" },
  changed: { label: "New NAV", icon: ArrowUp, tone: "tint" },
  processing: { label: "Analysing", icon: null, tone: "tint" },
  upToDate: { label: "Up to date", icon: Check, tone: "muted" },
};

/** A pipeline step's state in words, for the run dots' tooltips. */
export const NAV_SYNC_STEP_STATE_LABEL: Record<NavSyncStepState, string> = {
  done: "done",
  running: "running",
  failed: "failed",
  pending: "not run yet",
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
