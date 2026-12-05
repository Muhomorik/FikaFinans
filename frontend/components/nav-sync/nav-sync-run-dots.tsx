import { NAV_SYNC_STEP_STATE_LABEL } from "@/lib/nav-sync/format";
import type { NavSyncStepDto, NavSyncStepState } from "@/lib/types";
import { cn } from "@/lib/utils";

const DOT: Record<NavSyncStepState, string> = {
  pending: "bg-muted text-muted-foreground",
  done: "bg-primary/15 text-primary",
  running: "bg-primary text-background motion-safe:animate-pulse",
  failed: "bg-destructive/15 text-destructive",
};

interface NavSyncRunDotsProps {
  /** One state per step, or `null` when the fund was never run (all dots show as not run). */
  steps: NavSyncStepState[] | null;
  /** The step names, from the overview's top-level `steps`, for the tooltips. */
  stepNames: NavSyncStepDto[];
}

/**
 * One small numbered dot per pipeline step, so a run's progress reads at a glance. The dots are decorative
 * (the step name and state are tooltips only), so a visually hidden line says how far the run is.
 */
export function NavSyncRunDots({ steps, stepNames }: NavSyncRunDotsProps) {
  const done = steps?.filter((state) => state === "done").length ?? 0;

  return (
    <span className="inline-flex items-center">
      <span aria-hidden="true" className="inline-flex gap-[3px]">
        {stepNames.map((step, index) => {
          const state = steps?.[index] ?? "pending";
          return (
            <span
              key={step.number}
              data-step={step.number}
              title={`Step ${step.number} · ${step.name} · ${NAV_SYNC_STEP_STATE_LABEL[state]}`}
              className={cn("size-4 rounded-[3px] text-center font-mono text-[10px] leading-4", DOT[state])}
            >
              {step.number}
            </span>
          );
        })}
      </span>
      <span className="sr-only">{steps === null ? "never run" : `${done} of ${stepNames.length} steps done`}</span>
    </span>
  );
}
