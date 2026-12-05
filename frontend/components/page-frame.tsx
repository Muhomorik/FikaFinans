import type { ReactNode } from "react";
import { FreeTierBanner } from "@/components/free-tier-banner";
import { SiteFooter } from "@/components/site-footer";
import { SiteHeader } from "@/components/site-header";

/**
 * The frame every page shares: site header, then the content column with the free-tier notice on top, then the
 * footer. The notice is about the hosting, not about one page, so it lives here and shows everywhere.
 */
export function PageFrame({ children }: { children: ReactNode }) {
  return (
    <>
      <SiteHeader />
      <main className="mx-auto w-full max-w-6xl flex-1 px-4 py-8 sm:px-6">
        <div className="mb-6">
          <FreeTierBanner />
        </div>
        {children}
      </main>
      <SiteFooter />
    </>
  );
}
