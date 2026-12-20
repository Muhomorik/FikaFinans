import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncScope } from "@/components/nav-sync/nav-sync-scope";

describe("NavSyncScope", () => {
  it("names the company the funds are filtered to", () => {
    render(<NavSyncScope company="Schroder" />);

    expect(screen.getByText("Company:")).toBeInTheDocument();
    expect(screen.getByText("Schroder")).toBeInTheDocument();
  });

  it("shows nothing when the funds are not filtered", () => {
    const { container } = render(<NavSyncScope company={null} />);

    expect(container).toBeEmptyDOMElement();
  });
});
