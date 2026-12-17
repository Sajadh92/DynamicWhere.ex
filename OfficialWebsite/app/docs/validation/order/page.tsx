import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Order Validation",
  description:
    "Every rule enforced on an OrderBy — field existence, reserved names, and paths that end on a collection with nothing to compare.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/validation/order/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/validation/order">
      <h1>Order Validation</h1>
      <p>
        An <Link href="/docs/classes/order-by"><code>OrderBy</code></Link> has to
        name one comparable value per row. Any broken rule throws a{" "}
        <code>LogicException</code> with the listed error code.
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
            <td><code>Orders</code> must not hold a null entry (3.3.0)</td>
            <td><code>NullEntry(Orders)</code></td>
          </tr>
          <tr>
            <td>
              <code>Field</code> must be non-empty and exist on <code>T</code>, in
              any letter case. With <code>Joins</code> it may also be a field of a
              joined alias, but not the alias alone
            </td>
            <td><code>InvalidField</code></td>
          </tr>
          <tr>
            <td>
              <code>Field</code>&apos;s first segment must not be a name the
              expression parser keeps for itself, such as <code>new</code>,{" "}
              <code>iif</code> or <code>null</code>. Since 3.6.0 no segment may be
              a word it reads as an{" "}
              <Link href="/docs/breaking-changes#operator-names">operator</Link>,
              such as <code>and</code> or <code>mod</code>
            </td>
            <td><code>{`FieldPath[{path}]StartsWithReservedName`}</code></td>
          </tr>
          <tr>
            <td>
              <code>Field</code> must not end on a collection of entities.{" "}
              <code>Tags.Name</code> is fine, <code>Tags</code> is not
            </td>
            <td>
              <code>OrderFieldCannotEndOnComplexCollection(&#123;field&#125;)</code>
            </td>
          </tr>
        </tbody>
      </table>

      <Callout tone="info" title="Sort does not have to be unique here">
        Conditions, condition sets and joins refuse two entries with one{" "}
        <code>Sort</code>. Orders do not: entries that share one keep the order
        they have in the list.
      </Callout>

      <Callout tone="info" title="A Summary orders groups, not rows">
        The <code>Orders</code> of a <code>Summary</code> may name only a GroupBy
        field or an aggregation alias. See{" "}
        <Link href="/docs/validation/summary">Summary rules</Link>.
      </Callout>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/classes/order-by">OrderBy class</Link>
        </li>
        <li>
          <Link href="/docs/extensions/order#collection-paths">
            Order extension
          </Link>{" "}
          — how a path through a collection is sorted.
        </li>
        <li>
          <Link href="/docs/examples/order">Order JSON example</Link>
        </li>
      </ul>
    </DocPage>
  );
}
