import Link from "next/link";
import { ArrowLeft, Layers } from "lucide-react";
import { SectionHeader } from "@/components/section-header";
import { PIPELINE_STEPS, formatStepNumber, type PipelineStep } from "@/lib/pipeline/steps";

/** What a pipeline step's page shows until the step is planned: its name and number, and "Not planned yet". */
export function StepPlaceholder({ step }: { step: PipelineStep }) {
  return (
    <div className="animate-fade-up">
      <SectionHeader
        title={step.name}
        subtitle={`Step ${formatStepNumber(step.number)} of ${PIPELINE_STEPS.length}`}
        icon={<Layers className="h-6 w-6" aria-hidden="true" />}
      />

      <div className="rounded-xl border border-dashed border-border bg-card p-8 text-center">
        <p className="font-serif text-2xl font-bold tracking-tight">Not planned yet</p>
        <p className="mt-2 text-sm text-muted-foreground">
          This step has no page design and no API yet. Its output will be read from{" "}
          <span className="font-mono">{step.column}</span>.
        </p>
      </div>

      <Link
        href="/pipeline"
        className="mt-6 inline-flex items-center gap-1.5 rounded-md text-sm text-muted-foreground transition-colors hover:text-foreground"
      >
        <ArrowLeft className="size-4" aria-hidden="true" />
        All steps
      </Link>
    </div>
  );
}
