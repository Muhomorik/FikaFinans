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

  it("outlines a fund that was never analysed", () => {
    render(<NavSyncStatusLabel status="new" />);

    const chip = screen.getByText("Not analysed yet").parentElement;
    expect(chip).toHaveClass("border-primary", "text-primary", "bg-card");
  });

  it("tints a fund with new NAV with the brand colour", () => {
    render(<NavSyncStatusLabel status="changed" />);

    expect(screen.getByText("New NAV").parentElement).toHaveClass("bg-primary/10", "text-primary");
  });

  it("shows a pulsing pip instead of an icon while analysing", () => {
    const { container } = render(<NavSyncStatusLabel status="processing" />);

    expect(container.querySelector("svg")).toBeNull();
    const pip = container.querySelector('[data-slot="pip"]');
    expect(pip).toHaveAttribute("aria-hidden", "true");
    expect(pip).toHaveClass("motion-safe:animate-pulse");
    expect(screen.getByText("Analysing").parentElement).toHaveClass("bg-primary/10", "text-primary");
  });

  it("keeps a finished fund muted", () => {
    render(<NavSyncStatusLabel status="upToDate" />);

    const chip = screen.getByText("Up to date").parentElement;
    expect(chip).toHaveClass("bg-muted", "text-muted-foreground");
    expect(chip).not.toHaveClass("text-primary");
  });
});
