import { describe, expect, it } from "vitest";
import { filterNavSyncFunds } from "@/lib/nav-sync/filter";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { funds, counts } = navSyncOverviewFixture;

describe("filterNavSyncFunds", () => {
  it("returns every fund with no group and no search", () => {
    expect(filterNavSyncFunds(funds, null, "")).toEqual(funds);
  });

  it("keeps only the chosen group", () => {
    expect(filterNavSyncFunds(funds, "willRaise", "")).toHaveLength(counts.willRaise);
    expect(filterNavSyncFunds(funds, "inRun", "")).toHaveLength(counts.inRun);
    expect(filterNavSyncFunds(funds, "upToDate", "")).toHaveLength(counts.upToDate);
  });

  it("searches the fund name, ignoring case", () => {
    const result = filterNavSyncFunds(funds, null, "CORPORATE bond");

    expect(result.map((f) => f.isin)).toEqual(["LU0000000086"]);
  });

  it("searches the ISIN", () => {
    const result = filterNavSyncFunds(funds, null, "lu0000000045");

    expect(result.map((f) => f.isin)).toEqual(["LU0000000045"]);
  });

  it("ignores spaces around the search text", () => {
    expect(filterNavSyncFunds(funds, null, "  nordic  ")).toHaveLength(1);
  });

  it("applies the group and the search together", () => {
    expect(filterNavSyncFunds(funds, "upToDate", "nordic")).toHaveLength(1);
    expect(filterNavSyncFunds(funds, "inRun", "nordic")).toHaveLength(0);
  });

  it("keeps the original order", () => {
    const isins = filterNavSyncFunds(funds, "willRaise", "").map((f) => f.isin);

    expect(isins).toEqual([...isins].sort());
  });
});
