import type { Metadata } from "next";

/** One step of the 10-step per-fund pipeline. Names come from `Docs/pipeline-data.md`. */
export interface PipelineStep {
  /** 1 to 10. */
  number: number;
  /** Route folder under `/pipeline`, e.g. `04-signal-scorer`. */
  slug: string;
  /** Display name, e.g. "Signal Scorer". */
  name: string;
  /** The C# step name, e.g. `SignalScorer` (in `IStep04SignalScorerEntry`). */
  csharpName: string;
  /** The `IsinProgress` column holding the step's output for a fund, e.g. `Step04Json`. */
  column: string;
}

/** `4` → `"04"`. */
export function formatStepNumber(number: number): string {
  return String(number).padStart(2, "0");
}

function define(number: number, name: string): PipelineStep {
  const padded = formatStepNumber(number);
  return {
    number,
    slug: `${padded}-${name.toLowerCase().replaceAll(" ", "-")}`,
    name,
    csharpName: name.replaceAll(" ", ""),
    column: `Step${padded}Json`,
  };
}

/** The pipeline steps in run order. Step 10 reads across every fund; the others run per fund. */
export const PIPELINE_STEPS: readonly PipelineStep[] = [
  define(1, "Data Loader"),
  define(2, "Metrics Calculator"),
  define(3, "Macro Analyst"),
  define(4, "Signal Scorer"),
  define(5, "Macro Aligner"),
  define(6, "Catalyst Tagger"),
  define(7, "Thesis Validator"),
  define(8, "Recommender"),
  define(9, "Universe Enricher"),
  define(10, "Portfolio Constructor"),
];

/** The step with that number. Throws for a number that isn't a step, so a typo in a page fails the build. */
export function getStep(number: number): PipelineStep {
  const step = PIPELINE_STEPS.find((candidate) => candidate.number === number);
  if (!step) throw new Error(`There is no pipeline step ${number}`);
  return step;
}

/** The route of a step's page, e.g. `/pipeline/04-signal-scorer`. */
export function stepHref(step: PipelineStep): string {
  return `/pipeline/${step.slug}`;
}

/** Page metadata for a step's page: "Step 04 · Signal Scorer · FikaFinans". */
export function getStepMetadata(number: number): Metadata {
  const step = getStep(number);
  return { title: `Step ${formatStepNumber(step.number)} · ${step.name} · FikaFinans` };
}
