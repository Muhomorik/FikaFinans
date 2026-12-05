import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { NavSyncView } from "@/components/nav-sync/nav-sync-view";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import { loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";

vi.mock("@/lib/nav-sync/load-nav-sync-overview", () => ({ loadNavSyncOverview: vi.fn() }));

const { funds } = navSyncOverviewFixture;
const loader = vi.mocked(loadNavSyncOverview);

/** The data rows only, without the header row. */
function dataRows(): HTMLElement[] {
  return screen.getAllByRole("row").slice(1);
}

describe("NavSyncView", () => {
  beforeEach(() => {
    loader.mockReset();
    loader.mockImplementation(() => Promise.resolve(structuredClone(navSyncOverviewFixture)));
  });

  it("shows a loading status, then the funds", async () => {
    render(<NavSyncView />);

    expect(screen.getByRole("status")).toHaveTextContent("Loading NAV Sync…");

    expect(await screen.findAllByRole("row")).toHaveLength(funds.length + 1);
    expect(screen.queryByText("Loading NAV Sync…")).not.toBeInTheDocument();
  });

  it("shows the summary with the sample-data note", async () => {
    render(<NavSyncView />);

    expect(await screen.findByText("Schroder")).toBeInTheDocument();
    expect(screen.getByText("16 funds")).toBeInTheDocument();
    expect(screen.getByText("Sample data, backend not connected")).toBeInTheDocument();
  });

  it("narrows the table to a group when its chip is clicked", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.click(screen.getByRole("button", { name: "Analysing 1" }));

    expect(dataRows()).toHaveLength(1);
    expect(screen.getByRole("button", { name: "Analysing 1" })).toHaveAttribute("aria-pressed", "true");
  });

  it("lists Waiting funds first", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    const firstThree = dataRows().slice(0, 3);
    for (const row of firstThree) {
      expect(row).toHaveTextContent(/New NAV|Not analysed yet/);
    }
  });

  it("filters by the search text", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.type(screen.getByRole("searchbox", { name: "Search ISIN or name" }), "taiwanese");

    expect(dataRows()).toHaveLength(1);
    expect(screen.getByText("Schroder ISF Taiwanese Equity")).toBeInTheDocument();
  });

  it("shows the empty state when nothing matches", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.type(screen.getByRole("searchbox", { name: "Search ISIN or name" }), "zzz");

    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });

  it("loads again when Refresh is clicked", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.click(screen.getByRole("button", { name: "Refresh" }));

    expect(loader).toHaveBeenCalledTimes(2);
    expect(await screen.findAllByRole("row")).toHaveLength(funds.length + 1);
  });

  it("disables Refresh while loading", async () => {
    loader.mockImplementation(() => new Promise(() => {}));
    render(<NavSyncView />);

    expect(screen.getByRole("button", { name: "Refresh" })).toBeDisabled();
  });

  it("shows the error and loads again on Retry when the load fails", async () => {
    loader.mockRejectedValueOnce(new Error("Backend offline"));
    render(<NavSyncView />);

    expect(await screen.findByText("Couldn't load NAV Sync")).toBeInTheDocument();
    expect(screen.getByText("Backend offline")).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Retry" }));

    expect(await screen.findAllByRole("row")).toHaveLength(funds.length + 1);
  });

  it("aborts the load when it unmounts", () => {
    loader.mockImplementation(() => new Promise(() => {}));
    const { unmount } = render(<NavSyncView />);
    const signal = loader.mock.calls[0][0] as AbortSignal;

    unmount();

    expect(signal.aborted).toBe(true);
  });
});
