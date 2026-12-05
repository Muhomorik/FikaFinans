---
tags:
  - FikaFinans
  - NextJs
  - frontend
---
# Frontend structure

**One route per pipeline step, each step in its own folder.** Every step has its own layout,
so there is no single dynamic `[step]/page.tsx`. Each folder is one page, with its own files
and its own data load, and nothing else loads.

Status: `/nav-sync` is built (fake data). The pipeline pages are placeholders. Nothing calls the backend except `GET /api/ping`.

## What we decided (vs. the first suggestion)

| Topic | First suggestion | Decided |
| --- | --- | --- |
| Where data loads | Server components, `fetch` with `revalidate` | **Client, after mount.** The site is a static export (`output: "export"`), so there is no server at runtime. `revalidate`, `route.ts`, server actions and `generateMetadata` with fetches don't work. |
| Scope now | Scaffold the whole pipeline section | **NAV Sync page only.** Pipeline pages are empty placeholders: step number and name, "Not planned yet". No API, no data. |
| Fake data | not covered | A typed fixture in its own file, behind the same loader function the real fetch will use. No fake data inline in components. |
| Shared pieces | `loading.tsx` and `error.tsx` per section | Not used. Each client view shows its own skeleton and error card. |
| Tab bar across the 10 steps | In the pipeline layout | **Not built.** `/pipeline` lists the steps as a grid. Add a tab bar when steps have content. |
| Step 2 folder | `02-metrics` | `02-metrics-calculator`, so the slug matches the backend name. |
| Overview page | Status only (State, CurrentStep, LastError) | Placeholder list for now. No endpoint exposes those fields yet. |
| Process | not covered | TDD, one step at a time, test and code together. |

## Structure as built

```
app/
  nav-sync/page.tsx             ← header + SectionHeader + <NavSyncView />
  pipeline/
    layout.tsx                  ← shared frame: header, main, footer
    page.tsx                    ← list of the 10 steps, each links to its page
    01-data-loader/page.tsx     ← 3 lines: <StepPlaceholder step={getStep(1)} />
    02-metrics-calculator/page.tsx
    …
    10-portfolio-constructor/page.tsx

lib/
  types.ts                      ← mirrors the C# DTOs (NavSyncOverviewDto …)
  nav-sync/
    fixtures/nav-sync-overview.ts   ← the fake data, `satisfies NavSyncOverviewDto`
    load-nav-sync-overview.ts       ← loadNavSyncOverview(signal?), fake for now
    format.ts                       ← dates, status labels/icons, "why" sentence
    filter.ts                       ← group + search
  pipeline/steps.ts             ← PIPELINE_STEPS: number, slug, name, C# name, column

components/
  site-nav.tsx                  ← Overview · NAV Sync · Pipeline (aria-current)
  nav-sync/                     ← view, summary, filters, table, status, fund panel, skeleton
  pipeline/step-placeholder.tsx ← shared by the 10 step pages
```

Rule kept from the first suggestion: step-specific components live inside the step's folder (Next ignores everything there except `page.tsx`, `layout.tsx` and the like). They move to `components/pipeline/` only when a second step needs them.

## Pipeline steps

Names come from `Docs/pipeline-data.md`. Step 10 reads across every fund; the others run per fund.

| # | Route | Name | Progress column |
| --- | --- | --- | --- |
| 1 | `/pipeline/01-data-loader` | Data Loader | `Step01Json` |
| 2 | `/pipeline/02-metrics-calculator` | Metrics Calculator | `Step02Json` |
| 3 | `/pipeline/03-macro-analyst` | Macro Analyst | `Step03Json` |
| 4 | `/pipeline/04-signal-scorer` | Signal Scorer | `Step04Json` |
| 5 | `/pipeline/05-macro-aligner` | Macro Aligner | `Step05Json` |
| 6 | `/pipeline/06-catalyst-tagger` | Catalyst Tagger | `Step06Json` |
| 7 | `/pipeline/07-thesis-validator` | Thesis Validator | `Step07Json` |
| 8 | `/pipeline/08-recommender` | Recommender | `Step08Json` |
| 9 | `/pipeline/09-universe-enricher` | Universe Enricher | `Step09Json` |
| 10 | `/pipeline/10-portfolio-constructor` | Portfolio Constructor | `Step10Json` |

## How data loads (static export)

`page.tsx` stays a small server component. It renders one client view, and the view loads its
data after mount. Opening Step 4 loads only Step 4's data, and the other nine steps make no
requests.

```tsx
// app/nav-sync/page.tsx (built)
export default function NavSyncPage() {
  return (
    <>
      <SiteHeader />
      <main>…<SectionHeader … /><NavSyncView /></main>
      <SiteFooter />
    </>
  );
}
```

The view uses the same pattern as `backend-status.tsx`: an `AbortController` in `useEffect`, `setState` only in `.then`, and an `attempt` counter for Refresh and Retry. State is `loading | ready | error`.

```ts
// lib/nav-sync/load-nav-sync-overview.ts (today: fake)
export function loadNavSyncOverview(signal?: AbortSignal): Promise<NavSyncOverviewDto> {
  /* resolves structuredClone(fixture) after 400 ms; rejects with signal.reason on abort */
}
```

Going live later changes only the body of that function. It becomes
`fetch(`${API_URL}/api/nav-sync`, { signal, cache: "no-store" })` in the style of `lib/api.ts`,
and no component changes. Do it only when asked, because `frontend/CLAUDE.md` forbids real data
endpoints for now.

## NAV Sync (first built page)

- **Backend contract:** `GET /api/nav-sync` → `NavSyncOverviewDto` (`FikaFinans.FunctionApp/Dtos/Application/NavSyncOverviewDto.cs`). It is read-only and raises nothing.
- **Types:** `lib/types.ts` mirrors the C# records. Dates are `DateOnly` → `yyyy-MM-dd`; `readAt` is a `DateTimeOffset` ISO string; enums are camelCase strings. The JSDoc on each type names its C# record.
- **Fields:** `isin`, `name`, `companyName`, `latestNavDate`, `lastProcessedNavDate | null`, `status` (`new | changed | processing | upToDate`), `group` (`willRaise | inRun | upToDate`).
- **Page:** summary (company filter, read time, fund count, sample-data note), group chips with counts, search, a fund table and a detail panel with a "why" sentence, and Refresh.
- **Not on the web yet:** Raise, the per-row debug signal, step dots and the log. The DTO doesn't carry them.
- **Design rules followed:**
  - Status is an icon plus a word. There is no green, red or amber, which stay for market state.
  - Borders, not shadows.
  - Tabular numbers.
  - Dates written as "Nov 27, 2026".

## How to fill in a step

1. Plan the step's data and its endpoint on the backend first. Nothing is planned yet.
2. Add a type for the step's JSON in `lib/pipeline/types/stepNN.ts`, with JSDoc naming the C# class.
3. Add a typed fixture and a loader in `lib/pipeline/`, the same way as NAV Sync.
4. Write the step's view as a client component in its own folder, then change `page.tsx` from `<StepPlaceholder … />` to the view.
5. Test first: one test file per piece, loader mocked, no network.

## Still open (ideas, not decisions)

- **Endpoint shape:** `GET /api/pipeline/steps/{n}`, querying Azure Tables with `$select=RowKey,State,Step0nJson`, so the server never reads the other nine blobs. Not planned yet.
- **Big steps:** if one fund's JSON is large (steps 9 and 10), use master/detail. The step page shows a light list, and clicking a fund loads that fund's blob via `?isin=…`.
- **Azure Tables 64 KB limit:** `Step01Json` and `Step02Json` are about 84,000 characters each, mostly `NavBuckets`. The fix isn't chosen. See `Docs/pipeline-data.md`.
- **Pipeline overview:** status per fund (`State`, `CurrentStep`, `LastError`) needs an endpoint first.
- **Caching:** with no server there is no `revalidate`. If repeat loads get slow, cache on the client, or let the backend send cache headers.
- **Tab bar:** add it across the 10 steps once they have content.
