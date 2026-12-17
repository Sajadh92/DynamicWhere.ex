import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Example: Dynamic Joins — Filter & Summary without navigation properties",
  description:
    "End-to-end JSON and C# examples for dynamic Inner and Left joins, multi-hop joins, composite keys, self-joins, strongly-typed root filtering, Summary aggregation, guarded ApplyPolicy joins, and the Join extension.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/examples/joins/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/examples/joins">
      <h1>Dynamic Joins</h1>
      <p>
        Join two or more <code>IQueryable</code> sources dynamically via JSON in both{" "}
        <Link href="/docs/classes/filter"><code>Filter</code></Link> and{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link> without declaring EF Core
        navigation properties — ideal for DDD aggregates with foreign-key IDs, read-model DTO
        projections, and self-joins.
      </p>

      <h2 id="host-setup">1. Host allowlist setup (C#)</h2>
      <p>
        The caller can only join against sources you explicitly pass in{" "}
        <code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code>. Any EF Core Global Query Filters
        or pre-applied <code>.Where(...)</code> scopes on each <code>IQueryable</code> remain intact, as
        long as no joined query calls <code>IgnoreQueryFilters()</code>: EF Core applies it to the whole
        statement, so a request joining a mix is refused.
      </p>
      <Code lang="csharp">{`app.MapPost("/payments/search", async (Filter filter, AppDbContext db, CancellationToken ct) =>
{
    var joinSources = new Dictionary<string, IQueryable>
    {
        ["PaymentUploads"]  = db.PaymentUploads.AsNoTracking(),
        ["FundingAccounts"] = db.FundingAccounts.AsNoTracking()
    };

    try
    {
        FilterResult<dynamic> result = await db.Payments
            .AsNoTracking()
            .ToListAsyncDynamic(filter, joinSources, ct);

        return Results.Ok(result);
    }
    catch (LogicException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});`}</Code>

      <h2 id="multi-hop-left-join">2. Multi-hop Left Join (<code>A → B → C</code>)</h2>
      <p>
        Step 2 references <code>upload.FundingAccountId</code> introduced by Step 1. Unmatched{" "}
        <code>Left</code> join rows return <code>null</code> for the nested alias object instead of
        throwing or dropping outer rows:
      </p>
      <Code lang="json">{`{
  "joins": [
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
  ],
  "selects": [
    "ReferenceNumber",
    "NetAmount",
    "upload.FileName",
    "upload.TotalRecords",
    "fa.AccountNumber"
  ],
  "conditionGroup": {
    "connector": "Or",
    "conditions": [
      {
        "sort": 1,
        "field": "upload.TotalRecords",
        "dataType": "Number",
        "operator": "GreaterThan",
        "values": [50]
      },
      {
        "sort": 2,
        "field": "upload.FileName",
        "dataType": "Text",
        "operator": "IsNull",
        "values": []
      }
    ]
  },
  "orders": [
    { "sort": 1, "field": "NetAmount", "direction": "Descending" }
  ],
  "page": { "pageNumber": 1, "pageSize": 25 }
}`}</Code>

      <p>Response shape (<code>FilterResult&lt;dynamic&gt;</code>):</p>
      <Code lang="json">{`{
  "pageNumber": 1,
  "pageSize": 25,
  "pageCount": 1,
  "totalCount": 2,
  "data": [
    {
      "referenceNumber": "PAY-001",
      "netAmount": 1500.00,
      "upload": {
        "fileName": "payroll_jan.csv",
        "totalRecords": 120
      },
      "fa": {
        "accountNumber": "IQ-001"
      }
    },
    {
      "referenceNumber": "PAY-MANUAL",
      "netAmount": 100.00,
      "upload": null,
      "fa": null
    }
  ],
  "queryString": null
}`}</Code>

      <h2 id="typed-root-filter">3. Strongly-typed root result (<code>FilterResult&lt;T&gt;</code>)</h2>
      <p>
        Use <code>ToListAsync&lt;T&gt;(filter, joinSources, ct)</code> when you want to filter and
        sort by joined columns while still returning strongly-typed <code>T</code> entities.
      </p>
      <Callout tone="warn" title="Selects on typed results are root-only">
        On <code>ToList&lt;T&gt;</code> / <code>ToListAsync&lt;T&gt;</code>,{" "}
        <code>Filter.Selects</code> may only name properties of <code>T</code>. Referencing{" "}
        <code>&quot;upload.FileName&quot;</code> in <code>Selects</code> throws{" "}
        <code>LogicException</code> (
        <code>TypedSelectField[upload.FileName]CannotReferenceJoinedAlias</code>) — use{" "}
        <code>ToListAsyncDynamic</code> when projecting joined columns.
      </Callout>

      <h2 id="summary-join">4. Summary (<code>GroupBy</code> + <code>AggregateBy</code>) across joined tables</h2>
      <p>
        Group by a joined column and aggregate columns from either the root entity or any joined
        alias. Dotted group keys follow the standard <code>Summary</code> convention (dots removed,
        e.g. <code>&quot;upload.FileName&quot;</code> → <code>&quot;uploadFileName&quot;</code>),
        avoiding collisions even when both tables declare a <code>Status</code> column (
        <code>&quot;Status&quot;</code> vs <code>&quot;uploadStatus&quot;</code>):
      </p>
      <Code lang="json">{`{
  "joins": [
    {
      "sort": 1,
      "type": "Inner",
      "target": "PaymentUploads",
      "alias": "upload",
      "on": [
        { "leftField": "PaymentUploadId", "rightField": "Id" }
      ]
    }
  ],
  "groupBy": {
    "fields": ["upload.FileName"],
    "aggregateBy": [
      { "alias": "PaymentsCount", "aggregator": "Count" },
      { "field": "NetAmount", "alias": "TotalNetAmount", "aggregator": "Sumation" }
    ]
  },
  "having": {
    "connector": "And",
    "conditions": [
      {
        "sort": 1,
        "field": "PaymentsCount",
        "dataType": "Number",
        "operator": "GreaterThan",
        "values": [10]
      }
    ]
  },
  "orders": [
    { "sort": 1, "field": "TotalNetAmount", "direction": "Descending" }
  ]
}`}</Code>

      <Callout tone="warn" title="Do not sum the root across a join that repeats it">
        Each payment above has one upload, so <code>NetAmount</code> is added once. Join the payments
        to a table holding several rows for each and it is added once per row. Put the side with many
        rows at the root, or aggregate its own column.
      </Callout>

      <h2 id="guarded-policy-join">5. Multi-entity guarded joins (<code>ApplyPolicy</code>)</h2>
      <p>
        Pass <code>joinSources</code> to <code>PolicyQueryable&lt;T&gt;</code> and every joined
        entity is enforced against its own CLR policy attributes and dynamic rules —{" "}
        <code>[DwEntity(RequirePolicy = true)]</code>, <code>[DwNoJoin]</code>,{" "}
        <code>[DwForceWhere]</code> (applied to each <code>innerQuery</code> before joining so a{" "}
        <code>Left</code> join never turns into an <code>Inner</code> join or leaks cross-tenant
        rows), <code>[DwAlias]</code>, <code>[DwMask]</code>, <code>[DwAudit]</code>,{" "}
        <code>[DwCost]</code>, <code>MinGroupSize</code>, and <code>DwCaps.MaxJoins</code>:
      </p>
      <Code lang="csharp">{`var caller = await DwPolicy.PrepareAsync(
    new DwPolicyContext()
        .WithSubject(DwSubjectKind.User, userId)
        .WithValue("TenantId", tenantId),
    ct);

FilterResult<dynamic> guarded = await db.Payments
    .ApplyPolicy(caller)
    .ToListAsyncDynamic(filter, joinSources, ct);`}</Code>
      <p>
        A guarded join key has to be one the caller may filter and read, and has to tell one side of
        the join apart. See{" "}
        <Link href="/docs/classes/join-by#policy">Joins under a policy</Link>.
      </p>

      <h2 id="chain">6. The same joins as a chain (<code>Join</code>, 3.7.0)</h2>
      <p>
        When the host chooses the joins itself, it can write them with{" "}
        <Link href="/docs/extensions/join"><code>Join</code></Link> and add
        conditions on the aliases as clauses. The chain below makes the joins
        of section 2 in two calls and keeps the uploads of more than 50
        records. The same joined query then ends twice: as a page of rows, and
        as a total per file.
      </p>
      <Code lang="csharp">{`var upload = new JoinBy
{
    Sort = 1,
    Type = JoinType.Left,
    Target = "PaymentUploads",
    Alias = "upload",
    On = new List<JoinCondition> { new JoinCondition { LeftField = "PaymentUploadId", RightField = "Id" } }
};

var account = new JoinBy
{
    Sort = 1,
    Type = JoinType.Left,
    Target = "FundingAccounts",
    Alias = "fa",
    On = new List<JoinCondition> { new JoinCondition { LeftField = "upload.FundingAccountId", RightField = "Id" } }
};

JoinedQuery<Payment> large = db.Payments
    .AsNoTracking()
    .Join(upload, joinSources)
    .Join(account, joinSources) // after the first join, whatever its Sort says
    .Where(new Condition
    {
        Sort = 1,
        Field = "upload.TotalRecords",
        DataType = DataType.Number,
        Operator = Operator.GreaterThan,
        Values = new List<object> { 50 }
    })
    .Order(new OrderBy { Sort = 1, Field = "upload.FileName", Direction = Direction.Ascending });

FilterResult<dynamic> page = await large.ToListAsyncDynamic(new Filter
{
    Selects = new List<string> { "ReferenceNumber", "NetAmount", "upload.FileName", "fa.AccountNumber" },
    Page = new PageBy { PageNumber = 1, PageSize = 25 }
}, ct);

SummaryResult perFile = await large.ToListAsync(new Summary
{
    GroupBy = new GroupBy
    {
        Fields = new List<string> { "upload.FileName" },
        AggregateBy = new List<AggregateBy>
        {
            new AggregateBy { Field = "NetAmount", Alias = "Total", Aggregator = Aggregator.Sumation }
        }
    }
}, ct);`}</Code>
      <p>
        Pass the same <code>joinSources</code> dictionary to every{" "}
        <code>Join</code> of a chain: a target is one query for the whole
        chain, and <code>AsNoTracking()</code> builds a new one each time it is
        called. The summary leaves out the chain&apos;s order, which orders
        rows. Under a policy, start with{" "}
        <code>db.Payments.ApplyPolicy(caller).Join(...)</code>.
      </p>

      <h2 id="see-also">See also</h2>
      <ul>
        <li>
          <Link href="/docs/classes/join-by">JoinBy &amp; JoinCondition →</Link>
        </li>
        <li>
          <Link href="/docs/enums/join-type">JoinType enum →</Link>
        </li>
        <li>
          <Link href="/docs/policies/attributes">Policy Attributes (`[DwNoJoin]`) →</Link>
        </li>
        <li>
          <Link href="/docs/validation/join">Join validation →</Link>
        </li>
      </ul>
    </DocPage>
  );
}
