import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncList } from "@/components/nav-sync/nav-sync-list";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { funds, steps } = navSyncOverviewFixture;
const newFund = funds.find((f) => f.status === "new")!;
const changedFund = funds.find((f) => f.status === "changed")!;
const analysingFund = funds.find((f) => f.status === "processing")!;

function rowOf(isin: string): HTMLElement {
  return screen.getByText(isin).closest<HTMLElement>('[role="row"]')!;
}

describe("NavSyncList", () => {
  it("is a table with one row per fund plus the header row", () => {
    render(<NavSyncList funds={funds} steps={steps} />);

    expect(screen.getByRole("table", { name: "NAV Sync funds" })).toBeInTheDocument();
    expect(screen.getAllByRole("row")).toHaveLength(funds.length + 1);
    for (const header of ["Fund", "Latest NAV", "Last analysed", "Run", "Status"]) {
      expect(screen.getByRole("columnheader", { name: header })).toBeInTheDocument();
    }
  });

  it("shows the fund name with its ISIN beneath, and the company as a tooltip", () => {
    render(<NavSyncList funds={[changedFund]} steps={steps} />);

    const name = screen.getByText(changedFund.name);
    expect(name).toHaveAttribute("title", changedFund.companyName);
    expect(within(rowOf(changedFund.isin)).getByText(changedFund.isin)).toHaveClass("font-mono");
  });

  it("shows both dates as the API sends them", () => {
    render(<NavSyncList funds={[changedFund]} steps={steps} />);

    const row = within(rowOf(changedFund.isin));
    expect(row.getByText("2026-11-27")).toBeInTheDocument();
    expect(row.getByText("2026-11-20")).toBeInTheDocument();
  });

  it("shows a muted dash when the fund was never analysed", () => {
    render(<NavSyncList funds={[newFund]} steps={steps} />);

    expect(within(rowOf(newFund.isin)).getByText("—")).toHaveClass("text-muted-foreground");
  });

  it("shows the status chip and how far the run is", () => {
    render(<NavSyncList funds={[analysingFund, newFund]} steps={steps} />);

    const analysing = within(rowOf(analysingFund.isin));
    expect(analysing.getByText("Analysing")).toBeInTheDocument();
    expect(analysing.getByText("5 of 8 steps done")).toBeInTheDocument();

    const fresh = within(rowOf(newFund.isin));
    expect(fresh.getByText("Not analysed yet")).toBeInTheDocument();
    expect(fresh.getByText("never run")).toBeInTheDocument();
  });

  it("labels the date cells for the small-screen card layout", () => {
    render(<NavSyncList funds={[changedFund]} steps={steps} />);

    const row = rowOf(changedFund.isin);
    expect(within(row).getByText("2026-11-27").closest("[data-l]")).toHaveAttribute("data-l", "Latest NAV");
    expect(within(row).getByText("2026-11-20").closest("[data-l]")).toHaveAttribute("data-l", "Last analysed");
  });

  it("is read-only: nothing on it can be clicked", () => {
    render(<NavSyncList funds={funds} steps={steps} />);

    expect(screen.queryAllByRole("button")).toHaveLength(0);
  });

  it("shows an empty state when no fund matches", () => {
    render(<NavSyncList funds={[]} steps={steps} />);

    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });
});
