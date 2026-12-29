# DynamicWhere.ex — Official Documentation Site

Source for **doc.dynamicwhere.com**. Built with Next.js 15 (App Router), Tailwind v4 and TypeScript. Exports as a fully static site — no server required.

## Stack

- **Framework:** Next.js 15.1 (App Router, static export via `output: 'export'`)
- **Styling:** Tailwind CSS v4 (zero-config, inline `@theme`)
- **TypeScript:** 5.7
- **Search:** built in, from an index made at build time (see [Search](#search))
- **Fonts:** Inter (sans), JetBrains Mono (mono) — served from `app/fonts`
- **Code colours:** Shiki, at build time (`lib/highlight.ts`); the browser runs no highlighter
- **Theme:** Dark only. LTR. English only.

## Local development

```bash
cd "OfficialWebsite"
npm install
npm run dev
```

The dev server starts on http://localhost:3000.

## Production build (static export)

```bash
npm run build
```

Static output lands in `out/`.

## Deployment

Every push to `master` runs `.github/workflows/deploy-site.yml`, which builds the site and puts it on Cloudflare Workers with the settings in `wrangler.jsonc`. It needs two repository secrets: `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID`. A pull request only builds the site, in `ci.yml`.

By hand, from this folder:

```bash
npm run build && npx wrangler@4.166.0 deploy
```

## Search

The search box needs no service and no key. After `next build`, `scripts/search-index.mjs` reads the exported pages and writes `out/search.json`: every page under `/docs`, cut at its headings. The browser fetches it when the box is first opened (`/`, Ctrl K or ⌘ K) and searches it on the page. The ranking is in `lib/search.ts`.

`next dev` has no index, so there the box finds page titles only.

## Folder map

```
OfficialWebsite/
├── app/
│   ├── layout.tsx           Root layout + metadata + fonts
│   ├── page.tsx             Marketing landing page
│   ├── globals.css          Tailwind v4 + design tokens
│   ├── not-found.tsx        404 fallback
│   ├── manifest.ts, robots.ts, sitemap.ts   Generated metadata files
│   ├── privacy/, terms/     Legal pages
│   └── docs/                All documentation routes
│       ├── page.tsx                          /docs            Introduction
│       ├── installation/page.tsx             /docs/installation
│       ├── quick-start/page.tsx              /docs/quick-start
│       ├── enums/...                         /docs/enums/*
│       ├── classes/...                       /docs/classes/*
│       ├── extensions/...                    /docs/extensions/*
│       ├── validation/...                    /docs/validation/*
│       ├── examples/...                      /docs/examples/*
│       ├── cache/...                         /docs/cache/*
│       ├── policies/...                      /docs/policies/*
│       ├── ai/page.tsx                       /docs/ai
│       ├── errors/page.tsx                   /docs/errors
│       ├── breaking-changes/page.tsx         /docs/breaking-changes
│       └── changelog/page.tsx                /docs/changelog, from <PackageReleaseNotes>
├── components/
│   ├── DocPage.tsx          Wrapper used by every doc route
│   ├── DocLayout.tsx        Sidebar + article + table of contents
│   ├── Sidebar.tsx          Grouped nav that folds (data-driven from lib/nav.ts)
│   ├── Toc.tsx              "On this page", from the article's h2 headings
│   ├── BenchTabs.tsx        The example tabs on the home page
│   ├── Header.tsx           Sticky header with search + repo link
│   ├── Footer.tsx           Site footer
│   ├── PageNav.tsx          Prev/Next nav cards
│   ├── Code.tsx             Code block, coloured at build time
│   ├── CopyButton.tsx       Its copy button
│   ├── Callout.tsx          info / note / warn / success / danger
│   ├── JsonLd.tsx           Structured data for search engines
│   └── Search.tsx           Search box
├── lib/
│   ├── nav.ts               SITE metadata + flat nav tree
│   ├── home-examples.ts     Home page requests, each with the SQL captured from the library
│   ├── highlight.ts         Code colours
│   ├── search.ts            Search ranking
│   └── seo.ts               SEO helpers
├── scripts/
│   ├── skill-assets.mjs     Publishes the agent skill (before the build)
│   └── search-index.mjs     Writes out/search.json (after the build)
├── public/                  Static assets
├── PATTERN.md               Page authoring contract
├── next.config.mjs          Static export + trailing slash
├── wrangler.jsonc           Cloudflare Workers deployment
├── tailwind.config           (not needed — Tailwind v4 picks up @theme from globals.css)
├── postcss.config.mjs
└── tsconfig.json
```

## Adding a new doc page

1. Pick the route, e.g. `/docs/extensions/new-thing`.
2. Create `app/docs/extensions/new-thing/page.tsx` following the template in `PATTERN.md`.
3. Register it in `lib/nav.ts` under the appropriate `NavGroup`.

That's it. Sidebar, prev/next nav, and search indexing pick it up automatically.

## Conventions

- **Strict dark mode.** No light theme. No theme toggle. All tokens live in `app/globals.css` under `@theme`.
- **LTR only.** `<html dir="ltr">`. No RTL helpers.
- **English only.** No i18n wiring.
- **Every page wraps content in `<DocPage pathname="...">`** — that powers prev/next nav.
- **Code blocks use `<Code lang="...">`** from `components/Code.tsx` — never raw `<pre>`.
- **JSX-safe generics:** write `IQueryable&lt;T&gt;` in JSX text. Inside `<Code>{\`...\`}</Code>` template literals you can write `IQueryable<T>` literally.

## Domain

Production: **doc.dynamicwhere.com**, a custom domain of the Worker in `wrangler.jsonc`.

## License

The library and these docs are released under the MIT license, "Free Forever". See the [main repo](https://github.com/Sajadh92/DynamicWhere.ex).
