import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncFundPanel } from "@/components/nav-sync/nav-sync-fund-panel";
import { describeNavSyncFund } from "@/lib/nav-sync/format";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import type { NavSyncFundDto } from "@/lib/types";

const { funds } = navSyncOverviewFixture;
const newFund: NavSyncFundDto = funds.find((f) => f.status === "new")!;
const changedFund: NavSyncFundDto = funds.find((f) => f.status === "changed")!;

describe("NavSyncFundPanel", () => {
  it("asks for a selection when no fund is selected", () => {
    render(<NavSyncFundPanel fund={null} />);

    expect(screen.getByText("Select a fund")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { level: 3 })).not.toBeInTheDocument();
  });

  it("shows the fund's name, ISIN, company and status", () => {
    render(<NavSyncFundPanel fund={changedFund} />);

    expect(screen.getByRole("heading", { level: 3, name: changedFund.name })).toBeInTheDocument();
    expect(screen.getByText(changedFund.isin)).toBeInTheDocument();
    expect(screen.getByText(changedFund.companyName)).toBeInTheDocument();
    expect(screen.getByText("Changed")).toBeInTheDocument();
  });

  it("explains why the fund has its status", () => {
    render(<NavSyncFundPanel fund={changedFund} />);

    expect(screen.getByText(describeNavSyncFund(changedFund))).toBeInTheDocument();
  });

  it("shows both dates with where each comes from", () => {
    render(<NavSyncFundPanel fund={changedFund} />);

    const latest = screen.getByText("Latest NAV").closest("div")!;
    expect(within(latest).getByText("Nov 27, 2026")).toBeInTheDocument();
    expect(within(latest).getByText("YieldRaccoon")).toBeInTheDocument();

    const processed = screen.getByText("Last processed").closest("div")!;
    expect(within(processed).getByText("Nov 20, 2026")).toBeInTheDocument();
    expect(within(processed).getByText("Progress table")).toBeInTheDocument();
  });

  it("shows a dash when the fund was never processed", () => {
    render(<NavSyncFundPanel fund={newFund} />);

    const processed = screen.getByText("Last processed").closest("div")!;
    expect(within(processed).getByText("—")).toBeInTheDocument();
  });
});
