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
      <p>
        Since 3.7.0 a host can also pass a <code>JoinBy</code> to{" "}
        <Link href="/docs/extensions/join"><code>query.Join(join, joinSources)</code></Link>{" "}
        and write <code>Where</code>, <code>Order</code> and <code>Page</code>{" "}
        over the joined rows as a chain. It runs as the same request with the
        join inside it.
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
              not collide with a root property name, another join alias (whatever its letter case), or a{" "}
              <Link href="/docs/errors">word the expression parser keeps</Link>, such as{" "}
              <code>and</code>, <code>not</code> or <code>new</code>.
            </td>
          </tr>
          <tr>
            <td><code>On</code></td>
            <td><code>List&lt;JoinCondition&gt;</code></td>
            <td><code>[]</code></td>
            <td>
              One to eight equality key pairs combined with logical <code>AND</code> (single or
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
          <li>
            <strong>Columns empty on both sides:</strong> a text, number, Guid, boolean or enum
            column still compiles to plain equality, which a database can hash. A date column
            compiles to EF Core&apos;s null-aware comparison, which it cannot: give such a join
            another key column, or make the column required on one side.
          </li>
        </ul>
      </Callout>

      <h2 id="rows">What comes back, and how many rows</h2>
      <ul>
        <li>
          <strong>No <code>Selects</code>:</strong> each row carries the root&apos;s own columns and
          any navigation the query includes, and each joined source under its alias. The join loads
          no navigation the same query would not load without it, and one included with a filter of its
          own, <code>{`Include(o => o.Lines.Where(...))`}</code>, is left out.
        </li>
        <li>
          <strong>A join matching several rows repeats the root.</strong> Payments joined to their
          lines return a payment once per line. <code>TotalCount</code> counts joined rows, a typed{" "}
          <code>FilterResult&lt;T&gt;</code> holds the same entity several times, and in a{" "}
          <code>Summary</code> a <code>Sumation</code>, <code>Average</code> or <code>Count</code>{" "}
          over a root field counts it once per match. Aggregate the side that has many.
        </li>
        <li>
          <strong><code>IgnoreQueryFilters()</code> goes on every joined query or on none.</strong>{" "}
          EF Core applies it to the whole statement, so one source asking for it would lift the
          tenant or soft-delete filter of all the others. A request joining a mix is refused with{" "}
          <code>{`JoinSource[{target}]QueryFiltersMismatch`}</code>.
        </li>
        <li>
          <strong><code>Segment</code> takes no joins.</strong>
        </li>
      </ul>

      <h2 id="policy">Joins under a policy</h2>
      <p>
        Under <code>ApplyPolicy</code> every joined source is held to the attributes and rules of its
        own type, and a forced filter is applied before the join. A join also has four rules of its
        own:
      </p>
      <ul>
        <li>
          <strong>A key needs more than <code>Join</code>.</strong> The join keeps rows whose two
          sides are equal, which is a filter, and the other side&apos;s column then holds the same
          value. So a field is a key only when the caller may join on it, filter it with{" "}
          <code>Equal</code>, and select it unchanged. Anything less is refused with{" "}
          <code>FieldDeniedForJoin</code>, on either side and in both tiers, and{" "}
          <code>canJoin</code> in <code>POST /schema</code> is <code>false</code> for it.
        </li>
        <li>
          <strong>A key has to tell one side apart.</strong> A key that repeats on both sides of the
          rows joined so far multiplies them, and is refused with <code>CapExceeded</code> unless{" "}
          <Link href="/docs/policies/configuration#caps"><code>DwCaps.AllowManyToManyJoins</code></Link>{" "}
          is on. Many-to-one, one-to-many and a chain of them run; a low-cardinality column on both
          sides, or two one-to-many joins from the same root, do not.
        </li>
        <li>
          <strong><code>MinGroupSize</code> counts records, not rows.</strong> One person joined to
          twelve shifts is one person. The floor is measured over the distinct records of the root,
          and of every joined source one of whose fields is aggregated.
        </li>
        <li>
          <strong><code>DefaultOrderAsTiebreak</code> covers the repeats.</strong> The key of a source
          that repeats the root follows the root&apos;s default order, so a page stays total.
        </li>
      </ul>
      <p>
        <strong>To close a whole table to joins</strong>, store a rule denying{" "}
        <code>PolicyFeature.Join</code> on the field path <code>&quot;*&quot;</code> for its type. Every
        field is then refused as a key, whether the table is the root, the target or an alias joined
        earlier, for the global, tenant, role or user subject the rule names, and the table stays
        readable on its own. An <code>Allow</code> rule for <code>Join</code> on one field opens that key
        again. To close it for every caller in code, declare{" "}
        <Link href="/docs/policies/attributes#refuse-joins"><code>[DwEntity(RefuseJoins = true)]</code></Link>;{" "}
        <code>[DwNoJoin]</code> withholds one key. No policy tells <code>Inner</code> from{" "}
        <code>Left</code>.
      </p>
      <Callout tone="info" title="What counts as a key">
        A primary key, an alternate key or a unique index in the EF Core model, named whole, and
        followed through a projection that copies it. A row type with no such key, and rows in memory,
        declare one with <code>[Key]</code> or a member named <code>Id</code> or{" "}
        <code>&lt;Type&gt;Id</code>. Rows projected from a <code>GroupBy</code> or a <code>Join</code>{" "}
        need <code>[Key]</code>.
      </Callout>
      <Callout tone="warn" title="Without ApplyPolicy a join is bounded by nothing">
        The caps and the key rules belong to the policy layer. A public endpoint that takes{" "}
        <code>joins</code> unguarded lets a caller pair any two listed sources on any column.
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
        <li>
          <Link href="/docs/extensions/join"><code>.Join&lt;T&gt;</code> →</Link>
        </li>
        <li>
          <Link href="/docs/validation/join">Join validation →</Link> every rule, in the order it is checked.
        </li>
      </ul>
    </DocPage>
  );
}
