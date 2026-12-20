import { Skeleton } from "@/components/ui/skeleton";

const NAME_WIDTHS = ["w-3/5", "w-1/2", "w-2/3", "w-[55%]", "w-2/5"];

/** Loading placeholder that mirrors the final layout: company line, filter pills with search, and fund rows. */
export function NavSyncSkeleton() {
  return (
    <div aria-hidden="true" className="space-y-4">
      <Skeleton className="h-5 w-40" />
      <div className="flex flex-wrap gap-1.5">
        <Skeleton className="h-9 w-20 rounded-full" />
        <Skeleton className="h-9 w-28 rounded-full" />
        <Skeleton className="h-9 w-28 rounded-full" />
        <Skeleton className="h-9 w-32 rounded-full" />
      </div>
      <div className="rounded-xl bg-card ring-1 ring-foreground/10">
        {NAME_WIDTHS.map((width, row) => (
          <div key={row} className="flex items-center gap-4 border-t border-border/60 px-4 py-3 first:border-t-0">
            <div className="min-w-0 flex-1 space-y-1.5">
              <Skeleton className={`h-4 ${width}`} />
              <Skeleton className="h-3 w-24" />
            </div>
            <Skeleton className="hidden h-4 w-24 sm:block" />
            <Skeleton className="hidden h-4 w-24 sm:block" />
            <Skeleton className="hidden h-4 w-36 md:block" />
            <Skeleton className="h-5 w-24 rounded-full" />
          </div>
        ))}
      </div>
    </div>
  );
}
