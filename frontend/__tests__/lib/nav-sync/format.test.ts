import { describe, expect, it } from "vitest";
import {
  NAV_SYNC_GROUP_META,
  NAV_SYNC_STATUS_META,
  describeNavSyncFund,
  formatNavDate,
  isNavNewer,
} from "@/lib/nav-sync/format";
import type { NavSyncFundDto, NavSyncGroup, NavSyncStatus } from "@/lib/types";

function fund(overrides: Partial<NavSyncFundDto>): NavSyncFundDto {
  return {
    isin: "LU0000000011",
    name: "Sample Fund",
    companyName: "Sample Company",
    latestNavDate: "2026-11-27",
    lastProcessedNavDate: null,
    status: "new",
    group: "willRaise",
    ...overrides,
  };
}

describe("formatNavDate", () => {
  it("formats yyyy-MM-dd as 'Mon D, YYYY'", () => {
    expect(formatNavDate("2026-11-27")).toBe("Nov 27, 2026");
    expect(formatNavDate("2026-01-05")).toBe("Jan 5, 2026");
  });

  it("never shifts the day, whatever the time zone", () => {
    expect(formatNavDate("2026-12-31")).toBe("Dec 31, 2026");
    expect(formatNavDate("2027-01-01")).toBe("Jan 1, 2027");
  });

  it("shows a dash for a missing date", () => {
    expect(formatNavDate(null)).toBe("—");
  });

  it("returns an unparseable value unchanged", () => {
    expect(formatNavDate("not a date")).toBe("not a date");
  });
});

describe("isNavNewer", () => {
  it("is true when the fund was never processed", () => {
    expect(isNavNewer(fund({ lastProcessedNavDate: null }))).toBe(true);
  });

  it("is true when the latest NAV is later than the last processed one", () => {
    expect(isNavNewer(fund({ latestNavDate: "2026-11-27", lastProcessedNavDate: "2026-11-20" }))).toBe(true);
  });

  it("is false when the pipeline has finished the latest NAV", () => {
    expect(isNavNewer(fund({ latestNavDate: "2026-11-27", lastProcessedNavDate: "2026-11-27" }))).toBe(false);
  });
});

describe("describeNavSyncFund", () => {
  it("explains a new fund", () => {
    expect(describeNavSyncFund(fund({ status: "new" }))).toBe(
      "The pipeline has never processed this fund. YieldRaccoon has Nov 27, 2026.",
    );
  });

  it("explains a changed fund with both dates", () => {
    expect(describeNavSyncFund(fund({ status: "changed", lastProcessedNavDate: "2026-11-20" }))).toBe(
      "YieldRaccoon has Nov 27, 2026; the pipeline last finished Nov 20, 2026.",
    );
  });

  it("explains a fund that is being processed", () => {
    expect(describeNavSyncFund(fund({ status: "processing" }))).toBe(
      "A run is going for the NAV of Nov 27, 2026.",
    );
  });

  it("explains an up-to-date fund", () => {
    expect(describeNavSyncFund(fund({ status: "upToDate", lastProcessedNavDate: "2026-11-27" }))).toBe(
      "The pipeline has finished the latest NAV, Nov 27, 2026.",
    );
  });
});

describe("metadata", () => {
  const statuses: NavSyncStatus[] = ["new", "changed", "processing", "upToDate"];
  const groups: NavSyncGroup[] = ["willRaise", "inRun", "upToDate"];

  it("has a label, an icon and a tone for every status", () => {
    for (const status of statuses) {
      const meta = NAV_SYNC_STATUS_META[status];
      expect(meta.label, status).toBeTruthy();
      expect(meta.icon, status).toBeTruthy();
      expect(meta.tone, status).toBeTruthy();
    }
    expect(NAV_SYNC_STATUS_META.upToDate.label).toBe("Up to date");
  });

  it("has a label and a hint for every group", () => {
    for (const group of groups) {
      expect(NAV_SYNC_GROUP_META[group].label, group).toBeTruthy();
      expect(NAV_SYNC_GROUP_META[group].hint, group).toBeTruthy();
    }
    expect(NAV_SYNC_GROUP_META.willRaise.label).toBe("Will raise");
  });
});
