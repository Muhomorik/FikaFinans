import { describe, expect, it } from "vitest";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import type { NavSyncGroup, NavSyncStatus } from "@/lib/types";

// Mirrors NavSyncOverviewFund.GroupOf in FikaFinans.Application: New/Changed → WillRaise, Processing → InRun.
const GROUP_OF: Record<NavSyncStatus, NavSyncGroup> = {
  new: "willRaise",
  changed: "willRaise",
  processing: "inRun",
  upToDate: "upToDate",
};

describe("navSyncOverviewFixture", () => {
  const { funds, counts } = navSyncOverviewFixture;

  it("has counts that match the funds", () => {
    expect(counts).toEqual({
      total: funds.length,
      willRaise: funds.filter((f) => f.group === "willRaise").length,
      inRun: funds.filter((f) => f.group === "inRun").length,
      upToDate: funds.filter((f) => f.group === "upToDate").length,
    });
  });

  it("puts every fund in the group its status maps to", () => {
    for (const fund of funds) {
      expect(fund.group, fund.isin).toBe(GROUP_OF[fund.status]);
    }
  });

  it("covers every status", () => {
    const statuses = new Set(funds.map((f) => f.status));
    expect(statuses).toEqual(new Set<NavSyncStatus>(["new", "changed", "processing", "upToDate"]));
  });

  it("has unique ISINs", () => {
    expect(new Set(funds.map((f) => f.isin)).size).toBe(funds.length);
  });

  it("has no last processed date for new funds, and an older one for changed funds", () => {
    for (const fund of funds.filter((f) => f.status === "new")) {
      expect(fund.lastProcessedNavDate, fund.isin).toBeNull();
    }
    for (const fund of funds.filter((f) => f.status === "changed")) {
      expect(fund.lastProcessedNavDate, fund.isin).not.toBeNull();
      expect(fund.lastProcessedNavDate! < fund.latestNavDate, fund.isin).toBe(true);
    }
  });

  it("uses the wire formats: yyyy-MM-dd dates and an ISO read time", () => {
    for (const fund of funds) {
      expect(fund.latestNavDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
      if (fund.lastProcessedNavDate !== null) expect(fund.lastProcessedNavDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    }
    expect(Number.isNaN(new Date(navSyncOverviewFixture.readAt).getTime())).toBe(false);
  });
});
