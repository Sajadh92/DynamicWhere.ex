import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";

export const metadata: Metadata = {
  title: "JSON Cookbook — 13 copy-paste EF Core dynamic filter examples",
  description:
    "Thirteen copy-pasteable JSON examples for DynamicWhere.ex — select projection, single condition, condition groups, ordering, paging, group-by + aggregate, set operations, nested collections, dynamic shapes, and dynamic joins. Every extension method covered.",
  keywords: [
    "EF Core dynamic filter examples",
    "dynamic LINQ JSON examples",
    "ASP.NET Core search API examples",
    "EF Core GroupBy aggregate example",
    "EF Core Union Intersect Except example",
  ],
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/examples/" },
};

const EXAMPLES: { href: string; title: string; blurb: string }[] = [
  {
    href: "/docs/examples/select",
    title: "Select — Field Projection",
    blurb:
      "Direct scalars, dotted reference paths, dotted collection paths, whole objects, whole collections.",
  },
  {
    href: "/docs/examples/select-dynamic",
    title: "SelectDynamic — Dynamic Projection",
    blurb:
      "All eight path-style variants — direct, dotted reference, dotted collection, multi-level, merged, whole object, whole collection, deep reference.",
  },
  {
    href: "/docs/examples/joins",
    title: "Dynamic Joins — Filter & Summary",
    blurb:
      "Single-hop, multi-hop Left Join, composite keys, self-joins, typed root filtering, joined Summary, and guarded ApplyPolicy joins.",
  },
  {
    href: "/docs/examples/where-single",
    title: "Where (single Condition)",
    blurb:
      "Text IContains, Number Between, Date GreaterThan, DateTime Equal, Guid, Boolean, Enum In, IsNull, Text IIn.",
  },
  {
    href: "/docs/examples/where-group",
    title: "Where (ConditionGroup)",
    blurb: "AND group plus an AND/OR nested example, including the equivalent SQL.",
  },
  {
    href: "/docs/examples/nested-collection",
    title: "Nested Collection Navigation",
    blurb: "Field path through a collection — the library wraps it in .Any() lambdas.",
  },
  {
    href: "/docs/examples/group",
    title: "Group — GroupBy + Aggregations",
    blurb: "Group by a field plus Count, Average, Maximum aggregations.",
  },
  {
    href: "/docs/examples/order",
    title: "Order — Sorting",
    blurb: "Single OrderBy and multi-key OrderBy lists.",
  },
  {
    href: "/docs/examples/page",
    title: "Page — Pagination",
    blurb: "1-indexed page number and explicit page size.",
  },
  {
    href: "/docs/examples/filter",
    title: "Filter — Typed",
    blurb: "Full Filter request and the FilterResult<T> response shape.",
  },
  {
    href: "/docs/examples/filter-dynamic",
    title: "FilterDynamic — Dynamic Filter",
    blurb:
      "Full Filter request returning FilterResult<dynamic>, plus the projection-rule note.",
  },
  {
    href: "/docs/examples/summary",
    title: "Summary — Group + Aggregate + Having",
    blurb:
      "Full Summary request plus SummaryResult response with flattened dotted aliases.",
  },
  {
    href: "/docs/examples/segment",
    title: "Segment — Set Operations",
    blurb: "Union + Except across three condition sets, with logic note and response.",
  },
];

export default function Page() {
  return (
    <DocPage pathname="/docs/examples">
      <h1>JSON Cookbook</h1>
      <p>
        Thirteen copy-pasteable examples covering every extension method, every
        projection style, dynamic joins, and every set / aggregation shape DynamicWhere.ex
        supports. Each example is the exact JSON your front-end would send.
      </p>

      <h2 id="index">Index</h2>
      <table>
        <thead>
          <tr>
            <th>Example</th>
            <th>What it shows</th>
          </tr>
        </thead>
        <tbody>
          {EXAMPLES.map((e) => (
            <tr key={e.href}>
              <td>
                <Link href={e.href}>{e.title}</Link>
              </td>
              <td>{e.blurb}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <h2 id="how-to-use">How to use these</h2>
      <p>
        Every JSON body on these pages is the literal payload an HTTP client
        would POST to your endpoint. Bind it to the matching shape (
        <Link href="/docs/classes/filter"><code>Filter</code></Link>,{" "}
        <Link href="/docs/classes/segment"><code>Segment</code></Link>,{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link>, or a raw{" "}
        <Link href="/docs/classes/condition-group"><code>ConditionGroup</code></Link>
        ) and pass it to the corresponding{" "}
        <Link href="/docs/extensions/filter">extension method</Link>.
      </p>
    </DocPage>
  );
}
