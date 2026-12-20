import { render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import HomePage from "@/app/page";

describe("HomePage", () => {
  beforeEach(() => {
    // The page pings the backend on mount; never hit the network in tests.
    vi.stubGlobal("fetch", vi.fn(() => new Promise(() => {})));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("renders the page title", () => {
    render(<HomePage />);

    expect(screen.getByRole("heading", { level: 1, name: "Implementation status" })).toBeInTheDocument();
  });

  it("warns about the free tier", () => {
    render(<HomePage />);

    expect(screen.getByRole("note")).toHaveTextContent("Free tier");
  });

  it("renders the backend status panel", () => {
    render(<HomePage />);

    expect(screen.getByRole("region", { name: "Backend status" })).toBeInTheDocument();
  });

  it("renders the implementation table after the backend status", () => {
    render(<HomePage />);

    const backend = screen.getByRole("region", { name: "Backend status" });
    const implementation = screen.getByRole("region", { name: "Implementation status" });
    expect(backend.compareDocumentPosition(implementation) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });
});
