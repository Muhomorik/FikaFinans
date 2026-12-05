import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncStatusLabel } from "@/components/nav-sync/nav-sync-status";
import type { NavSyncStatus } from "@/lib/types";

describe("NavSyncStatusLabel", () => {
  it.each<[NavSyncStatus, string]>([
    ["new", "Not analysed yet"],
    ["changed", "New NAV"],
    ["processing", "Analysing"],
    ["upToDate", "Up to date"],
  ])("shows the word for %s", (status, label) => {
    render(<NavSyncStatusLabel status={status} />);

    expect(screen.getByText(label)).toBeInTheDocument();
  });

  it("pairs the word with a decorative icon, so colour is never the only signal", () => {
    const { container } = render(<NavSyncStatusLabel status="changed" />);

    expect(container.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
  });

  it("tints statuses that need attention with the brand colour", () => {
    render(<NavSyncStatusLabel status="new" />);

    expect(screen.getByText("Not analysed yet").parentElement).toHaveClass("text-primary");
  });

  it("keeps settled statuses neutral", () => {
    render(<NavSyncStatusLabel status="upToDate" />);

    expect(screen.getByText("Up to date").parentElement).not.toHaveClass("text-primary");
  });
});
