import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";

export const metadata: Metadata = {
  title: "Example: Order — Sorting",
  description: "Single OrderBy and multi-key OrderBy lists.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/examples/order/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/examples/order">
      <h1>Order — Single / Multiple Ordering</h1>
      <p>
        An <Link href="/docs/classes/order-by"><code>OrderBy</code></Link> entry
        with <code>Sort</code> + <code>Field</code> +{" "}
        <Link href="/docs/enums/direction"><code>Direction</code></Link>{" "}
        feeds <Link href="/docs/extensions/order"><code>Order&lt;T&gt;</code></Link>.
      </p>

      <h2 id="single-order">Single order</h2>
      <Code lang="json">{`{
  "sort": 1,
  "field": "CreatedAt",
  "direction": "Descending"
}`}</Code>

      <h2 id="multiple-orders">Multiple orders</h2>
      <Code lang="json">{`[
  { "sort": 1, "field": "LastName", "direction": "Ascending" },
  { "sort": 2, "field": "FirstName", "direction": "Ascending" }
]`}</Code>

      <h2 id="collection-path">Order by a value inside a collection</h2>
      <p>
        Dotted paths may cross collection navigations. Because a sort needs a
        single comparable value per row, the collection is reduced with an
        aggregate — <code>Min</code> ascending, <code>Max</code> descending.
      </p>
      <Code lang="json">{`[
  { "sort": 1, "field": "Tags.Value", "direction": "Ascending" },
  { "sort": 2, "field": "OrderItems.Product.Name", "direction": "Descending" }
]`}</Code>
      <p>
        Generated as <code>Tags.Min(Value) asc</code> and{" "}
        <code>OrderItems.Max(Product.Name) desc</code>. See{" "}
        <Link href="/docs/extensions/order#collection-paths">
          collection paths
        </Link>{" "}
        for empty-collection behaviour and limits.
      </p>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/extensions/order">Order extension</Link>
        </li>
        <li>
          <Link href="/docs/classes/order-by">OrderBy class</Link>
        </li>
        <li>
          <Link href="/docs/examples/nested-collection">
            Nested collection navigation
          </Link>
        </li>
        <li>
          <Link href="/docs/validation/order">Order validation rules</Link>
        </li>
      </ul>
    </DocPage>
  );
}
