import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep } from "@/lib/pipeline/steps";

describe("StepPlaceholder", () => {
  it("opens with the step's name and number", () => {
    render(<StepPlaceholder step={getStep(4)} />);

    expect(screen.getByRole("heading", { level: 2, name: "Signal Scorer" })).toBeInTheDocument();
    expect(screen.getByText("Step 04 of 10")).toBeInTheDocument();
  });

  it("says the step is not planned yet", () => {
    render(<StepPlaceholder step={getStep(4)} />);

    expect(screen.getByText("Not planned yet")).toBeInTheDocument();
  });

  it("names the progress column that will hold the step's output", () => {
    render(<StepPlaceholder step={getStep(10)} />);

    expect(screen.getByText("Step10Json")).toBeInTheDocument();
  });

  it("links back to the list of steps", () => {
    render(<StepPlaceholder step={getStep(4)} />);

    expect(screen.getByRole("link", { name: /All steps/ })).toHaveAttribute("href", "/pipeline");
  });
});
