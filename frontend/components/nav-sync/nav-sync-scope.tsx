import { Funnel } from "lucide-react";

/** "Company: Schroder", the company the funds are filtered to. Shows nothing when all companies are shown. */
export function NavSyncScope({ company }: { company: string | null }) {
  if (company === null) return null;

  return (
    <p className="flex flex-wrap items-center gap-x-2 text-sm text-muted-foreground">
      <Funnel className="size-3.5 text-primary" aria-hidden="true" />
      <span>Company:</span>
      <b className="font-medium text-foreground">{company}</b>
    </p>
  );
}
