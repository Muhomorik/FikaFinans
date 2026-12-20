import { Activity, ListChecks } from "lucide-react";
import { BackendStatus } from "@/components/backend-status";
import { ImplementationStatus } from "@/components/implementation-status";
import { PageFrame } from "@/components/page-frame";
import { SectionHeader } from "@/components/section-header";
import { IMPLEMENTATION_STATUS_UPDATED } from "@/lib/implementation-status";

/** Temporary overview: is the backend up, and how far each feature has moved to the cloud. */
export default function HomePage() {
  return (
    <PageFrame>
      <div className="mb-8 animate-fade-up">
        <h1 className="font-serif text-3xl font-bold tracking-tight sm:text-4xl">Implementation status</h1>
        <p className="mt-1.5 text-sm text-muted-foreground">
          How far each feature has moved to the cloud. Updated {IMPLEMENTATION_STATUS_UPDATED}.
        </p>
      </div>
      <div className="space-y-10">
        <div className="animate-fade-up stagger-1">
          <SectionHeader
            title="Backend"
            subtitle="Function App · ping"
            icon={<Activity className="h-6 w-6" aria-hidden="true" />}
          />
          <BackendStatus />
        </div>
        <div className="animate-fade-up stagger-2">
          <SectionHeader title="Implementation" icon={<ListChecks className="h-6 w-6" aria-hidden="true" />} />
          <ImplementationStatus />
        </div>
      </div>
    </PageFrame>
  );
}
