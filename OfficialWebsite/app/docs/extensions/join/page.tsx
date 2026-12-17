import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: ".Join<T>(join, joinSources)",
  description:
    "Join sources that share no navigation and write Where, Order and Page over the joined rows as a chain. Returns JoinedQuery<T>, or PolicyJoinedQuery<T> under ApplyPolicy, and runs as the same Filter or Summary carrying the joins.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/extensions/join/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/extensions/join">
      <h1>.Join&lt;T&gt;(join, joinSources)</h1>
      <p>
        New in <strong>3.7.0</strong>. Joins one or more sources to a query and
        starts a chain of clauses over the joined rows. <code>Where</code>,{" "}
        <code>Order</code> and <code>Page</code> on the chain can name the root
        and every joined alias. The chain runs as the{" "}
        <Link href="/docs/classes/filter"><code>Filter</code></Link> or{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link> carrying
        the same{" "}
        <Link href="/docs/classes/join-by"><code>Joins</code></Link> would run:
        the same SQL, and under a policy the same decisions.
      </p>

      <h2 id="signature">Signature</h2>
      <Code lang="csharp">{`public static JoinedQuery<T> Join<T>(
    this IQueryable<T> query,
    JoinBy join,
    IReadOnlyDictionary<string, IQueryable> joinSources)
    where T : class

public static JoinedQuery<T> Join<T>(
    this IQueryable<T> query,
    List<JoinBy> joins,
    IReadOnlyDictionary<string, IQueryable> joinSources)
    where T : class

// On the guarded handle, PolicyQueryable<T>
public PolicyJoinedQuery<T> Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)
public PolicyJoinedQuery<T> Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)`}</Code>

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
            <td><code>join</code> / <code>joins</code></td>
            <td>
              <Link href="/docs/classes/join-by"><code>JoinBy</code></Link> /{" "}
              <code>List&lt;JoinBy&gt;</code>
            </td>
            <td>
              The joins, in the order of their <code>Sort</code> values. A later
              one may name an earlier one&apos;s alias. An empty list joins
              nothing, and the chain runs as a plain query. Never modified.
            </td>
          </tr>
          <tr>
            <td><code>joinSources</code></td>
            <td><code>IReadOnlyDictionary&lt;string, IQueryable&gt;</code></td>
            <td>
              The sources the joins may name, keyed by target name. Only the
              joins&apos; own targets are read, and the query found for each is
              kept for the rest of the chain.
            </td>
          </tr>
        </tbody>
      </table>
      <p>
        <code>JoinedQuery&lt;T&gt;</code> lives in{" "}
        <code>DynamicWhere.ex.Source</code> and{" "}
        <code>PolicyJoinedQuery&lt;T&gt;</code> in{" "}
        <code>DynamicWhere.ex.Policies.Source</code>. Both are sealed and
        immutable, have no public constructor, and are not an{" "}
        <code>IQueryable</code>.
      </p>
      <p>
        LINQ&apos;s own <code>Queryable.Join</code> takes an inner sequence and
        three selectors, so calls to it, and the <code>join</code> of a query
        expression, bind as before.
      </p>

      <h2 id="why">Why a type of its own</h2>
      <p>
        <Link href="/docs/extensions/where"><code>Where</code></Link>,{" "}
        <Link href="/docs/extensions/order"><code>Order</code></Link> and{" "}
        <Link href="/docs/extensions/page"><code>Page</code></Link> take an{" "}
        <code>IQueryable&lt;T&gt;</code> and return one. After a join a row is
        no longer a <code>T</code>: it is the root and the joined rows together.
        An <code>IQueryable&lt;T&gt;</code> has nowhere to keep the aliases, so
        a condition on <code>upload.TotalRecords</code> could not be written
        against it. <code>Join</code> returns a type that keeps them, as{" "}
        <Link href="/docs/policies"><code>ApplyPolicy</code></Link> returns{" "}
        <code>PolicyQueryable&lt;T&gt;</code>. It records each clause, and the
        method that ends the chain runs them as one request.
      </p>

      <h2 id="example">Example</h2>
      <Code lang="csharp">{`// Build the sources once and pass the same dictionary to every Join of the chain.
var joinSources = new Dictionary<string, IQueryable>
{
    ["PaymentUploads"]  = db.PaymentUploads.AsNoTracking(),
    ["FundingAccounts"] = db.FundingAccounts.AsNoTracking()
};

var upload = new JoinBy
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
    .Join(account, joinSources) // follows the first join, whatever its Sort says
    .Where(new Condition
    {
        Sort = 1,
        Field = "upload.TotalRecords",
        DataType = DataType.Number,
        Operator = Operator.GreaterThan,
        Values = new List<object> { 50 }
    })
    .Order(new OrderBy { Sort = 1, Field = "upload.FileName", Direction = Direction.Ascending });

// A page of rows, with fields of the root and of both aliases.
FilterResult<dynamic> page = await large.ToListAsyncDynamic(new Filter
{
    Selects = new List<string> { "ReferenceNumber", "NetAmount", "upload.FileName", "fa.AccountNumber" },
    Page = new PageBy { PageNumber = 1, PageSize = 25 }
}, cancellationToken);

// The same joined query ended again, as a total per file.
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
}, cancellationToken);

// Whole payments, back on plain EF Core.
List<Payment> payments = await large.SelectRoot().ToListAsync(cancellationToken);`}</Code>
      <p>
        The first call runs the request a <code>Filter</code> with{" "}
        <code>Joins</code> of <code>upload</code> and <code>account</code>, the
        condition, the order, the page and the <code>Selects</code> makes, sent
        to{" "}
        <Link href="/docs/extensions/to-list-async-dynamic-filter">
          <code>ToListAsyncDynamic(filter, joinSources)</code>
        </Link>
        .
      </p>

      <h2 id="clauses">Clauses</h2>
      <p>
        Each clause returns a new joined query of the same type:{" "}
        <code>JoinedQuery&lt;T&gt;</code>, or{" "}
        <code>PolicyJoinedQuery&lt;T&gt;</code> under a policy.
      </p>
      <table>
        <thead>
          <tr>
            <th>Clause</th>
            <th>What it does</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              <code>Join(JoinBy, joinSources)</code> /{" "}
              <code>Join(List&lt;JoinBy&gt;, joinSources)</code>
            </td>
            <td>
              Joins more sources after the joins already made, whatever their{" "}
              <code>Sort</code> values. A <code>Sort</code> orders a join among
              the joins of its own call only.
            </td>
          </tr>
          <tr>
            <td>
              <code>Where(Condition)</code> /{" "}
              <code>Where(ConditionGroup)</code>
            </td>
            <td>
              Filters on the root or on an alias. Several are combined by AND.
              A chain of plain conditions does not nest deeper with each call.
            </td>
          </tr>
          <tr>
            <td>
              <code>Order(OrderBy)</code> /{" "}
              <code>Order(List&lt;OrderBy&gt;)</code>
            </td>
            <td>
              Orders by the root or an alias. A later <code>Order</code>{" "}
              replaces an earlier one, as on a plain query. An empty list
              changes nothing.
            </td>
          </tr>
          <tr>
            <td><code>Page(PageBy)</code></td>
            <td>Takes one page. The last clause of the chain.</td>
          </tr>
        </tbody>
      </table>

      <h2 id="endings">Endings</h2>
      <p>
        An ending runs the chain. The composable endings return a query without
        running it; the terminal endings read the rows.
      </p>
      <table>
        <thead>
          <tr>
            <th>Ending</th>
            <th>On <code>JoinedQuery&lt;T&gt;</code></th>
            <th>On <code>PolicyJoinedQuery&lt;T&gt;</code></th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>SelectRoot()</code></td>
            <td><code>IQueryable&lt;T&gt;</code></td>
            <td><code>PolicyQueryable&lt;T&gt;</code></td>
          </tr>
          <tr>
            <td><code>Select(List&lt;string&gt; fields)</code></td>
            <td><code>IQueryable&lt;T&gt;</code></td>
            <td><code>PolicyQueryable&lt;T&gt;</code></td>
          </tr>
          <tr>
            <td><code>SelectDynamic(List&lt;string&gt; fields)</code></td>
            <td><code>IQueryable</code></td>
            <td><code>IQueryable</code></td>
          </tr>
          <tr>
            <td><code>Group(GroupBy groupBy)</code></td>
            <td><code>IQueryable</code></td>
            <td><code>IQueryable</code></td>
          </tr>
          <tr>
            <td><code>Filter(Filter filter)</code></td>
            <td><code>IQueryable&lt;T&gt;</code></td>
            <td><code>PolicyQueryable&lt;T&gt;</code></td>
          </tr>
          <tr>
            <td><code>FilterDynamic(Filter filter)</code></td>
            <td><code>IQueryable</code></td>
            <td><code>IQueryable</code></td>
          </tr>
          <tr>
            <td><code>Summary(Summary summary)</code></td>
            <td><code>IQueryable</code></td>
            <td><code>IQueryable</code></td>
          </tr>
          <tr>
            <td><code>ToList(Filter filter, bool getQueryString = false)</code></td>
            <td><code>FilterResult&lt;T&gt;</code></td>
            <td><code>FilterResult&lt;T&gt;</code></td>
          </tr>
          <tr>
            <td>
              <code>ToListAsync(Filter, bool getQueryString = false)</code>,{" "}
              <code>(Filter, CancellationToken)</code>,{" "}
              <code>(Filter, bool, CancellationToken)</code>
            </td>
            <td><code>Task&lt;FilterResult&lt;T&gt;&gt;</code></td>
            <td><code>Task&lt;FilterResult&lt;T&gt;&gt;</code></td>
          </tr>
          <tr>
            <td><code>ToListDynamic(Filter filter, bool getQueryString = false)</code></td>
            <td><code>FilterResult&lt;dynamic&gt;</code></td>
            <td><code>FilterResult&lt;dynamic&gt;</code></td>
          </tr>
          <tr>
            <td>
              <code>ToListAsyncDynamic(Filter, bool getQueryString = false)</code>,{" "}
              <code>(Filter, CancellationToken)</code>,{" "}
              <code>(Filter, bool, CancellationToken)</code>
            </td>
            <td><code>Task&lt;FilterResult&lt;dynamic&gt;&gt;</code></td>
            <td><code>Task&lt;FilterResult&lt;dynamic&gt;&gt;</code></td>
          </tr>
          <tr>
            <td><code>ToList(Summary summary, bool getQueryString = false)</code></td>
            <td><code>SummaryResult</code></td>
            <td><code>SummaryResult</code></td>
          </tr>
          <tr>
            <td>
              <code>ToListAsync(Summary, bool getQueryString = false)</code>,{" "}
              <code>(Summary, CancellationToken)</code>,{" "}
              <code>(Summary, bool, CancellationToken)</code>
            </td>
            <td><code>Task&lt;SummaryResult&gt;</code></td>
            <td><code>Task&lt;SummaryResult&gt;</code></td>
          </tr>
        </tbody>
      </table>
      <ul>
        <li>
          <code>SelectRoot()</code> returns the whole root rows the joins and
          conditions keep, ordered and paged as the chain says. It is the way
          back to plain LINQ and EF Core:{" "}
          <code>.SelectRoot().ToListAsync()</code>. Under a policy it returns
          the guarded handle, on which{" "}
          <code>AsUnguardedQueryable()</code> leaves the policy deliberately.
        </li>
        <li>
          <code>Select</code> names root fields only: a typed row has nowhere
          to put a joined one. <code>SelectDynamic</code> names root fields,
          joined fields such as <code>upload.FileName</code>, or a whole alias.
        </li>
        <li>
          A <code>Filter</code> ending the chain adds its conditions by AND.
          Its orders and its page replace the chain&apos;s when it has them,
          and its <code>Selects</code> are the projection.
        </li>
        <li>
          A <code>Summary</code> or a <code>Group</code> ending the chain adds
          its conditions by AND and leaves out the chain&apos;s orders: they
          order rows, and a grouping has none. The summary&apos;s own{" "}
          <code>Orders</code>, <code>Having</code> and <code>Page</code> apply
          as given.
        </li>
        <li>
          There is no <code>Segment</code> ending: a segment takes no joins.
        </li>
      </ul>

      <h2 id="rules">Rules</h2>
      <ul>
        <li>
          <strong><code>Page</code> is the last clause.</strong> A{" "}
          <code>Join</code>, <code>Where</code>, <code>Order</code> or{" "}
          <code>Page</code> after it is refused with{" "}
          <code>JoinedQueryTakesNoClauseAfterPage</code>, and so are{" "}
          <code>Group</code>, <code>Summary</code>,{" "}
          <code>ToList(Summary)</code>, and a filter ending the chain that
          brings a condition, an order or a page. On a plain query{" "}
          <code>Page(...).Where(...)</code> filters the page that was taken; a
          recorded chain would apply the condition before it. A projection is
          fine after <code>Page</code>: it reads the page.
        </li>
        <li>
          <strong>The joins come from <code>Join</code>.</strong> A filter or
          a summary ending the chain with any <code>Joins</code> of its own is
          refused with <code>JoinedQueryTakesJoinsThroughJoin</code>. The host
          chose the joins and their sources; a request body may not add more.
          Null or empty is fine.
        </li>
        <li>
          <strong>A target is one query for the whole chain.</strong> Two{" "}
          <code>Join</code> calls that hand over different queries under one
          target name, compared ignoring case, are refused with{" "}
          <code>JoinSource[&lt;target&gt;]MustBeOneQuery</code>.{" "}
          <code>db.PaymentUploads.AsNoTracking()</code> is a new query each
          time it is called, so build the sources dictionary once and pass it
          to every <code>Join</code>.
        </li>
        <li>
          <strong>Arguments are copied.</strong> Every clause copies what it is
          given when it is called, and nothing the caller hands over is
          modified. A later edit of a <code>Condition</code> changes nothing,
          and one joined query can end more than once: a list and a summary of
          the same rows.
        </li>
        <li>
          <strong>Rows in memory</strong> join through{" "}
          <code>list.AsQueryable().Join(...)</code>, with sources that are in
          memory too.
        </li>
      </ul>

      <h2 id="refusals">Where a bad clause is refused</h2>
      <p>
        Without a policy a clause is checked by the call that writes it, as on
        a plain query: an unknown field, alias or target, a bad page or a bad
        join throws <code>LogicException</code> from that call. So a condition
        on an alias goes after the <code>Join</code> that makes the alias. A
        type declaring <code>[DwEntity(RequirePolicy = true)]</code>, as the
        root or as a joined source, is refused by <code>Join</code> with{" "}
        <code>PolicyRequired</code>.
      </p>
      <p>
        Under a policy a clause is recorded with only its arguments, its shape
        and the rules above checked. Names, types and permissions are judged
        once, when the chain ends, so nothing is refused, traced or audited
        twice, and under <code>Strict</code> no early check tells a caller what
        a field is before the policy has decided whether they may know.
      </p>

      <h2 id="policy">Under a policy</h2>
      <Code lang="csharp">{`PolicyJoinedQuery<Payment> guarded = db.Payments
    .ApplyPolicy(caller)
    .Join(upload, joinSources)
    .Where(new Condition
    {
        Sort = 1,
        Field = "upload.TotalRecords",
        DataType = DataType.Number,
        Operator = Operator.GreaterThan,
        Values = new List<object> { 50 }
    });

FilterResult<dynamic> rows = await guarded.ToListAsyncDynamic(new Filter
{
    Selects = new List<string> { "ReferenceNumber", "upload.FileName" }
}, cancellationToken);

PolicyTrace? trace = guarded.LastTrace;`}</Code>
      <ul>
        <li>
          Call <code>ApplyPolicy</code> before <code>Join</code>.{" "}
          <code>PolicyQueryable&lt;T&gt;.Join</code> returns{" "}
          <code>PolicyJoinedQuery&lt;T&gt;</code>, and the ending hands the
          whole request to the handle&apos;s joined methods, so forced
          predicates, masks, join keys, cardinality, the group floor and the
          audit are those of{" "}
          <Link href="/docs/classes/join-by#policy">a joined filter</Link>.
        </li>
        <li>
          <code>DwCaps.MaxJoins</code>, <code>MaxConditions</code> and the other
          caps count the whole chain, the conditions the host wrote included:
          six <code>Join</code> calls of one join each exceed a{" "}
          <code>MaxJoins</code> of 5 as six joins in one filter do.
        </li>
        <li>
          <code>SelectRoot</code>, <code>Select</code> and{" "}
          <code>SelectDynamic</code> take the default page,{" "}
          <code>DwCaps.DefaultPageSize</code>, when the chain has no{" "}
          <code>Page</code> and the deployment sets one.{" "}
          <code>Group</code> takes no page, not even the default one.
        </li>
        <li>
          <code>SelectDynamic</code> and <code>Group</code> are refused with{" "}
          <code>TransformRequiresMaterialization</code> when a value would be
          transformed on the way out, as <code>FilterDynamic</code> and{" "}
          <code>Summary</code> are. Use <code>ToListDynamic</code> or{" "}
          <code>ToList(Summary)</code>, which transform the rows.
        </li>
        <li>
          <code>LastTrace</code> is the trace of the handle the chain came
          from. Recording a clause decides nothing, so it is set by the method
          that ends the chain, and it is where a composable ending&apos;s
          decisions are read.
        </li>
      </ul>

      <Callout tone="warn" title="Without ApplyPolicy a join is bounded by nothing">
        The caps and the key rules belong to the policy layer. A chain built on
        an unguarded query joins whatever <code>joinSources</code> holds, on any
        column.
      </Callout>

      <h2 id="errors">Errors</h2>
      <table>
        <thead>
          <tr>
            <th>Message</th>
            <th>When</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>JoinedQueryTakesNoClauseAfterPage</code></td>
            <td>A clause, a grouping, or a filter bringing a condition, an order or a page, after <code>Page</code></td>
          </tr>
          <tr>
            <td><code>JoinedQueryTakesJoinsThroughJoin</code></td>
            <td>A filter or summary ending the chain carries <code>Joins</code></td>
          </tr>
          <tr>
            <td><code>JoinSource[&lt;target&gt;]MustBeOneQuery</code></td>
            <td>Two <code>Join</code> calls hand over different queries under one target name</td>
          </tr>
        </tbody>
      </table>
      <p>
        Every refusal a joined <code>Filter</code> or <code>Summary</code> can
        meet is listed on the{" "}
        <Link href="/docs/errors">Error Codes</Link> page.
      </p>

      <h2 id="see-also">See also</h2>
      <ul>
        <li>
          <Link href="/docs/classes/join-by">JoinBy &amp; JoinCondition</Link>{" "}
          for the join itself, and what a joined row holds.
        </li>
        <li>
          <Link href="/docs/examples/joins#chain">Dynamic Joins cookbook</Link>{" "}
          for a worked chain.
        </li>
        <li>
          <Link href="/docs/extensions#in-memory">The <code>joinSources</code> overloads</Link>,
          which take the joins inside the request.
        </li>
        <li>
          <Link href="/docs/validation/join">Join validation</Link>, every rule and its error code.
        </li>
      </ul>
    </DocPage>
  );
}
