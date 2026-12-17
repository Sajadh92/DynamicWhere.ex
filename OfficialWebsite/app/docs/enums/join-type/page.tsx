import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "JoinType",
  description:
    "JoinType enum — relational join semantics (Inner / Left) used by JoinBy in dynamic Filter and Summary queries.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/enums/join-type/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/enums/join-type">
      <h1>JoinType</h1>
      <p>
        <code>JoinType</code> selects the relational join behavior for a{" "}
        <Link href="/docs/classes/join-by"><code>JoinBy</code></Link> step inside a{" "}
        <Link href="/docs/classes/filter"><code>Filter</code></Link> or{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link>.
      </p>

      <h2 id="values">Values</h2>
      <table>
        <thead>
          <tr>
            <th>Value</th>
            <th>Number</th>
            <th>Description</th>
            <th>LINQ translation</th>
            <th>SQL equivalent</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>Inner</code></td>
            <td><code>0</code></td>
            <td>Keeps only outer rows that match at least one row in the target source.</td>
            <td><code>Queryable.Join(...)</code></td>
            <td><code>INNER JOIN</code></td>
          </tr>
          <tr>
            <td><code>Left</code></td>
            <td><code>1</code></td>
            <td>
              Keeps every outer row; unmatched target rows materialize as <code>null</code> (and
              selected non-nullable value-type columns lift safely to <code>Nullable&lt;T&gt;</code>).
            </td>
            <td><code>GroupJoin(...).SelectMany(g =&gt; g.DefaultIfEmpty(), ...)</code></td>
            <td><code>LEFT JOIN</code></td>
          </tr>
        </tbody>
      </table>

      <Callout tone="info">
        <code>Inner</code> (<code>0</code>) is the default when <code>type</code> is omitted in C#
        or JSON. A number naming neither value is refused with{" "}
        <code>JoinMustHasValidType</code>. Sending the names instead of the numbers needs a{" "}
        <code>JsonStringEnumConverter</code>, as every enum in a request does.
      </Callout>
      <p>
        A right join is a <code>Left</code> join with the root and the target swapped. There is no full
        or cross join: every join names at least one pair of equal columns in <code>On</code>.
      </p>

      <h2 id="json">JSON usage</h2>
      <Code lang="json">{`{
  "sort": 1,
  "type": "Left",
  "target": "PaymentUploads",
  "alias": "upload",
  "on": [
    { "leftField": "PaymentUploadId", "rightField": "Id" }
  ]
}`}</Code>

      <h2 id="csharp">C# usage</h2>
      <Code lang="csharp">{`using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;

var join = new JoinBy
{
    Sort = 1,
    Type = JoinType.Left,
    Target = "PaymentUploads",
    Alias = "upload",
    On = new List<JoinCondition>
    {
        new JoinCondition { LeftField = "PaymentUploadId", RightField = "Id" }
    }
};`}</Code>

      <h2 id="used-by">Used by</h2>
      <ul>
        <li>
          <Link href="/docs/classes/join-by"><code>JoinBy</code> →</Link> the join step definition
          carried on <code>Filter.Joins</code> and <code>Summary.Joins</code>.
        </li>
        <li>
          <Link href="/docs/examples/joins">Dynamic Joins cookbook →</Link> end-to-end C# and JSON
          examples for single-hop, multi-hop, composite, self-join, and guarded policy joins.
        </li>
        <li>
          <Link href="/docs/validation/join">Join validation →</Link> what a join step is refused for.
        </li>
      </ul>
    </DocPage>
  );
}
