"use client";

import { useEffect, useState } from "react";
import { RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { API_URL, ping } from "@/lib/api";
import { cn } from "@/lib/utils";

type Status =
  | { kind: "checking" }
  | { kind: "online"; utc: string }
  | { kind: "offline"; error: string };

const PING_TIMEOUT_MS = 5000;

/** Pings the Function App after mount (and on Retry) and shows whether it answered. */
export function BackendStatus() {
  const [status, setStatus] = useState<Status>({ kind: "checking" });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(new Error(`No answer within ${PING_TIMEOUT_MS / 1000}s`)), PING_TIMEOUT_MS);

    ping(controller.signal)
      .then((result) => setStatus({ kind: "online", utc: result.utc }))
      .catch((error: unknown) => {
        if (controller.signal.reason === "unmounted") return;
        const reason = controller.signal.aborted ? controller.signal.reason : error;
        setStatus({ kind: "offline", error: reason instanceof Error ? reason.message : String(reason) });
      })
      .finally(() => clearTimeout(timer));

    return () => {
      clearTimeout(timer);
      controller.abort("unmounted");
    };
  }, [attempt]);

  const retry = () => {
    setStatus({ kind: "checking" });
    setAttempt((n) => n + 1);
  };

  return (
    <section
      aria-label="Backend status"
      className="flex items-center justify-between gap-4 rounded-xl bg-card p-4 ring-1 ring-foreground/10"
    >
      <div className="flex items-center gap-3">
        <span
          aria-hidden
          className={cn(
            "size-2.5 rounded-full",
            status.kind === "checking" && "bg-muted-foreground animate-pulse",
            status.kind === "online" && "bg-chart-2",
            status.kind === "offline" && "bg-destructive",
          )}
        />
        <div>
          <p className="text-sm font-medium" role="status">
            {status.kind === "checking" && "Checking backend…"}
            {status.kind === "online" && "Backend online"}
            {status.kind === "offline" && "Backend offline"}
          </p>
          <p className="text-xs text-muted-foreground font-mono">
            {status.kind === "online" && `Server time ${new Date(status.utc).toLocaleString()}`}
            {status.kind === "offline" && status.error}
            {status.kind === "checking" && API_URL}
          </p>
        </div>
      </div>
      <Button variant="outline" size="sm" onClick={retry} disabled={status.kind === "checking"}>
        <RefreshCw data-icon="inline-start" />
        Retry
      </Button>
    </section>
  );
}
