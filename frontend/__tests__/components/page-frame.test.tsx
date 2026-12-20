import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { PageFrame } from "@/components/page-frame";

describe("PageFrame", () => {
  it("wraps the page in the site header, navigation and footer", () => {
    render(
      <PageFrame>
        <p>Page body</p>
      </PageFrame>,
    );

    expect(screen.getByRole("banner")).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Main" })).toBeInTheDocument();
    expect(screen.getByRole("contentinfo")).toBeInTheDocument();
  });

  it("puts the page body in main", () => {
    render(
      <PageFrame>
        <p>Page body</p>
      </PageFrame>,
    );

    expect(within(screen.getByRole("main")).getByText("Page body")).toBeInTheDocument();
  });

  it("warns about the free tier at the top of every page, above the page body", () => {
    render(
      <PageFrame>
        <p>Page body</p>
      </PageFrame>,
    );

    const main = screen.getByRole("main");
    const note = within(main).getByRole("note");
    const body = within(main).getByText("Page body");
    expect(note).toHaveTextContent("Free tier");
    expect(note.compareDocumentPosition(body) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });
});
