import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { NavSyncFilters } from "@/components/nav-sync/nav-sync-filters";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";

const { counts } = navSyncOverviewFixture;

function setup(overrides: Partial<React.ComponentProps<typeof NavSyncFilters>> = {}) {
  const props = {
    counts,
    group: null,
    onGroupChange: vi.fn(),
    search: "",
    onSearchChange: vi.fn(),
    ...overrides,
  };
  render(<NavSyncFilters {...props} />);
  return props;
}

describe("NavSyncFilters", () => {
  it("shows a chip per group with its count", () => {
    setup();

    expect(screen.getByRole("button", { name: "All 12" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Will raise 6" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "In run 2" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Up to date 4" })).toBeInTheDocument();
  });

  it("marks 'All' as pressed when no group is chosen", () => {
    setup({ group: null });

    expect(screen.getByRole("button", { name: "All 12" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: "In run 2" })).toHaveAttribute("aria-pressed", "false");
  });

  it("marks the chosen group as pressed", () => {
    setup({ group: "inRun" });

    expect(screen.getByRole("button", { name: "In run 2" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: "All 12" })).toHaveAttribute("aria-pressed", "false");
  });

  it("reports the group when a chip is clicked, and null for 'All'", async () => {
    const { onGroupChange } = setup({ group: "inRun" });

    await userEvent.click(screen.getByRole("button", { name: "Will raise 6" }));
    expect(onGroupChange).toHaveBeenLastCalledWith("willRaise");

    await userEvent.click(screen.getByRole("button", { name: "All 12" }));
    expect(onGroupChange).toHaveBeenLastCalledWith(null);
  });

  it("explains a group in the chip's tooltip", () => {
    setup();

    expect(screen.getByRole("button", { name: "Will raise 6" })).toHaveAttribute(
      "title",
      "New and Changed: Raise sends a signal for each",
    );
  });

  it("has a labelled search box showing the current text", () => {
    setup({ search: "euro" });

    expect(screen.getByRole("searchbox", { name: "Search ISIN or name" })).toHaveValue("euro");
  });

  it("reports what is typed in the search box", async () => {
    const { onSearchChange } = setup();

    await userEvent.type(screen.getByRole("searchbox", { name: "Search ISIN or name" }), "x");

    expect(onSearchChange).toHaveBeenCalledWith("x");
  });
});
