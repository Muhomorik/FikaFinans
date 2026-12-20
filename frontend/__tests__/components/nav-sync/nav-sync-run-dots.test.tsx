import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { NavSyncRunDots } from "@/components/nav-sync/nav-sync-run-dots";
import { navSyncOverviewFixture } from "@/lib/nav-sync/fixtures/nav-sync-overview";
import type { NavSyncStepState } from "@/lib/types";

const { steps, funds } = navSyncOverviewFixture;
const analysing = funds.find((f) => f.status === "processing")!;

function dots(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>("[data-step]"));
}

describe("NavSyncRunDots", () => {
  it("shows one numbered dot per step", () => {
    const { container } = render(<NavSyncRunDots steps={analysing.steps} stepNames={steps} />);

    expect(dots(container).map((d) => d.textContent)).toEqual(["1", "2", "3", "4", "5", "6", "7", "8"]);
  });

  it("styles each state differently", () => {
    const states: NavSyncStepState[] = ["done", "running", "failed", "pending", "pending", "pending", "pending", "pending"];
    const { container } = render(<NavSyncRunDots steps={states} stepNames={steps} />);
    const [done, running, failed, pending] = dots(container);

    expect(done).toHaveClass("text-primary");
    expect(running).toHaveClass("bg-primary");
    expect(failed).toHaveClass("text-destructive");
    expect(pending).toHaveClass("text-muted-foreground");
  });

  it("names the step and its state in each dot's tooltip", () => {
    const { container } = render(<NavSyncRunDots steps={analysing.steps} stepNames={steps} />);
    const all = dots(container);

    expect(all[0]).toHaveAttribute("title", "Step 1 · Data loader · done");
    expect(all[5]).toHaveAttribute("title", "Step 6 · Catalyst tagger · running");
    expect(all[7]).toHaveAttribute("title", "Step 8 · Recommender · not run yet");
  });

  it("tells a screen reader how far the run is, since the dots are decorative", () => {
    const { container } = render(<NavSyncRunDots steps={analysing.steps} stepNames={steps} />);

    expect(screen.getByText("5 of 8 steps done")).toHaveClass("sr-only");
    expect(container.querySelector("[data-step]")!.parentElement).toHaveAttribute("aria-hidden", "true");
  });

  it("shows all dots as not run, and says 'never run', when the fund has no steps", () => {
    const { container } = render(<NavSyncRunDots steps={null} stepNames={steps} />);

    expect(dots(container)).toHaveLength(8);
    for (const dot of dots(container)) expect(dot).toHaveClass("text-muted-foreground");
    expect(screen.getByText("never run")).toBeInTheDocument();
  });
});
