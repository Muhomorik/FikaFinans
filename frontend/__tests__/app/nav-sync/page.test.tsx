import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import NavSyncPage, { metadata } from "@/app/nav-sync/page";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import { loadNavSyncOverview } from "@/lib/nav-sync/load-nav-sync-overview";

vi.mock("@/lib/nav-sync/load-nav-sync-overview", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/nav-sync/load-nav-sync-overview")>()),
  loadNavSyncOverview: vi.fn(),
}));

describe("NavSyncPage", () => {
  beforeEach(() => {
    vi.mocked(loadNavSyncOverview).mockImplementation(() => Promise.resolve(structuredClone(navSyncOverviewFixture)));
  });

  it("has its own page title", () => {
    expect(metadata.title).toBe("NAV Sync · FikaFinans");
  });

  it("opens with the NAV Sync section header", () => {
    render(<NavSyncPage />);

    expect(screen.getByRole("heading", { level: 2, name: "NAV Sync" })).toBeInTheDocument();
    expect(screen.getByText("New NAV and analysis progress per fund")).toBeInTheDocument();
  });

  it("warns about the free tier above the section", () => {
    render(<NavSyncPage />);

    expect(screen.getByRole("note")).toHaveTextContent("Free tier");
  });

  it("shows the site navigation", () => {
    render(<NavSyncPage />);

    expect(screen.getByRole("navigation", { name: "Main" })).toBeInTheDocument();
  });

  it("shows the funds once loaded", async () => {
    render(<NavSyncPage />);

    expect(await screen.findAllByRole("row")).toHaveLength(navSyncOverviewFixture.funds.length + 1);
  });
});
