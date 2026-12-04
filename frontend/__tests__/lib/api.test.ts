import { afterEach, describe, expect, it, vi } from "vitest";
import { API_URL, ping } from "@/lib/api";

describe("ping", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("calls GET /api/ping and returns the parsed body", async () => {
    const body = { status: "ok", utc: "2026-12-04T10:00:00+00:00" };
    const fetchMock = vi.fn().mockResolvedValue(Response.json(body));
    vi.stubGlobal("fetch", fetchMock);

    const result = await ping();

    expect(fetchMock).toHaveBeenCalledWith(`${API_URL}/api/ping`, expect.objectContaining({ cache: "no-store" }));
    expect(result).toEqual(body);
  });

  it("throws on a non-2xx response", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(null, { status: 503 })));

    await expect(ping()).rejects.toThrow("Ping failed: HTTP 503");
  });
});
