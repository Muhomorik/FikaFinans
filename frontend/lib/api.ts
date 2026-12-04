import type { PingResponse } from "@/lib/types";

/** Function App base URL. Local default matches the FunctionApp launch profile (`--port 7230`). */
export const API_URL = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:7230";

/**
 * Smoke-test the backend: `GET /api/ping`.
 * The only endpoint the frontend calls for now — no real data yet.
 */
export async function ping(signal?: AbortSignal): Promise<PingResponse> {
  const response = await fetch(`${API_URL}/api/ping`, { signal, cache: "no-store" });
  if (!response.ok) {
    throw new Error(`Ping failed: HTTP ${response.status}`);
  }
  return (await response.json()) as PingResponse;
}
