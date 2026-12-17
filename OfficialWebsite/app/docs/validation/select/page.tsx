import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Select Validation",
  description:
    "Every rule enforced on a Selects list — at least one field, existing paths, a type the typed projection can construct, and no joined alias in a typed result.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/validation/select/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/validation/select">
      <h1>Select Validation</h1>
      <p>
        A projection is a list of field paths: the argument of{" "}
        <Link href="/docs/extensions/select"><code>Select</code></Link> and{" "}
        <Link href="/docs/extensions/select-dynamic"><code>SelectDynamic</code></Link>,
        and the <code>Selects</code> of a{" "}
        <Link href="/docs/classes/filter"><code>Filter</code></Link> or a{" "}
        <Link href="/docs/classes/segment"><code>Segment</code></Link>. Any broken
        rule throws a <code>LogicException</code> with the listed error code.
      </p>

      <h2 id="rules">Rules for every projection</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>The list must hold at least one field</td>
            <td><code>MustHaveFields</code></td>
          </tr>
          <tr>
            <td>
              Every entry must be non-empty and exist on <code>T</code>, in any
              letter case
            </td>
            <td><code>InvalidField</code></td>
          </tr>
          <tr>
            <td>
              An entry&apos;s first segment must not be a name the expression
              parser keeps for itself, such as <code>new</code>,{" "}
              <code>iif</code> or <code>null</code>. In a dynamic projection no
              segment may be a word it reads as an{" "}
              <Link href="/docs/breaking-changes#operator-names">operator</Link>{" "}
              either, such as <code>and</code> or <code>mod</code> (3.6.0)
            </td>
            <td><code>{`FieldPath[{path}]StartsWithReservedName`}</code></td>
          </tr>
        </tbody>
      </table>

      <Callout tone="info" title="Null is not empty">
        <code>Selects: null</code>, or leaving the property out, returns the whole
        row. <code>Selects: []</code> asks for a projection of nothing and is
        refused with <code>MustHaveFields</code>.
      </Callout>

      <h2 id="typed">Rules for a typed projection</h2>
      <p>
        <code>Select&lt;T&gt;</code>, <code>Filter&lt;T&gt;</code>,{" "}
        <code>ToList&lt;T&gt;</code> and <code>ToListAsync&lt;T&gt;</code> return
        rows of <code>T</code>, so the projection has to fit in one.
      </p>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              <code>T</code> must have a parameterless constructor. A positional
              record has none
            </td>
            <td><code>SelectTypeMustHaveParameterlessConstructor</code></td>
          </tr>
          <tr>
            <td>
              With <code>Joins</code>, an entry must not name a joined alias,
              whole or through a field of it
            </td>
            <td>
              <code>TypedSelectCannotProjectJoinedField(&#123;field&#125;)</code>
            </td>
          </tr>
        </tbody>
      </table>
      <p>
        The dynamic methods have neither rule:{" "}
        <code>SelectDynamic</code>, <code>FilterDynamic</code>,{" "}
        <code>ToListDynamic</code> and <code>ToListAsyncDynamic</code> build a row
        of their own, and over a join take{" "}
        <code>&quot;upload.FileName&quot;</code> or the whole{" "}
        <code>&quot;upload&quot;</code>.
      </p>

      <Callout tone="warn" title="A dynamic list counts before it reads the projection">
        Unguarded, <code>ToListDynamic</code> and <code>ToListAsyncDynamic</code>{" "}
        run their <code>COUNT</code> query before <code>Selects</code> is
        validated, so a bad field costs one query before it is refused.
      </Callout>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/extensions/select">Select extension</Link>
        </li>
        <li>
          <Link href="/docs/extensions/select-dynamic">SelectDynamic extension</Link>
        </li>
        <li>
          <Link href="/docs/examples/select">Select JSON example</Link>
        </li>
        <li>
          <Link href="/docs/policies/attributes#refuse-selects">
            Refusing a caller&apos;s projection
          </Link>{" "}
          — under a policy, a type can take no <code>Selects</code> at all.
        </li>
      </ul>
    </DocPage>
  );
}
