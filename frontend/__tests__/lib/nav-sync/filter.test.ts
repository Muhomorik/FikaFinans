import { describe, expect, it } from "vitest";
import { filterNavSyncFunds } from "@/lib/nav-sync/filter";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { funds, counts } = navSyncOverviewFixture;

describe("filterNavSyncFunds", () => {
  it("returns every fund with no group and no search", () => {
    const result = filterNavSyncFunds(funds, null, "");

    expect(result).toHaveLength(funds.length);
    expect(new Set(result.map((f) => f.isin))).toEqual(new Set(funds.map((f) => f.isin)));
  });

  it("keeps only the chosen group", () => {
    expect(filterNavSyncFunds(funds, "waiting", "")).toHaveLength(counts.waiting);
    expect(filterNavSyncFunds(funds, "analysing", "")).toHaveLength(counts.analysing);
    expect(filterNavSyncFunds(funds, "upToDate", "")).toHaveLength(counts.upToDate);
  });

  it("searches the fund name, ignoring case", () => {
    const result = filterNavSyncFunds(funds, null, "TAIWANESE equity");

    expect(result.map((f) => f.isin)).toEqual(["LU0270814014"]);
  });

  it("searches the ISIN", () => {
    const result = filterNavSyncFunds(funds, null, "lu1713307426");

    expect(result.map((f) => f.isin)).toEqual(["LU1713307426"]);
  });

  it("ignores spaces around the search text", () => {
    expect(filterNavSyncFunds(funds, null, "  taiwanese  ")).toHaveLength(1);
  });

  it("applies the group and the search together", () => {
    expect(filterNavSyncFunds(funds, "upToDate", "taiwanese")).toHaveLength(1);
    expect(filterNavSyncFunds(funds, "analysing", "taiwanese")).toHaveLength(0);
  });

  it("puts Waiting first, then Analysing, then Up to date, by name within each", () => {
    const result = filterNavSyncFunds(funds, null, "");
    const groups = result.map((f) => (f.status === "processing" ? 1 : f.status === "upToDate" ? 2 : 0));

    expect(groups).toEqual([...groups].sort());
    const waiting = result.filter((f) => f.status === "new" || f.status === "changed").map((f) => f.name);
    expect(waiting).toEqual([...waiting].sort((a, b) => a.localeCompare(b)));
  });
});
