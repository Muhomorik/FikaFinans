import { render, screen } from "@testing-library/react";
import type { Metadata } from "next";
import type { ComponentType } from "react";
import { describe, expect, it } from "vitest";
import PipelineIndexPage, { metadata as indexMetadata } from "@/app/pipeline/page";
import PipelineLayout from "@/app/pipeline/layout";
import { PIPELINE_STEPS, formatStepNumber, stepHref } from "@/lib/pipeline/steps";

type StepPage = { default: ComponentType; metadata: Metadata };

// One entry per step folder. A copy-paste slip (page 05 showing step 04) fails here.
const STEP_PAGES: Record<number, () => Promise<StepPage>> = {
  1: () => import("@/app/pipeline/01-data-loader/page"),
  2: () => import("@/app/pipeline/02-metrics-calculator/page"),
  3: () => import("@/app/pipeline/03-macro-analyst/page"),
  4: () => import("@/app/pipeline/04-signal-scorer/page"),
  5: () => import("@/app/pipeline/05-macro-aligner/page"),
  6: () => import("@/app/pipeline/06-catalyst-tagger/page"),
  7: () => import("@/app/pipeline/07-thesis-validator/page"),
  8: () => import("@/app/pipeline/08-recommender/page"),
  9: () => import("@/app/pipeline/09-universe-enricher/page"),
  10: () => import("@/app/pipeline/10-portfolio-constructor/page"),
};

describe("pipeline step pages", () => {
  it.each(PIPELINE_STEPS.map((step) => [step.number, step.name] as const))(
    "step %i shows its own name, number and title",
    async (number, name) => {
      const page = await STEP_PAGES[number]();

      render(<page.default />);

      expect(screen.getByRole("heading", { level: 2, name })).toBeInTheDocument();
      expect(screen.getByText(`Step ${formatStepNumber(number)} of 10`)).toBeInTheDocument();
      expect(page.metadata.title).toBe(`Step ${formatStepNumber(number)} · ${name} · FikaFinans`);
    },
  );
});

describe("PipelineIndexPage", () => {
  it("has its own page title", () => {
    expect(indexMetadata.title).toBe("Pipeline · FikaFinans");
  });

  it("lists every step with a link to its page", () => {
    render(<PipelineIndexPage />);

    for (const step of PIPELINE_STEPS) {
      const link = screen.getByRole("link", { name: new RegExp(step.name) });
      expect(link).toHaveAttribute("href", stepHref(step));
    }
    expect(screen.getAllByRole("listitem")).toHaveLength(PIPELINE_STEPS.length);
  });

  it("says the steps are not planned yet", () => {
    render(<PipelineIndexPage />);

    expect(screen.getByRole("heading", { level: 2, name: "Pipeline" })).toBeInTheDocument();
    expect(screen.getByText(/Not planned yet/)).toBeInTheDocument();
  });
});

describe("PipelineLayout", () => {
  it("wraps its page in the site header, navigation and footer", () => {
    render(
      <PipelineLayout>
        <p>Page body</p>
      </PipelineLayout>,
    );

    expect(screen.getByRole("navigation", { name: "Main" })).toBeInTheDocument();
    expect(screen.getByRole("main")).toHaveTextContent("Page body");
    expect(screen.getByRole("contentinfo")).toBeInTheDocument();
    expect(screen.getByRole("note")).toHaveTextContent("Free tier");
  });
});
