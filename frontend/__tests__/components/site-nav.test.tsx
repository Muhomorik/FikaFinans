import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SiteNav, isActiveLink } from "@/components/site-nav";

const pathname = vi.hoisted(() => ({ current: null as string | null }));
vi.mock("next/navigation", () => ({ usePathname: () => pathname.current }));

describe("isActiveLink", () => {
  it("matches the home link only on the home page", () => {
    expect(isActiveLink("/", "/")).toBe(true);
    expect(isActiveLink("/", "/nav-sync/")).toBe(false);
  });

  it("matches a section link with or without a trailing slash", () => {
    expect(isActiveLink("/nav-sync", "/nav-sync")).toBe(true);
    expect(isActiveLink("/nav-sync", "/nav-sync/")).toBe(true);
  });

  it("matches pages below a section", () => {
    expect(isActiveLink("/pipeline", "/pipeline/01-data-loader/")).toBe(true);
  });

  it("does not match a different section that starts with the same letters", () => {
    expect(isActiveLink("/nav", "/nav-sync/")).toBe(false);
  });

  it("matches nothing when the path is unknown", () => {
    expect(isActiveLink("/", null)).toBe(false);
  });
});

describe("SiteNav", () => {
  beforeEach(() => {
    pathname.current = null;
  });

  it("links to the overview, NAV Sync and the pipeline", () => {
    render(<SiteNav />);

    const nav = screen.getByRole("navigation", { name: "Main" });
    expect(nav).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Overview" })).toHaveAttribute("href", "/");
    expect(screen.getByRole("link", { name: "NAV Sync" })).toHaveAttribute("href", "/nav-sync");
    expect(screen.getByRole("link", { name: "Pipeline" })).toHaveAttribute("href", "/pipeline");
  });

  it("marks Pipeline on a step page", () => {
    pathname.current = "/pipeline/04-signal-scorer/";

    render(<SiteNav />);

    expect(screen.getByRole("link", { name: "Pipeline" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("link", { name: "NAV Sync" })).not.toHaveAttribute("aria-current");
  });

  it("marks the current page, and only that one", () => {
    pathname.current = "/nav-sync/";

    render(<SiteNav />);

    expect(screen.getByRole("link", { name: "NAV Sync" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("link", { name: "Overview" })).not.toHaveAttribute("aria-current");
  });

  it("marks the overview on the home page", () => {
    pathname.current = "/";

    render(<SiteNav />);

    expect(screen.getByRole("link", { name: "Overview" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("link", { name: "NAV Sync" })).not.toHaveAttribute("aria-current");
  });

  it("marks nothing when the path is unknown", () => {
    render(<SiteNav />);

    for (const link of screen.getAllByRole("link")) {
      expect(link).not.toHaveAttribute("aria-current");
    }
  });
});
