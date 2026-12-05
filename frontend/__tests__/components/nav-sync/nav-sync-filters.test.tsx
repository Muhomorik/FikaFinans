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
    updatedAt: null,
    ...overrides,
  };
  render(<NavSyncFilters {...props} />);
  return props;
}

describe("NavSyncFilters", () => {
  it("shows a chip per group with its count", () => {
    setup();

    expect(screen.getByRole("button", { name: "All 16" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Waiting 3" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Analysing 1" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Up to date 12" })).toBeInTheDocument();
  });

  it("marks 'All' as pressed when no group is chosen", () => {
    setup({ group: null });

    expect(screen.getByRole("button", { name: "All 16" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: "Analysing 1" })).toHaveAttribute("aria-pressed", "false");
  });

  it("marks the chosen group as pressed", () => {
    setup({ group: "analysing" });

    expect(screen.getByRole("button", { name: "Analysing 1" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: "All 16" })).toHaveAttribute("aria-pressed", "false");
  });

  it("reports the group when a chip is clicked, and null for 'All'", async () => {
    const { onGroupChange } = setup({ group: "analysing" });

    await userEvent.click(screen.getByRole("button", { name: "Waiting 3" }));
    expect(onGroupChange).toHaveBeenLastCalledWith("waiting");

    await userEvent.click(screen.getByRole("button", { name: "All 16" }));
    expect(onGroupChange).toHaveBeenLastCalledWith(null);
  });

  it("explains a group in the chip's tooltip", () => {
    setup();

    expect(screen.getByRole("button", { name: "Waiting 3" })).toHaveAttribute("title", "New NAV, or never analysed");
  });

  it("says when the overview was updated, in local time", () => {
    setup({ updatedAt: new Date(2026, 11, 3, 8, 4).toISOString() });

    expect(screen.getByText("Updated 2026-12-03 08:04")).toBeInTheDocument();
  });

  it("says nothing about an update when there is no real one", () => {
    setup({ updatedAt: null });

    expect(screen.queryByText(/^Updated/)).not.toBeInTheDocument();
  });

  it("has a labelled search box showing the current text", () => {
    setup({ search: "china" });

    expect(screen.getByRole("searchbox", { name: "Search fund or ISIN" })).toHaveValue("china");
  });

  it("reports what is typed in the search box", async () => {
    const { onSearchChange } = setup();

    await userEvent.type(screen.getByRole("searchbox", { name: "Search fund or ISIN" }), "x");

    expect(onSearchChange).toHaveBeenCalledWith("x");
  });
});
