import { describe, expect, it } from "vitest";
import {
  PIPELINE_STEPS,
  formatStepNumber,
  getStep,
  getStepMetadata,
  stepHref,
} from "@/lib/pipeline/steps";

describe("PIPELINE_STEPS", () => {
  it("has the ten steps in order, numbered 1 to 10", () => {
    expect(PIPELINE_STEPS.map((s) => s.number)).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
  });

  it("names the steps like the backend does", () => {
    expect(PIPELINE_STEPS.map((s) => s.name)).toEqual([
      "Data Loader",
      "Metrics Calculator",
      "Macro Analyst",
      "Signal Scorer",
      "Macro Aligner",
      "Catalyst Tagger",
      "Thesis Validator",
      "Recommender",
      "Universe Enricher",
      "Portfolio Constructor",
    ]);
  });

  it("has the route slugs the page folders use", () => {
    expect(PIPELINE_STEPS.map((s) => s.slug)).toEqual([
      "01-data-loader",
      "02-metrics-calculator",
      "03-macro-analyst",
      "04-signal-scorer",
      "05-macro-aligner",
      "06-catalyst-tagger",
      "07-thesis-validator",
      "08-recommender",
      "09-universe-enricher",
      "10-portfolio-constructor",
    ]);
  });

  it("has the C# step name and progress column of each step", () => {
    expect(getStep(1)).toMatchObject({ csharpName: "DataLoader", column: "Step01Json" });
    expect(getStep(4)).toMatchObject({ csharpName: "SignalScorer", column: "Step04Json" });
    expect(getStep(10)).toMatchObject({ csharpName: "PortfolioConstructor", column: "Step10Json" });
  });
});

describe("getStep", () => {
  it("returns the step with that number", () => {
    expect(getStep(4).name).toBe("Signal Scorer");
  });

  it.each([0, 11, 2.5])("throws for step %s, which doesn't exist", (number) => {
    expect(() => getStep(number)).toThrow(`There is no pipeline step ${number}`);
  });
});

describe("formatStepNumber", () => {
  it("pads to two digits", () => {
    expect(formatStepNumber(4)).toBe("04");
    expect(formatStepNumber(10)).toBe("10");
  });
});

describe("stepHref", () => {
  it("links to the step's page", () => {
    expect(stepHref(getStep(4))).toBe("/pipeline/04-signal-scorer");
  });
});

describe("getStepMetadata", () => {
  it("titles the page with the step number and name", () => {
    expect(getStepMetadata(4).title).toBe("Step 04 · Signal Scorer · FikaFinans");
  });
});
