import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "GroupBy Validation",
  description:
    "Every rule enforced on a GroupBy / AggregateBy shape — field shape, aliases, aggregator/type compatibility.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/validation/group-by/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/validation/group-by">
      <h1>GroupBy Validation</h1>
      <p>
        A <Link href="/docs/classes/group-by"><code>GroupBy</code></Link> shape
        is heavily validated because both the group keys and the aggregations
        feed the generated SQL <code>GROUP BY</code> / <code>SELECT</code>{" "}
        clauses.
      </p>

      <h2 id="rules">Rules</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>Must have at least one field</td>
            <td><code>GroupByMustHaveFields</code></td>
          </tr>
          <tr>
            <td>
              Every field must be non-empty and exist on <code>T</code>. So must
              every <code>AggregateBy.Field</code>, which only{" "}
              <code>Count</code> may leave out
            </td>
            <td><code>InvalidField</code></td>
          </tr>
          <tr>
            <td><code>AggregateBy</code> must not hold a null entry (3.3.0)</td>
            <td><code>NullEntry(AggregateBy)</code></td>
          </tr>
          <tr>
            <td>
              Fields must be unique (case-insensitive), and so must the columns they
              become without their dots: <code>CategoryName</code> and{" "}
              <code>Category.Name</code> are one (3.6.0)
            </td>
            <td><code>GroupByFieldsMustBeUnique</code></td>
          </tr>
          <tr>
            <td>
              Fields cannot be complex/navigation types — a collection of
              entities fails here too
            </td>
            <td><code>GroupByFieldCannotBeComplexType</code></td>
          </tr>
          <tr>
            <td>Fields cannot be a collection of collections</td>
            <td><code>GroupByFieldCannotBeCollectionType</code></td>
          </tr>
          <tr>
            <td>
              A <code>GroupBy</code> field or an <code>AggregateBy.Field</code>{" "}
              cannot start with a name the expression parser keeps for itself —{" "}
              <code>new</code>, <code>iif</code>, <code>np</code>,{" "}
              <code>isnull</code>, <code>is</code>, <code>as</code>,{" "}
              <code>cast</code>, <code>true</code>, <code>false</code>,{" "}
              <code>null</code>, in any letter case. Only the first segment counts. Since
              3.6.0 no segment may be a word it reads as an{" "}
              <Link href="/docs/breaking-changes#operator-names">operator</Link>, such
              as <code>and</code>, <code>not</code>, <code>mod</code> or{" "}
              <code>equal</code>
            </td>
            <td><code>{`FieldPath[{path}]StartsWithReservedName`}</code></td>
          </tr>
          <tr>
            <td>
              Aggregation alias must be a plain identifier — a leading letter
              (any script) or underscore, then letters, digits, or underscores. Since
              3.6.0 it is not a word the parser reads as an{" "}
              <Link href="/docs/breaking-changes#operator-names">operator</Link> either,
              nor, where <code>Having</code> or <code>Orders</code> reads it, one of the
              words in the row above
            </td>
            <td><code>InvalidAlias</code></td>
          </tr>
          <tr>
            <td>Aggregation aliases must be unique</td>
            <td><code>AggregationAliasesMustBeUnique</code></td>
          </tr>
          <tr>
            <td>
              Aggregation alias cannot match a GroupBy field, with its dots or without
              them (3.6.0)
            </td>
            <td>
              <code>AggregationAliasCannotBeGroupByField(&#123;alias&#125;)</code>
            </td>
          </tr>
          <tr>
            <td>
              Aggregation field must be a simple type — a collection of entities
              fails here too
            </td>
            <td><code>AggregationFieldMustBeSimpleType</code></td>
          </tr>
          <tr>
            <td>Aggregation field cannot be a collection of collections</td>
            <td><code>AggregationFieldCannotBeCollectionType</code></td>
          </tr>
          <tr>
            <td>
              <code>Sumation</code> / <code>Average</code> only work on numeric
              fields
            </td>
            <td>
              <code>
                UnsupportedAggregatorForType(&#123;agg&#125;,&#123;type&#125;)
              </code>
            </td>
          </tr>
          <tr>
            <td>
              <code>Minimum</code> / <code>Maximum</code> do not work on{" "}
              <code>Boolean</code>
            </td>
            <td>
              <code>
                UnsupportedAggregatorForType(&#123;agg&#125;,&#123;type&#125;)
              </code>
            </td>
          </tr>
        </tbody>
      </table>

      <Callout tone="info">
        Dotted GroupBy fields like <code>Category.Name</code> are allowed if the
        leaf is a simple type. Only the leaf is the actual key; the dotted path
        is flattened into an alias such as <code>CategoryName</code> in the
        result. See{" "}
        <Link href="/docs/examples/summary">the Summary example</Link>.
      </Callout>

      <Callout tone="warn">
        A path that ends on a collection is checked against its{" "}
        <em>element</em> type, so a collection of entities is reported as{" "}
        <code>GroupByFieldCannotBeComplexType</code> /{" "}
        <code>AggregationFieldMustBeSimpleType</code>, and a collection of simple
        values (<code>List&lt;string&gt;</code>) passes validation. The{" "}
        <code>...CannotBeCollectionType</code> codes are reached only by a
        collection of collections.
      </Callout>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/classes/group-by">GroupBy class</Link>
        </li>
        <li>
          <Link href="/docs/classes/aggregate-by">AggregateBy class</Link>
        </li>
        <li>
          <Link href="/docs/enums/aggregator">Aggregator enum</Link>
        </li>
      </ul>
    </DocPage>
  );
}
