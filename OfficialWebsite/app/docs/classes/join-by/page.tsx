import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "JoinBy & JoinCondition",
  description:
    "Dynamic relational join specification and equality key conditions for joining separate IQueryable sources without EF Core navigation properties.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/classes/join-by/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/classes/join-by">
      <h1>JoinBy &amp; JoinCondition</h1>
      <p>
        <code>JoinBy</code> defines one relational join step inside{" "}
        <Link href="/docs/classes/filter"><code>Filter.Joins</code></Link> or{" "}
        <Link href="/docs/classes/summary"><code>Summary.Joins</code></Link>. Steps execute in{" "}
        <code>Sort</code> order against an explicit allowlist of{" "}
        <code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code> sources passed by the host — no
        EF Core navigation properties required.
      </p>

      <h2 id="join-by-properties">JoinBy properties</h2>
      <table>
        <thead>
          <tr>
            <th>Property</th>
            <th>Type</th>
            <th>Default</th>
            <th>Description</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>Sort</code></td>
            <td><code>int</code></td>
            <td><code>0</code></td>
            <td>
              Unique execution order (lower runs first). Earlier join aliases are immediately
              available to later steps for multi-hop joins (<code>A → B → C</code>).
            </td>
          </tr>
          <tr>
            <td><code>Type</code></td>
            <td>
              <Link href="/docs/enums/join-type"><code>JoinType</code></Link>
            </td>
            <td><code>Inner</code></td>
            <td>Relational join behavior (<code>Inner</code> or <code>Left</code>).</td>
          </tr>
          <tr>
            <td><code>Target</code></td>
            <td><code>string?</code></td>
            <td>–</td>
            <td>
              Logical name of the target <code>IQueryable</code> in the caller&apos;s{" "}
              <code>joinSources</code> dictionary (resolved case-insensitively when unambiguous).
            </td>
          </tr>
          <tr>
            <td><code>Alias</code></td>
            <td><code>string?</code></td>
            <td>–</td>
            <td>
              Valid C# identifier used as the prefix (<code>&lt;alias&gt;.&lt;FieldPath&gt;</code>)
              in subsequent <code>On</code>, <code>ConditionGroup</code>, <code>Selects</code>,{" "}
              <code>GroupBy</code>, <code>AggregateBy</code>, and <code>Orders</code> clauses. Must
              not collide with a root property name, another join alias, or a reserved Dynamic LINQ
              keyword.
            </td>
          </tr>
          <tr>
            <td><code>On</code></td>
            <td><code>List&lt;JoinCondition&gt;</code></td>
            <td><code>[]</code></td>
            <td>
              One or more equality key pairs combined with logical <code>AND</code> (single or
              composite join keys).
            </td>
          </tr>
        </tbody>
      </table>

      <h2 id="join-condition-properties">JoinCondition properties</h2>
      <table>
        <thead>
          <tr>
            <th>Property</th>
            <th>Type</th>
            <th>Description</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>LeftField</code></td>
            <td><code>string?</code></td>
            <td>
              Scalar property path on the root entity (e.g. <code>&quot;PaymentUploadId&quot;</code>)
              or on an earlier joined alias (e.g. <code>&quot;upload.FundingAccountId&quot;</code>).
            </td>
          </tr>
          <tr>
            <td><code>RightField</code></td>
            <td><code>string?</code></td>
            <td>
              Scalar property path on the target entity being joined (e.g. <code>&quot;Id&quot;</code>{" "}
              or nested value-object scalar <code>&quot;Meta.ExternalCode&quot;</code>). Must not be
              prefixed with the target&apos;s own alias.
            </td>
          </tr>
        </tbody>
      </table>

      <Callout tone="info" title="Automatic key coercion &amp; SQL NULL != NULL on composite keys">
        <ul>
          <li>
            <strong>Nullable coercion:</strong> Joining <code>T</code> against{" "}
            <code>Nullable&lt;T&gt;</code> (for example <code>long?</code> ↔ <code>long</code> or{" "}
            <code>Guid?</code> ↔ <code>Guid</code>) lifts both sides automatically.
          </li>
          <li>
            <strong>Integral widening:</strong> Joining <code>byte</code> / <code>short</code> /{" "}
            <code>int</code> / <code>long</code> widens both sides to the wider integral type.
          </li>
          <li>
            <strong>Composite key null semantics:</strong> EF Core normally compares anonymous
            composite keys with C# null equality (<code>NULL == NULL</code>). DynamicWhere.ex
            excludes null nullable inner composite keys before joining so SQL relational semantics (
            <code>NULL != NULL</code>) hold on both <code>Inner</code> and <code>Left</code> joins.
          </li>
        </ul>
      </Callout>

      <h2 id="csharp-example">C# example</h2>
      <Code lang="csharp">{`var joins = new List<JoinBy>
{
    new JoinBy
    {
        Sort = 1,
        Type = JoinType.Left,
        Target = "PaymentUploads",
        Alias = "upload",
        On = new List<JoinCondition>
        {
            new JoinCondition { LeftField = "PaymentUploadId", RightField = "Id" }
        }
    },
    new JoinBy
    {
        Sort = 2,
        Type = JoinType.Left,
        Target = "FundingAccounts",
        Alias = "fa",
        On = new List<JoinCondition>
        {
            new JoinCondition { LeftField = "upload.FundingAccountId", RightField = "Id" }
        }
    }
};`}</Code>

      <h2 id="json-example">JSON example</h2>
      <Code lang="json">{`[
  {
    "sort": 1,
    "type": "Left",
    "target": "PaymentUploads",
    "alias": "upload",
    "on": [
      { "leftField": "PaymentUploadId", "rightField": "Id" }
    ]
  },
  {
    "sort": 2,
    "type": "Left",
    "target": "FundingAccounts",
    "alias": "fa",
    "on": [
      { "leftField": "upload.FundingAccountId", "rightField": "Id" }
    ]
  }
]`}</Code>

      <h2 id="clone">Clone</h2>
      <p>
        Both <code>JoinBy.Clone()</code> and <code>JoinCondition.Clone()</code> are public and
        deep-copied automatically whenever <code>Filter.Clone()</code> or{" "}
        <code>Summary.Clone()</code> is called.
      </p>

      <h2 id="see-also">See also</h2>
      <ul>
        <li>
          <Link href="/docs/enums/join-type">JoinType enum →</Link>
        </li>
        <li>
          <Link href="/docs/classes/filter">Filter →</Link> and{" "}
          <Link href="/docs/classes/summary">Summary →</Link>
        </li>
        <li>
          <Link href="/docs/examples/joins">Dynamic Joins cookbook →</Link>
        </li>
      </ul>
    </DocPage>
  );
}
