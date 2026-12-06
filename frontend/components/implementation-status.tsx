import Link from "next/link";
import { Circle, CircleCheck, CircleDashed, Minus, type LucideIcon } from "lucide-react";
import {
  FEATURE_ROWS,
  STEP_ROWS,
  type ImplementationRow,
  type ImplementationState,
  type PartStatus,
} from "@/lib/implementation-status";
import { formatStepNumber } from "@/lib/pipeline/steps";
import { cn } from "@/lib/utils";

const STATE_STYLE: Record<ImplementationState, { label: string; icon: LucideIcon; className: string }> = {
  done: {
    label: "Done",
    icon: CircleCheck,
    className: "border-status-done/20 bg-status-done/10 text-status-done",
  },
  "in-progress": {
    label: "In progress",
    icon: CircleDashed,
    className: "border-status-progress/20 bg-status-progress/10 text-status-progress",
  },
  "not-started": {
    label: "Not started",
    icon: Circle,
    className: "border-input bg-card text-muted-foreground",
  },
  "n/a": {
    label: "N/A",
    icon: Minus,
    className: "border-transparent text-muted-foreground",
  },
};

const PARTS = [
  { key: "backend", label: "Backend" },
  { key: "frontend", label: "Frontend" },
  { key: "wiring", label: "Event wiring" },
] as const;

/** Columns on `sm` and up: number, name, then one per part. Below `sm` each row stacks as a card. */
const ROW_GRID = "sm:grid sm:grid-cols-[2.5rem_minmax(0,1fr)_repeat(3,9rem)] sm:items-center sm:gap-x-3";

/** A pill with an icon and a word, so the state never rests on colour alone (WCAG 1.4.1). */
export function StatusBadge({ status }: { status: PartStatus }) {
  const style = STATE_STYLE[status.state];
  const Icon = style.icon;
  return (
    <span
      title={status.note}
      className={cn(
        "inline-flex h-6 items-center gap-1.5 rounded-full border px-2.5 text-xs font-medium whitespace-nowrap",
        style.className,
      )}
    >
      <Icon className="size-3" aria-hidden="true" />
      {status.label ?? style.label}
    </span>
  );
}

function StatusRow({ row }: { row: ImplementationRow }) {
  return (
    <li
      className={cn(
        "rounded-xl bg-card p-4 ring-1 ring-foreground/10 transition-colors hover:bg-muted/50",
        "sm:rounded-lg sm:bg-transparent sm:px-2 sm:py-2.5 sm:ring-0",
        ROW_GRID,
      )}
    >
      <span
        className="hidden font-serif text-xl font-bold tabular-nums tracking-tight text-primary sm:block"
        aria-hidden="true"
      >
        {row.number === undefined ? "" : formatStepNumber(row.number)}
      </span>
      <Link
        href={row.href}
        className="rounded-sm font-medium underline-offset-4 hover:underline"
      >
        {row.number !== undefined && (
          <span className="mr-2 font-serif font-bold tabular-nums text-primary sm:hidden" aria-hidden="true">
            {formatStepNumber(row.number)}
          </span>
        )}
        {row.name}
      </Link>
      <dl className="contents">
        {PARTS.map((part) => (
          <div key={part.key} className="mt-2 flex items-center justify-between gap-3 sm:mt-0 sm:block">
            <dt className="text-sm text-muted-foreground sm:sr-only">{part.label}</dt>
            <dd>
              <StatusBadge status={row[part.key]} />
            </dd>
          </div>
        ))}
      </dl>
    </li>
  );
}

/**
 * The implementation table: NAV Sync, then the ten pipeline steps, each with the state of its backend, frontend
 * and event wiring. The statuses are typed by hand in `lib/implementation-status.ts`.
 */
export function ImplementationStatus() {
  return (
    <section aria-label="Implementation status">
      <div
        className={cn(
          "hidden border-b border-border/60 px-2 pb-2 text-xs font-semibold uppercase tracking-[0.14em] text-muted-foreground",
          ROW_GRID,
        )}
        aria-hidden="true"
      >
        <span />
        <span>Feature</span>
        {PARTS.map((part) => (
          <span key={part.key}>{part.label}</span>
        ))}
      </div>

      <ul aria-label="Features" className="space-y-3 sm:space-y-0 sm:border-b sm:border-border/60 sm:py-1">
        {FEATURE_ROWS.map((row) => (
          <StatusRow key={row.key} row={row} />
        ))}
      </ul>

      <ol aria-label="Pipeline steps" className="mt-3 space-y-3 sm:mt-0 sm:space-y-0 sm:border-b sm:border-border/60 sm:py-1">
        {STEP_ROWS.map((row) => (
          <StatusRow key={row.key} row={row} />
        ))}
      </ol>
    </section>
  );
}
