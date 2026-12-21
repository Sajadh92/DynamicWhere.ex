import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "From — Single-Endpoint Queries",
  description:
    "Let callers pick the root table via Filter.From, Summary.From, or Segment.From so a single API endpoint handles every exposed entity under your policies and configuration.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/extensions/from/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/extensions/from">
      <h1>From — Single-Endpoint Queries</h1>
      <p>
        Set <code>From</code> on a <Link href="/docs/classes/filter"><code>Filter</code></Link>,{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link>, or{" "}
        <Link href="/docs/classes/segment"><code>Segment</code></Link> and execute it against an{" "}
        <code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code> of named sources. One endpoint can serve
        every allowed table — with full support for dynamic <Link href="/docs/extensions/join"><code>Joins</code></Link>,{" "}
        field-level policies, masking, forced predicates, caps, and auditing.
      </p>

      <h2 id="single-endpoint">Single Endpoint Example</h2>
      <Code lang="csharp">{`var sources = new Dictionary<string, IQueryable>(StringComparer.OrdinalIgnoreCase)
{
    ["Customers"] = db.Customers.AsNoTracking(),
    ["Orders"]    = db.Orders.AsNoTracking(),
    ["Products"]  = db.Products.AsNoTracking(),
};

app.MapPost("/api/query", async (Filter filter, HttpContext http, CancellationToken ct) =>
{
    DwPolicyContext ctx = await DwPolicy.PrepareAsync(
        new DwPolicyContext().WithSubject(DwSubjectKind.Tenant, tenantId)
                             .WithValue("TenantId", tenantId), ct);

    PolicySources handle = sources.ApplyPolicy(ctx);
    FilterResult<dynamic> result = await handle.ToListAsyncDynamic(filter, ct);
    return Results.Ok(result);
});`}</Code>

      <h2 id="json">Request Body</h2>
      <Code lang="json">{`{
  "from": "Orders",
  "joins": [
    {
      "sort": 1,
      "type": "Left",
      "target": "Customers",
      "alias": "customer",
      "on": [{ "leftField": "CustomerId", "rightField": "Id" }]
    }
  ],
  "selects": ["Id", "Total", "customer.Name"],
  "orders": [{ "sort": 1, "field": "Id", "direction": "Descending" }],
  "page": { "pageNumber": 1, "pageSize": 25 }
}`}</Code>
      <p>
        Lookups are case-insensitive and trimmed, even if the dictionary uses <code>StringComparer.Ordinal</code>.
        On a typed <code>IQueryable&lt;T&gt;</code> call (e.g. <code>db.Orders.ToListAsync(filter)</code>),{" "}
        <code>From</code> is ignored.
      </p>

      <h2 id="methods">Extension Methods</h2>
      <table>
        <thead>
          <tr>
            <th>Surface</th>
            <th>Methods</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>Unguarded (<code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code>)</td>
            <td>
              Standalone <code>sources.From(from?)</code> (returns <code>IQueryable</code>), plus{" "}
              <code>FilterDynamic</code>, <code>ToListDynamic</code>, <code>ToListAsyncDynamic</code>,{" "}
              <code>Summary</code>, <code>ToList(Summary)</code>, <code>ToListAsync(Summary)</code>,{" "}
              <code>ToListAsync(Segment)</code> (returns <code>SegmentResult&lt;dynamic&gt;</code>).
              All shape methods delegate to <code>sources.From(...)</code> and enforce{" "}
              <code>[DwEntity(RequirePolicy = true)]</code>.
            </td>
          </tr>
          <tr>
            <td>Guarded (<code>sources.ApplyPolicy(ctx)</code> → <code>PolicySources</code>)</td>
            <td>
              Standalone <code>handle.From(from?)</code> and the same methods plus <code>LastTrace</code>.
              Enforces <code>RequireFrom</code>, <code>DefaultFrom</code>, <code>RefuseFrom</code>,{" "}
              <code>RequireCatalogForFrom</code>, and delegates to <code>PolicyQueryable&lt;T&gt;</code>{" "}
              for full policy enforcement.
            </td>
          </tr>
        </tbody>
      </table>

      <h2 id="policies">Policy &amp; Configuration Controls</h2>
      <ul>
        <li>
          <code>DwPolicyOptions.RequireFrom</code> — bindable bool (default <code>false</code>). When{" "}
          <code>true</code>, requests against a sources dictionary must explicitly specify <code>From</code>.
        </li>
        <li>
          <code>DwPolicyOptions.DefaultFrom</code> — bindable string (default <code>null</code>). Used when{" "}
          <code>From</code> is omitted and <code>RequireFrom</code> is <code>false</code>; if unset and the
          dictionary has exactly one source, that source is used automatically.
        </li>
        <li>
          <code>[DwEntity(RefuseFrom = true)]</code> — prevents a table from being selected as the root{" "}
          <code>From</code> source while still allowing it as a join target (unless <code>RefuseJoins = true</code>).
          Pair with <code>RequirePolicy = true</code>; <code>ValidateModel</code> warns if it stands alone.
        </li>
        <li>
          <code>DwPolicyOptions.RequireCatalogForFrom</code> — bindable from <code>appsettings.json</code>{" "}
          (default <code>false</code>). When <code>true</code>, only sources exposed in{" "}
          <code>options.Entities</code> under that matching name may be queried via <code>From</code>.
        </li>
        <li>
          <code>PolicySchema.RefusesFrom</code> — exposes whether a type refuses selection as a root{" "}
          <code>From</code> source.
        </li>
        <li>
          <code>PolicySimulator.Simulate(clause, fromSources, ctx, options, resolver)</code> — dry-runs{" "}
          <code>Filter</code>, <code>Summary</code>, and <code>Segment</code> requests without executing or auditing.
        </li>
      </ul>

      <Callout tone="warn" title="Strict Tier Anti-Oracle">
        Under <code>DwTier.Strict</code>, an unknown source name, a source marked{" "}
        <code>[DwEntity(RefuseFrom = true)]</code>, and an unexposed source when{" "}
        <code>RequireCatalogForFrom = true</code> all throw identical{" "}
        <code>PolicyException(PolicyErrorCode.FromSourceDenied, &quot;*&quot;)</code> so callers cannot
        enumerate table names. All refusals are recorded when <code>AuditRefusals = true</code>.
      </Callout>

      <h2 id="errors">Error Codes</h2>
      <table>
        <thead>
          <tr>
            <th>Code</th>
            <th>Exception</th>
            <th>When</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>FromMustHasValidSource</code></td>
            <td><code>LogicException</code></td>
            <td><code>From</code> is null, empty, or whitespace.</td>
          </tr>
          <tr>
            <td><code>FromSource[...]NotFound</code></td>
            <td><code>LogicException</code></td>
            <td>Unguarded or Convenience tier when the name is absent or mapped to null.</td>
          </tr>
          <tr>
            <td><code>FromSource[...]ElementTypeMustBeReferenceType</code></td>
            <td><code>LogicException</code></td>
            <td>The resolved <code>IQueryable</code> element type is a value type.</td>
          </tr>
          <tr>
            <td><code>PolicyErrorCode.FromSourceDenied</code> (27)</td>
            <td><code>PolicyException</code></td>
            <td>
              <code>RefuseFrom = true</code>, unexposed under <code>RequireCatalogForFrom</code>, or
              unlisted source under <code>DwTier.Strict</code>.
            </td>
          </tr>
        </tbody>
      </table>
    </DocPage>
  );
}
