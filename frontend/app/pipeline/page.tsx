import type { Metadata } from "next";
import Link from "next/link";
import { Workflow } from "lucide-react";
import { SectionHeader } from "@/components/section-header";
import { PIPELINE_STEPS, formatStepNumber, stepHref } from "@/lib/pipeline/steps";

export const metadata: Metadata = {
  title: "Pipeline · FikaFinans",
};

export default function PipelineIndexPage() {
  return (
    <div className="animate-fade-up">
      <SectionHeader
        title="Pipeline"
        subtitle={`${PIPELINE_STEPS.length} steps · run per fund`}
        icon={<Workflow className="h-6 w-6" aria-hidden="true" />}
      />

      <p className="mb-6 text-sm text-muted-foreground">
        Not planned yet. Each step will get its own page, with its own data and layout.
      </p>

      <ol className="grid gap-3 sm:grid-cols-2">
        {PIPELINE_STEPS.map((step) => (
          <li key={step.slug}>
            <Link
              href={stepHref(step)}
              className="flex items-center gap-4 rounded-xl bg-card p-4 ring-1 ring-foreground/10 transition-colors hover:bg-muted/50"
            >
              <span className="font-serif text-3xl font-bold tabular-nums tracking-tight text-primary" aria-hidden="true">
                {formatStepNumber(step.number)}
              </span>
              <span className="flex flex-col">
                <span className="font-medium">{step.name}</span>
                <span className="font-mono text-xs text-muted-foreground">{step.column}</span>
              </span>
            </Link>
          </li>
        ))}
      </ol>
    </div>
  );
}
