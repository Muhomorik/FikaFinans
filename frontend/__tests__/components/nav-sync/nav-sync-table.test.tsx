import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { NavSyncTable } from "@/components/nav-sync/nav-sync-table";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import type { NavSyncFundDto } from "@/lib/types";

const { funds } = navSyncOverviewFixture;
const newFund: NavSyncFundDto = funds.find((f) => f.status === "new")!;
const changedFund: NavSyncFundDto = funds.find((f) => f.status === "changed")!;
const upToDateFund: NavSyncFundDto = funds.find((f) => f.status === "upToDate")!;

function rowOf(isin: string): HTMLElement {
  return screen.getByRole("button", { name: isin }).closest("tr")!;
}

describe("NavSyncTable", () => {
  it("renders one row per fund plus the header row", () => {
    render(<NavSyncTable funds={funds} selectedIsin={null} onSelect={() => {}} />);

    expect(screen.getAllByRole("row")).toHaveLength(funds.length + 1);
    for (const header of ["Status", "ISIN", "Fund", "Latest NAV", "Last processed"]) {
      expect(screen.getByRole("columnheader", { name: header })).toBeInTheDocument();
    }
  });

  it("shows a fund's status, name and formatted dates", () => {
    render(<NavSyncTable funds={[changedFund]} selectedIsin={null} onSelect={() => {}} />);

    const row = within(rowOf(changedFund.isin));
    expect(row.getByText("Changed")).toBeInTheDocument();
    expect(row.getByText(changedFund.name)).toBeInTheDocument();
    expect(row.getByText("Nov 27, 2026")).toBeInTheDocument();
    expect(row.getByText("Nov 20, 2026")).toBeInTheDocument();
  });

  it("puts the company in the fund name's tooltip", () => {
    render(<NavSyncTable funds={[newFund]} selectedIsin={null} onSelect={() => {}} />);

    expect(screen.getByText(newFund.name)).toHaveAttribute("title", newFund.companyName);
  });

  it("shows a muted dash when the fund was never processed", () => {
    render(<NavSyncTable funds={[newFund]} selectedIsin={null} onSelect={() => {}} />);

    expect(within(rowOf(newFund.isin)).getByText("—")).toHaveClass("text-muted-foreground");
  });

  it("highlights the latest NAV only when it is newer than the last processed one", () => {
    render(<NavSyncTable funds={[changedFund, upToDateFund]} selectedIsin={null} onSelect={() => {}} />);

    const newer = within(rowOf(changedFund.isin)).getByText("Nov 27, 2026");
    const settled = within(rowOf(upToDateFund.isin)).getAllByText("Nov 27, 2026")[0];
    expect(newer).toHaveClass("text-primary");
    expect(settled).not.toHaveClass("text-primary");
  });

  it("calls onSelect with the ISIN when a row's button is clicked", async () => {
    const onSelect = vi.fn();
    render(<NavSyncTable funds={funds} selectedIsin={null} onSelect={onSelect} />);

    await userEvent.click(screen.getByRole("button", { name: newFund.isin }));

    expect(onSelect).toHaveBeenCalledWith(newFund.isin);
  });

  it("calls onSelect when the row itself is clicked", async () => {
    const onSelect = vi.fn();
    render(<NavSyncTable funds={funds} selectedIsin={null} onSelect={onSelect} />);

    await userEvent.click(within(rowOf(changedFund.isin)).getByText(changedFund.name));

    expect(onSelect).toHaveBeenCalledWith(changedFund.isin);
  });

  it("marks only the selected fund", () => {
    render(<NavSyncTable funds={funds} selectedIsin={changedFund.isin} onSelect={() => {}} />);

    expect(screen.getByRole("button", { name: changedFund.isin })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: newFund.isin })).toHaveAttribute("aria-pressed", "false");
  });

  it("shows an empty state when no fund matches", () => {
    render(<NavSyncTable funds={[]} selectedIsin={null} onSelect={() => {}} />);

    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });
});
