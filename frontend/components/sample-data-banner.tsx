import { FlaskConical } from "lucide-react";

/**
 * Says the data on screen is sample data, and why. Amber (the `mixed` token) on purpose: it is a warning, so it
 * reads the same across both sites. Static: nothing to dismiss, it goes away when real data loads.
 */
export function SampleDataBanner({ reason }: { reason: string }) {
  return (
    <div
      role="status"
      className="flex items-center gap-2 rounded-lg border border-mixed/30 bg-mixed/10 px-4 py-2 text-[13px] text-muted-foreground"
    >
      <FlaskConical className="size-3.5 shrink-0 text-mixed" aria-hidden="true" />
      <p>
        <b className="font-medium text-foreground">Sample data</b> · {reason}
      </p>
    </div>
  );
}
