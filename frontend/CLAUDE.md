# Frontend — Stack & Rules

@AGENTS.md

## Design system

All UI follows the "Nordic Financial Editorial" design system. Its rules are below and its tokens are in
[app/globals.css](app/globals.css). Use the tokens and recipes; don't invent colours, shadows or fonts.

@DESIGN.md

## Current scope: ping only

- The only backend call is `GET /api/ping` ([lib/api.ts](lib/api.ts)). It shows whether the Function App is reachable.
- **Do not add calls to real data endpoints** (for example `/api/nav-sync`) until asked.
- The backend usually isn't running. "Backend offline" is a normal state, not a bug to fix.
- Nothing is deployed. Don't add GitHub workflows or Azure resources unless asked.

## Hosting model: static export (not a Node server)

- `next.config.ts` → `output: "export"` → `next build` writes static HTML/JS/CSS to `out/`.
- Target is **Azure Static Web Apps** (Free tier) once deployment happens.
- **There is no server at runtime.** Do not add `route.ts` handlers, `"use server"` actions, `revalidate`/ISR,
  middleware, or `generateMetadata` with dynamic fetches. They won't run.
- Fetch data on the client, after mount. Pre-rendered HTML is built on the build machine, so don't
  render locale- or time-dependent values during pre-rendering.
- API calls go straight to the Function App via `NEXT_PUBLIC_API_URL` (default `http://localhost:7230`).

## Tech stack

| Tech | Purpose |
| --- | --- |
| Next.js 16 (static export) | Build tool + routing |
| React 19 | UI |
| TypeScript 6.0 | Types (`eslint-config-next` needs `<6.1`) |
| Tailwind CSS 4 | Styling |
| shadcn/ui (Base UI) | Component primitives (`components/ui/`) |
| lucide-react | Icons |
| Vitest 5 + Testing Library | Unit tests (`__tests__/`) |

## Backend contract

- Backend: .NET 10 Azure Functions, isolated worker ([../FikaFinans.FunctionApp](../FikaFinans.FunctionApp)).
- JSON over the wire is **camelCase** (see the root [CLAUDE.md](../CLAUDE.md) naming table).
- Dates are **`DateTimeOffset`** → ISO 8601 with offset. Parse with `new Date(iso)` directly.
- Types mirror the backend's C# DTOs in [lib/types.ts](lib/types.ts).

## Testing

- Vitest, **explicit imports** (`import { describe, it, expect, vi } from "vitest"`), no globals.
- Tests live in `__tests__/`, mirroring `app/`, `components/`, `lib/`.
- Never hit the network: stub `fetch` with `vi.stubGlobal("fetch", ...)` and `vi.unstubAllGlobals()` in `afterEach`.
- Run from a `C:\` working directory. A lowercase `c:\` cwd (Git Bash `cd /c/...`) makes every suite fail with
  "failed to find the current suite". Use `cd "C:/Users/.../frontend"` before `npm test`.

## Linting

ESLint includes the React Compiler rules (`react-hooks/set-state-in-effect` and others). Don't call `setState`
synchronously in an effect body. Set it in async callbacks (`.then`) or in event handlers.

## Running

```bash
npm run dev        # local dev server, http://localhost:3000
npm run build      # static export to out/
npm test           # vitest
npm run lint
npm run typecheck
```
