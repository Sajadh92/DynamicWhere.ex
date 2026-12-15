import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: ".Where<T>(...)",
  description:
    "Apply a single Condition or a ConditionGroup (with nested sub-groups) to an IQueryable<T>.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/extensions/where/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/extensions/where">
      <h1>.Where&lt;T&gt;(...)</h1>
      <p>
        Apply a single{" "}
        <Link href="/docs/classes/condition"><code>Condition</code></Link> or a
        full{" "}
        <Link href="/docs/classes/condition-group">
          <code>ConditionGroup</code>
        </Link>{" "}
        (with optional nested sub-groups joined by <code>And</code> /{" "}
        <code>Or</code>) to a query.
      </p>

      <h2 id="single-condition">Single condition overload</h2>
      <Code lang="csharp">{`public static IQueryable<T> Where<T>(this IQueryable<T> query, Condition condition)
    where T : class`}</Code>

      <table>
        <thead>
          <tr>
            <th>Parameter</th>
            <th>Type</th>
            <th>Description</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>condition</code></td>
            <td><code>Condition</code></td>
            <td>The filter condition</td>
          </tr>
        </tbody>
      </table>

      <p>
        <strong>Returns:</strong> <code>IQueryable&lt;T&gt;</code> — filtered
        query.
      </p>

      <h2 id="group-condition">Condition-group overload</h2>
      <Code lang="csharp">{`public static IQueryable<T> Where<T>(this IQueryable<T> query, ConditionGroup group)
    where T : class`}</Code>

      <table>
        <thead>
          <tr>
            <th>Parameter</th>
            <th>Type</th>
            <th>Description</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>group</code></td>
            <td><code>ConditionGroup</code></td>
            <td>
              The filter group — flat <code>Conditions</code> plus optional
              nested <code>SubConditionGroups</code>
            </td>
          </tr>
        </tbody>
      </table>

      <p>
        <strong>Returns:</strong> <code>IQueryable&lt;T&gt;</code> — filtered
        query.
      </p>

      <h2 id="validations">Validations</h2>

      <p><strong>Condition validation</strong> (applied per condition):</p>
      <ul>
        <li>
          <code>Field</code> must be non-empty and exist on <code>T</code>{" "}
          (case-insensitive, auto-normalized) — error code{" "}
          <code>InvalidField</code>.
        </li>
        <li>
          <code>Field</code>&apos;s first segment must not be one of the expression
          parser&apos;s own words — <code>new</code>, <code>iif</code>,{" "}
          <code>np</code>, <code>isnull</code>, <code>is</code>, <code>as</code>,{" "}
          <code>cast</code>, <code>true</code>, <code>false</code>,{" "}
          <code>null</code>, in any letter case —{" "}
          <code>{`FieldPath[{path}]StartsWithReservedName`}</code>. The same check
          covers <code>Orders</code>, <code>Selects</code>,{" "}
          <code>GroupBy.Fields</code> and <code>AggregateBy.Field</code>; only the
          first segment counts, so <code>Owner.New</code> names the member. Since 3.6.0 a
          word the parser reads as an{" "}
          <Link href="/docs/breaking-changes#operator-names">operator</Link>, such as{" "}
          <code>and</code>, <code>not</code> or <code>mod</code>, is refused the same
          way in any segment.
        </li>
        <li>
          <code>Between</code> / <code>NotBetween</code> require exactly 2
          values — <code>RequiredTwoValue</code>.
        </li>
        <li>
          <code>In</code> / <code>IIn</code> / <code>NotIn</code> /{" "}
          <code>INotIn</code> require 1+ values — <code>RequiredValues</code>.
        </li>
        <li>
          <code>IsNull</code> / <code>IsNotNull</code> require 0 values —{" "}
          <code>NotRequiredValues</code>.
        </li>
        <li>
          All other operators require exactly 1 value —{" "}
          <code>RequiredOneValue({"{Operator}"})</code>.
        </li>
        <li>
          <code>Guid</code> values must parse as <code>Guid</code> —{" "}
          <code>InvalidFormat</code>.
        </li>
        <li>
          <code>Number</code> values must be a literal the expression parser reads
          — invariant, no thousands separator, no leading plus, no{" "}
          <code>NaN</code> — and one it can compare with the member the condition
          names, so <code>1.5</code> is refused on an <code>int?</code> and{" "}
          <code>1e-7</code> on a <code>decimal</code> (3.3.0) —{" "}
          <code>InvalidFormat</code>. The server&apos;s culture decides nothing.
          See <Link href="/docs/validation/condition">Condition validation</Link>.
        </li>
        <li>
          <code>Boolean</code> values must parse as <code>bool</code> —{" "}
          <code>InvalidFormat</code>.
        </li>
        <li>
          <code>Date</code> / <code>DateTime</code> values must be ISO&nbsp;8601,
          year-first, or a format declared with <code>DwDates.Configure</code> —{" "}
          <code>AmbiguousDateFormat</code> for a day/month-first date such as{" "}
          <code>01/09/2026</code>, <code>InvalidFormat</code> otherwise. The
          server&apos;s culture decides nothing. See{" "}
          <Link href="/docs/validation/condition">Condition validation</Link>.
        </li>
        <li>
          The <code>DataType</code> / <code>Operator</code> pair must be one the
          library supports — checked last, when the predicate is built, and
          reported as{" "}
          <code>
            {`Unsupported combination of DataType '<DataType>' and Operator '<Operator>'.`}
          </code>
        </li>
      </ul>

      <p><strong>ConditionGroup validation</strong> (applied per group):</p>
      <ul>
        <li>
          All <code>Condition.Sort</code> values within the group must be
          unique — <code>ConditionsUniqueSort</code>.
        </li>
        <li>
          All <code>SubConditionGroups.Sort</code> values must be unique —{" "}
          <code>SubConditionsGroupsUniqueSort</code>.
        </li>
        <li>Each child condition is validated individually.</li>
      </ul>

      <Callout tone="note">
        When a condition's <code>Field</code> path traverses a collection
        property (e.g., <code>Orders.OrderItems.ProductName</code>), the
        library automatically wraps the inner segment in a{" "}
        <code>.Any()</code> lambda. There is no built-in <code>.All()</code>{" "}
        support.
      </Callout>

      <Callout tone="info" title="Case-insensitive matching on PostgreSQL (3.5.0)">
        When the process chose <code>TextMatching.ILike</code> with{" "}
        <code>DwText.Configure</code>, both overloads rewrite the predicate they
        just parsed on a query EF Core&apos;s own provider translates:{" "}
        <code>IContains</code>, <code>IStartsWith</code>, <code>IEndsWith</code>{" "}
        and their negations become <code>ILIKE</code>, which a{" "}
        <code>pg_trgm</code> index serves. A predicate the caller composed with
        LINQ is left as written, and on any other provider nothing is rewritten.
        See{" "}
        <Link href="/docs/enums/operator#text-matching">case-insensitive matching</Link>.
      </Callout>

      <h2 id="example-single">Example — single condition</h2>
      <Code lang="csharp">{`var condition = new Condition
{
    Sort = 1,
    Field = "Name",
    DataType = DataType.Text,
    Operator = Operator.IContains,
    Values = new List<object> { "phone" }
};

var query = dbContext.Products.Where(condition);`}</Code>
      <Code lang="json">{`{
  "sort": 1,
  "field": "Name",
  "dataType": "Text",
  "operator": "IContains",
  "values": ["phone"]
}`}</Code>

      <h2 id="example-group">Example — condition group with nested OR</h2>
      <Code lang="csharp">{`var group = new ConditionGroup
{
    Connector = Connector.And,
    Conditions = new List<Condition>
    {
        new Condition
        {
            Sort = 1,
            Field = "IsActive",
            DataType = DataType.Boolean,
            Operator = Operator.Equal,
            Values = new List<object> { true }
        }
    },
    SubConditionGroups = new List<ConditionGroup>
    {
        new ConditionGroup
        {
            Sort = 1,
            Connector = Connector.Or,
            Conditions = new List<Condition>
            {
                new Condition { Sort = 1, Field = "Role", DataType = DataType.Text, Operator = Operator.Equal, Values = new List<object> { "Admin" } },
                new Condition { Sort = 2, Field = "Role", DataType = DataType.Text, Operator = Operator.Equal, Values = new List<object> { "Manager" } }
            }
        }
    }
};

var query = dbContext.Users.Where(group);`}</Code>

      <Code lang="json">{`{
  "connector": "And",
  "conditions": [
    { "sort": 1, "field": "IsActive", "dataType": "Boolean", "operator": "Equal", "values": ["true"] }
  ],
  "subConditionGroups": [
    {
      "sort": 1,
      "connector": "Or",
      "conditions": [
        { "sort": 1, "field": "Role", "dataType": "Text", "operator": "Equal", "values": ["Admin"] },
        { "sort": 2, "field": "Role", "dataType": "Text", "operator": "Equal", "values": ["Manager"] }
      ],
      "subConditionGroups": []
    }
  ]
}`}</Code>

      <p>
        Equivalent SQL:{" "}
        <code>WHERE IsActive = true AND (Role = 'Admin' OR Role = 'Manager')</code>
        .
      </p>

      <h2 id="see-also">See also</h2>
      <ul>
        <li>
          <Link href="/docs/classes/condition"><code>Condition</code></Link>{" "}
          and{" "}
          <Link href="/docs/classes/condition-group">
            <code>ConditionGroup</code>
          </Link>{" "}
          shapes.
        </li>
        <li>
          <Link href="/docs/validation/condition">Condition validation</Link>{" "}
          rules in detail.
        </li>
        <li>
          <Link href="/docs/examples/where-single">JSON Cookbook: single Where</Link>{" "}
          and{" "}
          <Link href="/docs/examples/where-group">group Where</Link>.
        </li>
      </ul>
    </DocPage>
  );
}
