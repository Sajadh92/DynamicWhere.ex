import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: ".From<T>(from)",
  description:
    "Serve several tables from one endpoint: a Filter, Summary or Segment names its root source with From, and runs on a dictionary of named sources, or under ApplyPolicy on PolicySources, where From<T> returns a guarded handle.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/extensions/from/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/extensions/from">
      <h1>.From&lt;T&gt;(from)</h1>
      <p>
        New in <strong>3.8.0</strong>. One endpoint can serve several tables.
        The host lists the sources a request may read in an{" "}
        <code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code>, and{" "}
        <code>From</code> on a{" "}
        <Link href="/docs/classes/filter"><code>Filter</code></Link>, a{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link> or a{" "}
        <Link href="/docs/classes/segment"><code>Segment</code></Link> names the
        root. Thirteen methods run on the dictionary, and the same thirteen on{" "}
        <code>PolicySources</code>, the handle{" "}
        <Link href="/docs/policies"><code>ApplyPolicy</code></Link> returns for
        it.
      </p>

      <h2 id="signature">Signature</h2>
      <Code lang="csharp">{`// DynamicWhere.ex.Source.Extension: no policy
public static IQueryable<T> From<T>(
    this IReadOnlyDictionary<string, IQueryable> sources,
    string? from = null)
    where T : class

// DynamicWhere.ex.Policies.Source: a caller attached to the same dictionary
public static PolicySources ApplyPolicy(
    this IReadOnlyDictionary<string, IQueryable> sources,
    DwPolicyContext context)

// On PolicySources: a guarded handle, never a plain query
public PolicyQueryable<T> From<T>(string? from = null) where T : class`}</Code>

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
            <td><code>sources</code></td>
            <td><code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code></td>
            <td>
              The sources a request may name, keyed by the name it writes. Each
              is an <code>IQueryable&lt;TRow&gt;</code> of a class. The same
              dictionary answers the request&apos;s{" "}
              <Link href="/docs/classes/join-by"><code>Joins</code></Link>.
            </td>
          </tr>
          <tr>
            <td><code>from</code></td>
            <td><code>string?</code></td>
            <td>
              The source name. On the shape methods it is the request&apos;s own{" "}
              <code>From</code>. Null or blank falls back as{" "}
              <a href="#name">How a name finds its source</a> says.
            </td>
          </tr>
          <tr>
            <td><code>T</code></td>
            <td>a class</td>
            <td>
              The row type of the source, which must be the source&apos;s exact
              element type.
            </td>
          </tr>
        </tbody>
      </table>

      <h2 id="methods">The thirteen methods</h2>
      <table>
        <thead>
          <tr>
            <th>Method</th>
            <th>On the dictionary</th>
            <th>On <code>PolicySources</code></th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>From&lt;T&gt;(from)</code></td>
            <td><code>IQueryable&lt;T&gt;</code></td>
            <td><code>PolicyQueryable&lt;T&gt;</code></td>
          </tr>
          <tr>
            <td><code>FilterDynamic(filter)</code></td>
            <td><code>IQueryable</code></td>
            <td><code>IQueryable</code></td>
          </tr>
          <tr>
            <td><code>ToListDynamic(filter, getQueryString)</code></td>
            <td><code>FilterResult&lt;dynamic&gt;</code></td>
            <td><code>FilterResult&lt;dynamic&gt;</code></td>
          </tr>
          <tr>
            <td>
              <code>ToListAsyncDynamic(filter, ...)</code>, three overloads
            </td>
            <td><code>Task&lt;FilterResult&lt;dynamic&gt;&gt;</code></td>
            <td><code>Task&lt;FilterResult&lt;dynamic&gt;&gt;</code></td>
          </tr>
          <tr>
            <td><code>Summary(summary)</code></td>
            <td><code>IQueryable</code></td>
            <td><code>IQueryable</code></td>
          </tr>
          <tr>
            <td><code>ToList(summary, getQueryString)</code></td>
            <td><code>SummaryResult</code></td>
            <td><code>SummaryResult</code></td>
          </tr>
          <tr>
            <td>
              <code>ToListAsync(summary, ...)</code>, three overloads
            </td>
            <td><code>Task&lt;SummaryResult&gt;</code></td>
            <td><code>Task&lt;SummaryResult&gt;</code></td>
          </tr>
          <tr>
            <td>
              <code>ToListAsync(segment)</code>, with and without a token
            </td>
            <td><code>Task&lt;SegmentResult&lt;dynamic&gt;&gt;</code></td>
            <td><code>Task&lt;SegmentResult&lt;dynamic&gt;&gt;</code></td>
          </tr>
        </tbody>
      </table>
      <p>
        The asynchronous methods take <code>getQueryString</code>, a{" "}
        <code>CancellationToken</code>, or both, as the typed ones do.{" "}
        <code>PolicySources</code> also has <code>LastTrace</code>. Each shape
        method finds the root and calls the typed method a host would have
        called on that source, so validation, SQL, result and errors are those
        of <Link href="/docs/extensions/to-list-async-dynamic-filter"><code>ToListAsyncDynamic</code></Link>{" "}
        and its siblings. There is no typed <code>ToList(Filter)</code> on the
        dictionary: the row type is not known at compile time, so the rows are
        dynamic.
      </p>

      <h2 id="example">One endpoint, under a policy</h2>
      <p>At startup, once:</p>
      <Code lang="csharp">{`builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));   // enum names in the body

DwPolicyOptions options = new()
{
    Tier = DwTier.Strict,            // an unknown, an unexposed and a closed name are refused alike
    RequireFrom = true,              // a request says which table it reads
    RequireCatalogForFrom = true,    // and only an exposed one answers, as root or as join target
};
options.Entities
    .Expose<Customer>("Customers")
    .Expose<Order>("Orders")
    .Expose<Product>("Products");

DwPolicy.Configure(options);`}</Code>
      <p>For each request:</p>
      <Code lang="csharp">{`app.MapPost("/api/query", async (Filter filter, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
{
    // Built for this request, from this request's DbContext.
    Dictionary<string, IQueryable> sources = new()
    {
        ["Customers"] = db.Customers,
        ["Orders"]    = db.Orders,
        ["Products"]  = db.Products,
    };

    // Who is asking comes from the signed-in user, never from the body.
    string tenantId = user.FindFirstValue("tenant_id")!;

    DwPolicyContext caller = await DwPolicy.PrepareAsync(
        new DwPolicyContext()
            .WithSubject(DwSubjectKind.Tenant, tenantId)
            .WithValue("TenantId", tenantId),
        ct);

    try
    {
        FilterResult<dynamic> result = await sources.ApplyPolicy(caller).ToListAsyncDynamic(filter, ct);
        return Results.Ok(result);
    }
    catch (PolicyException ex)
    {
        return Results.Json(new { error = ex.Code, field = ex.FieldPath }, statusCode: 403);
    }
    catch (LogicException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.RequireAuthorization();`}</Code>

      <Callout tone="danger" title="Build the dictionary for each request">
        A dictionary of <code>db.Orders</code> built once for the application
        shares one <code>DbContext</code> between concurrent requests, and EF
        Core fails the second query with{" "}
        <em>A second operation was started on this context instance</em>. Build
        it inside the handler, from the injected context. A{" "}
        <code>PolicySources</code> is per request too, as a{" "}
        <code>PolicyQueryable&lt;T&gt;</code> is.
      </Callout>

      <h2 id="json">Request body</h2>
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
        <code>&quot;Left&quot;</code> and <code>&quot;Descending&quot;</code> are
        enum names. The library ships no converter, so they arrive as names only
        where the host registers <code>JsonStringEnumConverter</code>, as the
        startup code above does; without it the request fails to bind and
        ASP.NET Core answers 400. See{" "}
        <Link href="/docs/quick-start#step-4">Quick Start</Link>. The join
        targets come from the same dictionary as the root.
      </p>

      <h2 id="name">How a name finds its source</h2>
      <ul>
        <li>
          <code>From</code> is trimmed. A name longer than 256 characters is
          refused as no name at all.
        </li>
        <li>
          A key the dictionary itself finds for the name ends the lookup, a{" "}
          <code>null</code> beneath it included, which is not found.
        </li>
        <li>
          Otherwise the name stands for the one key equal to it once the key is
          trimmed, ignoring case, whatever comparer the dictionary was built
          with: <code>&quot;orders&quot;</code> finds{" "}
          <code>&quot;Orders&quot;</code>. Two such keys are refused as not
          found, so the order the dictionary was filled in never decides which
          source is read.
        </li>
        <li>
          Null or blank, without a policy: the sole source of a one-entry
          dictionary, and with any other count <code>InvalidFrom</code>.
        </li>
        <li>
          Null or blank, on <code>PolicySources</code>:{" "}
          <code>InvalidFrom</code> when{" "}
          <Link href="/docs/policies/configuration#from"><code>RequireFrom</code></Link>{" "}
          is set; otherwise <code>DefaultFrom</code> when one is set; otherwise
          the sole source; otherwise <code>InvalidFrom</code>.
        </li>
      </ul>
      <p>
        The unguarded methods read no policy configuration:{" "}
        <code>RequireFrom</code>, <code>DefaultFrom</code> and{" "}
        <code>RequireCatalogForFrom</code> belong to <code>PolicySources</code>{" "}
        alone. Every rule and its error code is on{" "}
        <Link href="/docs/validation/from">From validation</Link>.
      </p>

      <h2 id="typed">From&lt;T&gt;: a typed chain from a name</h2>
      <Code lang="csharp">{`// Without a policy: the query the host listed, as IQueryable<Product>.
IQueryable<Product> products = sources.From<Product>("Products");

List<Product> cheapest = await products
    .Order(new OrderBy { Sort = 1, Field = "Price" })
    .Page(new PageBy { PageNumber = 1, PageSize = 10 })
    .ToListAsync(ct);

// Under a policy: a guarded handle over the source.
PolicyQueryable<Order> orders = sources.ApplyPolicy(caller).From<Order>("Orders");

FilterResult<Order> page = await orders.ToListAsync(filter, ct);`}</Code>
      <ul>
        <li>
          <code>T</code> must be the source&apos;s exact element type. A base
          type, an interface or <code>object</code> is answered as a name that
          matches nothing.
        </li>
        <li>
          On <code>PolicySources</code> nothing hands a source back as a plain
          query. <code>From&lt;T&gt;</code> returns a{" "}
          <code>PolicyQueryable&lt;T&gt;</code>, which scopes, masks and audits
          as any guarded handle does, and <code>AsUnguardedQueryable()</code> on
          it is the one deliberate way out.
        </li>
        <li>
          A handle from <code>From&lt;T&gt;</code> joins against the{" "}
          <code>joinSources</code> its own call is given.
        </li>
      </ul>

      <h2 id="unguarded">Without a policy</h2>
      <Code lang="csharp">{`FilterResult<dynamic>  rows   = await sources.ToListAsyncDynamic(filter, ct);
SummaryResult          totals = await sources.ToListAsync(summary, ct);
SegmentResult<dynamic> merged = await sources.ToListAsync(segment, ct);`}</Code>
      <ul>
        <li>
          The dictionary is then the whole allow-list: a caller reads every row
          of every key, as a root or through a join. Keep this for internal
          tools, and guard a public endpoint.
        </li>
        <li>
          A source whose row type is marked{" "}
          <code>[DwEntity(RequirePolicy = true)]</code> is refused with{" "}
          <code>PolicyRequired</code>. Its <code>FieldPath</code> is the name
          the request sent, never the CLR type name: the caller chose a key and
          never saw the type behind it. A join target that requires a policy
          is refused the same way, by the target the request wrote.
        </li>
        <li>
          An error that names the source writes every control character,
          format character and line or paragraph separator of the name as{" "}
          <code>\u</code> and four hex digits, so a name holding a line break
          cannot start a line of its own in a log.
        </li>
        <li>
          The asynchronous methods are <code>async</code>: a null argument, an
          unknown <code>From</code> and every refusal arrive in the task.
        </li>
      </ul>

      <h2 id="policy">Under a policy</h2>
      <p>
        <code>sources.ApplyPolicy(context)</code> returns{" "}
        <code>PolicySources</code>. Each call resolves <code>From</code>, passes
        it through one gate, and runs the request on the{" "}
        <code>PolicyQueryable&lt;T&gt;</code> of the source it names: forced
        predicates, masks, transforms, caps, the group floor, the default order,
        joins and the audit are that handle&apos;s. The gate checks, in order:
      </p>
      <table>
        <thead>
          <tr>
            <th>The name</th>
            <th><code>Convenience</code></th>
            <th><code>Strict</code>, outside a dry run</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              matches no source, or <code>From&lt;T&gt;</code> asks for another
              row type
            </td>
            <td>
              <code>LogicException</code>{" "}
              <code>{`FromSource[{from}]NotFound`}</code>
            </td>
            <td>
              <code>PolicyException</code> <code>FromSourceDenied</code> (27),{" "}
              <code>FieldPath</code> <code>&quot;*&quot;</code>,{" "}
              <code>SourceOrigin</code> <code>null</code>
            </td>
          </tr>
          <tr>
            <td>
              is outside the catalogue while{" "}
              <code>RequireCatalogForFrom</code> is set
            </td>
            <td>
              <code>FromSourceDenied</code>, <code>FieldPath</code> the name,{" "}
              <code>SourceOrigin</code>{" "}
              <code>DwPolicyOptions.RequireCatalogForFrom</code>
            </td>
            <td>the same refusal as the first row</td>
          </tr>
          <tr>
            <td>
              names a type marked{" "}
              <Link href="/docs/policies/attributes#refuse-from"><code>[DwEntity(RefuseFrom = true)]</code></Link>
            </td>
            <td>
              <code>FromSourceDenied</code>, <code>FieldPath</code> the name,{" "}
              <code>SourceOrigin</code>{" "}
              <code>DwEntityAttribute(RefuseFrom = true)</code>
            </td>
            <td>the same refusal as the first row</td>
          </tr>
          <tr>
            <td>
              names a source no request can run on: its rows are not of a
              class, or it is not an <code>IQueryable&lt;T&gt;</code> of them
            </td>
            <td>
              <code>LogicException</code>{" "}
              <code>{`FromSource[{from}]ElementTypeMustBeReferenceType`}</code>
            </td>
            <td>the same refusal as the first row</td>
          </tr>
        </tbody>
      </table>

      <Callout tone="warn" title="Strict answers every refused name alike">
        Under <code>DwTier.Strict</code> an unknown name, a source of another
        type, one outside the catalogue, a closed one and one the host listed
        that no request can run on are one exception, member for member, so a
        caller cannot tell a table that does not exist from one it may not
        read, and cannot list the names. The reason is in{" "}
        <code>LastTrace</code> and, with <code>AuditRefusals</code>, in one
        audit event for each refusal. Under <code>Convenience</code> the
        answers differ.
      </Callout>

      <ul>
        <li>
          <strong>A dry run hides nothing.</strong> It records the catalogue
          and <code>RefuseFrom</code> decisions and runs the query, in either
          tier. A name that matches no source is then the plain{" "}
          <code>{`FromSource[{from}]NotFound`}</code>, and a source no request
          can run on the plain{" "}
          <code>{`FromSource[{from}]ElementTypeMustBeReferenceType`}</code>,
          since there is nothing to read.
        </li>
        <li>
          <strong>The catalogue limits joins too.</strong> With{" "}
          <code>RequireCatalogForFrom</code>, the joins of a request run
          through <code>PolicySources</code> resolve their targets among the
          exposed sources only, so a source closed as a root is refused as a
          join target exactly as one the host never listed. They are worked
          out from the dictionary for each joined request, so a key the host
          removes is gone from the next request&apos;s joins as it is gone as a
          root.
        </li>
        <li>
          <strong>The policy is the element type&apos;s.</strong> A source typed
          as a base class, with <code>Cast&lt;BaseRow&gt;()</code> or as an{" "}
          <code>IQueryable&lt;BaseRow&gt;</code>, is read under the base
          type&apos;s policy, exactly as a typed{" "}
          <code>ApplyPolicy&lt;BaseRow&gt;</code> is. A derived type&apos;s{" "}
          <code>RefuseFrom</code>, <code>RequirePolicy</code> and scope do not
          apply to it. See{" "}
          <Link href="/docs/validation/from#base-type">From validation</Link>.
        </li>
        <li>
          <strong><code>RefuseFrom</code> closes the root only.</strong> A
          request rooted elsewhere still joins such a type and reads its rows.
          Set <code>RefuseJoins</code> as well to close it to callers.
        </li>
        <li>
          <strong>The schema says it.</strong>{" "}
          <code>PolicySchema.RefusesFrom</code>, <code>refusesFrom</code> in{" "}
          <Link href="/docs/policies/admin#schema"><code>POST /schema</code></Link>,
          is true for such a type.
        </li>
        <li>
          <strong>The simulator agrees.</strong>{" "}
          <code>PolicySimulator.Simulate(filter, fromSources, context, options, resolver)</code>,
          with a summary or a segment in place of the filter, takes a map of
          names to row types and passes <code>From</code> through the same gate,
          auditing nothing.
        </li>
      </ul>

      <h2 id="typed-calls">A typed call ignores From</h2>
      <p>
        Only the dictionary methods and <code>PolicySources</code> read{" "}
        <code>From</code>. <code>db.Orders.ToListAsync(filter)</code> and{" "}
        <code>db.Orders.ApplyPolicy(caller).ToListAsync(filter)</code> query
        orders whatever the body&apos;s <code>from</code> says, and refuse
        nothing, as they ignored an unknown <code>from</code> before 3.8.0. Bind
        a request to a typed method only where the host chose the table.
      </p>

      <h2 id="segment">A segment returns whole rows</h2>
      <p>
        <code>ToListAsync(segment)</code> returns{" "}
        <code>SegmentResult&lt;dynamic&gt;</code>, and its rows are whole
        entities of the source&apos;s type, exactly the rows of the typed{" "}
        <Link href="/docs/extensions/to-list-async-segment"><code>ToListAsync&lt;T&gt;(Segment)</code></Link>.
        With <code>Selects</code>, a member not named holds its default. They
        are not the nested rows <code>ToListDynamic</code> projects.
      </p>

      <h2 id="errors">Errors</h2>
      <table>
        <thead>
          <tr>
            <th>Error</th>
            <th>Exception</th>
            <th>When</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>FromMustHasValidSource</code></td>
            <td><code>LogicException</code></td>
            <td>
              No name: <code>From</code> is null or blank and nothing stands in
              for it, or it is longer than 256 characters.
            </td>
          </tr>
          <tr>
            <td><code>{`FromSource[{from}]NotFound`}</code></td>
            <td><code>LogicException</code></td>
            <td>
              No source answers to the name, two keys do, the key holds{" "}
              <code>null</code>, or <code>From&lt;T&gt;</code> asks for another
              row type. Under <code>Strict</code>, outside a dry run,{" "}
              <code>FromSourceDenied</code> instead.
            </td>
          </tr>
          <tr>
            <td><code>{`FromSource[{from}]ElementTypeMustBeReferenceType`}</code></td>
            <td><code>LogicException</code></td>
            <td>
              The source is not an <code>IQueryable&lt;T&gt;</code> of a class:
              a value type, an interface, <code>string</code>,{" "}
              <code>object</code> from <code>Cast&lt;object&gt;()</code>, or a
              wrapper that is not generic. A host&apos;s mistake. Under{" "}
              <code>Strict</code>, outside a dry run,{" "}
              <code>FromSourceDenied</code> instead, so the answer does not say
              the name is listed.
            </td>
          </tr>
          <tr>
            <td><code>PolicyRequired</code> (10)</td>
            <td><code>PolicyException</code></td>
            <td>
              Without a policy, a source or a join target whose row type
              requires one. <code>FieldPath</code> is the name the request
              sent.
            </td>
          </tr>
          <tr>
            <td><code>FromSourceDenied</code> (27)</td>
            <td><code>PolicyException</code></td>
            <td>
              On <code>PolicySources</code>: <code>RefuseFrom</code>, a source
              outside the catalogue under <code>RequireCatalogForFrom</code>,
              and under <code>Strict</code> a name that matches nothing, a
              source of another row type and one no request can run on.
            </td>
          </tr>
        </tbody>
      </table>
      <p>
        A null <code>sources</code> or a null shape is an{" "}
        <code>ArgumentNullException</code>. Everything the typed method checks
        follows.
      </p>

      <h2 id="see-also">See also</h2>
      <ul>
        <li>
          <Link href="/docs/validation/from">From validation</Link>, every rule
          and its error code.
        </li>
        <li>
          <Link href="/docs/policies/configuration#from">Policy configuration</Link>,{" "}
          <code>RequireFrom</code>, <code>DefaultFrom</code> and{" "}
          <code>RequireCatalogForFrom</code>.
        </li>
        <li>
          <Link href="/docs/policies/attributes#refuse-from">Refusing a type as a root</Link>,{" "}
          <code>[DwEntity(RefuseFrom = true)]</code>.
        </li>
        <li>
          <Link href="/docs/extensions/join"><code>.Join&lt;T&gt;</code></Link>,
          for the joins a request or a chain carries.
        </li>
        <li>
          <Link href="/docs/policies/security#posture">Getting the posture right</Link>.
        </li>
      </ul>
    </DocPage>
  );
}
