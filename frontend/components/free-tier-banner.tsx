import { Snowflake } from "lucide-react";

/**
 * Always-on notice for the free-tier hosting: the backend sleeps when idle, so the first request can take up to
 * a minute, and it can be offline when the monthly budget runs out. Blue strip with a still snowflake, like the
 * KanelBulleKapital banner, so it reads as information, not as a market signal. Nothing to dismiss.
 */
export function FreeTierBanner() {
  return (
    <div
      role="note"
      className="flex items-center gap-2 rounded-lg border border-blue-500/20 bg-blue-500/5 px-4 py-2 text-[13px] text-muted-foreground"
    >
      <Snowflake className="size-3.5 shrink-0 text-blue-500" aria-hidden="true" />
      <p className="flex flex-wrap gap-x-2">
        <b className="font-medium text-foreground">Free tier</b> <i aria-hidden="true" className="not-italic opacity-50">·</i>{" "}
        <span>first load up to 60 s</span> <i aria-hidden="true" className="not-italic opacity-50">·</i>{" "}
        <span>may be offline when the budget runs out</span>
      </p>
    </div>
  );
}
