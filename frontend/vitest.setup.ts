import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";

// Vitest globals are off, so Testing Library can't register its own cleanup.
afterEach(() => {
  cleanup();
});

// jsdom doesn't scroll for real; render Lenis as a pass-through.
vi.mock("lenis/react", () => ({
  ReactLenis: ({ children }: { children: React.ReactNode }) => children,
  useLenis: () => undefined,
}));
