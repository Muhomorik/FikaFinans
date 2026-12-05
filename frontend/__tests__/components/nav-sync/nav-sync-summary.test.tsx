import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncSummary } from "@/components/nav-sync/nav-sync-summary";
import { formatReadTime } from "@/lib/nav-sync/format";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { readAt, counts } = navSyncOverviewFixture;

describe("NavSyncSummary", () => {
  it("shows the company filter", () => {
    render(<NavSyncSummary readAt={readAt} companyFilter="Schroder" total={counts.total} />);

    expect(screen.getByText("Company filter")).toBeInTheDocument();
    expect(screen.getByText("Schroder")).toBeInTheDocument();
  });

  it("says 'All companies' when there is no filter", () => {
    render(<NavSyncSummary readAt={readAt} companyFilter={null} total={counts.total} />);

    expect(screen.getByText("All companies")).toBeInTheDocument();
  });

  it("shows when the overview was read, as local HH:MM", () => {
    render(<NavSyncSummary readAt={readAt} companyFilter="Schroder" total={counts.total} />);

    expect(screen.getByText("Read")).toBeInTheDocument();
    expect(screen.getByText(formatReadTime(readAt))).toBeInTheDocument();
  });

  it("shows how many funds there are", () => {
    render(<NavSyncSummary readAt={readAt} companyFilter="Schroder" total={counts.total} />);

    expect(screen.getByText("12 funds")).toBeInTheDocument();
  });

  it("uses the singular for one fund", () => {
    render(<NavSyncSummary readAt={readAt} companyFilter="Schroder" total={1} />);

    expect(screen.getByText("1 fund")).toBeInTheDocument();
  });

  it("shows the sample-data note only when asked to", () => {
    const { rerender } = render(<NavSyncSummary readAt={readAt} companyFilter="Schroder" total={12} isSample />);
    expect(screen.getByText("Sample data, backend not connected")).toBeInTheDocument();

    rerender(<NavSyncSummary readAt={readAt} companyFilter="Schroder" total={12} />);
    expect(screen.queryByText("Sample data, backend not connected")).not.toBeInTheDocument();
  });
});
