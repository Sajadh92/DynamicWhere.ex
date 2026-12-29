import type { Metadata } from "next";
import Link from "next/link";
import { SISTERS, SITE } from "@/lib/nav";
import Footer from "@/components/Footer";
import Header from "@/components/Header";
import { Code } from "@/components/Code";
import BenchTabs from "@/components/BenchTabs";
import { CAPTURED_WITH, HOME_EXAMPLES, type HomeExample } from "@/lib/home-examples";
import JsonLd from "@/components/JsonLd";
import { HOME_FAQ, breadcrumbJsonLd, faqJsonLd } from "@/lib/seo";

const HOME_TITLE = `${SITE.name} — JSON Dynamic LINQ Filter for Entity Framework Core (.NET 6/7/8/9/10)`;
const HOME_DESC =
  "Free open-source .NET library for dynamic, JSON-driven LINQ queries on EF Core. Filter, join, sort, paginate, project, group, aggregate, and run UNION / INTERSECT / EXCEPT — all from a JSON body. Works with ASP.NET Core on .NET 6, 7, 8, 9, and 10.";

export const metadata: Metadata = {
  title: HOME_TITLE,
  description: HOME_DESC,
  alternates: { canonical: `https://${SITE.domain}/` },
  openGraph: {
    title: HOME_TITLE,
    description: HOME_DESC,
    url: `https://${SITE.domain}/`,
    siteName: SITE.name,
    type: "website",
  },
  twitter: {
    card: "summary_large_image",
    title: HOME_TITLE,
    description: HOME_DESC,
  },
};

type Feature = { title: string; desc: string; icon: string; href: string };

const FEATURES: Feature[] = [
  {
    title: "Filters from JSON",
    desc: "Nested And / Or groups and 28 operators, straight from your front-end. No expression trees, no string LINQ.",
    icon: "filter",
    href: "/docs/classes/condition-group",
  },
  {
    title: "Sort, page and project",
    desc: "One Filter object holds the conditions, the order, the page and the fields to return.",
    icon: "layers",
    href: "/docs/classes/filter",
  },
  {
    title: "Group and aggregate",
    desc: "Sum, Average, Count, Min, Max, FirstOrDefault and LastOrDefault, with an optional Having.",
    icon: "chart",
    href: "/docs/classes/summary",
  },
  {
    title: "Set operations",
    desc: "Union, Intersect and Except across several condition sets, sent as one query.",
    icon: "merge",
    href: "/docs/classes/segment",
  },
  {
    title: "Nested paths",
    desc: "Dotted paths through references and collections, wrapped with .Any() where one is needed.",
    icon: "tree",
    href: "/docs/examples/nested-collection",
  },
  {
    title: "Joins without navigations",
    desc: "Inner and Left joins from JSON, across only the sources your endpoint allows.",
    icon: "join",
    href: "/docs/examples/joins",
  },
  {
    title: "Field-level policies",
    desc: "Decide per caller what may be filtered, sorted, grouped and seen, with masking and tokenization.",
    icon: "shield",
    href: "/docs/policies",
  },
  {
    title: "Reflection cache",
    desc: "Thread-safe, with FIFO, LRU or LFU eviction and five tuned presets.",
    icon: "cpu",
    href: "/docs/cache",
  },
];

const ENDPOINT_SNIPPET = `using DynamicWhere.ex.Source;
using DynamicWhere.ex.Classes.Complex;

app.MapPost("/products/search", async (Filter filter, AppDbContext db) =>
    Results.Ok(await db.Products.ToListAsyncDynamic(filter)));`;

const ENUM_SNIPPET = `using System.Text.Json.Serialization;

builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));`;

const DOCS_MAP: Array<{ title: string; links: Array<{ title: string; href: string }> }> = [
  {
    title: "Start",
    links: [
      { title: "Installation", href: "/docs/installation" },
      { title: "Quick Start", href: "/docs/quick-start" },
      { title: "JSON Cookbook", href: "/docs/examples" },
      { title: "For AI Agents", href: "/docs/ai" },
    ],
  },
  {
    title: "Shapes and methods",
    links: [
      { title: "Classes", href: "/docs/classes" },
      { title: "Enums", href: "/docs/enums" },
      { title: "Extension Methods", href: "/docs/extensions" },
      { title: "Validation Rules", href: "/docs/validation" },
    ],
  },
  {
    title: "Policies",
    links: [
      { title: "Overview", href: "/docs/policies" },
      { title: "Attributes", href: "/docs/policies/attributes" },
      { title: "Masking & Tokenization", href: "/docs/policies/transforms" },
      { title: "Security & k-anonymity", href: "/docs/policies/security" },
    ],
  },
  {
    title: "Run and fix",
    links: [
      { title: "Cache Presets", href: "/docs/cache/presets" },
      { title: "Error Codes", href: "/docs/errors" },
      { title: "Breaking Changes", href: "/docs/breaking-changes" },
      { title: "Changelog", href: "/docs/changelog" },
    ],
  },
];

const WRAP = "mx-auto max-w-[1160px] px-5 sm:px-6";
const H2 = "text-balance text-[1.75rem] font-bold leading-tight tracking-tight text-white sm:text-[2.1rem]";
const LEAD = "mt-3 max-w-[60ch] text-[16px] leading-relaxed text-[var(--color-fg-2)]";

export default function HomePage() {
  return (
    <>
      <Header />
      <main id="main" tabIndex={-1}>
        {/* HERO: what it is, then the thing itself */}
        <section className={`${WRAP} pb-16 pt-12 lg:pb-24 lg:pt-16`}>
          <div className="grid gap-x-12 gap-y-6 lg:grid-cols-[1.15fr_1fr] lg:items-end">
            <h1 className="text-balance text-[2.5rem] font-bold leading-[1.06] tracking-[-0.03em] text-white sm:text-[3.5rem] lg:text-[4rem]">
              Dynamic LINQ from JSON.{" "}
              <span className="text-[var(--color-link)]">For Entity Framework Core.</span>
            </h1>

            <div>
              <p className="max-w-[60ch] text-pretty text-[16.5px] leading-relaxed text-[var(--color-fg-2)]">
                <strong className="font-semibold text-white">DynamicWhere.ex</strong> is a free,
                open-source .NET library. Your front-end sends a JSON request, the library checks it
                and builds the EF Core query. Works with ASP.NET Core on .NET 6, 7, 8, 9 and 10.
              </p>
              <div className="mt-6 flex flex-wrap gap-3">
                <Link
                  href="/docs/quick-start"
                  className="inline-flex min-h-11 items-center rounded-lg bg-[var(--color-accent-2)] px-5 text-[15px] font-semibold text-white transition hover:bg-[#7c3aed]"
                >
                  Get started
                </Link>
                <Link
                  href="/docs/examples"
                  className="inline-flex min-h-11 items-center rounded-lg border border-[var(--color-border-2)] px-5 text-[15px] font-semibold text-white transition hover:bg-[var(--color-bg-3)]"
                >
                  JSON Cookbook
                </Link>
              </div>
            </div>
          </div>

          <div className="mt-10 lg:mt-14">
            <BenchTabs
              label="Example requests"
              tabs={HOME_EXAMPLES.map((x) => ({ id: x.id, title: x.tab, panel: <Bench example={x} /> }))}
            />
            <p className="mt-3 text-[13.5px] leading-relaxed text-[var(--color-fg-3)]">
              This SQL is what version {CAPTURED_WITH} sends to SQL Server through EF Core 8. Every
              request also sends a count, and the <code>@__p</code> parameters carry the page.
            </p>
          </div>
        </section>

        {/* FEATURES */}
        <section className="border-t border-[var(--color-border)] bg-[var(--color-bg-2)]">
          <div className={`${WRAP} py-16 lg:py-20`}>
            <h2 className={H2}>Everything you need to query dynamically</h2>
            <p className={LEAD}>
              Three shapes (Filter, Summary and Segment), 61 extension methods, and a policy layer
              that decides who sees what.
            </p>

            <div className="mt-10 grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
              {FEATURES.map((f) => (
                <Link
                  key={f.title}
                  href={f.href}
                  className="block rounded-xl border border-[var(--color-border)] bg-[var(--color-panel)] p-5 transition hover:border-[var(--color-accent)]"
                >
                  <span className="text-[var(--color-link)]">
                    <FeatureIcon kind={f.icon} />
                  </span>
                  <h3 className="mt-4 text-[16px] font-semibold text-white">{f.title}</h3>
                  <p className="mt-1.5 text-[14px] leading-relaxed text-[var(--color-fg-2)]">{f.desc}</p>
                </Link>
              ))}
            </div>
          </div>
        </section>

        {/* START */}
        <section className="border-t border-[var(--color-border)]">
          <div className={`${WRAP} py-16 lg:py-20`}>
            <h2 className={H2}>From install to a working endpoint</h2>
            <ol className="mt-8">
              {[
                {
                  title: "Add the package",
                  text: "From NuGet, into any project that already uses EF Core.",
                  code: <Code lang="bash">dotnet add package DynamicWhere.ex</Code>,
                },
                {
                  title: "Read enums by name",
                  text: "Requests write “GreaterThan”, not a number, so tell ASP.NET Core to read names.",
                  code: <Code lang="csharp">{ENUM_SNIPPET}</Code>,
                },
                {
                  title: "Accept a Filter",
                  text: "Bind the request body and call one method. You get the rows with page and total counts.",
                  code: <Code lang="csharp">{ENDPOINT_SNIPPET}</Code>,
                },
              ].map((s, i) => (
                <li
                  key={s.title}
                  className="grid gap-x-12 gap-y-1 border-t border-[var(--color-border)] py-6 lg:grid-cols-[1fr_1.6fr] lg:items-center"
                >
                  <div>
                    <h3 className="text-[17px] font-semibold text-white">
                      <span className="mr-3 font-mono text-[var(--color-link)]">{i + 1}</span>
                      {s.title}
                    </h3>
                    <p className="mt-1.5 max-w-[46ch] text-[15px] leading-relaxed text-[var(--color-fg-2)]">{s.text}</p>
                  </div>
                  {s.code}
                </li>
              ))}
            </ol>
          </div>
        </section>

        {/* DOCS MAP */}
        <section className="border-t border-[var(--color-border)] bg-[var(--color-bg-2)]">
          <div className={`${WRAP} py-16 lg:py-20`}>
            <h2 className={H2}>Find it in the docs</h2>
            <p className={LEAD}>
              Or press <kbd className="kbd">/</kbd> on any page to search all of it.
            </p>
            <div className="mt-8 grid grid-cols-2 gap-x-6 gap-y-8 lg:grid-cols-4">
              {DOCS_MAP.map((g) => (
                <div key={g.title}>
                  <h3 className="text-[15px] font-semibold text-white">{g.title}</h3>
                  <ul className="mt-2">
                    {g.links.map((l) => (
                      <li key={l.href}>
                        <Link
                          href={l.href}
                          className="inline-block py-1.5 text-[15px] text-[var(--color-link)] hover:text-white hover:underline"
                        >
                          {l.title}
                        </Link>
                      </li>
                    ))}
                  </ul>
                </div>
              ))}
            </div>
          </div>
        </section>

        {/* FAQ */}
        <section id="faq" className="border-t border-[var(--color-border)]" aria-labelledby="faq-heading">
          <div className={`${WRAP} grid gap-x-12 gap-y-8 py-16 lg:grid-cols-[1fr_1.9fr] lg:py-20`}>
            <div>
              <h2 id="faq-heading" className={H2}>
                Questions people ask first
              </h2>
              <p className={LEAD}>About EF Core support, safety and the licence.</p>
            </div>

            <div className="border-b border-[var(--color-border)]">
              {HOME_FAQ.map((f) => (
                <details key={f.q} className="group border-t border-[var(--color-border)]">
                  <summary className="flex cursor-pointer list-none items-center justify-between gap-4 py-4 text-[16px] font-semibold text-white">
                    <span>{f.q}</span>
                    <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true" className="shrink-0 text-[var(--color-link)] transition group-open:rotate-45 motion-reduce:transition-none">
                      <path d="M12 5v14M5 12h14" />
                    </svg>
                  </summary>
                  <p className="max-w-[68ch] pb-5 text-[15px] leading-relaxed text-[var(--color-fg-2)]">{f.a}</p>
                </details>
              ))}
            </div>
          </div>
        </section>
      </main>

      {/* OUR OTHER PLUGINS */}
      <section className="border-t border-[var(--color-border)] bg-[var(--color-bg-2)]">
        <div className={`${WRAP} grid gap-x-12 gap-y-8 py-14 lg:grid-cols-[1fr_1.9fr]`}>
          <div>
            <h2 className="text-balance text-[1.35rem] font-bold leading-tight text-white">
              Two more free plugins for Claude Code
            </h2>
            <p className="mt-2 text-[15px] leading-relaxed text-[var(--color-fg-2)]">
              Also by us. Each one works alone; DynamicWhere.ex does not need them.
            </p>
          </div>
          <div className="grid gap-8 sm:grid-cols-2">
            {SISTERS.map((s) => (
              <div key={s.href}>
                <h3 className="text-[16px] font-semibold text-white">
                  <a className="hover:text-[var(--color-link)]" href={s.href} target="_blank" rel="noopener">{s.name}</a>
                </h3>
                <p className="mt-1.5 text-[14.5px] leading-relaxed text-[var(--color-fg-2)]">{s.desc}</p>
                <a className="mt-2 inline-block py-1 text-[14px] text-[var(--color-link)] hover:text-white" href={s.market} target="_blank" rel="noopener">
                  See it on Claude Marketplace
                </a>
              </div>
            ))}
          </div>
        </div>
      </section>

      <Footer />

      <JsonLd data={faqJsonLd(HOME_FAQ)} />
      <JsonLd
        data={breadcrumbJsonLd([
          { name: "Home", href: "/" },
          { name: "Documentation", href: "/docs" },
        ])}
      />
    </>
  );
}

/** One request beside the call that runs it and the SQL it becomes. */
function Bench({ example }: { example: HomeExample }) {
  const label = "px-[1.1rem] pt-4 text-[13px] font-semibold text-[var(--color-fg-2)]";

  return (
    <>
      <div className="flex flex-wrap items-baseline justify-between gap-x-6 gap-y-1 border-b border-[var(--color-border)] px-[1.1rem] py-3 text-[15px]">
        <p className="text-white">{example.asks}</p>
        <Link href={example.href} className="text-[14px] text-[var(--color-link)] hover:text-white">
          How it works
        </Link>
      </div>
      <div className="grid lg:grid-cols-2">
        <div className="min-w-0 border-b border-[var(--color-border)] lg:border-b-0 lg:border-r">
          <p className={label}>The request</p>
          <Code lang="json">{example.json}</Code>
        </div>
        <div className="min-w-0">
          <div className="border-b border-[var(--color-border)]">
            <p className={label}>Your C#</p>
            <Code lang="csharp">{example.csharp}</Code>
          </div>
          <p className={label}>The SQL that runs</p>
          <Code lang="sql">{example.sql}</Code>
        </div>
      </div>
    </>
  );
}

function FeatureIcon({ kind }: { kind: string }) {
  const props = {
    width: 22,
    height: 22,
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    strokeWidth: 1.75,
    strokeLinecap: "round" as const,
    strokeLinejoin: "round" as const,
  };
  switch (kind) {
    case "filter": return <svg {...props}><polygon points="22 3 2 3 10 12.46 10 19 14 21 14 12.46 22 3" /></svg>;
    case "layers": return <svg {...props}><polygon points="12 2 2 7 12 12 22 7 12 2" /><polyline points="2 17 12 22 22 17" /><polyline points="2 12 12 17 22 12" /></svg>;
    case "chart": return <svg {...props}><line x1="18" y1="20" x2="18" y2="10" /><line x1="12" y1="20" x2="12" y2="4" /><line x1="6" y1="20" x2="6" y2="14" /></svg>;
    case "merge": return <svg {...props}><circle cx="18" cy="18" r="3" /><circle cx="6" cy="6" r="3" /><path d="M6 21V9a9 9 0 0 0 9 9" /></svg>;
    case "join": return <svg {...props}><circle cx="9" cy="12" r="6" /><circle cx="15" cy="12" r="6" /></svg>;
    case "tree": return <svg {...props}><path d="M12 2v6M12 8l-4 4M12 8l4 4M8 12v6M16 12v6M8 18h.01M16 18h.01M12 22h.01" /></svg>;
    case "cpu": return <svg {...props}><rect x="4" y="4" width="16" height="16" rx="2" /><rect x="9" y="9" width="6" height="6" /><line x1="9" y1="1" x2="9" y2="4" /><line x1="15" y1="1" x2="15" y2="4" /><line x1="9" y1="20" x2="9" y2="23" /><line x1="15" y1="20" x2="15" y2="23" /><line x1="20" y1="9" x2="23" y2="9" /><line x1="20" y1="14" x2="23" y2="14" /><line x1="1" y1="9" x2="4" y2="9" /><line x1="1" y1="14" x2="4" y2="14" /></svg>;
    case "shield": return <svg {...props}><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" /><path d="M9 12h6" /></svg>;
    default: return null;
  }
}
