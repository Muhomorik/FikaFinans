import type { ReactNode } from "react";

/** Editorial section opener: double hairline, primary icon tile, UPPERCASE serif title, tracked subtitle. */
export function SectionHeader({
  title,
  subtitle,
  icon,
}: {
  title: string;
  /** Optional. Leave it out when the title says enough. */
  subtitle?: string;
  /** A 24px lucide icon, e.g. `<Layers className="h-6 w-6" aria-hidden />`. */
  icon: ReactNode;
}) {
  return (
    <div className="mb-8 border-y border-foreground/30 py-6">
      <div className="flex items-center gap-4">
        <div className="flex h-12 w-12 items-center justify-center rounded-md bg-primary/15 text-primary">
          {icon}
        </div>
        <div>
          <h2 className="font-serif text-4xl font-bold uppercase leading-none tracking-tight">
            {title}
          </h2>
          {subtitle && (
            <p className="mt-2 text-sm font-semibold uppercase tracking-[0.14em] text-muted-foreground">
              {subtitle}
            </p>
          )}
        </div>
      </div>
    </div>
  );
}
