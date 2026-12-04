import { BackendStatus } from "@/components/backend-status";
import { ThemeToggle } from "@/components/theme-toggle";

export default function HomePage() {
  return (
    <main className="mx-auto flex w-full max-w-5xl flex-1 flex-col gap-6 px-6 py-10">
      <header className="flex items-center justify-between">
        <h1 className="text-2xl font-semibold tracking-tight">FikaFinans</h1>
        <ThemeToggle />
      </header>
      <p className="text-muted-foreground">
        Nothing here yet. Grab a fika while the dashboard brews.
      </p>
      <BackendStatus />
    </main>
  );
}
