"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { cn } from "@/lib/utils";

const NAV_LINKS = [
  { href: "/", label: "Overview" },
  { href: "/nav-sync", label: "NAV Sync" },
  { href: "/pipeline", label: "Pipeline" },
] as const;

/**
 * Whether a nav link is the current page (or a section the current page is in).
 * The site is exported with trailing slashes, so `/nav-sync/` must match `/nav-sync`.
 * `pathname` is `null` outside the app router (and in tests), which matches nothing.
 */
export function isActiveLink(href: string, pathname: string | null): boolean {
  if (pathname === null) return false;
  const path = pathname.length > 1 ? pathname.replace(/\/$/, "") : pathname;
  return href === "/" ? path === "/" : path === href || path.startsWith(`${href}/`);
}

/** The main navigation in the site header. The current page gets `aria-current="page"`. */
export function SiteNav() {
  const pathname = usePathname();

  return (
    <nav aria-label="Main" className="flex items-center gap-1">
      {NAV_LINKS.map(({ href, label }) => {
        const active = isActiveLink(href, pathname);
        return (
          <Link
            key={href}
            href={href}
            aria-current={active ? "page" : undefined}
            className={cn(
              "rounded-md px-2.5 py-1.5 text-sm transition-colors hover:text-foreground",
              active ? "bg-primary/10 font-medium text-foreground" : "text-muted-foreground",
            )}
          >
            {label}
          </Link>
        );
      })}
    </nav>
  );
}
