import { describe, expect, it } from "vitest";
import { FEATURE_ROWS, STEP_ROWS } from "@/lib/implementation-status";

describe("STEP_ROWS", () => {
  it("has one row per pipeline step, in order", () => {
    expect(STEP_ROWS.map((row) => row.number)).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
  });

  it("links each step to its page", () => {
    expect(STEP_ROWS[0].href).toBe("/pipeline/01-data-loader");
  });

  it("notes which trigger will start each step", () => {
    expect(STEP_ROWS[0].wiring.note).toBe("Queue trigger on new NAV prices");
    expect(STEP_ROWS[3].wiring.note).toBe("Queue trigger on step 3 done");
    expect(STEP_ROWS[9].wiring.note).toBe("Daily timer trigger");
  });
});

describe("FEATURE_ROWS", () => {
  it("lists NAV Sync with its page link", () => {
    expect(FEATURE_ROWS.map((row) => [row.name, row.href])).toEqual([["NAV Sync", "/nav-sync"]]);
  });
});
