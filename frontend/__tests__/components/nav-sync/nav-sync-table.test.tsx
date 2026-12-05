import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncTable } from "@/components/nav-sync/nav-sync-table";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { funds } = navSyncOverviewFixture;
const newFund = funds.find((f) => f.status === "new")!;
const changedFund = funds.find((f) => f.status === "changed")!;

function rowOf(isin: string): HTMLElement {
  return screen.getByText(isin).closest("tr")!;
}

describe("NavSyncTable", () => {
  it("renders one row per fund plus the header row", () => {
    render(<NavSyncTable funds={funds} />);

    expect(screen.getAllByRole("row")).toHaveLength(funds.length + 1);
    for (const header of ["Status", "ISIN", "Fund", "Latest NAV", "Last analysed"]) {
      expect(screen.getByRole("columnheader", { name: header })).toBeInTheDocument();
    }
  });

  it("shows a fund's status, name and dates as the API sends them", () => {
    render(<NavSyncTable funds={[changedFund]} />);

    const row = within(rowOf(changedFund.isin));
    expect(row.getByText("New NAV")).toBeInTheDocument();
    expect(row.getByText(changedFund.name)).toBeInTheDocument();
    expect(row.getByText("2026-11-27")).toBeInTheDocument();
    expect(row.getByText("2026-11-20")).toBeInTheDocument();
  });

  it("puts the company in the fund name's tooltip", () => {
    render(<NavSyncTable funds={[newFund]} />);

    expect(screen.getByText(newFund.name)).toHaveAttribute("title", newFund.companyName);
  });

  it("shows a muted dash when the fund was never analysed", () => {
    render(<NavSyncTable funds={[newFund]} />);

    expect(within(rowOf(newFund.isin)).getByText("—")).toHaveClass("text-muted-foreground");
  });

  it("is read-only: nothing on it can be clicked", () => {
    render(<NavSyncTable funds={funds} />);

    expect(screen.queryAllByRole("button")).toHaveLength(0);
  });

  it("shows an empty state when no fund matches", () => {
    render(<NavSyncTable funds={[]} />);

    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });
});
