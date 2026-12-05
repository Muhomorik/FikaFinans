import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FreeTierBanner } from "@/components/free-tier-banner";

describe("FreeTierBanner", () => {
  it("warns about the slow first load and that the site may be offline", () => {
    render(<FreeTierBanner />);

    expect(screen.getByRole("note")).toHaveTextContent(
      "Free tier · first load up to 60 s · may be offline when the budget runs out",
    );
  });

  it("has a decorative icon, so the words carry the meaning", () => {
    const { container } = render(<FreeTierBanner />);

    expect(container.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
  });

  it("is always there: nothing to dismiss", () => {
    render(<FreeTierBanner />);

    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
