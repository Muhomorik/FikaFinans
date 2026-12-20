import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { ImplementationStatus, StatusBadge } from "@/components/implementation-status";

describe("ImplementationStatus", () => {
  it("lists NAV Sync and the ten pipeline steps", () => {
    render(<ImplementationStatus />);

    expect(within(screen.getByRole("list", { name: "Features" })).getAllByRole("listitem")).toHaveLength(1);
    expect(within(screen.getByRole("list", { name: "Pipeline steps" })).getAllByRole("listitem")).toHaveLength(10);
  });

  it("links each row to its page", () => {
    render(<ImplementationStatus />);

    expect(screen.getByRole("link", { name: "NAV Sync" })).toHaveAttribute("href", "/nav-sync");
    expect(screen.getByRole("link", { name: "Data Loader" })).toHaveAttribute("href", "/pipeline/01-data-loader");
  });

  it("names the part each badge belongs to", () => {
    render(<ImplementationStatus />);

    const navSync = screen.getByRole("link", { name: "NAV Sync" }).closest("li")!;
    expect(within(navSync).getByText("Backend").nextSibling).toHaveTextContent("Done");
    expect(within(navSync).getByText("Frontend").nextSibling).toHaveTextContent("Mock data");
    expect(within(navSync).getByText("Event wiring").nextSibling).toHaveTextContent("N/A");
  });
});

describe("StatusBadge", () => {
  it.each([
    ["done", "Done"],
    ["in-progress", "In progress"],
    ["not-started", "Not started"],
    ["n/a", "N/A"],
  ] as const)("labels %s as %s", (state, label) => {
    render(<StatusBadge status={{ state }} />);

    expect(screen.getByText(label)).toBeInTheDocument();
  });

  it("prefers a custom label and shows the note as a tooltip", () => {
    render(<StatusBadge status={{ state: "in-progress", label: "Mock data", note: "Fixture" }} />);

    expect(screen.getByText("Mock data")).toHaveAttribute("title", "Fixture");
  });
});
