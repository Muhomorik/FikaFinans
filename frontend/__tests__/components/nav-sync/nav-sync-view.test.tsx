import { act, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { NavSyncView } from "@/components/nav-sync/nav-sync-view";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import { loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";

const flags = vi.hoisted(() => ({ sample: true }));
vi.mock("@/lib/nav-sync/load-nav-sync-overview", () => ({
  loadNavSyncOverview: vi.fn(),
  get NAV_SYNC_IS_SAMPLE() {
    return flags.sample;
  },
}));

const { funds } = navSyncOverviewFixture;
const loader = vi.mocked(loadNavSyncOverview);

/** The data rows only, without the header row. */
function dataRows(): HTMLElement[] {
  return screen.getAllByRole("row").slice(1);
}

describe("NavSyncView", () => {
  beforeEach(() => {
    flags.sample = true;
    loader.mockReset();
    loader.mockImplementation(() => Promise.resolve(structuredClone(navSyncOverviewFixture)));
  });

  it("shows a loading status, then the funds", async () => {
    render(<NavSyncView />);

    expect(screen.getByRole("status")).toHaveTextContent("Loading NAV Sync…");

    expect(await screen.findAllByRole("row")).toHaveLength(funds.length + 1);
    expect(screen.queryByText("Loading NAV Sync…")).not.toBeInTheDocument();
  });

  it("names the company filter", async () => {
    render(<NavSyncView />);

    expect(await screen.findByText("Schroder")).toBeInTheDocument();
    expect(screen.getByText("Company:")).toBeInTheDocument();
  });

  it("shows the sample-data banner, and no check time, while the data is sample data", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    expect(screen.getByRole("status")).toHaveTextContent("Sample data · backend not connected");
    expect(screen.queryByText(/YR check/)).not.toBeInTheDocument();
  });

  it("shows when YieldRaccoon was checked, and no banner, once the data is real", async () => {
    flags.sample = false;
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    expect(screen.getByText(/^YR checked \d{4}-\d{2}-\d{2} \d{2}:\d{2}$/)).toBeInTheDocument();
    expect(screen.queryByText(/Sample data/)).not.toBeInTheDocument();
  });

  it("says YieldRaccoon was never checked when the backend has no check yet", async () => {
    flags.sample = false;
    loader.mockImplementation(() => Promise.resolve({ ...structuredClone(navSyncOverviewFixture), navCheckedAt: null }));
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    expect(screen.getByText("No YR check yet")).toBeInTheDocument();
  });

  it("narrows the list to a group when its pill is clicked", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.click(screen.getByRole("button", { name: "Analysing 1" }));

    expect(dataRows()).toHaveLength(1);
    expect(screen.getByRole("button", { name: "Analysing 1" })).toHaveAttribute("aria-pressed", "true");
  });

  it("lists Waiting funds first", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    for (const row of dataRows().slice(0, 3)) {
      expect(row).toHaveTextContent(/New NAV|Not analysed yet/);
    }
  });

  it("filters by the search text", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.type(screen.getByRole("searchbox", { name: "Search fund or ISIN" }), "taiwanese");

    expect(dataRows()).toHaveLength(1);
    expect(within(dataRows()[0]).getByText("Schroder ISF Taiwanese Equity")).toBeInTheDocument();
  });

  it("shows the empty state when nothing matches", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.type(screen.getByRole("searchbox", { name: "Search fund or ISIN" }), "zzz");

    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });

  it("refreshes quietly when the window gets focus: the list stays on screen", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");
    await act(async () => {}); // let React attach the focus listener

    act(() => {
      window.dispatchEvent(new Event("focus"));
    });

    expect(loader).toHaveBeenCalledTimes(2);
    expect(screen.queryByText("Loading NAV Sync…")).not.toBeInTheDocument();
    expect(screen.getAllByRole("row")).toHaveLength(funds.length + 1);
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
