import { Skeleton } from "@/components/ui/skeleton";

/** Loading placeholder that mirrors the final layout: summary line, filter chips, table and fund panel. */
export function NavSyncSkeleton() {
  return (
    <div aria-hidden="true" className="space-y-4">
      <Skeleton className="h-5 w-72" />
      <div className="flex gap-2">
        <Skeleton className="h-8 w-20 rounded-lg" />
        <Skeleton className="h-8 w-28 rounded-lg" />
        <Skeleton className="h-8 w-24 rounded-lg" />
        <Skeleton className="h-8 w-28 rounded-lg" />
      </div>
      <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_22rem]">
        <div className="space-y-px overflow-hidden rounded-xl bg-card p-4 ring-1 ring-foreground/10">
          {Array.from({ length: 8 }, (_, row) => (
            <Skeleton key={row} className="mb-2 h-8 w-full" />
          ))}
        </div>
        <Skeleton className="h-64 rounded-xl" />
      </div>
    </div>
  );
}
