import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Validation",
  description:
    "Every validation rule DynamicWhere.ex enforces before executing a query — fail fast with a LogicException carrying a stable error code.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/validation/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/validation">
      <h1>Validation</h1>
      <p>
        As DynamicWhere.ex translates your JSON into an{" "}
        <code>IQueryable&lt;T&gt;</code>, every shape is validated. A bad input
        throws a <code>LogicException</code> carrying a stable, machine-readable
        error code so your API can surface a precise 400 to the client.
      </p>

      <h2 id="how-validation-works">How validation works</h2>
      <p>
        Validation is performed inside each extension method on the input shape
        you pass, clause by clause as the query is composed. The library throws{" "}
        <code>LogicException</code> carrying the error string as its{" "}
        <code>Message</code> whenever a rule is broken. Most failures stop the
        call before any SQL runs — but not all: the dynamic terminals run their{" "}
        <code>COUNT</code> query before <code>Orders</code>, <code>Page</code>{" "}
        and <code>Selects</code> are validated. A <code>Segment</code> is combined
        into one query, and every clause of it is validated before that query
        runs.
      </p>

      <Callout tone="info">
        Catch <code>LogicException</code> in your controller pipeline and map its{" "}
        <code>Message</code> — the error string itself; there is no separate code
        property — to a structured error response. See the full list of codes in{" "}
        <Link href="/docs/errors">Error Codes</Link>.
      </Callout>

      <h2 id="rule-categories">Rule categories</h2>
      <p>
        Rules are grouped by the shape they protect. Each page below documents
        every rule and the exact error code it raises.
      </p>

      <table>
        <thead>
          <tr>
            <th>Shape</th>
            <th>Page</th>
            <th>Protects</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>Selects</code></td>
            <td>
              <Link href="/docs/validation/select">Select rules</Link>
            </td>
            <td>At least one field, existing paths, and a type the typed projection can build.</td>
          </tr>
          <tr>
            <td><code>From</code></td>
            <td>
              <Link href="/docs/validation/from">From rules</Link>
            </td>
            <td>
              A name that one listed source answers to, of a row type a request can
              run on, and, under a policy, a source the caller may read as its root.
            </td>
          </tr>
          <tr>
            <td><code>JoinBy</code> / <code>JoinCondition</code></td>
            <td>
              <Link href="/docs/validation/join">Join rules</Link>
            </td>
            <td>
              Unique sort, allowlisted target, valid non-colliding C# alias, scalar compatible{" "}
              <code>On</code> keys, same query provider, and root-only typed <code>Selects</code>.
            </td>
          </tr>
          <tr>
            <td><code>Condition</code></td>
            <td>
              <Link href="/docs/validation/condition">Condition rules</Link>
            </td>
            <td>Field existence, operator/value arity, parseable values.</td>
          </tr>
          <tr>
            <td><code>ConditionGroup</code></td>
            <td>
              <Link href="/docs/validation/condition-group">
                ConditionGroup rules
              </Link>
            </td>
            <td>Unique sort indices across sibling conditions and groups.</td>
          </tr>
          <tr>
            <td><code>GroupBy</code> / <code>AggregateBy</code></td>
            <td>
              <Link href="/docs/validation/group-by">GroupBy rules</Link>
            </td>
            <td>Group field shape, aggregation aliases, aggregator/type compatibility.</td>
          </tr>
          <tr>
            <td><code>OrderBy</code></td>
            <td>
              <Link href="/docs/validation/order">Order rules</Link>
            </td>
            <td>Field existence, and a path that ends on one comparable value.</td>
          </tr>
          <tr>
            <td><code>PageBy</code></td>
            <td>
              <Link href="/docs/validation/page">Page rules</Link>
            </td>
            <td>Positive page number and page size.</td>
          </tr>
          <tr>
            <td><code>Summary</code></td>
            <td>
              <Link href="/docs/validation/summary">Summary rules</Link>
            </td>
            <td>Required GroupBy, valid order / having field references.</td>
          </tr>
          <tr>
            <td><code>Segment</code></td>
            <td>
              <Link href="/docs/validation/segment">Segment rules</Link>
            </td>
            <td>Set-operation ordering and required intersection.</td>
          </tr>
        </tbody>
      </table>

      <p>
        A <Link href="/docs/classes/filter"><code>Filter</code></Link> has no rules
        of its own: each of its clauses is held to the page of its shape. Its{" "}
        <code>From</code>, like a summary&apos;s and a segment&apos;s, is checked
        only by a call on a dictionary of named sources, and before every other
        clause.
      </p>

      <h2 id="null-entries">Null entries</h2>
      <p>
        A list in the request must not hold a <code>null</code>. Since 3.3.0{" "}
        <code>&quot;conditions&quot;: [null]</code> is refused with{" "}
        <code>{`ListOf[Conditions]MustNotHasNullEntry`}</code>, and the same goes
        for <code>SubConditionGroups</code>, <code>ConditionSets</code>,{" "}
        <code>Orders</code>, <code>AggregateBy</code>, <code>Joins</code> and{" "}
        <code>On</code>. A null or blank name in <code>Selects</code> or{" "}
        <code>GroupBy.Fields</code> is refused with <code>InvalidField</code>.
      </p>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/errors">Error Codes</Link> — the full enum of error
          codes raised by validation.
        </li>
        <li>
          <Link href="/docs/classes/condition">Condition</Link> — the shape most
          rules guard.
        </li>
      </ul>
    </DocPage>
  );
}
