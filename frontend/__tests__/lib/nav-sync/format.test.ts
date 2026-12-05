import { describe, expect, it } from "vitest";
import {
  NAV_SYNC_GROUP_META,
  NAV_SYNC_STATUS_META,
  NAV_SYNC_STEP_STATE_LABEL,
  formatNavDate,
  formatUpdatedAt,
  groupOf,
} from "@/lib/nav-sync/format";
import type { NavSyncStatus } from "@/lib/types";

describe("formatNavDate", () => {
  it("shows a yyyy-MM-dd date as the API sends it", () => {
    expect(formatNavDate("2026-11-27")).toBe("2026-11-27");
  });

  it("shows a dash for a fund that was never analysed", () => {
    expect(formatNavDate(null)).toBe("—");
  });
});

describe("formatUpdatedAt", () => {
  it("formats a timestamp as local yyyy-MM-dd HH:mm", () => {
    const local = new Date(2026, 11, 3, 8, 4);

    expect(formatUpdatedAt(local.toISOString())).toBe("2026-12-03 08:04");
  });

  it("uses 24-hour time, with midnight as 00:xx", () => {
    const local = new Date(2026, 10, 28, 0, 5);

    expect(formatUpdatedAt(local.toISOString())).toBe("2026-11-28 00:05");
  });

  it("returns an unparseable value unchanged", () => {
    expect(formatUpdatedAt("not a time")).toBe("not a time");
  });
});

describe("groupOf", () => {
  it.each<[NavSyncStatus, string]>([
    ["new", "waiting"],
    ["changed", "waiting"],
    ["processing", "analysing"],
    ["upToDate", "upToDate"],
  ])("puts %s in %s", (status, group) => {
    expect(groupOf(status)).toBe(group);
  });
});

describe("metadata", () => {
  it("names each status in plain words", () => {
    expect(NAV_SYNC_STATUS_META.new.label).toBe("Not analysed yet");
    expect(NAV_SYNC_STATUS_META.changed.label).toBe("New NAV");
    expect(NAV_SYNC_STATUS_META.processing.label).toBe("Analysing");
    expect(NAV_SYNC_STATUS_META.upToDate.label).toBe("Up to date");
  });

  it("has a look for every status, and an icon for all but Analysing (which pulses instead)", () => {
    expect(NAV_SYNC_STATUS_META.new).toMatchObject({ tone: "outline" });
    expect(NAV_SYNC_STATUS_META.changed).toMatchObject({ tone: "tint" });
    expect(NAV_SYNC_STATUS_META.processing).toMatchObject({ tone: "tint", icon: null });
    expect(NAV_SYNC_STATUS_META.upToDate).toMatchObject({ tone: "muted" });
    for (const status of ["new", "changed", "upToDate"] as const) {
      expect(NAV_SYNC_STATUS_META[status].icon, status).toBeTruthy();
    }
  });

  it("names a step state in words", () => {
    expect(NAV_SYNC_STEP_STATE_LABEL).toEqual({
      done: "done",
      running: "running",
      failed: "failed",
      pending: "not run yet",
    });
  });

  it("has a label and a hint for every group", () => {
    expect(NAV_SYNC_GROUP_META.waiting.label).toBe("Waiting");
    expect(NAV_SYNC_GROUP_META.analysing.label).toBe("Analysing");
    expect(NAV_SYNC_GROUP_META.upToDate.label).toBe("Up to date");
    for (const group of ["waiting", "analysing", "upToDate"] as const) {
      expect(NAV_SYNC_GROUP_META[group].hint, group).toBeTruthy();
    }
  });
});
