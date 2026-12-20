# Frontend — FikaFinans

> Next.js 16 web frontend for FikaFinans. Built as a static export, ready for Azure Static Web Apps.
> Talks to the .NET Function App in [../FikaFinans.FunctionApp/](../FikaFinans.FunctionApp/).
>
> ⚠️ **Early scaffold:** the only backend call is `GET /api/ping`, which shows whether the Function App is reachable.
> No real data endpoints are wired up yet, and nothing is deployed.

## 🛠️ Tech Stack

| Technology | Version | Purpose |
| --- | --- | --- |
| Next.js | 16.5 | React framework (App Router) |
| React | 19.3 | UI |
| TypeScript | 6.0 | Type safety |
| Tailwind CSS | 4.x | Styling |
| shadcn + Base UI | latest | Component primitives |
| next-themes | 0.4 | Dark/light mode |
| lucide-react | 1.x | Icons |
| Lenis | 1.x | Smooth scrolling |
| Vitest + Testing Library | 5.x | Unit tests |

> TypeScript is held at 6.0 because `eslint-config-next` 16.5 supports TypeScript `<6.1`, and ESLint at 9 because
> `eslint-plugin-react` doesn't support ESLint 10 yet.

## 🎨 Design System

The UI follows **Nordic Financial Editorial**: parchment and cinnamon by day, espresso and gold by night,
Cormorant Garamond headlines over Outfit body text. Read [DESIGN.md](DESIGN.md) before adding UI. It covers the
colour rules, WCAG 2.2 AA contrast requirements, typography, layout and component recipes.

## 🚀 Quick Start

Prerequisite: Node.js 24.15 or later (required by Vitest 5 and jsdom 31).

```bash
npm install
npm run dev          # http://localhost:3000
```

For now the overview page is an implementation-status table: backend status on top, then each feature's backend,
frontend and event-wiring state. Update the statuses and the date in
[lib/implementation-status.ts](lib/implementation-status.ts). The page pings the backend on load. With the Function App stopped it shows **Backend offline**, which is expected.

### Connecting to the local Function App

1. Start `FikaFinans.FunctionApp` from Visual Studio. Its launch profile listens on `http://localhost:7230`.
2. Allow the dev server's origin. Add this to `FikaFinans.FunctionApp/local.settings.json` (git-ignored):

   ```json
   "Host": {
     "CORS": "http://localhost:3000"
   }
   ```

3. Press **Retry** on the status panel. It should turn to **Backend online**.

## 📜 Available Scripts

| Script | Description |
| --- | --- |
| `npm run dev` | Start the Next.js dev server |
| `npm run build` | Static export to `out/` |
| `npm start` | Not usable with static export; serve `out/` instead |
| `npm run lint` | ESLint (Next.js core-web-vitals + TypeScript rules) |
| `npm run typecheck` | `tsc --noEmit` |
| `npm test` | Vitest, single run |
| `npm run test:watch` | Vitest, watch mode |
| `npm run test:ci` | Vitest with V8 coverage |

## 📁 Project Structure

```text
frontend/
├── app/                      # App Router entry (layout, page, globals.css)
├── components/
│   ├── ui/                   # shadcn primitives (button, badge, card, separator, skeleton)
│   ├── backend-status.tsx    # Ping panel
│   ├── implementation-status.tsx  # Overview status table
│   ├── section-header.tsx    # Editorial section opener
│   ├── site-header.tsx       # Sticky top bar with logo lockup
│   ├── site-footer.tsx
│   ├── theme-provider.tsx    # next-themes + Lenis
│   └── theme-toggle.tsx
├── lib/
│   ├── api.ts                # Backend client (ping only for now)
│   ├── implementation-status.ts   # Hand-kept statuses for the overview page
│   ├── types.ts              # Mirrors of backend DTOs
│   └── utils.ts              # cn() helper
├── __tests__/                # Vitest tests, mirroring the source folders
├── public/                   # Static assets
├── staticwebapp.config.json  # Azure Static Web Apps routing/headers (for later)
├── vitest.config.mts
└── next.config.ts
```

## 🔐 Environment Variables

| Variable | Purpose | Default |
| --- | --- | --- |
| `NEXT_PUBLIC_API_URL` | Function App base URL | `http://localhost:7230` |

Create `.env.local` (git-ignored) to override. `NEXT_PUBLIC_*` values are baked in at build time.

## 🔌 Backend API

| Method | Path | Used by |
| --- | --- | --- |
| GET | `/api/ping` | Backend status panel |

Response: `{ "status": "ok", "utc": "<ISO 8601 with offset>" }`. Source: [PingApi.cs](../FikaFinans.FunctionApp/Api/PingApi.cs).

## 🧪 Testing

```bash
npm test               # run once
npm run test:watch     # watch mode
```

Tests live in [`__tests__/`](__tests__) and mirror `app/`, `components/` and `lib/`. They stub `fetch`, so they never call the
backend. The config follows the [official Next.js Vitest guide](https://nextjs.org/docs/app/guides/testing/vitest).

## 🐛 Troubleshooting

<details>
<summary><strong>Vitest: "failed to find the current suite", every test file fails with 0 tests</strong></summary>

The shell's working directory uses a lowercase drive letter (`c:\…` instead of `C:\…`), so Vitest loads itself twice.
Git Bash's `cd /c/...` and some VS Code terminals do this. Visual Studio, Windows Terminal and JetBrains IDEs use `C:\`
and are not affected. Fix: `cd "C:/Users/.../frontend"` and run again. The Vitest docs don't cover this.

</details>

<details>
<summary><strong>Backend status stays "offline" while the Function App is running</strong></summary>

Usually CORS. Check the browser console for a CORS error and add the `Host.CORS` entry shown in Quick Start.
Also check the port: the launch profile uses `7230`, while `func start` on its own defaults to `7071`.

</details>

## ☁️ Deployment

Not deployed yet. `output: "export"` and [staticwebapp.config.json](staticwebapp.config.json) keep the app ready for the
Azure Static Web Apps Free tier.

## 📚 Related

- [CLAUDE.md](CLAUDE.md) — rules for AI assistants working in this folder
- [../README.md](../README.md) — project overview
- [../Docs/data-locations.md](../Docs/data-locations.md) — where FikaFinans keeps its data
