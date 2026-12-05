import { describe, expect, it } from "vitest";
import { groupOf } from "@/lib/nav-sync/format";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import type { NavSyncStatus } from "@/lib/types";

describe("navSyncOverviewFixture", () => {
  const { funds, counts, steps } = navSyncOverviewFixture;

  it("has counts that match the funds", () => {
    expect(counts).toEqual({
      total: funds.length,
      waiting: funds.filter((f) => groupOf(f.status) === "waiting").length,
      analysing: funds.filter((f) => groupOf(f.status) === "analysing").length,
      upToDate: funds.filter((f) => groupOf(f.status) === "upToDate").length,
    });
  });

  it("covers every status", () => {
    const statuses = new Set(funds.map((f) => f.status));
    expect(statuses).toEqual(new Set<NavSyncStatus>(["new", "changed", "processing", "upToDate"]));
  });

  it("has unique ISINs", () => {
    expect(new Set(funds.map((f) => f.isin)).size).toBe(funds.length);
  });

  it("lists the eight per-fund steps once, numbered 1 to 8", () => {
    expect(steps.map((s) => s.number)).toEqual([1, 2, 3, 4, 5, 6, 7, 8]);
    expect(steps[0].name).toBe("Data loader");
    expect(steps[7].name).toBe("Recommender");
  });

  it("has no last analysed date and no steps for a fund that was never analysed", () => {
    for (const fund of funds.filter((f) => f.status === "new")) {
      expect(fund.lastAnalysedNavDate, fund.isin).toBeNull();
      expect(fund.steps, fund.isin).toBeNull();
    }
  });

  it("has an older last analysed date for funds with new NAV", () => {
    for (const fund of funds.filter((f) => f.status === "changed")) {
      expect(fund.lastAnalysedNavDate, fund.isin).not.toBeNull();
      expect(fund.lastAnalysedNavDate! < fund.latestNavDate, fund.isin).toBe(true);
    }
  });

  it("has one state per step for every fund that has run", () => {
    for (const fund of funds.filter((f) => f.steps !== null)) {
      expect(fund.steps, fund.isin).toHaveLength(steps.length);
    }
  });

  it("shows a fund that is analysing with exactly one running step", () => {
    for (const fund of funds.filter((f) => f.status === "processing")) {
      expect(fund.steps!.filter((s) => s === "running"), fund.isin).toHaveLength(1);
    }
  });

  it("shows every step done for funds that are not analysing", () => {
    for (const fund of funds.filter((f) => f.status === "changed" || f.status === "upToDate")) {
      expect(fund.steps!.every((s) => s === "done"), fund.isin).toBe(true);
    }
  });

  it("uses the wire formats: yyyy-MM-dd dates and an ISO read time", () => {
    for (const fund of funds) {
      expect(fund.latestNavDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
      if (fund.lastAnalysedNavDate !== null) expect(fund.lastAnalysedNavDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    }
    expect(Number.isNaN(new Date(navSyncOverviewFixture.readAt).getTime())).toBe(false);
  });
});
