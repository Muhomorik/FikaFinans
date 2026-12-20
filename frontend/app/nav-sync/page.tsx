import type { Metadata } from "next";
import { RefreshCw } from "lucide-react";
import { NavSyncView } from "@/components/nav-sync/nav-sync-view";
import { PageFrame } from "@/components/page-frame";
import { SectionHeader } from "@/components/section-header";

export const metadata: Metadata = {
  title: "NAV Sync · FikaFinans",
};

export default function NavSyncPage() {
  return (
    <PageFrame>
      <div className="animate-fade-up">
        <SectionHeader
          title="NAV Sync"
          subtitle="New NAV and analysis progress per fund"
          icon={<RefreshCw className="h-6 w-6" aria-hidden="true" />}
        />
        <NavSyncView />
      </div>
    </PageFrame>
  );
}
