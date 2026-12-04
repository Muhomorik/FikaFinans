import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { BackendStatus } from "@/components/backend-status";

describe("BackendStatus", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("shows 'checking' while the ping is in flight", () => {
    vi.stubGlobal("fetch", vi.fn(() => new Promise(() => {})));

    render(<BackendStatus />);

    expect(screen.getByRole("status")).toHaveTextContent("Checking backend…");
  });

  it("shows 'online' when the ping succeeds", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(Response.json({ status: "ok", utc: "2026-12-04T10:00:00+00:00" })),
    );

    render(<BackendStatus />);

    expect(await screen.findByText("Backend online")).toBeInTheDocument();
  });

  it("shows 'offline' when the backend isn't running", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));

    render(<BackendStatus />);

    expect(await screen.findByText("Backend offline")).toBeInTheDocument();
    expect(screen.getByText("Failed to fetch")).toBeInTheDocument();
  });

  it("pings again when Retry is clicked", async () => {
    const fetchMock = vi.fn().mockRejectedValue(new TypeError("Failed to fetch"));
    vi.stubGlobal("fetch", fetchMock);
    render(<BackendStatus />);
    await screen.findByText("Backend offline");

    await userEvent.click(screen.getByRole("button", { name: "Retry" }));

    expect(fetchMock).toHaveBeenCalledTimes(2);
  });
});
