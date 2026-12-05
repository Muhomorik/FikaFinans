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

  it("renders the app title", () => {
    render(<HomePage />);

    expect(screen.getByRole("heading", { level: 1, name: "FikaFinans" })).toBeInTheDocument();
  });

  it("warns about the free tier", () => {
    render(<HomePage />);

    expect(screen.getByRole("note")).toHaveTextContent("Free tier");
  });

  it("renders the backend status panel", () => {
    render(<HomePage />);

    expect(screen.getByRole("region", { name: "Backend status" })).toBeInTheDocument();
  });
});
