import { PIPELINE_STEPS, stepHref } from "@/lib/pipeline/steps";

/**
 * How far one part of a feature is built.
 * - `done`: built and working.
 * - `in-progress`: partly built.
 * - `not-started`: nothing yet.
 * - `n/a`: this part doesn't apply to the feature.
 */
export type ImplementationState = "done" | "in-progress" | "not-started" | "n/a";

/** One part of a feature: its state, plus an optional label and tooltip. */
export interface PartStatus {
  state: ImplementationState;
  /** Replaces the state's own label in the badge, e.g. "Mock data" for an in-progress frontend. */
  label?: string;
  /** Shown as a tooltip, e.g. which kind of trigger the wiring will be. */
  note?: string;
}

/** One row of the implementation table: a feature and the state of its three parts. */
export interface ImplementationRow {
  key: string;
  /** The step number, or `undefined` for a feature outside the pipeline (NAV sync). */
  number?: number;
  name: string;
  href: string;
  /** The feature's Azure Function, including the storage it reads and writes. */
  backend: PartStatus;
  /** The feature's page: a real page, not the step placeholder. */
  frontend: PartStatus;
  /** The trigger that starts the feature's Function in the cloud. */
  wiring: PartStatus;
}

/**
 * When the statuses below were last checked. A plain string, not a `Date`: the page is pre-rendered on the build
 * machine, so it must not format dates itself. Update it with every status change.
 */
export const IMPLEMENTATION_STATUS_UPDATED = "Dec 6, 2026";

const NOT_STARTED: PartStatus = { state: "not-started" };

/** Features outside the pipeline. */
export const FEATURE_ROWS: readonly ImplementationRow[] = [
  {
    key: "nav-sync",
    name: "NAV Sync",
    href: "/nav-sync",
    backend: { state: "done", note: "GET /api/nav-sync" },
    frontend: { state: "in-progress", label: "Mock data", note: "The page reads a fixture, not the API" },
    wiring: { state: "n/a", note: "Called by the page, no trigger" },
  },
];

/** What starts each step in the cloud. Steps 2–8 follow the step before; 9 and 10 run once a day. */
function wiringNote(number: number): string {
  if (number === 1) return "Queue trigger on new NAV prices";
  if (number >= 9) return "Daily timer trigger";
  return `Queue trigger on step ${number - 1} done`;
}

/**
 * Per-step overrides, keyed by step number. A step missing here has all three parts not started.
 * Example: `1: { backend: { state: "in-progress" } }`.
 */
const STEP_STATUS: Partial<Record<number, Partial<Pick<ImplementationRow, "backend" | "frontend" | "wiring">>>> = {};

/** The pipeline steps, in run order. */
export const STEP_ROWS: readonly ImplementationRow[] = PIPELINE_STEPS.map((step) => ({
  key: step.slug,
  number: step.number,
  name: step.name,
  href: stepHref(step),
  backend: NOT_STARTED,
  frontend: NOT_STARTED,
  wiring: { state: "not-started", note: wiringNote(step.number) },
  ...STEP_STATUS[step.number],
}));
