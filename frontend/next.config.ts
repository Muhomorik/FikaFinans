import { execFileSync } from "node:child_process";
import type { NextConfig } from "next";

function git(...args: string[]): string {
  try {
    return execFileSync("git", args, { stdio: ["ignore", "pipe", "ignore"] })
      .toString()
      .trim();
  } catch {
    return "unknown";
  }
}

const nextConfig: NextConfig = {
  // Static export: `next build` writes plain HTML/JS/CSS to out/.
  // Keeps the app ready for Azure Static Web Apps — no Node server at runtime.
  output: "export",
  images: { unoptimized: true },
  trailingSlash: true,
  env: {
    NEXT_PUBLIC_BUILD_SHA: (process.env.NEXT_PUBLIC_BUILD_SHA ?? git("rev-parse", "--short", "HEAD")).slice(0, 7),
    NEXT_PUBLIC_BUILD_BRANCH: process.env.NEXT_PUBLIC_BUILD_BRANCH ?? git("rev-parse", "--abbrev-ref", "HEAD"),
    NEXT_PUBLIC_BUILD_TIME: process.env.NEXT_PUBLIC_BUILD_TIME ?? new Date().toISOString(),
  },
};

export default nextConfig;
