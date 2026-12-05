import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncTable } from "@/components/nav-sync/nav-sync-table";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { funds, steps } = navSyncOverviewFixture;
const newFund = funds.find((f) => f.status === "new")!;
const changedFund = funds.find((f) => f.status === "changed")!;
const analysingFund = funds.find((f) => f.status === "processing")!;

function rowOf(isin: string): HTMLElement {
  return screen.getByText(isin).closest("tr")!;
}

describe("NavSyncTable", () => {
  it("renders one row per fund plus the header row", () => {
    render(<NavSyncTable funds={funds} steps={steps} />);

    expect(screen.getAllByRole("row")).toHaveLength(funds.length + 1);
    for (const header of ["Status", "ISIN", "Fund", "Latest NAV", "Last analysed", "Run"]) {
      expect(screen.getByRole("columnheader", { name: header })).toBeInTheDocument();
    }
  });

  it("shows a fund's status, name and dates as the API sends them", () => {
    render(<NavSyncTable funds={[changedFund]} steps={steps} />);

    const row = within(rowOf(changedFund.isin));
    expect(row.getByText("New NAV")).toBeInTheDocument();
    expect(row.getByText(changedFund.name)).toBeInTheDocument();
    expect(row.getByText("2026-11-27")).toBeInTheDocument();
    expect(row.getByText("2026-11-20")).toBeInTheDocument();
  });

  it("shows how far a fund's run is", () => {
    render(<NavSyncTable funds={[analysingFund, newFund]} steps={steps} />);

    expect(within(rowOf(analysingFund.isin)).getByText("5 of 8 steps done")).toBeInTheDocument();
    expect(within(rowOf(newFund.isin)).getByText("never run")).toBeInTheDocument();
  });

  it("puts the company in the fund name's tooltip", () => {
    render(<NavSyncTable funds={[newFund]} steps={steps} />);

    expect(screen.getByText(newFund.name)).toHaveAttribute("title", newFund.companyName);
  });

  it("shows a muted dash when the fund was never analysed", () => {
    render(<NavSyncTable funds={[newFund]} steps={steps} />);

    expect(within(rowOf(newFund.isin)).getByText("—")).toHaveClass("text-muted-foreground");
  });

  it("is read-only: nothing on it can be clicked", () => {
    render(<NavSyncTable funds={funds} steps={steps} />);

    expect(screen.queryAllByRole("button")).toHaveLength(0);
  });

  it("shows an empty state when no fund matches", () => {
    render(<NavSyncTable funds={[]} steps={steps} />);

    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });
});
