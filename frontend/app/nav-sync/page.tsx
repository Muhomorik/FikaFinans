import type { Metadata } from "next";
import { RefreshCw } from "lucide-react";
import { FreeTierBanner } from "@/components/free-tier-banner";
import { NavSyncView } from "@/components/nav-sync/nav-sync-view";
import { SectionHeader } from "@/components/section-header";
import { SiteFooter } from "@/components/site-footer";
import { SiteHeader } from "@/components/site-header";

export const metadata: Metadata = {
  title: "NAV Sync · FikaFinans",
};

export default function NavSyncPage() {
  return (
    <>
      <SiteHeader />
      <main className="mx-auto w-full max-w-6xl flex-1 px-4 py-8 sm:px-6">
        <div className="animate-fade-up">
          <div className="mb-6">
            <FreeTierBanner />
          </div>
          <SectionHeader
            title="NAV Sync"
            subtitle="New NAV and analysis progress per fund"
            icon={<RefreshCw className="h-6 w-6" aria-hidden="true" />}
          />
          <NavSyncView />
        </div>
      </main>
      <SiteFooter />
    </>
  );
}
