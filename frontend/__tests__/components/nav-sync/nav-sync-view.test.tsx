import { render, screen, within } from "@testing-library/react";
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
    expect(screen.getByText("12 funds")).toBeInTheDocument();
    expect(screen.getByText("Sample data, backend not connected")).toBeInTheDocument();
  });

  it("narrows the table to a group when its chip is clicked", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.click(screen.getByRole("button", { name: "In run 2" }));

    expect(dataRows()).toHaveLength(2);
    expect(screen.getByRole("button", { name: "In run 2" })).toHaveAttribute("aria-pressed", "true");
  });

  it("filters by the search text", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.type(screen.getByRole("searchbox", { name: "Search ISIN or name" }), "corporate");

    expect(dataRows()).toHaveLength(1);
    expect(screen.getByText("Schroder Sample Euro Corporate Bond A Acc")).toBeInTheDocument();
  });

  it("shows the empty state when nothing matches", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");

    await userEvent.type(screen.getByRole("searchbox", { name: "Search ISIN or name" }), "zzz");

    expect(screen.getByText("No funds match")).toBeInTheDocument();
  });

  it("asks for a selection, then shows the chosen fund in the panel", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");
    expect(screen.getByText("Select a fund")).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "LU0000000045" }));

    const panel = screen.getByRole("region", { name: "Selected fund" });
    expect(within(panel).getByRole("heading", { level: 3, name: "Schroder Sample US Large Cap A Acc" })).toBeInTheDocument();
    expect(screen.queryByText("Select a fund")).not.toBeInTheDocument();
  });

  it("loads again when Refresh is clicked, and keeps the selection", async () => {
    render(<NavSyncView />);
    await screen.findAllByRole("row");
    await userEvent.click(screen.getByRole("button", { name: "LU0000000045" }));

    await userEvent.click(screen.getByRole("button", { name: "Refresh" }));

    expect(loader).toHaveBeenCalledTimes(2);
    await screen.findAllByRole("row");
    expect(screen.getByRole("region", { name: "Selected fund" })).toBeInTheDocument();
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
