import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Policy Attributes — the complete reference",
  description: "Every DynamicWhere.ex policy attribute: DwDeny, DwOperators, DwAlias, DwForceWhere, DwRequireWhere, DwMask, DwGeneralize, DwCost, DwAudit and the rest, with what each one does.",
  keywords: ["DwMask", "DwDeny attribute", "DwForceWhere", "EF Core attribute security", "field level attributes .NET"],
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/policies/attributes/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/policies/attributes">
      <h1>Policy Attributes</h1>
      <p>
        The compile-time half of the feature. Every field-level attribute below
        is <strong>sealed by default</strong> — no runtime rule can lift it unless
        you write <code>Overridable = true</code>. See{" "}
        <Link href="/docs/policies/precedence">Precedence</Link>.
      </p>

      <h2 id="entity">Type level</h2>
      <table>
        <thead><tr><th>Attribute</th><th>Effect</th></tr></thead>
        <tbody>
          <tr>
            <td><code>[DwEntity(RequirePolicy = true)]</code></td>
            <td>Querying this type without a policy context throws <code>PolicyRequired</code> instead of returning rows.</td>
          </tr>
          <tr>
            <td><code>[DwEntity(DefaultOrder = &quot;CreatedAt desc, Id&quot;)]</code></td>
            <td>The order a guarded query takes when its caller sends none. See <Link href="/docs/policies/attributes#default-order">Default order</Link>.</td>
          </tr>
          <tr>
            <td><code>[DwEntity(DefaultOrderAsTiebreak = true)]</code></td>
            <td>A guarded caller&apos;s orders end with every <code>DefaultOrder</code> field they did not name, so tied rows keep one order from page to page (3.5.0). See <Link href="/docs/policies/attributes#default-order-tiebreak">The default as a tiebreak</Link>.</td>
          </tr>
          <tr>
            <td><code>[DwEntity(RefuseSelects = true)]</code></td>
            <td>A guarded query that sends a non-empty <code>Selects</code> is refused with <code>SelectsRefused</code> (3.5.0). Unguarded calls ignore it, so pair it with <code>RequirePolicy</code>. See <Link href="/docs/policies/attributes#refuse-selects">Refusing a caller&apos;s projection</Link>.</td>
          </tr>
          <tr>
            <td><code>[DwEntity(RefuseJoins = true)]</code></td>
            <td>No guarded query joins the type, as the root (<code>JoinsRefused</code>) or as a target (<code>JoinTargetDenied</code>) (3.6.0). Unguarded calls ignore it, so pair it with <code>RequirePolicy</code>. See <Link href="/docs/policies/attributes#refuse-joins">Refusing joins</Link>.</td>
          </tr>
          <tr>
            <td><code>[DwEntity(RefuseFrom = true)]</code></td>
            <td>No request run through <code>PolicySources</code> names the type as its <code>From</code> (<code>FromSourceDenied</code>) (3.8.0). It closes the root only: a join still reaches the type unless <code>RefuseJoins</code> is set too. See <Link href="/docs/policies/attributes#refuse-from">Refusing a type as a root</Link>.</td>
          </tr>
        </tbody>
      </table>
      <Callout tone="warn" title="RequirePolicy is the one that catches a forgotten guard">
        Without it, a code path that never calls <code>ApplyPolicy</code> returns
        everything, and nothing complains. With it, the omission is a startup-
        loud failure on the first call rather than a silent disclosure.
        <strong>Only this library&apos;s own extension methods run the check</strong>,
        so plain EF Core or LINQ against the <code>DbSet</code> is not intercepted
        and returns rows as it always did.
      </Callout>

      <h2 id="default-order">Default order</h2>
      <p>
        A caller who pages a query without ordering it gets whichever rows the
        database returns first, so two pages can repeat or miss a row.{" "}
        <code>DefaultOrder</code> names the order a guarded query takes when its
        caller sends none — <code>Orders</code> null or empty.
      </p>
      <Code lang="csharp">{`[DwEntity(RequirePolicy = true, DefaultOrder = "CreatedAt desc, Id")]
public class Ticket
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Title { get; set; } = string.Empty;
}`}</Code>
      <ul>
        <li>
          Entries are separated by commas. Each is a field path, optionally
          followed by <code>asc</code> or <code>desc</code> in any letter case, and
          ascending when neither is written. A path may cross a navigation, and a
          blank entry — the one a trailing comma leaves — is ignored.
        </li>
        <li>
          It applies only through <code>ApplyPolicy</code>: to{" "}
          <code>ToList</code>, <code>ToListAsync</code>, <code>ToListDynamic</code>{" "}
          and <code>ToListAsyncDynamic</code> with a <code>Filter</code>, to{" "}
          <code>ToListAsync</code> with a <code>Segment</code>, to the composable{" "}
          <code>Filter</code> and <code>FilterDynamic</code>, and to the composable{" "}
          <code>Page</code> on a source nothing has ordered and whose projection
          hides no field the default names.
        </li>
        <li>
          It never applies outside the guarded handle. A core method on a plain{" "}
          <code>IQueryable&lt;T&gt;</code> or <code>IEnumerable&lt;T&gt;</code> —
          including one called on what <code>AsUnguardedQueryable()</code>{" "}
          returns — does not read it, and orders only as its caller asks, as in
          3.0.0.
        </li>
        <li>
          The caller&apos;s own orders win. The default is appended to them only
          as a tiebreak, when the type or the posture asks for it (3.5.0,{" "}
          <Link href="/docs/policies/attributes#default-order-tiebreak">below</Link>).
          A query that is already ordered keeps its order,
          whether an <code>IQueryable&lt;T&gt;</code> was ordered before it was
          guarded —{" "}
          <code>{`db.Tickets.OrderBy(t => t.Title).ApplyPolicy(caller)`}</code> — or
          an <code>Order</code> was composed on the guarded handle first, as in{" "}
          <code>{`guarded.Order(order).Page(page)`}</code> — even when the policy
          dropped every order that call sent. Since 3.2.0 a <code>Filter</code>{" "}
          composed on the handle with orders counts the same way. An in-memory
          sequence sorted before <code>ApplyPolicy</code> is not recognised as
          ordered, because it reaches the policy as a query with no{" "}
          <code>OrderBy</code> in it, so it takes the default; send that order with
          the filter instead. A <code>Summary</code> never takes the default, and
          neither do the composable <code>Where</code>, <code>Select</code> and{" "}
          <code>Order</code>, except that <code>Order</code> takes it as a
          tiebreak.
        </li>
        <li>
          A projection made before <code>ApplyPolicy</code> takes the default only
          when it cannot hide a field the default names. Only the outermost{" "}
          <code>Select</code> of the chain counts, because it makes the rows the
          default orders. Since 3.2.0 it hides nothing when it builds{" "}
          <code>T</code> itself in an object initializer and assigns every field
          the default names a column, at every level of a nested path:{" "}
          <code>&quot;Owner.Name&quot;</code> needs{" "}
          <code>{`Owner = new OwnerRow { Name = … }`}</code>. On EF Core a column
          is a member the model maps on the entity the <code>Select</code> reads,
          read directly (<code>t.Code</code>), through reference navigations
          (<code>t.Owner.Name</code>) or through <code>EF.Property</code>, a
          shadow property included; in memory any assigned field is one. EF Core
          then translates the order. A projection over an anonymous or other
          intermediate row reads no entity, so it takes no default.
        </li>
        <li>
          Any other projection leaves the query in its own order, as every
          projection did in 3.1.0: a constructor with arguments, a default field
          the initializer does not assign, a nested path through anything but an
          initializer, a member the model does not map, or a default field the
          projection computes, by the application&apos;s own method{" "}
          (<code>{`Label = Decorate(r.Code)`}</code>), a framework one such as{" "}
          <code>Regex.Replace</code> or <code>ToUpper</code>, or an operator. EF
          Core evaluates some of these on the client, where it can project the
          value but cannot order by it, and which ones it translates depends on
          the provider, so none is ordered by: a default must never be the reason
          a query that ran unguarded fails.
        </li>
        <li>
          A projection composed on the guarded handle takes no default, even when
          it keeps every field the default names. The guarded{" "}
          <code>Select</code>, as in{" "}
          <code>{`guarded.Select(fields).Page(page)`}</code>, and a guarded{" "}
          <code>Filter</code> whose <code>Selects</code> is set leave the rest of
          the chain unordered. The default is for the rows the caller&apos;s
          source makes.
        </li>
      </ul>
      <Code lang="csharp">{`[DwEntity(RequirePolicy = true, DefaultOrder = "CreatedAt desc, Id")]
public class TicketRow
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Title { get; set; } = string.Empty;
}

// Takes the default: the initializer builds TicketRow and assigns CreatedAt and Id.
var ordered = db.Tickets
    .Select(t => new TicketRow { Id = t.Id, CreatedAt = t.CreatedAt, Title = t.Title })
    .ApplyPolicy(caller);

// Keeps its own order: CreatedAt is not assigned, so the default could name
// a member these rows do not carry.
var unordered = db.Tickets
    .Select(t => new TicketRow { Id = t.Id, Title = t.Title })
    .ApplyPolicy(caller);`}</Code>
      <p>
        The default is gated like any order. A field in it that this caller may not
        order by is left out — never refused, because the caller did not send it —
        and the trace records a <code>Dropped</code> decision for{" "}
        <code>Order</code> whose reason starts{" "}
        <code>left out of the default order</code>. Ordering by that field would
        rank rows by a value the caller may not see. In a <code>Segment</code> a
        field this caller may not use in a segment is left out too, and recorded the
        same way, because a segment refuses that field in any clause; a filter
        still orders by it. A dry run keeps the field and still records the
        decision, and a caller whose own orders were all dropped under the{" "}
        <code>Convenience</code> tier gets no default in their place, unless the
        default is a tiebreak, which then follows an empty list.
      </p>
      <p>
        A field the default keeps that is audited for <code>Order</code>, by{" "}
        <code>[DwAudit(PolicyFeature.Order)]</code> or by a rule, is recorded as a
        use, with <code>Effect</code> <code>Allow</code>, each time a guarded query
        orders by it, as a caller&apos;s own order is. A field the default leaves
        out is not recorded: the query does not order by it, and the caller never
        named it. A dry run keeps the field, so it records it with its{" "}
        <code>Order</code> effect — <code>Deny</code> for a field this caller may
        not order by — and <code>DryRun</code> <code>true</code>.
      </p>
      <p>
        A default is never a reason for the library to refuse a query. An entry
        naming a field the type does not have is skipped, so is an entry that is not
        a field and a direction, so is one no query can order by, such as a
        collection of entities, and so is one starting with a name the expression
        parser keeps for itself; a field named twice is ordered by once. Nothing is ordered that the
        declaration does not name, so a type without a <code>DefaultOrder</code> is
        ordered only as its caller asks.{" "}
        <Link href="/docs/policies/configuration#validate">Startup validation</Link>{" "}
        reports an unreadable entry, a field no query can order by, a field whose
        name starts with one of the expression parser&apos;s own words — which no
        query can reach at all — and a field the type&apos;s own attributes seal
        against ordering as errors. A field the type does not have, a field only{" "}
        <code>Overridable</code> attributes deny for ordering — a rule can lift
        those — and a field denied for segments are warnings.
      </p>
      <Callout tone="warn" title="End it with a unique field">
        Rows that share every value the default names can still change places
        between pages. End the default with the key —{" "}
        <code>&quot;CreatedAt desc, Id&quot;</code> — so that no two rows tie.
      </Callout>
      <h3 id="default-order-tiebreak">The default as a tiebreak</h3>
      <p>
        <em>New in 3.5.0, opt-in.</em> A caller who sorts by a field many rows
        share — a status, a count, a timestamp one batch wrote — leaves the order of
        the tied rows to the database. PostgreSQL may return them differently on
        every query, depending on whether the planner walks an index or sorts, so
        paging can show one row on two pages and another on none while{" "}
        <code>totalCount</code> stays right. The default can end the
        caller&apos;s orders instead:
      </p>
      <Code lang="csharp">{`[DwEntity(DefaultOrder = "CreatedAt desc, Id", DefaultOrderAsTiebreak = true)]
public class Instruction { /* ... */ }

// Or for every type that declares a DefaultOrder:
DwPolicy.Configure(new DwPolicyOptions { DefaultOrderAsTiebreak = true });

// A caller ordering by Status now reads ORDER BY Status, CreatedAt DESC, Id.`}</Code>
      <ul>
        <li>
          Every field of the default the caller did not name follows the
          caller&apos;s last <code>Sort</code>, in its declared direction. A field
          the caller already orders by keeps the caller&apos;s place and direction
          and is not added again. The caller&apos;s own <code>Filter</code> is
          never modified.
        </li>
        <li>
          The default&apos;s own rules hold: a field this caller may not order by is
          left out and recorded, in a <code>Segment</code> so is a field the caller
          may not use there, an audited field is recorded as a use when it is
          appended, and a dry run keeps every field. A caller whose orders were all
          dropped under <code>Convenience</code> gets the whole default.
        </li>
        <li>
          It applies wherever a guarded query takes a caller&apos;s orders: the{" "}
          <code>Filter</code> terminals, <code>ToListAsync</code> with a{" "}
          <code>Segment</code>, the composable <code>Filter</code>,{" "}
          <code>FilterDynamic</code> and <code>Order</code> — so{" "}
          <code>{`guarded.Order(byStatus).Page(page)`}</code> is total too — and the
          simulator, whose sanitized clause shows it. A source ordered before{" "}
          <code>ApplyPolicy</code> takes it after the caller&apos;s orders, which
          replace that order.
        </li>
        <li>
          It is skipped where the default is: a projection that could hide a field
          the default names, and a projection composed on the handle. A{" "}
          <code>Summary</code> orders groups and never takes it.
        </li>
        <li>
          <code>DwPolicyOptions.DefaultOrderAsTiebreak</code> turns it on for every
          type that declares a default, and a type cannot opt out while it is on; a
          type without a default is unaffected. The option freezes with the posture,
          binds from <code>DefaultOrderAsTiebreak</code>, and a second{" "}
          <code>DwPolicy.Configure</code> asking for a different value is refused.{" "}
          <Link href="/docs/policies/configuration#validate">Startup validation</Link>{" "}
          warns when the attribute is set on a type whose <code>DefaultOrder</code>{" "}
          names no usable field.
        </li>
      </ul>
      <Callout tone="warn" title="Total only with a unique last field">
        The tiebreak makes the order total only when the default ends with a unique
        field, such as the key. Rows tied on every field the default names can still
        change places.
      </Callout>
      <Callout tone="warn" title="A derived type's [DwEntity] replaces its base type's">
        <code>[DwEntity]</code> allows one per type, and .NET attribute inheritance
        hands a derived type its own when it declares one. The base type&apos;s{" "}
        <code>DefaultOrder</code>, <code>DefaultOrderAsTiebreak</code>,{" "}
        <code>RequirePolicy</code>, <code>RefuseSelects</code>,{" "}
        <code>RefuseJoins</code> and <code>RefuseFrom</code> are then gone, not merged: a subclass declaring{" "}
        <code>[DwEntity(DefaultOrder = &quot;Id&quot;)]</code> no longer requires a
        policy, and one declaring <code>[DwEntity(RequirePolicy = true)]</code>{" "}
        takes projections again. Repeat every setting on the derived type.
      </Callout>

      <h2 id="refuse-selects">Refusing a caller&apos;s projection</h2>
      <p>
        New in <strong>3.5.0</strong>. Some row types are meant to be read whole.
        A read-only projection is the usual case: a caller who narrows it gets a
        row that reports a default value for every member they did not name, and
        a default reads as data. <code>RefuseSelects</code> makes the policy
        refuse the narrowing.
      </p>
      <Code lang="csharp">{`[DwEntity(RequirePolicy = true, RefuseSelects = true)]
public class TicketRow
{
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? Title { get; set; }

    [DwNoSelect]
    public string? Secret { get; set; }
}

IQueryable<TicketRow> rows = db.Tickets.Select(t =>
    new TicketRow { Id = t.Id, Code = t.Code, Title = t.Title, Secret = t.Secret });

// Refused in both tiers: PolicyException, SelectsRefused, FieldPath "*", Feature Select.
await rows.ApplyPolicy(caller).ToListAsync(new Filter { Selects = new() { "Code" } });

// Runs: the whole row, less Secret, which the policy withholds itself.
await rows.ApplyPolicy(caller).ToListAsync(new Filter());`}</Code>
      <p>
        A guarded query that sends a non-empty <code>Selects</code> for such a type
        is refused with <code>PolicyException</code>{" "}
        <code>SelectsRefused</code> (23), whose <code>FieldPath</code> is{" "}
        <code>&quot;*&quot;</code>, <code>Feature</code> <code>Select</code> and{" "}
        <code>SourceOrigin</code>{" "}
        <code>&quot;DwEntityAttribute(RefuseSelects = true)&quot;</code>. Both
        tiers refuse: dropping the list would hand back whole rows, an answer to a
        request the caller did not make.
      </p>
      <ul>
        <li>
          <strong>The names are gated first</strong>, exactly as on any other type.
          Under <code>Strict</code> a name the caller may not select, or one that
          matches nothing, is refused as <code>FieldDeniedForSelect</code> —{" "}
          <code>FieldDeniedForSegment</code> inside a segment — and audited under
          its own path. Under <code>Convenience</code> a denied name is dropped and
          a name that matches nothing fails validation, as on any type. Under
          either tier a list whose every name was dropped is{" "}
          <code>AllSelectsDenied</code>. Only a list of names the caller may select
          reaches <code>SelectsRefused</code>, so a denied name and one that
          matches nothing are still refused alike, and the refusal tells a caller
          no more than a type without the flag would by returning the columns
          they named.
        </li>
        <li>
          <strong>Where it applies:</strong> wherever a guarded query takes a
          caller&apos;s projection — <code>ToList</code>, <code>ToListAsync</code>,{" "}
          <code>ToListDynamic</code> and <code>ToListAsyncDynamic</code> with a{" "}
          <code>Filter</code>, <code>ToListAsync</code> with a{" "}
          <code>Segment</code>, the composable <code>Filter</code>,{" "}
          <code>FilterDynamic</code>, <code>Select</code> and{" "}
          <code>SelectDynamic</code> — and{" "}
          <Link href="/docs/policies/admin#simulate">the simulator</Link>.
        </li>
        <li>
          <strong>What it never refuses.</strong> A <code>Selects</code> that is
          null or empty is never refused as <code>SelectsRefused</code>: null
          returns the whole row, and an empty list means what it means on any
          type — the policy synthesizes a projection where a denied member needs
          one, and otherwise the pipeline refuses <code>[]</code> as{" "}
          <code>MustHasFields</code>. The projection the policy
          synthesizes to withhold a denied member is the library&apos;s, not the
          caller&apos;s, so a whole <code>TicketRow</code> still comes back
          without <code>Secret</code>.
        </li>
        <li>
          <strong>Traced, audited and simulated.</strong> The trace records a{" "}
          <code>Denied</code> decision on <code>&quot;*&quot;</code> for{" "}
          <code>Select</code>, with <code>DwEntityAttribute(RefuseSelects = true)</code>{" "}
          as its reason. With{" "}
          <Link href="/docs/policies/configuration#audit-refusals"><code>AuditRefusals</code></Link>{" "}
          on, the refusal is recorded with <code>FieldPath</code>{" "}
          <code>&quot;*&quot;</code> and <code>ErrorCode</code>{" "}
          <code>SelectsRefused</code>. A dry run records the decision and runs the
          projection as written. A host refusing the list in its endpoint, before
          the gate, could do none of this, and a probe for a denied member would
          leave no record there; the gate refuses it, and records it, under the
          member&apos;s own path.
        </li>
        <li>
          <strong>The schema says it once.</strong>{" "}
          <code>PolicySchema.RefusesSelects</code>, <code>refusesSelects</code> in{" "}
          <Link href="/docs/policies/admin#schema"><code>POST /schema</code></Link>,
          is true for such an entity. A field&apos;s <code>CanSelect</code> keeps
          meaning whether its value comes back, which it does, in a row the caller
          cannot narrow, so a front end offers no column picker rather than hiding
          the columns.
        </li>
      </ul>
      <Callout tone="warn" title="Pair it with RequirePolicy">
        An unguarded query never reads the flag, so without{" "}
        <code>RequirePolicy</code> the type can still be queried unguarded, and
        that query honours <code>Selects</code>.{" "}
        <Link href="/docs/policies/configuration#validate">Startup validation</Link>{" "}
        warns when the flag stands alone, declared or inherited.
      </Callout>

      <h2 id="refuse-joins">Refusing joins</h2>
      <p>
        New in <strong>3.6.0</strong>. <code>RefuseJoins</code> is for a type no
        caller may combine with another through{" "}
        <Link href="/docs/classes/join-by">a dynamic join</Link>, whatever its
        fields allow.
      </p>
      <Code lang="csharp">{`[DwEntity(RequirePolicy = true, RefuseJoins = true)]
public class Payslip
{
    public int Id { get; set; }
    public string? Month { get; set; }
}`}</Code>
      <ul>
        <li>
          <strong>On either side.</strong> A guarded query on the type that sends{" "}
          <code>Joins</code> is refused with <code>JoinsRefused</code> (26), once it
          has passed the caps and before any name in a join is read. A guarded query
          on another type that names it as a <code>Target</code> is refused with{" "}
          <code>JoinTargetDenied</code> (25). Both tiers refuse, because dropping a
          join widens the result.
        </li>
        <li>
          <strong><code>Strict</code> hides it.</strong> A closed target is refused
          there exactly as one the host never listed, so a caller does not learn it
          is there. The trace and the audit name it.
        </li>
        <li>
          <strong>The type is still read on its own.</strong> A null or empty{" "}
          <code>Joins</code> is never refused. A dry run records the decision and
          runs the join.
        </li>
        <li>
          <strong>What it does not cover.</strong> The type read is the one a source
          hands back, so a projection into another type is that type&apos;s to
          declare. A navigation to the type is not a join.
        </li>
        <li>
          <strong>It closes the type for everybody.</strong> To close it for some
          callers, or to leave a few keys open,{" "}
          <Link href="/docs/classes/join-by#policy">store a rule</Link> denying{" "}
          <code>Join</code> on <code>&quot;*&quot;</code> instead.
        </li>
        <li>
          <strong>The schema says it.</strong> <code>refusesJoins</code> in{" "}
          <Link href="/docs/policies/admin#schema"><code>POST /schema</code></Link> is
          true, and <code>canJoin</code> is false for every field.
        </li>
      </ul>
      <p>
        An unguarded query never reads the flag, so pair it with{" "}
        <code>RequirePolicy</code>.{" "}
        <Link href="/docs/policies/configuration#validate">Startup validation</Link>{" "}
        warns when it stands alone.
      </p>

      <h2 id="refuse-from">Refusing a type as a root</h2>
      <p>
        New in <strong>3.8.0</strong>. <code>RefuseFrom</code> is for a table a{" "}
        <Link href="/docs/extensions/from">single endpoint</Link> lists so that
        requests can join it, and that no caller may read as the root of a
        request: a lookup table, most often.
      </p>
      <Code lang="csharp">{`[DwEntity(RequirePolicy = true, RefuseFrom = true)]
public class Currency
{
    public int Id { get; set; }
    public string? Code { get; set; }
}`}</Code>
      <ul>
        <li>
          <strong>Both tiers refuse.</strong> A request run through{" "}
          <code>PolicySources</code> that names the type&apos;s source as its{" "}
          <code>From</code> is refused with <code>FromSourceDenied</code> (27).
          Under <code>Convenience</code> the refusal names the source and the
          attribute.
        </li>
        <li>
          <strong><code>Strict</code> hides it.</strong> A closed source is
          refused there exactly as a name the host never listed:{" "}
          <code>FieldPath</code> <code>&quot;*&quot;</code>, no{" "}
          <code>SourceOrigin</code>. The trace and the audit name it. A dry run
          records the decision and runs the query.
        </li>
        <li>
          <strong>It closes the root only, and hides nothing a join reaches.</strong>{" "}
          A request rooted at another source that names this type as a{" "}
          <code>Target</code> reads its rows, and the join answering tells a
          caller the type is there. Set{" "}
          <Link href="/docs/policies/attributes#refuse-joins"><code>RefuseJoins</code></Link>{" "}
          as well to close it to callers altogether.
        </li>
        <li>
          <strong>Server code still queries it.</strong> The flag is read for
          the name a request sent, for <code>DefaultFrom</code> and for{" "}
          <code>PolicySources.From&lt;T&gt;</code>. A typed handle,{" "}
          <code>db.Currencies.ApplyPolicy(caller)</code>, never reads it.
        </li>
        <li>
          <strong>The schema says it.</strong> <code>refusesFrom</code> in{" "}
          <Link href="/docs/policies/admin#schema"><code>POST /schema</code></Link> is
          true, so a front end leaves the type out of the tables to start from.
        </li>
      </ul>
      <p>
        An unguarded dictionary call never reads the flag, so pair it with{" "}
        <code>RequirePolicy</code>.{" "}
        <Link href="/docs/policies/configuration#validate">Startup validation</Link>{" "}
        warns when it stands alone, and reports a <code>DefaultFrom</code> that
        names such a type as an error.
      </p>

      <h2 id="access">Access control</h2>
      <h2 id="access">Access control</h2>
      <table>
        <thead><tr><th>Attribute</th><th>Effect</th></tr></thead>
        <tbody>
          <tr><td><code>[DwDeny(features)]</code></td><td>The composable primitive. Refuse any combination of the seven features (<code>Where</code>, <code>Select</code>, <code>Order</code>, <code>Group</code>, <code>Aggregate</code>, <code>Segment</code>, <code>Join</code>).</td></tr>
          <tr><td><code>[DwDenied]</code></td><td>Refuse all seven.</td></tr>
          <tr><td><code>[DwNoWhere]</code></td><td>Refuse filtering.</td></tr>
          <tr><td><code>[DwNoSelect]</code></td><td>Refuse projection. The field stays filterable and countable.</td></tr>
          <tr><td><code>[DwNoOrder]</code></td><td>Refuse sorting. The fix startup validation names for a masked field.</td></tr>
          <tr><td><code>[DwNoGroup]</code></td><td>Refuse grouping.</td></tr>
          <tr><td><code>[DwNoAggregate]</code></td><td>Refuse aggregation.</td></tr>
          <tr><td><code>[DwNoJoin]</code></td><td>Refuse using the field as a <code>LeftField</code> or <code>RightField</code> join key in <code>JoinBy.On</code> (raises <code>FieldDeniedForJoin</code>, 3.6.0). <code>[DwNoWhere]</code>, <code>[DwNoSelect]</code>, <code>[DwOperators]</code> without <code>Equal</code> and any transform refuse it as a key too — see <Link href="/docs/classes/join-by#policy">Joins under a policy</Link>.</td></tr>
          <tr><td><code>[DwOperators(Allow = ..., Deny = ...)]</code></td><td>Restrict which operators may target the field. Restrictions from several sources intersect.</td></tr>
        </tbody>
      </table>
      <Code lang="csharp">{`// Confirmable, not searchable: a caller can check a code it already knows
// and cannot sweep for one it does not.
[DwOperators(Allow = new[] { Operator.Equal, Operator.In })]
public string EmployeeCode { get; set; }`}</Code>
      <Callout tone="note" title="A denial for Select reaches a request that names nothing">
        A request that sends no <code>Selects</code> would return the whole row.
        So a field denied for <code>Select</code> — at the top of the type, or
        beneath a member where its value can reach the result — makes a guarded
        query project the allowed members instead. See{" "}
        <Link href="/docs/policies/configuration#no-selects">A request that sends no Selects</Link>.
      </Callout>
      <Callout tone="note" title="A class navigation is a separate field; a framework-typed member is not (3.3.0)">
        A denial on a class navigation covers that path alone: <code>Contact</code> is
        denied and <code>Contact.Email</code> is a field of its own, because it
        is declared by an application&apos;s own type and can carry an attribute.
        Decorate it, or deny its path. Nothing can be decorated beneath a member
        whose type the framework declares — <code>Salary.Value</code> and{" "}
        <code>Salary.HasValue</code> on a <code>decimal?</code>,{" "}
        <code>Secret.Length</code>, <code>Born.Year</code>,{" "}
        <code>Bag.Count</code>, <code>Lines.Count</code> on an application&apos;s
        own collection class — so since <strong>3.3.0</strong> such a path takes
        the policy of the member it reads, from whichever provider supplied it:
        the deny effects per feature, the <code>[DwOperators]</code> restriction
        (intersected), the <code>[DwCost]</code> weight and the audited features.
        Not the alias, the required filter, the forced scope or the description,
        which are about the member itself. One feature is one feature:{" "}
        <code>[DwNoWhere] Born</code> refuses <code>WHERE Born.Year</code> and
        still allows <code>GROUP BY Born.Year</code>, and a member nothing denies
        is read beneath as before. A member only a <em>subtype</em> of the
        navigated type declares is not such a path, and is still decided by the
        rules naming it. Until 3.3.0 no fragment named such a path, so it
        resolved as allowed.
      </Callout>
      <Callout tone="note" title="A struct's parts take the struct member's policy (3.4.0)">
        A struct is a value, not a navigation. A path beneath a member whose
        type is an application&apos;s own struct — a value type outside the{" "}
        <code>System</code> namespaces — or a collection of them takes that
        member&apos;s policy beside its own: its deny effects, its{" "}
        <code>[DwOperators]</code> restriction (intersected with the
        path&apos;s own), its <code>[DwCost]</code> weight and its audited
        features, from whichever provider supplied them, and never its alias,
        required filter, forced scope or description. The part&apos;s own
        attributes still apply, and precedence decides as usual: a sealed
        attribute beats every rule, so no rule reopens a part of a sealed{" "}
        <code>[DwDenied]</code> struct, and a rule beats an overridable
        attribute. Every struct on the path decides it, and a struct inside a
        class navigation counts where the class itself does not. A struct
        member that is itself transformed refuses <code>Select</code>,{" "}
        <code>Group</code> and <code>Aggregate</code> on its parts. Until 3.4.0
        a <code>[DwDenied]</code> struct&apos;s parts were filtered on, sorted
        by, grouped by and handed back by a dynamic projection.
      </Callout>
      <Code lang="csharp">{`public readonly record struct LocalizedText(string Ar, string En);
public readonly record struct Iban(string Country, string Number);

public class TenantRow
{
    // Name.Ar and Name.En: refused as filters and sorts, still selectable.
    [DwNoWhere, DwNoOrder]
    public LocalizedText Name { get; set; }

    // Iban.Number: refused in every clause, as Iban is.
    [DwDenied]
    public Iban Iban { get; set; }
}`}</Code>
      <Callout tone="note" title="A nullable struct member is covered too (3.4.0)">
        A query names a part of an <code>Iban?</code> through the nullable,{" "}
        <code>Iban.Value.Number</code>, where the attribute walk names it{" "}
        <code>Iban.Number</code>, so the policy reads such a path as the walk
        names it: the <code>Value</code> is dropped, and the nullable&apos;s own{" "}
        <code>Iban.HasValue</code> is read as the member <code>Iban</code>.
        With <code>[DwDenied]</code> on an <code>Iban?</code>, both are
        refused as <code>Iban</code> is, a <code>[DwDenied]</code> member inside
        a nullable struct is refused, and a mask on one is applied where a
        selection names it through <code>Value</code>. A framework nullable,{" "}
        <code>Salary.Value</code>, is unchanged. Until 3.4.0 such a path matched
        no rule and was allowed, in every clause and both terminals.
      </Callout>
      <Callout tone="note" title="A denial on an override or an implementation (3.2.0)">
        An access-control attribute on another declaration of a member applies
        to its path too: on the interface member a class or its subtype
        implements with it, on an override of either accessor a subtype
        declares, on a public member a subtype hides with <code>new</code>, and
        on the implementation a type gives an interface member, explicit,
        inherited or declared by an open generic class, through a variant
        instantiation too. A row read through the base type or
        the interface is still that subtype, so the denial holds for the path on
        every row, in every clause. Until 3.2.0 only the declaration walked, and
        the attributes above it, were read. The other attributes are still read
        from the declaration walked only.
      </Callout>

      <h2 id="injection">Injection</h2>
      <table>
        <thead><tr><th>Attribute</th><th>Effect</th></tr></thead>
        <tbody>
          <tr><td><code>[DwAlias("name")]</code></td><td>A public name, accepted anywhere a field path is. Renamed back on the way out, after materialization.</td></tr>
          <tr><td><code>[DwForceWhere(op, Value =, ContextValue =, AllowNull =)]</code></td><td>A predicate ANDed into every guarded query, whether the caller asked or not. With <code>AllowNull = true</code> a row whose member is null passes as well — see <Link href="/docs/policies/attributes#allow-null">below</Link>.</td></tr>
          <tr><td><code>[DwRequireWhere(Operators =)]</code></td><td>The caller must filter on this field. Throws in both tiers.</td></tr>
        </tbody>
      </table>
      <Code lang="csharp">{`// The row-level boundary. ContextValue reads from DwPolicyContext.Values,
// so the tenant comes from the request rather than from the source.
[DwForceWhere(Operator.Equal, ContextValue = "TenantId")]
public int TenantId { get; set; }

// Not a denial: an unscoped read of every department is the query worth
// refusing, and a requirement refuses it without blocking the scoped one.
[DwRequireWhere]
public string Department { get; set; }`}</Code>
      <Callout tone="note" title="Forced predicates are ANDed, never elected">
        Several sources can each force a predicate on the same field, and all of
        them apply. A conjunction can only narrow, so a low-authority rule can
        tighten a tenant scope and can never discard one.
      </Callout>
      <Callout tone="danger" title="Fixed (security) in 3.3.0: a type first met at the depth limit read as a cycle">
        All three are left out around a cycle, where they are meaningless on a
        type reached from itself, and they follow navigations up to four
        segments otherwise. The attribute walk returned at its depth limit with
        the type still marked as being inside it, so a type <em>first</em> met at
        the fourth segment read as a cycle wherever it was met again in the same
        walk: a forced scope, a required filter and an alias were then dropped
        from a shorter path reaching that type directly, and which of two members
        was declared first decided whether a tenant scope applied. All three now
        apply on every path within four segments that is not around a cycle. A
        query that ran unscoped is scoped, and a required filter may now be
        demanded. A path beneath a member whose type the framework declares
        takes none of the three: a filter on <code>TenantId.Value</code> does not
        satisfy a <code>[DwRequireWhere]</code> on <code>TenantId</code>. Nor does
        a part of an application&apos;s struct take any of them from its struct
        member (3.4.0).
      </Callout>

      <h2 id="allow-null">A forced predicate that lets null through</h2>
      <p>
        A record can belong to one tenant or to none — a system role no
        institution owns. An equality scope never matches the row whose column is
        null, and several forced predicates on one member are joined by{" "}
        <code>And</code>, so no combination of them can say &quot;or null&quot;.{" "}
        <code>AllowNull = true</code> widens one predicate to{" "}
        <code>(field op value OR field IS NULL)</code>.
      </p>
      <Code lang="csharp">{`// Tenant 5 sees its own roles, and the roles no institution owns.
[DwForceWhere(Operator.Equal, ContextValue = "TenantId", AllowNull = true)]
public int? InstitutionId { get; set; }`}</Code>
      <ul>
        <li>
          The widened term is placed in a group of its own and joined by{" "}
          <code>And</code> to the caller&apos;s group and to every other forced
          predicate, so a caller&apos;s <code>Or</code> cannot merge with it:{" "}
          <code>(Name = A OR Name = B) AND (InstitutionId = 5 OR InstitutionId IS NULL)</code>.
        </li>
        <li>
          It works with every operator that takes a value. It is refused with{" "}
          <code>ArgumentException</code> at resolution, and reported by{" "}
          <Link href="/docs/policies/configuration#validate">startup validation</Link>,
          on <code>Operator.IsNull</code> or <code>Operator.IsNotNull</code>, which
          already decide about null, and on a member that can never be null, such
          as an <code>int</code>.
        </li>
        <li>
          The context value is still required. A context that does not supply{" "}
          <code>TenantId</code> is refused with <code>MissingContextValue</code>:
          the flag widens which rows pass, not which callers are scoped.
        </li>
        <li>
          The widened term is a disjunction, so it does not satisfy a{" "}
          <code>[DwRequireWhere]</code> on the same member. The caller still has to
          filter on it.
        </li>
        <li>
          The trace records the injection as{" "}
          <code>forced predicate (Equal, or null)</code>, with the operator&apos;s
          name. A dry run injects nothing, as for every forced predicate.
        </li>
      </ul>
      <p>
        A runtime rule sets the same flag on its <code>ForcedPredicate</code> — see{" "}
        <Link href="/docs/policies/store#forced">Dynamic store</Link>.
      </p>

      <h2 id="transforms">Transformation</h2>
      <p>
        Covered in full on <Link href="/docs/policies/transforms">Transforms &amp; masking</Link>.
      </p>
      <table>
        <thead><tr><th>Attribute</th><th>Effect</th></tr></thead>
        <tbody>
          <tr><td><code>[DwMask(strategy)]</code></td><td>Obscure the value. Nine strategies.</td></tr>
          <tr><td><code>[DwMutate(typeof(T))]</code></td><td>Hand the value to your own <code>IValueTransformer</code>.</td></tr>
          <tr><td><code>[DwDefault]</code> / <code>[DwDefault("v")]</code></td><td>Replace with the type default or a constant.</td></tr>
          <tr><td><code>[DwGeneralize(mode)]</code></td><td>Reduce precision, keeping the type.</td></tr>
          <tr><td><code>[DwTruncate(n)]</code></td><td>Shorten text.</td></tr>
          <tr><td><code>[DwFormat("fmt")]</code></td><td>Render through a .NET format string.</td></tr>
        </tbody>
      </table>
      <p>
        All six also carry <code>AllowAggregate</code> and{" "}
        <code>MinGroupSize</code> — see{" "}
        <Link href="/docs/policies/security">Security</Link>, because those two
        are the k-anonymity control and are easy to miss.
      </p>

      <h2 id="metadata">Discovery, cost and audit</h2>
      <table>
        <thead><tr><th>Attribute</th><th>Effect</th></tr></thead>
        <tbody>
          <tr><td><code>[DwDescribe(Label =, Description =, Group =, Order =)]</code></td><td>Describes the field for the schema endpoint, so a front end builds its filter UI from the entity rather than a hand-maintained copy.</td></tr>
          <tr><td><code>[DwAllowedValues(...)]</code></td><td>Offer a list rather than a free-text box.</td></tr>
          <tr><td><code>[DwCost(weight)]</code></td><td>Charge the field against the query budget, so an expensive field costs more of a caller allowance.</td></tr>
          <tr><td><code>[DwAudit(features)]</code></td><td>Record every use to <code>IDwAuditSink</code>. Refused queries are recorded separately, whether or not a field carries this attribute, by <Link href="/docs/policies/configuration#audit-refusals"><code>DwPolicyOptions.AuditRefusals</code></Link>.</td></tr>
        </tbody>
      </table>

      <h2 id="overridable">Overridable</h2>
      <p>
        Every field-level policy attribute carries <code>Overridable</code>, which
        defaults to <strong>false</strong>. One attribute can be sealed while
        another on the same member is replaceable.
      </p>
      <p>
        Two exceptions. The type-level <code>[DwEntity]</code> derives from{" "}
        <code>Attribute</code> rather than the policy base and has no{" "}
        <code>Overridable</code> at all. And the flag decides nothing on{" "}
        <code>[DwOperators]</code> or <code>[DwForceWhere]</code>, because those
        two are intersected and collected rather than elected — see{" "}
        <Link href="/docs/policies/precedence">Precedence</Link>.
      </p>
      <Code lang="csharp">{`// The mask is absolute; the description is a suggestion an operator may change.
[DwMask(MaskStrategy.Full)]
[DwDescribe(Label = "National ID", Overridable = true)]
public string NationalId { get; set; }`}</Code>

      <Callout tone="warn" title="A carrier on a self-referencing type">
        <code>[DwAlias]</code>, <code>[DwRequireWhere]</code> and{" "}
        <code>[DwForceWhere]</code> describe the entity being queried, so they
        are not replicated onto reflections of a type reached from itself —{" "}
        <code>Employee.Manager</code>, <code>Category.Parent</code>. A scope
        declared one navigation away on a <em>different</em> type, such as{" "}
        <code>Order.Buyer.TenantId</code>, still applies.
      </Callout>
    </DocPage>
  );
}
