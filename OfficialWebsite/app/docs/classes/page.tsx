import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Classes Reference — Condition, Filter, Segment, Summary",
  description:
    "Reference for every DynamicWhere.ex JSON class — Condition, ConditionGroup, ConditionSet, OrderBy, GroupBy, AggregateBy, PageBy, Filter, Segment, Summary, and their result wrappers. The complete schema for dynamic EF Core queries.",
  keywords: [
    "DynamicWhere.ex classes",
    "Condition ConditionGroup Filter",
    "EF Core filter JSON schema",
    "dynamic LINQ class reference",
  ],
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/classes/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/classes">
      <h1>Classes</h1>
      <p>
        DynamicWhere.ex is shaped by a small set of plain C# classes that map 1:1 to JSON. Mix them
        together to express any filter, projection, sort, page, group, aggregate, or set operation.
      </p>

      <Callout tone="info" title="Three categories">
        <strong>Core</strong> classes are the building blocks. <strong>Complex</strong> classes are
        the top-level shapes you send from a client. <strong>Result</strong> classes are the
        strongly-typed wrappers you get back.
      </Callout>

      <h2 id="core">Core classes</h2>
      <p>Small composable pieces. You rarely send these on their own.</p>
      <table>
        <thead>
          <tr>
            <th>Class</th>
            <th>What it represents</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              <Link href="/docs/classes/join-by">
                <code>JoinBy</code> / <code>JoinCondition</code>
              </Link>
            </td>
            <td>
              Dynamic <code>Inner</code> or <code>Left</code> relational join step and equality key
              pairs across separate <code>IQueryable</code> sources.
            </td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/condition">
                <code>Condition</code>
              </Link>
            </td>
            <td>A single filter predicate (field + operator + values).</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/condition-group">
                <code>ConditionGroup</code>
              </Link>
            </td>
            <td>An <code>And</code> / <code>Or</code> grouping of conditions and nested groups.</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/group-by">
                <code>GroupBy</code>
              </Link>
            </td>
            <td>Group-key fields plus a list of aggregations.</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/aggregate-by">
                <code>AggregateBy</code>
              </Link>
            </td>
            <td>One aggregation (Count / Sumation / Minimum / Maximum / Average) with an alias.</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/order-by">
                <code>OrderBy</code>
              </Link>
            </td>
            <td>A single sort criterion (field + direction).</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/page-by">
                <code>PageBy</code>
              </Link>
            </td>
            <td>Pagination — page number and page size.</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/condition-set">
                <code>ConditionSet</code>
              </Link>
            </td>
            <td>One member of a <code>Segment</code> joined by set operations.</td>
          </tr>
        </tbody>
      </table>

      <h2 id="complex">Complex classes</h2>
      <p>Top-level shapes you serialize from the front-end and pass to extension methods.</p>
      <table>
        <thead>
          <tr>
            <th>Class</th>
            <th>What it represents</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              <Link href="/docs/classes/filter">
                <code>Filter</code>
              </Link>
            </td>
            <td>Optional joins + where + select + order + page in one object.</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/summary">
                <code>Summary</code>
              </Link>
            </td>
            <td>Optional joins → where → group → having → order → page for aggregate reporting.</td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/segment">
                <code>Segment</code>
              </Link>
            </td>
            <td>Multiple condition sets combined with <code>Union</code> / <code>Intersect</code> / <code>Except</code>.</td>
          </tr>
        </tbody>
      </table>

      <h2 id="results">Result classes</h2>
      <p>Returned by the terminal extension methods. Always contain pagination metadata.</p>
      <table>
        <thead>
          <tr>
            <th>Class</th>
            <th>Returned by</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              <Link href="/docs/classes/filter-result">
                <code>FilterResult&lt;T&gt;</code>
              </Link>
            </td>
            <td>
              <code>ToList&lt;T&gt;(Filter)</code> / <code>ToListAsync&lt;T&gt;(Filter)</code> / dynamic variants.
            </td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/summary-result">
                <code>SummaryResult</code>
              </Link>
            </td>
            <td>
              <code>ToList&lt;T&gt;(Summary)</code> / <code>ToListAsync&lt;T&gt;(Summary)</code>.
            </td>
          </tr>
          <tr>
            <td>
              <Link href="/docs/classes/segment-result">
                <code>SegmentResult&lt;T&gt;</code>
              </Link>
            </td>
            <td>
              <code>ToListAsync&lt;T&gt;(Segment)</code>.
            </td>
          </tr>
        </tbody>
      </table>

      <h2 id="next">Next</h2>
      <ul>
        <li>
          <Link href="/docs/classes/condition">Condition →</Link> the smallest filter unit.
        </li>
        <li>
          <Link href="/docs/classes/filter">Filter →</Link> the most common top-level shape.
        </li>
        <li>
          <Link href="/docs/examples">JSON Cookbook →</Link> copy-pasteable end-to-end examples.
        </li>
      </ul>
    </DocPage>
  );
}
