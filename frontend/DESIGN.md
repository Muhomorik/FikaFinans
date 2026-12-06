# Design system: Nordic Financial Editorial

> Warm Scandinavian warmth meets sharp financial precision. A parchment-and-cinnamon reading surface by day,
> espresso-and-gold by night, with a high-contrast serif for headlines and a clean geometric sans for everything
> you read and click.

The tokens live in [app/globals.css](app/globals.css). Fonts are loaded in [app/layout.tsx](app/layout.tsx).
This file explains the rules behind them. Read it before adding UI.

## Principles

1. **Editorial, not app chrome.** Sections open like newspaper sections, with a double hairline, an UPPERCASE serif
   title and a tracked uppercase subtitle ([SectionHeader](components/section-header.tsx)). Use big serif text for
   what matters and small sans text for everything else.
2. **One brand hue.** `primary` (cinnamon in light mode, gold in dark mode) is the only decorative colour.
   Everything else is a warm neutral. Use primary for icons, active states, the main action and soft tints
   (`bg-primary/5` to `/15`). Never use it for large solid areas.
3. **Colour means market state.** Green, red and amber appear only as `risk-on` / `risk-off` / `mixed` and
   `signal-strong` / `signal-moderate` / `signal-weak`. Never use them for decoration, and always pair them with
   an icon and a word. The one exception is implementation status, which has its own `status-*` tokens.
4. **Borders, not shadows.** Show depth with a 1px ring (`ring-1 ring-foreground/10`) or a hairline
   (`border-border/60`). There are no shadow tokens.
5. **Quiet motion.** Content fades up once, staggered 50ms per item. Nothing loops except loading indicators.
   Reduced motion is honoured globally.

## Colour tokens

All values are `oklch()`. `:root` holds the light theme and `.dark` the dark theme. `next-themes` switches them
with the class strategy.

| Role | Tokens | Use for |
| --- | --- | --- |
| Ground | `background`, `card`, `popover` | Page, cards, menus |
| Ink | `foreground`, `card-foreground` | Content text. Use `text-foreground/85` for long reading text in cards |
| Quiet | `muted`, `muted-foreground`, `secondary`, `accent` | Meta text, subtitles, hover grounds |
| Brand | `primary`, `primary-foreground`, `ring` | Icons, the main action, focus |
| Lines | `border`, `input` | `border` for decorative hairlines. `input` for anything a user must see to find a control (input outlines, empty indicator dots) |
| Error | `destructive` | Errors and irreversible actions, as a 10% tint with destructive text, never a solid red block |
| Market | `risk-on`, `risk-off`, `mixed`, `signal-*` | Market state only (principle 3) |
| Status | `status-done` (green), `status-progress` (blue) | Implementation status only. "Not started" is an outlined `input` chip, "N/A" plain muted text |
| Charts | `chart-1` … `chart-5` | Series in charts: primary, green, amber, violet, red |

Recipes:

- **Semantic pill:** `bg-<token>/10 text-<token> border-<token>/20`
- **Outlined chip:** `border-<token> text-<token> bg-card`
- **Primary tints:** `/5` for a large ground, `/10` for a logo tile or a chip with primary text (the strongest tint
  allowed behind primary text), `/15` for an icon tile (icons only)

## Accessibility: WCAG 2.2 AA

The tokens were tuned so every text/ground pair the components use passes AA in both themes. Keep it that way:

- Text needs ≥4.5:1 and large text (24px+, or 18.66px+ bold) ≥3:1 against the ground it actually sits on,
  including tints (1.4.3).
- Control boundaries, focus rings, meaningful icons and chart marks need ≥3:1 (1.4.11). Use `input` for
  boundaries. `border` is decorative.
- Never put same-hue text on a tint stronger than `/10`. Don't fade text with opacity, except `foreground/85`.
- Market colours always come with an icon and a word (1.4.1).
- Interactive targets are at least 24×24px (2.5.8).
- Keep the global `:focus-visible` outline (2.4.7). Don't remove it with `outline-none` unless you replace it.
- Animation respects `prefers-reduced-motion`. `globals.css` handles CSS animation and
  [theme-provider.tsx](components/theme-provider.tsx) turns off Lenis smooth scrolling (2.3.3).
- Disabled controls (`opacity-50`) are exempt from contrast, but disabled shouldn't be the only way to say why
  something is unavailable.

## Typography

| Family | Tailwind | Role |
| --- | --- | --- |
| **Cormorant Garamond** 400–700 | `font-serif`, `font-heading` | Page titles, section titles (UPPERCASE), card titles, the wordmark. Always `tracking-tight` |
| **Outfit** 300–700 | `font-sans` (default) | Body, UI, labels |
| **Geist Mono** | `font-mono` | Times, build stamps, technical values. Uppercase, tracked `0.12–0.14em`, `tabular-nums` |

- Scale: 48 / 36 / 24 / 20 / 16px serif, 14 / 12 / 10px sans.
- Labels and subtitles are UPPERCASE with `tracking-[0.14em]`.
- Reading text is `text-sm leading-relaxed`.

## Layout and spacing

- Tailwind's 4px grid. Content column is `max-w-6xl`, gutters are `px-4 sm:px-6`.
- Sticky header is `h-14`, main is `py-8`, sections are stacked with `space-y-10`.
- Cards sit in `grid gap-3 sm:grid-cols-2`, with 16px padding (12px for `size="sm"`).
- Radius base is `0.625rem`: controls `rounded-md` / `rounded-lg`, cards `rounded-xl`, badges and pills fully round.

Page shell (see [app/page.tsx](app/page.tsx)):

```tsx
<>
  <SiteHeader />
  <main className="mx-auto w-full max-w-6xl flex-1 px-4 py-8 sm:px-6">
    <div className="mb-8 animate-fade-up">
      <h1 className="font-serif text-3xl font-bold tracking-tight sm:text-4xl">Page title</h1>
      <p className="mt-1.5 text-sm text-muted-foreground">One-line context.</p>
    </div>
    <div className="space-y-10">
      <section className="animate-fade-up stagger-1">
        <SectionHeader title="Section" subtitle="What it covers" icon={<Layers className="h-6 w-6" aria-hidden="true" />} />
        <div className="grid gap-3 sm:grid-cols-2">{/* Cards */}</div>
      </section>
    </div>
  </main>
  <SiteFooter />
</>
```

## Surface, motion, icons

- **Grain:** `body.grain-overlay` lays fractal noise at 3% opacity over everything, for a paper feel. Keep it.
- **Header:** `bg-background/80 backdrop-blur-md` over a `border-border/60` hairline.
- **Motion:** `animate-fade-up` (12px rise, 0.5s) and `animate-fade-in` (0.4s) on first render. `stagger-1` …
  `stagger-6` add 50ms steps. Colour transitions are 150ms.
- **Icons:** lucide-react only, stroke 2, `currentColor`. Sizes: 12px in pills, 14px in meta rows, 16px in buttons
  and the logo tile, 20px beside card titles, 24px in section-header tiles. Decorative icons get
  `aria-hidden="true"`.
- **Logo:** there is no logo file. The lockup is a 32px `rounded-lg bg-primary/10` tile holding lucide
  `TrendingUp` in `text-primary`, followed by the name in Cormorant semibold 20px ([site-header.tsx](components/site-header.tsx)).

## Content and voice

- Headlines are short nouns: "Market Pulse", "Capital Flows". Section titles are UPPERCASE; page titles are
  sentence case.
- Subtitles state cadence or scope in a few words, joined with a middle dot: "News brief · every 4 hours".
- Status copy leads with a bold two-word state, then an em dash and a plain explanation:
  "**Backend offline** — …".
- Numbers use tabular figures and `en-US` separators ("18,204"), durations to one decimal ("41.2s"), times as
  24h `HH:MM`, date ranges as "Apr 6 – Apr 12, 2026".
- No emoji in the UI.

## Components

| Component | File | Notes |
| --- | --- | --- |
| Button | [components/ui/button.tsx](components/ui/button.tsx) | `default` for the one main action per view, `outline`/`ghost` for toolbars |
| Badge | [components/ui/badge.tsx](components/ui/badge.tsx) | Neutral labels only. Market meaning needs semantic colour and an icon |
| Card | [components/ui/card.tsx](components/ui/card.tsx) | Editorial title: `flex items-center gap-2.5 font-serif text-2xl font-bold tracking-tight` with a 20px primary icon. Empty state: `border-dashed` |
| Separator | [components/ui/separator.tsx](components/ui/separator.tsx) | 1px `bg-border` rule |
| Skeleton | [components/ui/skeleton.tsx](components/ui/skeleton.tsx) | Mirror the final layout exactly, wrapped in `aria-hidden="true"` |
| SectionHeader | [components/section-header.tsx](components/section-header.tsx) | Once per major section. The subtitle is optional |
| StatusBadge | [components/implementation-status.tsx](components/implementation-status.tsx) | Semantic pill in `status-*` with an icon and a word: Done, In progress, Not started, N/A |
| SiteHeader / SiteFooter | [components/site-header.tsx](components/site-header.tsx), [components/site-footer.tsx](components/site-footer.tsx) | Page chrome |

Add more shadcn primitives with `npx shadcn@latest add <name>`. They pick up the tokens automatically.

The design also defines market components that FikaFinans doesn't have yet. Build them from these recipes when needed:

- **SentimentBadge:** semantic pill in `risk-on` / `risk-off` / `mixed` with TrendingUp / TrendingDown /
  ArrowLeftRight and the word.
- **SignalBadge:** semantic pill in `signal-strong` / `-moderate` / `-weak` with Zap / Minus.
- **ConfidenceBadge:** a row of dots, filled `bg-primary`, empty `bg-input`.
- **Banner:** a full-width strip above the header. Warning uses `border-amber-500/30 bg-amber-500/10` with
  `role="alert"`; info uses `border-blue-500/20 bg-blue-500/5` with `role="status"`. The dismiss button is `size-6`.
