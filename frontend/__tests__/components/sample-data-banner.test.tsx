import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { SampleDataBanner } from "@/components/sample-data-banner";

describe("SampleDataBanner", () => {
  it("says the data is sample data, and why", () => {
    render(<SampleDataBanner reason="backend not connected" />);

    expect(screen.getByRole("status")).toHaveTextContent("Sample data · backend not connected");
  });

  it("has a decorative icon, so the words carry the meaning", () => {
    const { container } = render(<SampleDataBanner reason="backend unreachable" />);

    expect(container.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
  });

  it("uses the amber warning token and has nothing to dismiss", () => {
    render(<SampleDataBanner reason="backend unreachable" />);

    expect(screen.getByRole("status")).toHaveClass("bg-mixed/10");
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
