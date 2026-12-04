import { Activity } from "lucide-react";
import { BackendStatus } from "@/components/backend-status";
import { SectionHeader } from "@/components/section-header";
import { SiteFooter } from "@/components/site-footer";
import { SiteHeader } from "@/components/site-header";

export default function HomePage() {
  return (
    <>
      <SiteHeader />
      <main className="mx-auto w-full max-w-6xl flex-1 px-4 py-8 sm:px-6">
        <div className="mb-8 animate-fade-up">
          <h1 className="font-serif text-3xl font-bold tracking-tight sm:text-4xl">FikaFinans</h1>
          <p className="mt-1.5 text-sm text-muted-foreground">
            Nothing here yet. Grab a fika while the dashboard brews.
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
        </div>
      </main>
      <SiteFooter />
    </>
  );
}
