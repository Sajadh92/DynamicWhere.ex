import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Breaking Changes & Known Limitations",
  description:
    "Behaviour, constraints, and edge cases in DynamicWhere.ex that you should know about before shipping to production.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/breaking-changes/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/breaking-changes">
      <h1>Breaking Changes & Known Limitations</h1>
      <p>
        DynamicWhere.ex is intentionally opinionated about how queries are shaped.
        The sixty-three points below cover constraints, surprises, and corner cases —
        read them before designing an API around the library so you can pick the
        right entry points and avoid runtime exceptions in production.
      </p>
      <Callout tone="danger" title="Visible changes in 3.9.0">
        Point&nbsp;63 is new in <strong>3.9.0</strong>. A deployment can
        declare that its <code>DateTime</code> members hold UTC instants, which
        Npgsql&apos;s default <code>timestamp with time zone</code> mapping
        needs before a date condition on such a member runs at all. It is off
        unless declared, and nothing changes for a deployment that leaves it
        off. No signature changes. Four error texts that carry a name the
        caller wrote now cut it to 256 characters and escape what would break
        a log line, and the strict tier answers one more unusable join target
        as a target that does not exist.
      </Callout>
      <Callout tone="danger" title="Visible changes in 3.8.0">
        Point&nbsp;62 is new in <strong>3.8.0</strong>. A request can name its
        root source with <code>From</code>, so one endpoint serves several
        tables. No signature changes, and two things are visible to code
        written for 3.7.0: a <code>Filter</code>,{" "}
        <code>Summary</code> or <code>Segment</code> written as JSON carries a{" "}
        <code>from</code> member, and a class deriving from one of them that
        declares a <code>From</code> of its own now hides the inherited member.
        Three answers about a join target change with it: what{" "}
        <code>PolicyRequired</code> names, and under a policy what a target
        that is no typed query, or a name longer than 256 characters, is
        answered with.
      </Callout>
      <Callout tone="danger" title="Behaviour changes in 3.6.0">
        Points&nbsp;58 to 61 changed in <strong>3.6.0</strong>. A{" "}
        <code>Filter</code> or a <code>Summary</code> can carry joins, and the
        policy layer has a seventh feature, <code>Join</code>, so{" "}
        <code>PolicyFeature.All</code> is a new number (point&nbsp;58). A name the
        expression parser reads as an operator is refused by name, where it failed
        as a server error, and a column can be called <code>Item</code>{" "}
        (point&nbsp;59). Aliases a caller makes up no longer take memory for good
        (point&nbsp;60). And what is beneath an absent navigation is null in every
        clause, where a summary failed for one row without it (point&nbsp;61).
      </Callout>
      <Callout tone="danger" title="Behaviour changes in 3.5.0">
        Points&nbsp;55 to 57 changed in <strong>3.5.0</strong>. A summary with no{" "}
        <code>groupBy</code> is refused as a malformed request, with{" "}
        <code>GroupByMustHasAtLeastOneField</code>, where it failed as a server
        error (point&nbsp;55). Two new features change nothing until a deployment
        uses them: a row type can refuse a caller&apos;s <code>Selects</code>{" "}
        inside the policy gate with <code>[DwEntity(RefuseSelects = true)]</code>,
        where the refusal is traced, audited and simulated (point&nbsp;56), and on
        PostgreSQL the case-insensitive pattern operators can match with{" "}
        <code>ILIKE</code>, so a trigram index serves them (point&nbsp;57).
      </Callout>
      <Callout tone="danger" title="Behaviour changes in 3.4.0">
        Points&nbsp;46 to 54 changed in <strong>3.4.0</strong>. A declared purpose
        can carry page caps of its own, so an export reads every match in one
        statement while a screen keeps its page (point&nbsp;46), and a context
        stores its purpose trimmed (point&nbsp;47). Four security fixes: the
        parts of a struct take the struct member&apos;s policy, where a denied
        struct&apos;s parts were filtered on and returned (point&nbsp;48); a typed
        selection beneath a collection of structs carries only what it names,
        where each element came back whole (point&nbsp;51); a transform on a
        struct&apos;s member is applied, where every one was skipped, with a
        struct that cannot be written back now failing the query
        (point&nbsp;52); and a member of a nullable struct is policed as the
        policy names it, where a path through <code>Value</code> matched
        nothing (point&nbsp;53). Under <code>Strict</code>, a path through a
        member a constructor builds is refused rather than failing in the
        provider (point&nbsp;49), and a typed selection through a struct returns
        its values rather than its default (point&nbsp;50). And{" "}
        <code>Bind</code> reports a value a property refuses as the{" "}
        <code>InvalidOperationException</code> it documents (point&nbsp;54).
      </Callout>
      <Callout tone="danger" title="Behaviour changes in 3.3.0">
        Points&nbsp;30 to 45 changed in <strong>3.3.0</strong>. Under{" "}
        <code>Strict</code>, a path that exists on the type and names no value
        the query can compute is refused rather than run, where the provider
        used to throw and the caller saw a five-hundred (point&nbsp;30).{" "}
        <code>LastTrace</code> is assigned before a request is sanitized, so a
        refused request leaves its own trace readable (point&nbsp;31). And{" "}
        <code>DwPolicy.Configure</code> takes a second call asking for the
        posture already in force, which is what lets an integration suite start
        several hosts over one composition root (point&nbsp;32). A query that
        exhausts the audit buffer under <code>Strict</code> is now refused with
        the clause&apos;s own field refusal rather than with{" "}
        <code>CapExceeded</code> (point&nbsp;33). Four more refusals that named
        a field under <code>Strict</code> name the clause instead
        (point&nbsp;34). And <code>[DwAudit]</code> records the audited members
        a projection the caller never named hands back, which an empty{" "}
        <code>Selects</code> used to return unrecorded (point&nbsp;36), and{" "}
        <code>MaxNavigationDepth</code> answers an alias the way it answers a
        name that matches nothing (point&nbsp;35). A path the attribute walk
        cannot name is policed rather than allowed: one beneath a member whose
        type the framework declares (point&nbsp;37), a transform the walk
        reached no path to (point&nbsp;38), a type first met at the walk&apos;s
        depth limit (point&nbsp;39), and a path past four segments where a host
        raised <code>MaxNavigationDepth</code> (point&nbsp;40). A page
        number whose offset passes <code>Int32</code> is an empty page
        (point&nbsp;41). And the four methods that hand back a query for the
        caller to run are refused on a type whose only transformed member sits
        where the policy names no path (point&nbsp;42), and{" "}
        <code>[DwAudit]</code> records a member no path names once the rows show
        it (point&nbsp;43). Two shapes of malformed request that used to reach
        the caller as a five-hundred are refused as requests now: a{" "}
        <code>Number</code> value the expression parser cannot read, or cannot
        compare with the member the condition names (point&nbsp;44), and a{" "}
        <code>null</code> entry inside one of the request&apos;s lists
        (point&nbsp;45).
      </Callout>
      <Callout tone="danger" title="Behaviour changes in 3.2.0">
        Points&nbsp;25 to 29 changed in <strong>3.2.0</strong>, and each is
        visible to code written for 3.1.0. A guarded query that sends no{" "}
        <code>Selects</code> synthesizes its projection whenever a denied value
        can reach the result, and the projection keeps what the source carries:
        the assigned members of a projected row, and an entity&apos;s columns,
        owned and complex members, while an entity&apos;s navigations and the
        objects of a row in memory are left out (point&nbsp;25).{" "}
        <code>Selects</code> naming a member is gated against every denial
        beneath it, and a narrowing that cannot be built is refused
        (point&nbsp;26). A declared default order reaches a projection that
        builds <code>T</code> and assigns every field the default names
        (point&nbsp;27). Every async terminal gains overloads that take a{" "}
        <code>CancellationToken</code>, so <code>ToListAsync(filter, default)</code>{" "}
        no longer compiles, and the async dynamic <code>Filter</code> and the
        async <code>Summary</code> read through EF Core&apos;s asynchronous
        operators (point&nbsp;28). And a type in an application namespace that
        starts with <code>System</code> is policed (point&nbsp;29).
      </Callout>
      <Callout tone="danger" title="Behaviour changes in 3.1.0">
        Eleven behaviours changed in <strong>3.1.0</strong>. Each one fixes a defect,
        and each one is visible to a caller that depended on the old shape. Date
        comparisons now read the member&apos;s type before building
        the predicate (point&nbsp;14) and accept a value only in ISO&nbsp;8601, a
        year-first form, or a format the deployment declares (point&nbsp;15); an
        unpaged <code>PageCount</code> is now <code>1</code>{" "}
        rather than <code>TotalCount</code> (point&nbsp;16); the{" "}
        <code>Select</code> constructor refusal carries a stable code instead of an
        English sentence (point&nbsp;17); a guarded query is refused unless its
        context was prepared (point&nbsp;18); a segment&apos;s condition sets
        are combined, ordered and paged in the database (point&nbsp;19); a member
        named <code>Root</code>, <code>It</code> or <code>Parent</code> is read as
        that member rather than as the row, and{" "}
        <code>ParsingConfig.Default</code> is no longer read (point&nbsp;20); a
        guarded request whose condition groups nest deeper than{" "}
        <code>MaxConditionDepth</code>, or a guarded segment with more sets than{" "}
        <code>MaxConditionSets</code>, is refused (point&nbsp;21); under the
        strict tier a result no longer carries the policy trace (point&nbsp;22),
        and a field that does not exist is refused exactly as a denied one is, with
        no field named (point&nbsp;23); and a guarded condition carrying more
        values than <code>MaxConditionValues</code>, or a guarded summary computing
        more aggregates than <code>MaxAggregates</code>, is refused, while a{" "}
        <code>Count</code> is now charged to the query budget (point&nbsp;24).
      </Callout>
      <Callout tone="danger" title="Upgrade to 2.1.4">
        Releases before <strong>2.1.4</strong> did not escape condition values before
        embedding them in the generated expression. A value carrying a{" "}
        <code>\</code> or a <code>&quot;</code> ended its string literal early — a search
        term ending in <code>\</code> threw{" "}
        <code>ParseException: &apos;)&apos; or &apos;,&apos; expected</code>, and a crafted value
        could close the literal and append predicate logic of its own, returning rows
        the filter should never have matched. See point&nbsp;12.
      </Callout>

      <h2 id="parameterless-constructor">1. Parameterless Constructor Required for Select Projection</h2>
      <p>
        <code>Select&lt;T&gt;(fields)</code> requires <code>T</code> to have a
        parameterless (default) constructor. If <code>T</code> does not have one, a{" "}
        <code>LogicException</code> is thrown, with{" "}
        <code>SelectTypeMustHaveParameterlessConstructor</code> as its{" "}
        <code>Message</code> and the type&apos;s name on{" "}
        <code>Subject</code> — see point&nbsp;17 for what that message used to be.
        Most EF Core entity classes have parameterless constructors by default.
      </p>
      <Callout tone="danger" title="Hard requirement">
        Records with positional parameters and classes whose only constructor takes
        required arguments are <strong>not</strong> usable as the target type for{" "}
        <Link href="/docs/extensions/select"><code>Select&lt;T&gt;</code></Link> or
        for the typed <Link href="/docs/classes/filter"><code>Filter</code></Link>{" "}
        projection. Use <Link href="/docs/extensions/select-dynamic"><code>SelectDynamic</code></Link>{" "}
        instead, or add an explicit parameterless constructor to your DTO.
      </Callout>

      <h2 id="async-only-segment">2. Segment Operations are Async-Only</h2>
      <p>
        <code>ToListAsync&lt;T&gt;(Segment)</code> is the only entry point for
        segment queries. There is no synchronous <code>ToList&lt;T&gt;(Segment)</code>{" "}
        variant. The condition sets are combined into one query that the database
        orders and pages (point&nbsp;19). Under <code>ApplyPolicy</code>,{" "}
        <Link href="/docs/policies/configuration#caps"><code>DwCaps.MaxConditionSets</code></Link>{" "}
        (default 10) bounds how many sets one request may carry.
      </p>
      <Callout tone="danger" title="No synchronous overload">
        If you need to compose UNION / INTERSECT / EXCEPT across multiple condition
        sets you <em>must</em> use the async pipeline. See{" "}
        <Link href="/docs/classes/segment"><code>Segment</code></Link> and{" "}
        <Link href="/docs/extensions/to-list-async-segment"><code>ToListAsync&lt;T&gt;(Segment)</code></Link>.
      </Callout>

      <h2 id="case-insensitive-tolower">3. Case-Insensitive Operators use <code>.ToLower()</code></h2>
      <p>
        All <code>I*</code> operators (e.g., <code>IContains</code>,{" "}
        <code>IEqual</code>) normalize both sides via <code>.ToLower()</code>. This
        works correctly with SQL Server (<code>COLLATE</code> is typically
        case‑insensitive), but be aware of potential performance or behavior
        differences on case‑sensitive database collations (e.g., PostgreSQL with{" "}
        <code>C</code> locale).
      </p>
      <Callout tone="warn" title="Mind your collation">
        On case‑sensitive collations the provider may not be able to use an index
        for a <code>LOWER(column)</code> predicate, which can turn a fast seek into
        a table scan. If you target PostgreSQL with <code>C</code> locale, consider
        a functional index on <code>LOWER(column)</code> or use the case‑sensitive
        operator variants.
      </Callout>
      <p>
        Since <strong>3.5.0</strong> a deployment on PostgreSQL can opt in to{" "}
        <code>ILIKE</code> for the six pattern operators — <code>IContains</code>,{" "}
        <code>IStartsWith</code>, <code>IEndsWith</code> and their negations — with{" "}
        <code>{`DwText.Configure(o => o.CaseInsensitive = TextMatching.ILike)`}</code>,
        so that a <code>pg_trgm</code> index on the column can serve them, where
        it cannot serve <code>lower(column) LIKE</code>. <code>IEqual</code>,{" "}
        <code>INotEqual</code>, <code>IIn</code>, <code>INotIn</code> and{" "}
        <code>Having</code> stay lowered, nothing changes without the opt-in, and
        the choice is the whole process&apos;s. See point&nbsp;57 and{" "}
        <Link href="/docs/enums/operator#text-matching">case-insensitive matching</Link>.
      </p>

      <h2 id="enum-string-storage">4. Enum Filtering Matches the Member Name, Whatever the Column Stores</h2>
      <p>
        <Link href="/docs/enums/data-type"><code>DataType.Enum</code></Link>{" "}
        compares the member <em>name</em> you send (<code>&quot;Pending&quot;</code>),
        and it works whether the column stores names or integers: the dynamic LINQ
        parser converts the name to the enum value before EF Core translates the
        comparison. <code>DataType.Enum</code> has no value-format check at all, so
        nothing is rejected at validation time.
      </p>
      <Callout tone="danger" title="Substring operators need a string member">
        <code>Contains</code>, <code>StartsWith</code> and <code>EndsWith</code>{" "}
        (and their <code>Not</code> forms) only bind on a member that really is a{" "}
        <code>string</code>. On an enum-typed member the parser has no such method
        to bind and throws <code>ParseException</code> from{" "}
        <code>System.Linq.Dynamic.Core</code> — as does a name that is not a member
        of the enum. For enums use <code>Equal</code>, <code>NotEqual</code>,{" "}
        <code>In</code>, <code>NotIn</code>, <code>IsNull</code> or{" "}
        <code>IsNotNull</code>.
      </Callout>

      <h2 id="having-aliases">5. Having Clause Fields Reference Aliases, Not Entity Properties</h2>
      <p>
        In a <Link href="/docs/classes/summary"><code>Summary</code></Link>,{" "}
        <code>Having</code> is itself a{" "}
        <Link href="/docs/classes/condition-group"><code>ConditionGroup</code></Link>,
        so the path is <code>Having.Conditions[].Field</code> — and each field in
        its nested <code>SubConditionGroups</code> as well. Every one of them must
        match an <code>AggregateBy.Alias</code>, not an entity property path.
      </p>
      <Callout tone="warn" title="Aliases only">
        A <code>Having</code> condition that references an entity property directly
        (e.g., <code>"UnitPrice"</code> instead of the alias{" "}
        <code>"AvgPrice"</code>) throws{" "}
        <code>HavingFieldMustExistInAggregateByAlias</code>. See{" "}
        <Link href="/docs/errors">the error code reference</Link>.
      </Callout>

      <h2 id="groupby-flattens-dotted">6. GroupBy Flattens Dotted Field Names in Results</h2>
      <p>
        Dotted <code>GroupBy</code> fields (e.g., <code>Category.Name</code>)
        produce flattened alias keys in the dynamic result objects (e.g.,{" "}
        <code>CategoryName</code>). Order fields in <code>Summary.Orders</code>{" "}
        should use the dotted form; the library handles alias mapping internally.
      </p>
      <Callout tone="warn" title="Dotted in → flattened out">
        Inside the result, access the grouped column as{" "}
        <code>row.CategoryName</code> — not <code>row.Category.Name</code>. When
        writing <code>Summary.Orders</code> entries, keep the dotted form (
        <code>"Category.Name"</code>) and the library will map it to the flattened
        alias for you.
      </Callout>

      <h2 id="collection-any">7. Collection Navigation Auto-Wraps with <code>.Any()</code></h2>
      <p>
        When a condition's <code>Field</code> path traverses a collection property,
        the library automatically inserts <code>.Any()</code> lambdas. This means
        the filter checks if <strong>any</strong> item in the collection matches —
        there is no built‑in <code>.All()</code> support.
      </p>
      <Callout tone="warn" title="No .All() support">
        There is no negated <code>.Any()</code> either. The <code>Not</code>{" "}
        operators are emitted <em>inside</em> the <code>Any</code> lambda, so{" "}
        <code>NotEqual</code> on a path through a collection means &quot;some
        element does not match&quot;, not &quot;no element matches&quot;.
        Universal quantification has to be expressed outside the library — split
        it into two queries, or apply it in memory on the materialized result. See{" "}
        <Link href="/docs/examples/nested-collection">the nested‑collection
        example</Link>.
      </Callout>

      <h2 id="cache-eventually-consistent">8. Thread-Safe Cache, But Configuration Changes are Eventually Consistent</h2>
      <p>
        <code>CacheExpose.Configure()</code> is thread‑safe, but already‑in‑progress
        operations may use the previous configuration until they complete.
      </p>
      <Callout tone="warn" title="In-flight calls keep the old config">
        Treat configuration as a startup concern when possible. Hot‑swapping the
        cache strategy at peak traffic is safe but won't retroactively re‑classify
        ongoing operations. See{" "}
        <Link href="/docs/cache/configuration">cache configuration</Link>.
      </Callout>
      <Callout tone="warn" title="Fixed in 3.1.0: an invented field name stayed in memory">
        Validating a field path recorded an access for eviction before the path
        was validated. A path that fails adds no cache entry for eviction to
        remove, so under <code>LRU</code> — the default — or <code>LFU</code>{" "}
        every distinct invalid name a caller sent kept its record for the life of
        the process, and a caller sending unique invented names grew the process
        without limit, fastest under a strict policy, which resolves every unknown
        name in a request. A path is now tracked only once it has validated.
      </Callout>

      <h2 id="get-query-string-ef-core">9. <code>getQueryString</code> Parameter Requires EF Core Provider</h2>
      <p>
        Passing <code>getQueryString: true</code> to <code>ToList</code> /{" "}
        <code>ToListAsync</code> calls <code>.ToQueryString()</code>, which needs
        an active EF Core database provider to produce SQL. On an in‑memory{" "}
        <code>IEnumerable&lt;T&gt;</code> it does not fail:{" "}
        <code>QueryString</code> holds a placeholder sentence where the SQL would
        be.
      </p>
      <Callout tone="warn" title="EF Core only">
        Only enable <code>getQueryString</code> when the source is a real{" "}
        <code>DbSet&lt;T&gt;</code> or an EF Core‑backed{" "}
        <code>IQueryable&lt;T&gt;</code>. On an in‑memory collection you get the
        placeholder sentence rather than SQL. Use it as a development aid, not as
        a production feature.
      </Callout>

      <h2 id="dynamic-return-types">10. <code>SelectDynamic</code> / <code>FilterDynamic</code> / <code>ToListDynamic</code> / <code>ToListAsyncDynamic</code> Return Non-Generic Types</h2>
      <p>
        These methods return <code>IQueryable</code> or{" "}
        <code>FilterResult&lt;dynamic&gt;</code> instead of the strongly‑typed
        equivalents. Downstream code must work with <code>dynamic</code> objects.
        Property names in the dynamic result follow these rules:
      </p>
      <ul>
        <li>
          <strong>Non‑dotted paths</strong> (<code>Name</code>,{" "}
          <code>Category</code>, <code>OrderItems</code>, …) are projected as‑is —
          access them by their exact field name at runtime.
        </li>
        <li>
          <strong>Dotted paths through reference navigations</strong> (e.g.,{" "}
          <code>Category.Name</code>) produce <strong>nested dynamic objects</strong>{" "}
          reflecting the navigation hierarchy — access them as{" "}
          <code>result.Category.Name</code>, not as a flat{" "}
          <code>CategoryName</code>.
        </li>
        <li>
          <strong>Dotted paths through collection navigations</strong> (e.g.,{" "}
          <code>Category.Vendors.Id</code>) generate a <code>Select</code> lambda
          per collection segment — the result is a nested collection of dynamic
          objects accessible as <code>result.Category.Vendors[0].Id</code>.
        </li>
        <li>
          <strong>Multiple dotted fields</strong> sharing the same root segment
          (e.g., <code>Category.Name</code> + <code>Category.Id</code>) are merged
          into a single nested object: <code>result.Category.Name</code> and{" "}
          <code>result.Category.Id</code>.
        </li>
        <li>
          <strong>Mixed whole‑navigation + sub‑field paths</strong>: when both{" "}
          <code>"Category"</code> and <code>"Category.Name"</code> are requested,
          the sub‑field projection takes precedence and <code>"Category"</code> is
          silently dropped.
        </li>
      </ul>
      <Callout tone="warn" title="Two different shapes — typed vs. dynamic">
        Note that <Link href="/docs/extensions/select-dynamic"><code>SelectDynamic</code></Link>{" "}
        preserves the navigation hierarchy (nested), whereas the typed{" "}
        <code>GroupBy</code> result flattens dotted names (point&nbsp;6). They are
        different on purpose — pick the extension method that matches the shape
        your client expects.
      </Callout>

      <h2 id="order-page-before-projection">11. All Filter Extensions Apply Order and Page Before the Select Projection</h2>
      <p>
        All Filter extensions — both typed (<code>Filter&lt;T&gt;</code>,{" "}
        <code>ToList&lt;T&gt;(Filter)</code>,{" "}
        <code>ToListAsync&lt;T&gt;(Filter)</code>, and{" "}
        <code>ToListAsync&lt;T&gt;(Segment)</code> since 3.1.0) and dynamic (
        <code>FilterDynamic&lt;T&gt;</code>, <code>ToListDynamic&lt;T&gt;</code>,{" "}
        <code>ToListAsyncDynamic&lt;T&gt;</code>) — apply ordering and pagination
        on the typed <code>IQueryable&lt;T&gt;</code> <strong>before</strong> the
        select projection. This ensures that field names referenced in{" "}
        <code>orders</code> always resolve against the original entity type{" "}
        <code>T</code>, regardless of which fields are projected.
      </p>
      <Callout tone="warn" title="Order on the entity, project after">
        You can sort by a column that is not in your <code>Select.Fields</code>{" "}
        list. The library resolves <code>orders[].field</code> against{" "}
        <code>T</code>'s original property graph, then projects to the requested
        subset. This is the right behaviour for almost every list endpoint — it
        just surprises people who expected the order field to also need to be in
        the projection.
      </Callout>

      <h2 id="values-are-literals">12. Condition Values Become Escaped Literals, Not Query Parameters</h2>
      <p>
        A condition&apos;s <code>Values</code> are written into the generated dynamic
        LINQ expression as string literals. Since <strong>2.1.4</strong> they are
        escaped first — a backslash is doubled and a double quote is backslash‑escaped
        — so any value matches literally, <code>\</code> and <code>&quot;</code>{" "}
        included, and a value can no longer break out of its literal to alter the
        predicate.
      </p>
      <p>
        The literal then reaches the provider as a constant, so EF Core inlines it
        into the SQL rather than binding a parameter — a{" "}
        <code>Contains</code> on <code>{`"الثانية\\"`}</code> renders as{" "}
        <code>{`instr(lower("p"."Name"), 'الثانية\\') > 0`}</code>. EF Core escapes
        that literal for SQL itself, so this is not a SQL injection path.
      </p>
      <Callout tone="warn" title="No plan-cache reuse across distinct values">
        Because values are inlined rather than parameterized, each distinct search
        term produces a distinct SQL statement. On SQL Server that means a separate
        plan‑cache entry per term. If a high‑cardinality free‑text filter is on a hot
        path, consider enabling forced parameterization at the database level.
      </Callout>
      <Callout tone="danger" title="Fixed in 3.1.0: a long In list ended the process">
        <code>In</code>, <code>NotIn</code>, <code>IIn</code> and{" "}
        <code>INotIn</code> on <code>Text</code>, and <code>In</code> and{" "}
        <code>NotIn</code> on <code>Guid</code>, <code>Number</code> and{" "}
        <code>Enum</code>, joined their values into one flat chain —{" "}
        <code>{`f == "a" || f == "b" || …`}</code> — which the expression parser
        reads as one level of nesting per value. EF Core and the expression
        compiler walk that tree recursively, so a single condition carrying about
        seven hundred values overflowed the request thread&apos;s stack, guarded or
        not, and a stack overflow ends the process: no <code>catch</code> can stop
        it. A list longer than 32 values is now nested as a balanced tree of flat
        chains of at most 32 terms, all joined by the same operator. A list of 32
        or fewer is written exactly as before, so its predicate and its SQL do not
        change, and a longer list returns the same rows. Under{" "}
        <code>ApplyPolicy</code>, <code>MaxConditionValues</code> also bounds the
        values of one condition (point&nbsp;24).
      </Callout>

      <h2 id="alias-identifier">13. <code>AggregateBy.Alias</code> Must Be a Plain Identifier</h2>
      <p>
        The alias is emitted verbatim into the generated <code>Select</code>{" "}
        projection, so since <strong>2.1.4</strong> it must be a leading letter or
        underscore followed by letters, digits, or underscores. Letters are matched by
        Unicode category, so a non‑Latin alias such as <code>&quot;المجموع&quot;</code>{" "}
        stays valid.
      </p>
      <Callout tone="warn" title="Tightened in 2.1.4">
        Earlier releases only rejected aliases containing a dot, which let an alias
        holding a comma — <code>&quot;Total, 1 as Leaked&quot;</code> — append terms of
        its own to the projection. Aliases carrying any other separator (a space, a
        dash) never parsed in the first place, so nothing that previously worked is
        rejected; a malformed alias now throws{" "}
        <code>AggregationMustHasValidAlias</code> at validation time instead of failing
        later. See <Link href="/docs/classes/aggregate-by"><code>AggregateBy</code></Link>.
      </Callout>

      <h2 id="date-member-type">14. Date Comparisons Resolve the Member&apos;s Type</h2>
      <p>
        Before <strong>3.1.0</strong> every{" "}
        <Link href="/docs/enums/data-type"><code>DataType.Date</code></Link> and{" "}
        <code>DataType.DateTime</code> condition produced the same string per
        operator, whatever the member actually was — for{" "}
        <code>GreaterThanOrEqual</code>,{" "}
        <code>{`{field} != null && {field} >= DateTime.Parse("…")`}</code>. The
        builder now reads the member&apos;s CLR type first and emits the null guard,
        the literal, and the <code>.Date</code> access that type can actually take.
      </p>
      <ul>
        <li>
          The null guard is emitted <strong>only for a member that can be null</strong>.
          A non-nullable member reached through a navigation —{" "}
          <code>Approval.ApprovedAt</code> — guards each navigation instead:{" "}
          <code>{`Approval != null && …`}</code>.
        </li>
        <li>
          A <code>DateTimeOffset</code> member is compared against a{" "}
          <code>DateTimeOffset</code> literal; a <code>DateTime</code> member
          against a <code>DateTime</code> literal; a <code>DateOnly</code> member
          against a <code>DateOnly</code>, as a day under both data types.
        </li>
        <li>
          A nullable member is unwrapped with <code>.Value</code> under its guard,
          so <code>DataType.Date</code> emits <code>{`{field}.Value.Date`}</code> —
          or <code>{`{field}.Value`}</code> on a <code>DateOnly?</code>, which is
          already a day.
        </li>
        <li>
          A <code>Having</code> condition names an aggregate alias rather than a
          member, so the type comes from what the alias stands for: a{" "}
          <code>Minimum</code>, <code>Maximum</code>, <code>FirstOrDefault</code> or{" "}
          <code>LastOrDefault</code> returns one of the values it read, so it has that
          member&apos;s type — nullable if the member is. On PostgreSQL a{" "}
          <code>Having</code> on <code>Maximum</code> of a <code>timestamptz</code>{" "}
          column becomes{" "}
          <code>{`HAVING max(col) > TIMESTAMPTZ '…'`}</code>.
        </li>
      </ul>
      <Callout tone="danger" title="Fixed: DateTimeOffset members were unusable">
        Until 3.1.0 <em>every</em> comparison on a <code>DateTimeOffset</code>{" "}
        member threw. On a non-nullable one the null guard compared a struct against{" "}
        <code>null</code> and failed with{" "}
        <code>
          InvalidOperationException: The binary operator NotEqual is not defined
          for the types &apos;System.DateTimeOffset&apos; and
          &apos;System.Object&apos;
        </code>
        . On a nullable one the literal was built as the wrong type — for{" "}
        <code>GreaterThanOrEqual</code>,{" "}
        <code>
          ParseException: Operator &apos;&gt;=&apos; incompatible with operand types
          &apos;DateTimeOffset?&apos; and &apos;DateTime&apos;
        </code>
        . And <code>DataType.Date</code> on <em>any</em> nullable date member threw,
        because a nullable has no <code>.Date</code> — on a <code>DateTime?</code>,{" "}
        <code>
          ParseException: No property or field &apos;Date&apos; exists in type
          &apos;DateTime?&apos;
        </code>
        . All of these now work.
      </Callout>
      <Callout tone="danger" title="Fixed: DateOnly members could not be compared">
        Until 3.1.0 no comparison on a <code>DateOnly</code> member worked. Only{" "}
        <code>IsNull</code> and <code>IsNotNull</code> did.{" "}
        <code>DataType.Date</code> asked it for a <code>.Date</code> it does not
        have —{" "}
        <code>
          ParseException: No property or field &apos;Date&apos; exists in type
          &apos;DateOnly&apos;
        </code>{" "}
        — and <code>DataType.DateTime</code> compared it against a{" "}
        <code>DateTime</code> literal —{" "}
        <code>
          ParseException: Operator &apos;==&apos; incompatible with operand types
          &apos;DateOnly&apos; and &apos;DateTime&apos;
        </code>
        . Both data types now compare a <code>DateOnly</code> as a day, and a
        nullable <code>DateOnly</code> is guarded like any other nullable date. On
        PostgreSQL an <code>Equal</code> becomes{" "}
        <code>{`WHERE "Day" = DATE '2026-09-01'`}</code>.
      </Callout>
      <Callout tone="warn" title="IsNull answers a constant on a non-nullable member of the entity itself">
        With the guard gone, there is nothing left for{" "}
        <Link href="/docs/enums/operator"><code>IsNull</code></Link> and{" "}
        <code>IsNotNull</code> to test on a non-nullable date member of the entity
        itself, so they answer with the constant the guard already implied:{" "}
        <code>IsNull</code> is <code>false</code> and <code>IsNotNull</code> is{" "}
        <code>true</code>. On PostgreSQL that reaches the database as{" "}
        <code>WHERE FALSE</code> and, for <code>IsNotNull</code>, as no predicate at
        all. On a non-nullable <code>DateTimeOffset</code>, where both used to throw
        like every other operator, they now answer. Reached through a navigation,
        as in <code>Approval.ApprovedAt</code>, they test the navigation instead:{" "}
        <code>IsNull</code> matches the rows with no approval, because a provider
        reads the member of a missing approval as NULL.
      </Callout>
      <Callout tone="note" title="Unchanged: the guard sits outside the comparison">
        On a nullable member the guard still wraps the <em>whole</em> comparison,
        so a null row fails every comparison — including the negative ones. A row
        whose date is unset does not match <code>NotEqual</code> and does not match{" "}
        <code>NotBetween</code>. Combine with <code>IsNull</code> under an{" "}
        <code>Or</code> if you want the unset rows back.
      </Callout>

      <h2 id="date-value-formats">15. Date Values Are ISO 8601, Year-First, or a Declared Format</h2>
      <p>
        Condition values for the two date types are now read against an explicit
        list of formats, never the lenient .NET parser, and re-emitted in
        round-trip form — at validation and in the builder alike, as the
        member&apos;s own date type. Every deployment accepts ISO&nbsp;8601
        extended calendar dates (
        <code>2026-09-01</code>, optionally with a time after a <code>T</code> or
        a space, a fraction, and <code>Z</code> or an offset) and year-first dates
        with <code>/</code> or <code>.</code> (<code>2026/09/01</code>,{" "}
        <code>2026.09.01</code>), plus any format the deployment declares. The
        other ISO&nbsp;8601 forms are <code>InvalidFormat</code>: basic (
        <code>20260901</code>), week (<code>2026-W36-2</code>), ordinal (
        <code>2026-244</code>) and reduced precision (<code>2026-09</code>,{" "}
        <code>2026-09-01T12</code>). The
        shipped predicate used to carry your raw text into a{" "}
        <code>DateTime.Parse</code> that the runtime evaluated in the host&apos;s
        culture, so the same filter meant different days on two servers; the
        host&apos;s culture and calendar now play no part.
      </p>
      <Callout tone="danger" title="Day-first and month-first values are now refused">
        A numeric date that leads with a day or a month —{" "}
        <code>&quot;01/09/2026&quot;</code>, <code>&quot;15/09/2026&quot;</code>,{" "}
        <code>&quot;09/15/2026&quot;</code>, <code>&quot;01.09.2026&quot;</code>,{" "}
        <code>&quot;1/9/26&quot;</code>, with or without a time — is refused with
        the new code{" "}
        <Link href="/docs/errors"><code>AmbiguousDateFormat</code></Link>, whatever
        its numbers, with the field on <code>LogicException.Subject</code>. A server
        whose culture used to read such values refuses them now, unless it
        declares the form. The refusal goes by shape on purpose: refusing only values with
        two valid readings would fail on the 5th of the month and pass on the 15th,
        so a client would find out in production instead of on its first request.
        Send ISO&nbsp;8601 — <code>&quot;2026-09-15&quot;</code>,{" "}
        <code>&quot;2026-09-15T12:00:00Z&quot;</code> — or declare the form your
        clients send once at startup, with{" "}
        <code>{`DwDates.Configure(o => o.Formats.Add("dd/MM/yyyy"))`}</code>; see{" "}
        <Link href="/docs/enums/data-type#date-formats">DataType → Date formats</Link>.
      </Callout>
      <Callout tone="warn" title="Values the lenient parser guessed at are now InvalidFormat">
        Anything that is neither an accepted form nor a day-first or month-first
        date is refused with{" "}
        <Link href="/docs/errors"><code>InvalidFormat</code></Link>. That includes
        values the lenient parser used to accept without a word:{" "}
        <code>&quot;12:00&quot;</code> was today at noon,{" "}
        <code>&quot;1/9&quot;</code> a day of the current year, and{" "}
        <code>&quot;Sep 2026&quot;</code> and{" "}
        <code>&quot;1 September 2026&quot;</code> were 1 September.
      </Callout>
      <Callout tone="warn" title="Zones: DateTimeOffset normalizes to UTC, DateTime does not">
        On a <code>DateTimeOffset</code> member the value is normalized to UTC, and
        a value carrying no zone is <em>read</em> as UTC — which is what keeps{" "}
        <code>DataType.Date</code> comparing the calendar day you wrote rather than
        the day it happens to be on the server. On PostgreSQL{" "}
        <code>DataType.Date</code> translates to{" "}
        <code>{`date_trunc('day', col AT TIME ZONE 'UTC')`}</code>.{" "}
        <code>DateTime</code> members keep the previous behaviour: a value carrying
        a zone is converted to the host&apos;s local time, which is the reading a{" "}
        <code>timestamp without time zone</code> column is compared against.
      </Callout>
      <Callout tone="warn" title="C# date objects in Values are written year-first">
        A <code>DateTime</code>, <code>DateTimeOffset</code> or{" "}
        <code>DateOnly</code> placed in <code>Condition.Values</code> from C# is
        now written as year-first text —{" "}
        <code>&quot;2026-09-01T12:30:00&quot;</code>,{" "}
        <code>&quot;2026-09-01T12:30:00+03:00&quot;</code>,{" "}
        <code>&quot;2026-09-01&quot;</code> — instead of the month-first invariant
        form <code>&quot;09/01/2026 12:30:00&quot;</code>, so a C# caller is never
        refused for sending an unambiguous value. It also ends a silent misreading:
        that month-first text used to be parsed back in the host&apos;s culture, so
        on a day-first server <code>new DateTime(2026, 9, 1)</code> filtered on
        9 January.
      </Callout>
      <Callout tone="warn" title="A local DateTime keeps its offset on a DateTimeOffset member">
        A C# <code>DateTime</code> whose <code>Kind</code> is <code>Local</code>{" "}
        — <code>DateTime.Now</code>, or the value Newtonsoft.Json produces from a
        string carrying an offset — placed in <code>Values</code> with{" "}
        <code>DataType.DateTime</code> against a <code>DateTimeOffset</code> or{" "}
        <code>DateTimeOffset?</code> member, or against a <code>Having</code> alias
        over such a member&apos;s aggregate, is written with its offset:{" "}
        <code>&quot;2026-09-17T15:00:00+03:00&quot;</code>. It filters on the
        moment it holds. Written with no zone it would be read as UTC, which on a
        host at UTC+3 names a moment three hours later, with no error. Everything
        else keeps no zone, on purpose. Under <code>DataType.Date</code> a local{" "}
        <code>DateTime</code> is written without one, so{" "}
        <code>DateTime.Today</code> compares the day it was written for — on a host
        ahead of UTC, local midnight on the 17th is still the 16th in UTC. A{" "}
        <code>DateTime</code> or <code>DateOnly</code> member gets none. A{" "}
        <code>DateTime</code> of <code>Kind</code> <code>Utc</code> or{" "}
        <code>Unspecified</code> gets none, and on a <code>DateTimeOffset</code>{" "}
        member it is read as UTC. Text values — every JSON string System.Text.Json
        binds — are never touched.
      </Callout>

      <h2 id="unpaged-page-count">16. <code>PageCount</code> on an Unpaged Result Is <code>1</code></h2>
      <p>
        When a <code>Filter</code> or <code>Summary</code> carries no{" "}
        <code>Page</code>, <code>PageCount</code> is now <code>1</code> — the one
        page the whole result occupies — and <code>0</code> when nothing matched.
        It used to equal <code>TotalCount</code>: the calculation divided by a page
        size of <code>1</code> whenever none was sent, so a 5,000-row result
        reported 5,000 pages of one row each.
      </p>
      <Callout tone="danger" title="Check anything that renders a pager">
        A client that draws page links straight from <code>PageCount</code> drew one
        link per row on every unpaged endpoint and now draws a single link. Applies
        to <Link href="/docs/classes/filter-result"><code>FilterResult&lt;T&gt;</code></Link>{" "}
        — typed and dynamic, sync and async — to{" "}
        <Link href="/docs/classes/summary-result"><code>SummaryResult</code></Link>,
        and to{" "}
        <Link href="/docs/classes/segment-result"><code>SegmentResult&lt;T&gt;</code></Link>,
        which used to report <code>0</code> for an unpaged request with condition
        sets.{" "}
        <code>PageNumber</code> and{" "}
        <code>PageSize</code> are unchanged — both still report <code>0</code> when
        no page was sent. The exception is a guarded query when the deployment
        sets{" "}
        <Link href="/docs/policies/configuration#caps"><code>DwCaps.DefaultPageSize</code></Link>:
        the query is given page <code>1</code> at that size, and reports it.
      </Callout>

      <h2 id="select-code">17. <code>Select</code>&apos;s Constructor Refusal Is Now a Stable Code</h2>
      <p>
        The refusal in point&nbsp;1 used to arrive as an English sentence —{" "}
        <code>{`Select projection requires a parameterless constructor on type '{T}'.`}</code>{" "}
        — which a caller could not match on, because the type name was
        interpolated into it. The <code>Message</code> is now the fixed
        code <code>SelectTypeMustHaveParameterlessConstructor</code>, and the
        type&apos;s name rides on a new property,{" "}
        <code>LogicException.Subject</code> (<code>string?</code>).{" "}
        <code>LogicException</code> gained a second constructor for it,{" "}
        <code>LogicException(string message, string? subject)</code>.
      </p>
      <Callout tone="danger" title="Two things to update">
        Middleware that string-matched the old sentence stops matching, and anything
        that scraped the type name out of the message must read{" "}
        <code>Subject</code> instead. The count of stable codes went from 27 to 28
        (30 with point&nbsp;15&apos;s <code>AmbiguousDateFormat</code> and
        point&nbsp;20&apos;s{" "}
        <code>{`FieldPath[{path}]StartsWithReservedName`}</code>), leaving one
        validation failure whose message is a sentence rather than a code —{" "}
        <code>{`Unsupported combination of DataType '{type}' and Operator '{op}'.`}</code>{" "}
        See <Link href="/docs/errors">the error code reference</Link>.
      </Callout>
      <Callout tone="note" title="Guarded queries reach it too">
        A member carrying <code>[DwNoSelect]</code> makes the policy layer
        synthesize a projection for a query that sent none — since 3.2.0
        whatever the member holds, and beneath another member when its value
        can reach the result (point&nbsp;25) — so a typed guarded query on a
        type with no parameterless constructor raises
        the same code, even though the caller never asked for a{" "}
        <code>Select</code>. The dynamic terminals project through{" "}
        <code>SelectDynamic</code> and are not affected.
      </Callout>

      <h2 id="policy-prepared">18. A Guarded Query Requires a Prepared Context</h2>
      <p>
        A query guarded through{" "}
        <Link href="/docs/policies"><code>ApplyPolicy</code></Link> whose{" "}
        <code>DwPolicyContext</code> never went through{" "}
        <code>DwPolicy.PrepareAsync</code> is refused with a{" "}
        <code>PolicyException</code> carrying{" "}
        <code>PolicyContextNotPrepared</code> — whether or not a policy store is
        configured, and at the <code>ApplyPolicy</code> call itself, before any
        terminal runs. A store provider already refused one, because it had no pinned
        snapshot to answer from; with attributes alone nothing refused it, so the
        same missing call was a failure in one deployment and silence in another.{" "}
        <code>DwPolicyContext.IsPrepared</code> is public, so you can assert it
        yourself.
      </p>
      <Callout tone="warn" title="The explicit-options overload does not check">
        The <code>ApplyPolicy</code> overload that takes explicit options and a
        resolver is exempt: a host composing its own options owns preparation. The
        check applies to the overloads that read the ambient{" "}
        <code>DwPolicy</code> configuration, because that is where{" "}
        <code>PrepareAsync</code> is the documented ceremony. A store handed to the
        explicit overload still refuses an unprepared context on its own.
      </Callout>

      <h2 id="segment-in-database">19. A Segment&apos;s Sets Are Combined in the Database</h2>
      <p>
        <Link href="/docs/extensions/to-list-async-segment"><code>ToListAsync(Segment)</code></Link>{" "}
        turns its condition sets into one query. <code>Union</code> and{" "}
        <code>Intersect</code> join the sets&apos; conditions with{" "}
        <code>OR</code> and <code>AND</code>; <code>Except</code> removes its
        set&apos;s rows with <code>NOT EXISTS</code> on the primary key; and a type
        with no primary key uses SQL <code>UNION</code> /{" "}
        <code>INTERSECT</code> / <code>EXCEPT</code>. The combined query is then
        ordered, paged, projected and counted exactly like a{" "}
        <code>Filter</code>.
      </p>
      <p>
        Until 3.1.0 each set was loaded into a list, and the lists were combined
        in memory by object reference. That was right only for a tracking query
        with no <code>Selects</code>. With <code>AsNoTracking()</code>, with{" "}
        <code>Selects</code>, and under <code>ApplyPolicy</code>, which always runs
        untracked, <code>Intersect</code> returned nothing, <code>Except</code>{" "}
        removed nothing and <code>Union</code> counted a row once for every set
        that matched it. Every row of every set was read before the page was cut.
      </p>
      <ul>
        <li>
          <strong>Results.</strong> Untracked, projected and guarded segments
          return the rows their sets describe. A tracking query without{" "}
          <code>Selects</code> returns the same rows it did.
        </li>
        <li>
          <strong>Ordering.</strong> Sorting runs in the database, so text follows
          its collation rather than .NET&apos;s string comparison, and NULLs fall
          where the provider puts them. <code>Orders</code> apply before{" "}
          <code>Selects</code>, so an order field no longer has to be selected. A
          segment with no <code>Orders</code> comes back in whatever order the
          database chooses, as a filter does.
        </li>
        <li>
          <strong>Reads.</strong> Only the requested page is read, plus one{" "}
          <code>COUNT</code> for <code>TotalCount</code>.
        </li>
        <li>
          <strong>Providers.</strong> On a type with a primary key, only{" "}
          <code>Except</code> needs the provider to translate a correlated{" "}
          <code>EXISTS</code>. A type with no primary key needs every column to be
          comparable — not PostgreSQL <code>json</code> or SQL Server{" "}
          <code>xml</code> — and support for the SQL set operators its sets use.
        </li>
      </ul>

      <h2 id="root-it-parent-members">20. Members Named <code>Root</code>, <code>It</code> or <code>Parent</code> Are Read as Members</h2>
      <p>
        <code>System.Linq.Dynamic.Core</code> reads <code>it</code>,{" "}
        <code>root</code> and <code>parent</code> as keywords, in any letter case,
        wherever an identifier can stand, and the library writes member paths into
        its expressions as they are named. Before <strong>3.1.0</strong> it parsed
        with those keywords on:
      </p>
      <ul>
        <li>
          A navigation named <code>Root</code> or <code>It</code> was read as the
          row itself. <code>Root.Name</code> filtered, sorted, grouped and
          aggregated — and through <code>SelectDynamic</code> projected — the
          row&apos;s own <code>Name</code>.
        </li>
        <li>
          A navigation named <code>Parent</code> threw <code>ParseException</code>.
        </li>
        <li>
          An <code>AggregateBy.Alias</code> named <code>root</code>,{" "}
          <code>it</code> or <code>parent</code> failed in <code>Having</code> and
          in <code>Summary.Orders</code>.
        </li>
      </ul>
      <p>
        Every expression is now parsed with a <code>ParsingConfig</code> the
        library owns: the parser&apos;s defaults with{" "}
        <code>AreContextKeywordsEnabled = false</code>, so <code>it</code>,{" "}
        <code>root</code> and <code>parent</code> name members like any other
        identifier. No setting restores the keyword reading.
      </p>
      <Callout tone="danger" title="Fixed: a policy decided on one column while the query read another">
        Under <code>ApplyPolicy</code> the gate decided on the path the caller
        named while the database read the row&apos;s own column. A dynamic
        projection of <code>Root.Name</code> returned the values of a{" "}
        <code>[DwDenied]</code> <code>Name</code>, a filter on{" "}
        <code>Root.Name</code> tested the denied column, and a{" "}
        <code>[DwForceWhere]</code> scope reached through a navigation named{" "}
        <code>Root</code> filtered the row&apos;s own column instead of the linked
        record&apos;s.
      </Callout>
      <Callout tone="warn" title="ParsingConfig.Default is no longer read">
        The library used to parse through the shared{" "}
        <code>ParsingConfig.Default</code>. It no longer reads that instance, so a
        change a host makes to it does not reach DynamicWhere queries, and the
        library&apos;s own configuration does not reach the host&apos;s dynamic
        LINQ. No setting carries a host&apos;s changes to{" "}
        <code>ParsingConfig.Default</code> into the library&apos;s parsing.
      </Callout>
      <Callout tone="danger" title="A path that starts with one of the parser's own words is now refused by name">
        The parser reads its functions and literals before it looks for a member,
        and it still does: <code>new</code>, <code>iif</code>, <code>np</code>,{" "}
        <code>isnull</code>, <code>is</code>, <code>as</code>, <code>cast</code>,{" "}
        <code>true</code>, <code>false</code> and <code>null</code>, in any letter
        case, shadow the <em>first</em> segment of a field path. So{" "}
        <strong>3.1.0</strong> refuses such a path itself, with a{" "}
        <code>LogicException</code> whose message is{" "}
        <code>{`FieldPath[{path}]StartsWithReservedName`}</code> and whose{" "}
        <Link href="/docs/errors#subject"><code>Subject</code></Link> carries that
        first segment, trimmed. It is raised where a path is validated, so a
        condition <code>Field</code>, an <code>Orders</code> entry, a{" "}
        <code>Selects</code> entry, a <code>GroupBy.Fields</code> entry, an{" "}
        <code>AggregateBy.Field</code> and the member a <code>[DwAlias]</code>{" "}
        stands for all answer alike — guarded or not. A <code>DefaultOrder</code>{" "}
        entry naming one is skipped instead, as an unreadable entry is, because a
        default order never refuses a query; the startup scan reports it. A member that cannot be reached cannot be filtered, sorted, grouped,
        aggregated or projected: rename the CLR property and keep the column with{" "}
        <code>[Column(&quot;New&quot;)]</code>.
      </Callout>
      <Callout tone="danger" title="What a member with one of those names did before 3.1.0">
        Nothing announced itself. <code>New</code>, <code>Iif</code>,{" "}
        <code>Np</code>, <code>IsNull</code>, <code>Is</code>, <code>As</code> and{" "}
        <code>Cast</code> raised the parser&apos;s <code>ParseException</code>,{" "}
        <code>True</code> and <code>False</code> an{" "}
        <code>InvalidOperationException</code>, and <code>Null</code> was read as
        the null literal — so the predicate compared null with the caller&apos;s
        value and the query returned <strong>no rows and no error</strong>. A typed{" "}
        <code>Selects</code> entry naming such a member used to work, because a
        typed projection is built without the parser; it is refused now too, so one
        rule covers every clause. Under <code>ApplyPolicy</code> the{" "}
        <code>Convenience</code> tier and any dry run give the new code, while the{" "}
        <code>Strict</code> tier outside a dry run answers with the clause&apos;s{" "}
        <code>FieldDeniedFor*</code> code and <code>FieldPath</code>{" "}
        <code>&quot;*&quot;</code>, as it answers for every name it cannot use. The{" "}
        <Link href="/docs/policies/configuration#validate">startup scan</Link>{" "}
        reports a <code>DefaultOrder</code> entry naming one as an error.
      </Callout>
      <Callout tone="note" title="Names that only look reserved">
        Only the first segment is the parser&apos;s: <code>Owner.New</code> names
        the member, because the parser looks for a member after a dot. An alias
        named after one of these words still works — only the path it stands for is
        checked. And <code>it</code>, <code>root</code>, <code>parent</code> and{" "}
        <code>outerIt</code>, whose keywords this point turns off, are members like
        any other identifier, as is every predefined type name the parser
        knows: <code>String</code>, <code>Boolean</code>, <code>Char</code>,{" "}
        <code>Byte</code>, <code>SByte</code>, <code>Int16</code>,{" "}
        <code>Int32</code>, <code>Int64</code>, <code>UInt16</code>,{" "}
        <code>UInt32</code>, <code>UInt64</code>, <code>Single</code>,{" "}
        <code>Double</code>, <code>Decimal</code>, <code>DateTime</code>,{" "}
        <code>DateTimeOffset</code>, <code>TimeSpan</code>, <code>Guid</code>,{" "}
        <code>Math</code>, <code>Convert</code>, <code>Uri</code>,{" "}
        <code>Object</code> and <code>Enum</code>.
      </Callout>

      <h2 id="condition-depth-and-set-caps">21. <code>MaxConditionDepth</code> and <code>MaxConditionSets</code> Refuse Guarded Requests 3.0 Ran</h2>
      <p>
        Two caps are new in <strong>3.1.0</strong>. Only a query guarded through{" "}
        <Link href="/docs/policies/configuration#caps"><code>ApplyPolicy</code></Link>{" "}
        enforces them; an unguarded call is not affected. Both default to{" "}
        <code>10</code>, refuse a value below <code>1</code>, freeze with the rest
        of the posture, and bind from configuration as{" "}
        <code>Caps:MaxConditionDepth</code> and <code>Caps:MaxConditionSets</code>.
      </p>
      <table>
        <thead>
          <tr><th>Cap</th><th>What it counts</th><th>Refusal</th></tr>
        </thead>
        <tbody>
          <tr>
            <td><code>DwCaps.MaxConditionDepth</code></td>
            <td>
              How deeply condition groups nest. The top group counts as{" "}
              <code>1</code> and each level of <code>SubConditionGroups</code> adds{" "}
              <code>1</code>, counted on the caller&apos;s groups before any forced
              predicate is injected — on a <code>Filter</code>&apos;s group, on the
              deeper of a <code>Summary</code>&apos;s conditions and its{" "}
              <code>Having</code>, and on each <code>Segment</code> set separately.
            </td>
            <td>
              <code>PolicyException</code> with <code>CapExceeded</code> and{" "}
              <code>SourceOrigin</code>{" "}
              <code>&quot;MaxConditionDepth cap (10), request had 11&quot;</code>
            </td>
          </tr>
          <tr>
            <td><code>DwCaps.MaxConditionSets</code></td>
            <td>
              How many condition sets one <code>Segment</code> sends, empty sets
              included.
            </td>
            <td>
              <code>PolicyException</code> with <code>CapExceeded</code> and{" "}
              <code>SourceOrigin</code>{" "}
              <code>&quot;MaxConditionSets cap (10), request had 11&quot;</code>
            </td>
          </tr>
        </tbody>
      </table>
      <p>
        Nothing bounded either shape before. <code>MaxConditions</code> counts
        conditions and says nothing about how deeply their groups nest, and a set
        with no conditions passes every other cap while still adding to the one
        statement a segment becomes.
      </p>
      <Callout tone="danger" title="A request 3.0 ran can be refused">
        A guarded filter nested eleven groups deep, or a guarded segment carrying
        eleven or more condition sets, ran on 3.0.0 and is refused on 3.1.0. A
        deployment whose clients send such requests raises the cap, in code or
        from configuration:
        <Code lang="csharp">{`DwPolicy.Configure(new DwPolicyOptions
{
    Caps = { MaxConditionDepth = 20, MaxConditionSets = 25 },
}, providers);`}</Code>
        <Code lang="json">{`{
  "DynamicWhere": {
    "Policies": {
      "Caps": { "MaxConditionDepth": 20, "MaxConditionSets": 25 }
    }
  }
}`}</Code>
      </Callout>

      <h2 id="strict-trace-off-result">22. The Strict Tier Keeps the Policy Trace Off the Result</h2>
      <p>
        On 3.0.0 every guarded terminal put its <code>PolicyTrace</code> on the
        result, in both tiers:{" "}
        <Link href="/docs/classes/filter-result"><code>FilterResult&lt;T&gt;.Policy</code></Link>{" "}
        from <code>ToList</code>, <code>ToListAsync</code>,{" "}
        <code>ToListDynamic</code> and <code>ToListAsyncDynamic</code> with a{" "}
        <code>Filter</code>,{" "}
        <Link href="/docs/classes/summary-result"><code>SummaryResult.Policy</code></Link>{" "}
        from <code>ToList</code> and <code>ToListAsync</code> with a{" "}
        <code>Summary</code>, and{" "}
        <Link href="/docs/classes/segment-result"><code>SegmentResult&lt;T&gt;.Policy</code></Link>{" "}
        from <code>ToListAsync</code> with a <code>Segment</code>. The trace names
        every field a policy dropped, the attribute or rule that sealed each one,
        and every predicate injected on the caller&apos;s behalf — the detail the
        strict tier already refuses to hand over through{" "}
        <code>getQueryString</code> — and an API that serializes a result sends it
        to the caller.
      </p>
      <p>
        <Link href="/docs/policies/configuration#trace"><code>DwPolicyOptions.IncludeTraceInResult</code></Link>{" "}
        (<code>bool?</code>, default <code>null</code>) now decides.{" "}
        <code>null</code> follows the tier: off under <code>DwTier.Strict</code>, on
        under <code>DwTier.Convenience</code>. <code>true</code> or{" "}
        <code>false</code> overrides the tier in either one. It freezes with the
        posture and binds from the configuration key{" "}
        <code>IncludeTraceInResult</code>.
      </p>
      <Callout tone="danger" title="Under the strict tier result.Policy is null">
        Code that reads <code>Policy</code> from a strict-tier guarded result now
        reads <code>null</code>. The trace is still recorded, on the{" "}
        <code>PolicyQueryable&lt;T&gt;.LastTrace</code> of the handle that ran the
        query, and audit events are written exactly as before. Set{" "}
        <code>IncludeTraceInResult = true</code> to put the trace back on the result.
        <Code lang="csharp">{`var guarded = db.Employees.ApplyPolicy(caller);
var result  = await guarded.ToListAsync(filter);

PolicyTrace? sent     = result.Policy;      // null under DwTier.Strict, unless IncludeTraceInResult = true
PolicyTrace? recorded = guarded.LastTrace;  // recorded whatever the setting says`}</Code>
      </Callout>

      <h2 id="strict-unknown-field">23. The Strict Tier Answers an Unknown Field and a Denied Field Alike</h2>
      <p>
        On 3.0.0 a guarded query told a field that does not exist from one the
        caller may not use. A name that matched nothing on <code>T</code> failed
        validation with <code>LogicException</code>{" "}
        <code>ConditionMustHasValidFieldName</code> before any policy decision was
        made, and a denied field was refused with a <code>PolicyException</code>{" "}
        naming the field — and, where one source decided, that rule or attribute on{" "}
        <code>RuleId</code> and <code>SourceOrigin</code>. A caller probing the
        strict tier learned which columns exist, including the ones they may never
        read, one guess at a time, and each refusal confirmed the guess.
      </p>
      <p>
        Under <code>DwTier.Strict</code>, outside a dry run, the two now answer
        alike:
      </p>
      <ul>
        <li>
          A name that matches nothing is gated as a field denied for every feature,
          at the step where a denial is raised — after the caps — so it gets the
          code a <code>[DwDenied]</code> field gets in that clause:{" "}
          <code>FieldDeniedForWhere</code>, <code>FieldDeniedForSelect</code>,{" "}
          <code>FieldDeniedForOrder</code>, <code>FieldDeniedForGroup</code> or{" "}
          <code>FieldDeniedForAggregate</code>. A name padded with dots or blank
          segments — <code>NoSuchColumn....</code>,{" "}
          <code>. . . . X</code> — is normalized the way a real path is, so it
          gets the refusal a padded real field gets rather than failing{" "}
          <code>MaxNavigationDepth</code>.
        </li>
        <li>
          Inside a segment every field refusal is{" "}
          <code>FieldDeniedForSegment</code>, with <code>Feature</code>{" "}
          <code>Segment</code>, whichever clause refused it: a condition in any set,
          an order, a select, or the field taking part at all. Answered by clause, a
          field denied for every clause but not for segments would say{" "}
          <code>FieldDeniedForOrder</code> where a name that matches nothing says{" "}
          <code>FieldDeniedForSegment</code>. Filters and summaries keep their
          per-clause codes.
        </li>
        <li>
          Every refusal with one of those six codes carries{" "}
          <code>FieldPath = &quot;*&quot;</code>, <code>RuleId = null</code> and{" "}
          <code>SourceOrigin = null</code>, whatever the field — a real denied field
          and an alias included — so the message is the same too:{" "}
          <code>{`FieldDeniedForWhere: field '*', feature 'Where', tier 'Strict'.`}</code>
        </li>
        <li>
          A <code>CapExceeded</code> refusal names no path either.{" "}
          <code>MaxNavigationDepth</code> and <code>MaxAuditEvents</code>, the two
          caps that named a field, used to report its canonical path, which
          confirmed that the path exists. They report <code>&quot;*&quot;</code>,
          and <code>SourceOrigin</code> still names the cap — except the audit
          buffer, which since <strong>3.3.0</strong> refuses with the
          clause&apos;s own field refusal under <code>Strict</code> outside a dry
          run, and names no cap either (point&nbsp;33).
        </li>
        <li>
          <code>MaxQueryCost</code> is checked after every field has passed its
          gate, not before. A field weighted by <code>[DwCost]</code> that the
          caller may not use is refused as denied before its weight can count,
          exactly as a name that does not exist is, so the budget cannot tell the
          two apart. An allowed weighted field is still refused with{" "}
          <code>QueryCostExceeded</code>.
        </li>
        <li>
          <code>MissingContextValue</code> has <code>FieldPath</code>{" "}
          <code>&quot;*&quot;</code> and a <code>null</code>{" "}
          <code>SourceOrigin</code>, so it names neither the scope&apos;s column nor
          the context key it reads — together they describe how rows are
          partitioned.
        </li>
        <li>
          The trace keeps the real path and reason: an unknown name is recorded as{" "}
          <code>Denied</code>, with the reason <code>names nothing on</code>{" "}
          followed by the type&apos;s name. With{" "}
          <Link href="/docs/policies/configuration#audit-refusals"><code>AuditRefusals</code></Link>{" "}
          on, the audit event names the field, the scoped field of a{" "}
          <code>MissingContextValue</code>, or the unknown name the caller sent.
        </li>
      </ul>
      <Callout tone="danger" title="Check anything that reads FieldPath or matches the validation code">
        Under the strict tier an error response built from{" "}
        <code>PolicyException.FieldPath</code> now says <code>*</code>, and a
        handler that matched <code>ConditionMustHasValidFieldName</code> for a
        misspelt field receives a <code>PolicyException</code> instead. It still
        derives from <code>LogicException</code>, so an existing{" "}
        <code>catch</code> still catches it. Inside a segment, a handler that
        matched a clause&apos;s code receives <code>FieldDeniedForSegment</code>,
        and a <code>MissingContextValue</code> carries neither the column nor its
        key. No setting restores the old answer under the strict tier. The
        convenience tier is unchanged — an unknown field fails validation, a
        refusal names the field with its <code>RuleId</code> and{" "}
        <code>SourceOrigin</code>, and the cost budget is checked before gating —
        and a dry run refuses nothing, so an unknown name fails validation there
        too.
      </Callout>

      <h2 id="values-and-aggregates-caps">24. <code>MaxConditionValues</code> and <code>MaxAggregates</code> Refuse Guarded Requests 3.0 Ran</h2>
      <p>
        Two more caps are new in <strong>3.1.0</strong>. As with point&nbsp;21,
        only a query guarded through{" "}
        <Link href="/docs/policies/configuration#caps"><code>ApplyPolicy</code></Link>{" "}
        enforces them; an unguarded call is not affected.{" "}
        <code>MaxConditionValues</code> defaults to <code>1000</code> and{" "}
        <code>MaxAggregates</code> to <code>50</code>. Both refuse a value below{" "}
        <code>1</code>, freeze with the rest of the posture, and bind from
        configuration as <code>Caps:MaxConditionValues</code> and{" "}
        <code>Caps:MaxAggregates</code>.
      </p>
      <table>
        <thead>
          <tr><th>Cap</th><th>What it counts</th><th>Refusal</th></tr>
        </thead>
        <tbody>
          <tr>
            <td><code>DwCaps.MaxConditionValues</code></td>
            <td>
              The values one condition carries. The condition carrying the most is
              the one compared, wherever it sits: a <code>Filter</code>&apos;s
              conditions, a <code>Summary</code>&apos;s conditions and its{" "}
              <code>Having</code>, and every set of a <code>Segment</code>.
            </td>
            <td>
              <code>PolicyException</code> with <code>CapExceeded</code>,{" "}
              <code>FieldPath</code> <code>&quot;*&quot;</code> and{" "}
              <code>SourceOrigin</code>{" "}
              <code>&quot;MaxConditionValues cap (1000), request had 1001&quot;</code>
            </td>
          </tr>
          <tr>
            <td><code>DwCaps.MaxAggregates</code></td>
            <td>
              The <code>AggregateBy</code> entries one summary sends, through the{" "}
              <code>Summary</code> terminals and the composable <code>Group</code>{" "}
              and <code>Summary</code>. The count the group-size floor adds for
              itself is not the caller&apos;s and is not counted.
            </td>
            <td>
              <code>PolicyException</code> with <code>CapExceeded</code>,{" "}
              <code>FieldPath</code> <code>&quot;*&quot;</code> and{" "}
              <code>SourceOrigin</code>{" "}
              <code>&quot;MaxAggregates cap (50), request had 51&quot;</code>
            </td>
          </tr>
        </tbody>
      </table>
      <p>
        Nothing bounded either shape before. An <code>In</code> or a{" "}
        <code>NotIn</code> is one comparison per value, so a single condition
        could hand the database a predicate of any size while spending one
        condition from <code>MaxConditions</code> and one field from the cost
        budget. Every aggregate is a column of every group, and one with no field
        — a <code>Count</code> — named nothing a <code>[DwCost]</code> weight
        could be set on, so any number of them cost nothing.
      </p>
      <p>
        That <code>Count</code> is now charged as well: an aggregate with no{" "}
        <code>Field</code> costs <code>DwCaps.DefaultFieldCost</code> toward{" "}
        <code>MaxQueryCost</code>, where it used to cost nothing. A guarded summary
        that sat just under its budget can now go over it and be refused with{" "}
        <code>QueryCostExceeded</code>.
      </p>
      <p>
        Every count cap — <code>MaxConditions</code>,{" "}
        <code>MaxConditionDepth</code>, <code>MaxConditionSets</code>,{" "}
        <code>MaxConditionValues</code>, <code>MaxAggregates</code>,{" "}
        <code>MaxOrderFields</code> and <code>MaxPageSize</code> — is now checked
        before any field name is resolved, because resolving every name of an
        oversized request is the work the caps exist to refuse;{" "}
        <code>MaxNavigationDepth</code> still runs once names are resolved. A
        request that is too large <em>and</em> names a field that does not exist
        is refused with <code>CapExceeded</code> in both tiers, where 3.0.0
        resolved names first and answered{" "}
        <code>ConditionMustHasValidFieldName</code>.
      </p>
      <Callout tone="danger" title="A request 3.0 ran can be refused">
        A guarded summary computing more than fifty aggregates, or one whose{" "}
        <code>Count</code> aggregates now take it over <code>MaxQueryCost</code>,
        ran on 3.0.0 and is refused on 3.1.0. So is a guarded condition carrying
        more than a thousand values — which on 3.0.0 could end the process instead
        (point&nbsp;12). A deployment whose clients send such requests raises the
        cap, in code or from configuration:
        <Code lang="csharp">{`DwPolicy.Configure(new DwPolicyOptions
{
    Caps = { MaxConditionValues = 5000, MaxAggregates = 100, MaxQueryCost = 2000 },
}, providers);`}</Code>
        <Code lang="json">{`{
  "DynamicWhere": {
    "Policies": {
      "Caps": { "MaxConditionValues": 5000, "MaxAggregates": 100, "MaxQueryCost": 2000 }
    }
  }
}`}</Code>
      </Callout>

      <h2 id="synthesized-projection">25. A Guarded Query That Sends No <code>Selects</code> Keeps What the Source Carries</h2>
      <p>
        A request with no <code>Selects</code> returns whole rows, denied fields
        included, so a guarded query synthesizes a projection when a denied
        field could reach the result. <strong>3.2.0</strong> changed when it
        does so and what the projection keeps. The rules are on{" "}
        <Link href="/docs/policies/configuration#no-selects">Policy configuration</Link>.
      </p>
      <ul>
        <li>
          <strong>When.</strong> A field denied at the top of <code>T</code>{" "}
          asks for it whatever the field holds. A field denied beneath a member
          asks for it when its value can reach the result: on an entity, beneath
          a column, an owned or complex member, or a navigation the query loads
          through an <code>Include</code>, an automatic include or a lazy
          loader; on a projected row, beneath a member the initializer assigns;
          in memory, beneath any member. A chain that reaches its rows through
          a navigation, a <code>SelectMany</code>, a <code>Join</code> or a{" "}
          <code>GroupBy</code> counts every navigation as loaded when it also has
          an include, or a lambda that builds an object, gets one from an
          application&apos;s method, or captures a query with its own include or
          projection. A field a subtype of{" "}
          <code>T</code> declares, one a subtype of a member&apos;s type
          declares, and one beneath a member EF Core does not map, count too. A
          member that can hold an object of any type asks for nothing on its
          own. It does so in both tiers, typed and dynamic, for a{" "}
          <code>Filter</code> and a <code>Segment</code>. Until 3.2.0 only a
          simple field denied at the top of <code>T</code> asked for one. A
          denial beneath a navigation nothing loads never leaves the database, so
          an entity whose only denials sit there is read exactly as in 3.1.0.
        </li>
        <li>
          <strong>What.</strong> The allowed members, which replace the allowed
          scalars. A row a projection builds keeps the members its initializer
          assigns. An entity keeps its mapped columns, converted and JSON ones
          included except a converted one that can hold an object of any type,
          its owned and complex members, and every collection of
          simple values such as <code>byte[]</code> or{" "}
          <code>List&lt;string&gt;</code>. Rows in memory keep their values. A
          member holding an object is kept whole when nothing it can hold is
          denied, narrowed to the allowed fields where the core&apos;s narrowing
          translates, and otherwise left out whole.
        </li>
      </ul>
      <Callout tone="danger" title="Fixed (security): a denial beneath a member was not enforced">
        With every denied field beneath a member and none at the top of{" "}
        <code>T</code>, nothing was synthesized, and the whole row came back
        with the denied value in it: in a list or nested object of a row
        projected before <code>ApplyPolicy</code>, in a row held in memory, and
        in an entity&apos;s included, automatically included, lazily loaded or
        owned member — typed and dynamic, in both tiers, for a{" "}
        <code>Filter</code> and a <code>Segment</code>.
      </Callout>
      <Callout tone="danger" title="Fixed (security): what a query loads was read too narrowly">
        An include named from the root and reached through{" "}
        <code>{`Select(o => o.Customer)`}</code>, <code>SelectMany</code> or{" "}
        <code>Join</code>, a projection behind another <code>Select</code>, an
        initializer after a constructor with arguments, and a lazy loader the
        constructor takes and keeps in a field or a property of any name each
        loaded a denied value the gate read as unloaded, and so did an injected{" "}
        <code>DbContext</code> or EF Core 7&apos;s asynchronous loader delegate,
        and a reshaping lambda that got its row from an application&apos;s
        method or from a captured query or object. An application&apos;s own
        collection class hid its own denied members, and a guarded query
        through a provider wrapping EF Core&apos;s, such as LinqKit&apos;s{" "}
        <code>AsExpandable</code>, ran tracking, so the context filled in
        navigations it already held and a masked value became a pending change.
        A field a subtype declares — a derived entity&apos;s, or a
        subclass&apos;s held by a base-typed member — was not read at all, nor
        was a <code>[DwDenied]</code> on an override, on a public member hidden
        with <code>new</code> or on an interface member&apos;s implementation,
        and
        under a{" "}
        <code>&quot;*&quot;</code> deny a path the walk never asked about was
        allowed. Each came back.
      </Callout>
      <Callout tone="danger" title="Rows of a derived type come back as T">
        When a type the model derives from <code>T</code>, or a loaded subclass
        of a row in memory, declares a denied field, the rows are projected to{" "}
        <code>T</code>, so a derived type&apos;s allowed fields are dropped too,
        and a member declared as a base type is narrowed to it. Over an abstract{" "}
        <code>T</code> the typed terminals fail with{" "}
        <code>SelectTypeMustHaveParameterlessConstructor</code>; the dynamic ones
        return its members. Query the derived type,{" "}
        <code>{`OfType<Company>()`}</code>, to keep its fields. Rows in memory
        can be any loaded subtype, so there the rows are projected whenever one
        declares a denied field. A <code>[DwDenied]</code> on an override, on a
        public member a subtype hides with <code>new</code>, or on an interface
        member&apos;s implementation, through a variant instantiation too,
        denies the base path for every row, in every clause.
      </Callout>
      <Callout tone="danger" title="Fixed (security): a denied member that holds no simple value came back">
        A field denied at the top of <code>T</code> whose own type is not a
        simple value — a byte array, a list, an owned object, a JSON column —
        synthesized no projection either, so with nothing else denied the whole
        row came back with it.
      </Callout>
      <Callout tone="danger" title="Nested objects and lists come back">
        In 3.1.0, as soon as any field was denied, every nested object and list
        of a row projected before <code>ApplyPolicy</code> came back null or
        empty, and so did an entity&apos;s columns holding an object, its owned
        and complex members and its collections of simple values. They are
        returned now, whole or narrowed, except a converted value that can hold
        an object of any type, which the policy cannot see into. A member that cannot be narrowed is
        left out whole, and the trace records a <code>Dropped</code> decision
        whose reason starts <code>left out whole</code>.
      </Callout>
      <Callout tone="danger" title="What a projection leaves out">
        Once a projection is needed it leaves out an entity&apos;s navigations,
        included ones too, since projecting one would load it: under{" "}
        <code>Convenience</code> name the navigation in <code>Selects</code> to
        get it narrowed, and under <code>Strict</code> name its allowed fields.
        It leaves out
        the objects a row in memory holds, since a kept object is the
        caller&apos;s own and a transform would change it in place, and a value
        EF Core does not map, which EF Core could compute only by reading the
        whole entity, the denied columns included. A member with no setter and
        a member named with one of the parser&apos;s words are left out too. A
        typed query projects into <code>T</code>, so <code>T</code> needs a
        public parameterless constructor for it, as it already did
        (point&nbsp;1).
      </Callout>
      <Callout tone="warn" title="A forced scope on a list's element type filters rows, not elements">
        A forced scope declared on a list&apos;s element type asks for no
        projection on its own. It filters the rows that hold the list, never its
        elements, so <code>Selects</code> naming the list returns every element,
        those the scope excludes included, as in every release. A projection
        needed for another reason leaves such a list out whole. Scope the
        elements where the row is built.
      </Callout>

      <h2 id="selects-beneath">26. <code>Selects</code> Naming a Member Is Gated Against Every Denial Beneath It</h2>
      <p>
        When <code>Selects</code> names a navigation with a denied field beneath
        it, the <code>Convenience</code> tier replaces the entry with the
        allowed fields beneath it, and the <code>Strict</code> tier refuses it.
        Since <strong>3.2.0</strong> the gate finds every denial beneath the
        member, and refuses, with <code>FieldDeniedForSelect</code>, a narrowing
        it cannot build as gated. See{" "}
        <Link href="/docs/policies/configuration#navigation-selects">A navigation named in Selects</Link>.
      </p>
      <table>
        <thead>
          <tr><th><code>Selects</code> names</th><th>Until 3.1.0</th><th>Since 3.2.0</th></tr>
        </thead>
        <tbody>
          <tr>
            <td>A navigation whose key, <code>Id</code>, is denied</td>
            <td>
              The convenience tier narrowed the key away, and the core&apos;s
              typed projection, which adds the key of every nested node it
              builds, put it back.
            </td>
            <td>
              Refused in both tiers, as naming a sibling of the key already
              was.
            </td>
          </tr>
          <tr>
            <td>A navigation named through another, <code>Main.Lead</code>, when <code>Main.Id</code> is denied</td>
            <td>Kept, and the projection added <code>Main</code>&apos;s key.</td>
            <td>Refused: the key of every node the path passes through is gated.</td>
          </tr>
          <tr>
            <td>
              A member typed as a collection the core does not unwrap —{" "}
              <code>IReadOnlyList&lt;T&gt;</code>,{" "}
              <code>IReadOnlyCollection&lt;T&gt;</code>,{" "}
              <code>Collection&lt;T&gt;</code> or an application&apos;s own —
              with a denied field beneath it
            </td>
            <td>
              Every field beneath it came back, the denied ones included, in both
              tiers: the projection gate read collections through a narrower list
              than the attribute walker, and found nothing beneath the member.
            </td>
            <td>
              The gate reads collections the way the walker does. The strict
              tier refuses the denied field, and the convenience tier&apos;s
              narrowing, which the core cannot project, is refused too.
            </td>
          </tr>
          <tr>
            <td>
              A member that carries a field denied where no path reaches it:
              deeper than four segments, inside a framework generic such as{" "}
              <code>Dictionary&lt;string, T&gt;</code>, declared by a subtype of
              its type, in an entity navigation&apos;s owned chain or converted
              column, or, under a <code>&quot;*&quot;</code> deny, on a path the
              walk never asks about
            </td>
            <td>Returned, the denied field included.</td>
            <td>
              Refused under <code>Strict</code>. Under <code>Convenience</code>{" "}
              narrowed where the core can narrow it, which builds the declared
              type, and refused where it cannot.
            </td>
          </tr>
          <tr>
            <td>A member with a denied property that has no setter beneath it, or a rule on a path reached through a cycle</td>
            <td>Not found, so the member came back with it.</td>
            <td>Found: the gate reads the providers&apos; rules as well as the walk.</td>
          </tr>
        </tbody>
      </table>
      <p>
        A member that cannot be narrowed at all — a column, a complex property
        or a member stored as JSON, a member of a row in memory, or one a
        projection builds some way the core cannot narrow — is refused in both
        tiers when something beneath it is denied.
      </p>
      <Callout tone="danger" title="Fixed (security): named members carried denied values out">
        A request that ran on 3.1.0 can now be refused. Under the{" "}
        <code>Convenience</code> tier the refusal names the denied key, the
        first denied field beneath the member, or, for a denial no path names,
        the member itself; under <code>Strict</code> its <code>FieldPath</code>{" "}
        is <code>&quot;*&quot;</code>. A request that sends no{" "}
        <code>Selects</code> is not refused for such a member: its synthesized
        projection narrows the member or leaves it out whole (point&nbsp;25).
      </Callout>
      <Callout tone="warn" title="What the policy cannot see into">
        A member typed <code>object</code>, a framework interface or a
        collection that is not generic, such as <code>IEnumerable</code>,{" "}
        <code>ArrayList</code> or an application&apos;s own, is opaque to the
        policy: it never asks for a projection, a synthesized projection over a
        projected row or rows in memory leaves it out, and naming it returns
        whatever it holds. A framework generic holding a policed type, such as{" "}
        <code>Dictionary&lt;string, LineDto&gt;</code>, has no paths beneath it:
        naming it is refused in both tiers where the core cannot narrow it,
        narrowed away under <code>Convenience</code> beneath a navigation, and a
        synthesized projection leaves it out. Hold such values in a list of the
        policed type instead.
      </Callout>

      <h2 id="default-order-projection">27. <code>DefaultOrder</code> Reaches a Projection That Builds <code>T</code></h2>
      <p>
        In 3.1.0 a <code>Select</code> anywhere in the chain kept a guarded query
        in its own order, because a default applied after a projection could
        name a field the projection left out, which EF Core cannot translate.
        Since <strong>3.2.0</strong> only the outermost <code>Select</code>{" "}
        counts, because it makes the rows the default orders. When it builds{" "}
        <code>T</code> in an object initializer and assigns every field the{" "}
        <Link href="/docs/policies/attributes#default-order"><code>[DwEntity(DefaultOrder)]</code></Link>{" "}
        names a column, at every level of a nested path, the default applies. A
        column is a member the EF Core model maps on the entity the{" "}
        <code>Select</code> reads, read directly, through reference navigations
        or through <code>EF.Property</code>; in memory any assigned field is
        one. A value the projection computes, by any method or operator, even
        one EF Core could translate, a member the model does not map, a
        constructor with arguments, a default field the initializer does not
        assign, or a nested path through anything but an initializer still
        leaves the query in its own order: ordering by it could fail where the
        unguarded query ran.
      </p>
      <Code lang="csharp">{`[DwEntity(DefaultOrder = "CreatedAt desc, Id")]
public class TicketRow
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Title { get; set; } = string.Empty;
}

// 3.1.0: unordered. 3.2.0: ordered by CreatedAt desc, Id.
var rows = db.Tickets
    .Select(t => new TicketRow { Id = t.Id, CreatedAt = t.CreatedAt, Title = t.Title })
    .ApplyPolicy(caller)
    .ToList(new Filter());`}</Code>
      <ul>
        <li>
          A projection composed on the guarded handle — the guarded{" "}
          <code>Select</code>, or a guarded <code>Filter</code> whose{" "}
          <code>Selects</code> is set — keeps the rest of the chain unordered,
          even when it keeps every default field. So{" "}
          <code>{`guarded.Select(["Id", "Title"]).Page(page)`}</code> pages as it
          did in 3.0.0, unordered.
        </li>
        <li>
          A <code>Filter</code> composed on the handle that sent orders gets no
          default later in the chain, even when the policy dropped every one of
          them, as a composed <code>Order</code> already did not.
        </li>
      </ul>
      <Callout tone="danger" title="A projected query that ran unordered can now be ordered">
        A guarded query over such a projection that sends no orders now comes
        back in the declared order, where it used to come back in the
        database&apos;s. Paging through it is stable if the default ends with a
        unique field.
      </Callout>

      <h2 id="cancellation-token">28. Every Async Terminal Takes a <code>CancellationToken</code></h2>
      <p>
        Since <strong>3.2.0</strong> every asynchronous terminal, guarded and
        unguarded, has overloads that take a <code>CancellationToken</code>:{" "}
        <Link href="/docs/extensions/to-list-async-filter"><code>ToListAsync</code></Link>{" "}
        and{" "}
        <Link href="/docs/extensions/to-list-async-dynamic-filter"><code>ToListAsyncDynamic</code></Link>{" "}
        with a <code>Filter</code>,{" "}
        <Link href="/docs/extensions/to-list-async-summary"><code>ToListAsync</code></Link>{" "}
        with a <code>Summary</code>, and{" "}
        <Link href="/docs/extensions/to-list-async-segment"><code>ToListAsync</code></Link>{" "}
        with a <code>Segment</code>. The token reaches the count and the read. The
        overloads sit beside the 3.1 signatures, which are unchanged, so code
        compiled against 3.1 still binds. That brings the extension methods to
        28. A reflection lookup by name alone finds more overloads than it did,
        and where it found one — <code>ToListAsyncDynamic</code>, on the
        extension class and on the guarded handle — it now finds several, so{" "}
        <code>Type.GetMethod</code> given only the name throws{" "}
        <code>AmbiguousMatchException</code>; pass the parameter types.
      </p>
      <Callout tone="danger" title="ToListAsync(filter, default) no longer compiles">
        <code>default</code> fits both <code>bool getQueryString</code> and the
        new <code>CancellationToken</code> overload, so the call is ambiguous
        (CS0121). So are <code>ToListAsyncDynamic(filter, default)</code> and{" "}
        <code>ToListAsync(summary, default)</code>, on a query and on the guarded
        handle alike. Write <code>false</code>, a token, or a named argument.
        <Code lang="csharp">{`await query.ToListAsync(filter, default);              // CS0121 since 3.2.0
await query.ToListAsync(filter, false);                // as 3.1 read it
await query.ToListAsync(filter, cancellationToken);    // the new overload`}</Code>
      </Callout>
      <Callout tone="warn" title="The dynamic and summary reads go through EF Core">
        <code>ToListAsyncDynamic</code> and the async <code>Summary</code> read
        through EF Core&apos;s <code>ToListAsync</code> instead of Dynamic
        LINQ&apos;s <code>ToDynamicListAsync</code>, which had no token to pass
        on, and the async <code>Summary</code> counts through{" "}
        <code>CountAsync</code> where it counted synchronously. So on an EF Core
        query a canceled token now reaches the database. The rows and the counts
        are the same. A provider that is not EF Core&apos;s keeps Dynamic
        LINQ&apos;s read, on the calling thread.
      </Callout>

      <h2 id="system-namespace">29. A Type in a Namespace That Starts with <code>System</code> Is Policed</h2>
      <p>
        The attribute walker does not descend into the framework&apos;s own
        types, which carry no policy attributes. Until <strong>3.2.0</strong>{" "}
        it took any namespace whose name started with <code>System</code> for
        the framework&apos;s, so an application namespace such as{" "}
        <code>SystemsCorp.Payroll</code> or <code>SystemX.Domain</code> got no
        policy beneath its types. A <code>[DwDenied]</code> field on such a type,
        reached through a member, was returned, filterable and sortable. Only{" "}
        <code>System</code> and the namespaces beneath it are the
        framework&apos;s now.
      </p>
      <Callout tone="danger" title="Fixed (security): an application namespace was read as the framework's">
        A guarded request that filtered on, sorted by or selected such a field
        ran on 3.1.0. It is now refused or dropped, as for any denied field.
      </Callout>

      <h2 id="unexpressible-path">30. Under <code>Strict</code>, a Path the Query Cannot Compute Is Refused</h2>
      <p>
        A member of a row&apos;s type is not always a value a database can
        produce. A shared type with two columns and a getter over them —{" "}
        <code>LocalizedText</code> with <code>Ar</code>, <code>En</code> and{" "}
        <code>IsEmpty</code> — gives two paths that translate and one that
        cannot. The policy has nothing to say about the third:{" "}
        <code>[DwNoWhere]</code> on <code>Name</code> matches that path and not
        the ones beneath it. So every check passed, and EF Core threw{" "}
        <code>InvalidOperationException</code> — a five-hundred where the strict
        tier promises a refusal, and the one place the tier answered a caller
        with neither an answer nor a refusal.
      </p>
      <p>
        Since <strong>3.3.0</strong> such a path is refused as an unknown name
        is: the clause&apos;s own code, <code>FieldPath</code>{" "}
        <code>&quot;*&quot;</code>, in every clause the database has to compute
        — a filter, an order, a grouping key, an aggregated field, and a filter
        or an order inside a <code>Segment</code>. It is refused only where the
        whole set of members a container can produce is known.
      </p>
      <p>
        <strong><code>Selects</code> is not one of them.</strong> A projection
        is the last thing the provider builds, and EF Core evaluates that one on
        the client when it cannot translate it, so{" "}
        <code>Selects = [&quot;Id&quot;, &quot;Name.IsEmpty&quot;]</code>{" "}
        returns the computed value exactly as it did before. Refusing it would
        take back a projection that has always worked.
      </p>
      <table>
        <thead>
          <tr><th>Source of the rows</th><th>Read from</th><th><code>Name.IsEmpty</code></th></tr>
        </thead>
        <tbody>
          <tr><td>An entity</td><td>the EF Core model: columns, shadow properties, owned and complex members, navigations</td><td>Refused</td></tr>
          <tr><td>A row a <code>Select</code> built before <code>ApplyPolicy</code></td><td>that initializer&apos;s own assignments, at every level, both branches of a conditional included</td><td>Refused</td></tr>
          <tr><td>…where the initializer assigns the member from something else: a method call, a captured value, a subquery, two branches building it two ways</td><td>nothing — the assignment is not one this shape reads</td><td>Left alone, as before</td></tr>
          <tr><td>…where the <code>Select</code> copies the member, <code>Name = role.Name</code></td><td>the model, beneath the member it copies</td><td>Refused</td></tr>
          <tr><td>Rows in memory</td><td>nothing — the getter runs</td><td>Runs, as before</td></tr>
          <tr><td>Anything beneath a column, converted or not</td><td>nothing — the converter decides</td><td>Left alone, as before</td></tr>
          <tr><td>A framework member: <code>Length</code>, <code>Year</code>, <code>HasValue</code></td><td>nothing — the provider translates it</td><td>Runs, as before</td></tr>
          <tr><td>A source the library cannot read</td><td>nothing</td><td>Left alone, as before</td></tr>
          <tr><td>A provider in front of EF Core: an expression expander, a decompiler</td><td>nothing — it rewrites what EF Core cannot translate</td><td>Left alone, as before</td></tr>
          <tr><td>A column only a subtype maps, queried through the base</td><td>the queried type&apos;s model, which is what EF Core translates against</td><td>Refused</td></tr>
          <tr><td>A projection a provider that is not EF Core&apos;s ran</td><td>nothing — its rules are its own</td><td>Left alone, as before</td></tr>
        </tbody>
      </table>
      <p>
        An anonymous type is left alone whole: EF Core follows each of its
        members to its argument, so no member of such a row is refused here.
        Since <strong>3.4.0</strong> a row or a member an application type&apos;s
        constructor builds with arguments has every member the constructor
        leaves unbound refused, and a clause on the member itself, because EF
        Core follows a member only through an
        initializer&apos;s binding; 3.3.0 left such a projection alone, and every
        clause on one failed inside the provider (point&nbsp;49). A projection is
        otherwise read only as far as its initializer can be read. An entity query names every
        producible member from the model; a projection
        names them only where each assignment is a nested initializer, a member
        copied from the entity, a value built and left empty, or a conditional
        over those — a null branch beside one of them included. A member
        assigned nothing but a null is left alone, like any assignment this
        shape cannot read. Past <code>MaxComplexDepth</code> — eight levels
        — it stops reading and stops speaking, and under <code>Strict</code>
        such a path still reaches the provider and still fails there, exactly as
        it did before 3.3.0.
      </p>
      <p>
        <strong>Left alone</strong> is not a promise that the path runs. The
        policy does not refuse it, so it behaves exactly as it does unguarded:{" "}
        <code>Name.IsEmpty</code> beneath a column mapped through a value
        converter still fails inside the provider, as it always has.
      </p>
      <p>
        An unmapped getter on the entity itself,{" "}
        <code>Display =&gt; $&quot;&#123;Code&#125;:&#123;Id&#125;&quot;</code>,
        is refused for the same reason. The convenience tier and a dry run are
        unchanged: both fail exactly as the unguarded query does, which is the
        provider&apos;s own error.
      </p>
      <Callout tone="warn" title="The rule is the model's">
        A member the model maps nowhere is one the database cannot compute, so
        the strict tier refuses it wherever the database has to. A member a
        translator inside EF Core computes without a mapping — a member
        translator plugin, a replaced query preprocessor — is refused with the
        rest: map it, or filter on the columns beneath it.
      </Callout>
      <p>
        A provider <em>in front of</em> EF Core is a different case, and is left
        alone. LinqKit&apos;s <code>AsExpandable()</code> and
        DelegateDecompiler&apos;s <code>Decompile()</code> exist to rewrite the
        members EF Core cannot translate, so a member they compute is one the
        query produces, over a projection and over an entity alike. The test is
        EF Core&apos;s own provider type, from EF Core&apos;s own assembly —
        every other provider is left alone for the same reason turned around: a
        host&apos;s own, registered through{" "}
        <code>ReplaceService&lt;IAsyncQueryProvider, …&gt;</code>, may rewrite or
        may pass straight through, the library cannot tell, and refusing on that
        guess would take back a query the rewriting host answers today. A row the
        library itself projected is read like any other: the core&apos;s typed{" "}
        <code>Select</code> null-guards every nested node it builds, and both
        branches of that guard are read, so composing <code>Select</code> and
        then filtering refuses what the bare handle refuses.
      </p>
      <p>
        The refusal raises no <code>[DwAudit]</code> event, for the reason an
        unknown name raises none: no field was read, and the refusal names none.{" "}
        <code>AuditRefusals</code> records it, and so does the trace. A
        simulation has no source, so <code>PolicySimulator</code> and{" "}
        <code>/simulate</code> cannot refuse such a path — they show the request
        running where the strict query refuses it.
      </p>

      <h2 id="last-trace-timing">31. <code>LastTrace</code> Is Set Before a Request Is Sanitized</h2>
      <p>
        Since <strong>3.3.0</strong>{" "}
        <code>PolicyQueryable&lt;T&gt;.LastTrace</code> carries the trace of a
        request that was refused. It used to be assigned after sanitizing
        returned, so a refusal left it holding the previous request&apos;s
        trace, or null on the first. A strict refusal names no field on purpose,
        and the trace is where the real path and the reason live, so this is
        what makes one readable. Code that read <code>LastTrace</code> after
        catching a <code>PolicyException</code> and expected the earlier
        request&apos;s trace reads this request&apos;s now.
      </p>

      <h2 id="configure-twice">32. <code>Configure</code> Takes the Same Posture Twice</h2>
      <p>
        Until <strong>3.3.0</strong> the first{" "}
        <code>DwPolicy.Configure</code> won and every later call threw, so an
        integration suite starting several{" "}
        <code>WebApplicationFactory</code> hosts over one composition root had
        to read <code>IsConfigured</code> first — a check-then-act two hosts
        starting at once can both pass. A second call asking for the posture
        already in force now does nothing and returns; one asking for a
        different posture still throws{" "}
        <code>InvalidOperationException</code>. The comparison happens inside
        the lock that does the configuring, so no caller needs a lock of its
        own.
      </p>
      <p>
        Compared: the tier, <code>DryRun</code>,{" "}
        <code>IncludeTraceInResult</code>, <code>AuditRefusals</code>,{" "}
        <code>HashSalt</code>, <code>StoreFailure</code>,{" "}
        <code>MaxSnapshotAge</code>, <code>RefreshInterval</code>, every cap
        value, the exposed entity catalogue with every name it answers to and
        the name each type is reported under, and the provider types in the
        order supplied. Writing a value&apos;s own default down is not a
        difference: the group floor, and <code>IncludeTraceInResult</code>{" "}
        written as the tier&apos;s own answer, are compared by the value that
        applies. Every other cap is compared as written. A type exposed under two names is reported under the last one,
        so two catalogues resolving every name alike are still refused when the
        order differs. Not compared, and not
        replaced: <code>TokenVault</code>, <code>Services</code> and the
        provider instances — a second host builds its own, and no two are ever
        the same reference.
      </p>
      <Callout tone="warn" title="A second host runs with the first host's vault, container and rule stores">
        In one test process that is what you want. Elsewhere, start a second
        host only if it is. <code>AddDwPolicies</code> also registers the
        posture in force rather than the instance it has just built, so a
        container resolving <code>DwPolicyOptions</code> after a second
        registration gets the first one&apos;s. Code that relied on the second
        call throwing no longer sees the exception.
      </Callout>

      <h2 id="audit-cap-refusal">33. The Audit Cap Refuses Like Any Other Field, Under <code>Strict</code></h2>
      <p>
        An audited field records one event per use, and the library refuses the
        query rather than dropping a record when{" "}
        <code>DwCaps.MaxAuditEvents</code> is reached — fail closed, because an
        access with nothing written down is the one outcome{" "}
        <code>[DwAudit]</code> exists to prevent. Until <strong>3.3.0</strong>{" "}
        that refusal carried <code>CapExceeded</code> and a{" "}
        <code>SourceOrigin</code> naming the cap, while a name matching nothing
        carried the ordinary field refusal and no origin.
      </p>
      <p>
        Two answers, and the difference told a caller that the name they had
        guessed is a real field <em>and</em> an audited one — the inference the
        strict tier exists to prevent, since an unknown name is never audited
        and never reaches the cap. Under <code>Strict</code>, outside a dry run,
        the cap now refuses with the same code, the same{" "}
        <code>FieldPath</code> <code>&quot;*&quot;</code> and the same absent
        origin as any other field refusal. The request still fails, the trace
        still records which refusal it really was, and{" "}
        <code>Convenience</code> and a dry run still answer{" "}
        <code>CapExceeded</code>. Code switching on <code>CapExceeded</code>{" "}
        under <code>Strict</code> sees the change.
      </p>

      <h2 id="strict-names-the-clause">34. Four More Refusals Name the Clause Under <code>Strict</code></h2>
      <p>
        A strict refusal names no field, and four did.{" "}
        <code>AmbiguousFieldName</code> told a caller that the name they wrote
        matches more than one field, which is to say at least one; it is refused
        as an unknown name is since <strong>3.3.0</strong>, with the ambiguity
        kept in the trace for the operator who has to fix the aliases.{" "}
        <code>AmbiguousGroupKey</code> reported the grouping key&apos;s
        canonical path — the column behind whatever alias the caller wrote — and
        an origin saying its values are transformed; it reports{" "}
        <code>&quot;*&quot;</code> and no origin.{" "}
        <code>TransformRequiresMaterialization</code> listed every transformed
        column on the type to a caller who named none of them.{" "}
        <code>MissingHashSalt</code> and <code>MissingTokenVault</code> named the
        masked field a deployment forgot to configure for. Those three report{" "}
        <code>&quot;*&quot;</code> and no origin;{" "}
        <code>TransformRequiresMaterialization</code> reports{" "}
        <code>&quot;*&quot;</code> and keeps an origin, which names the method
        and what to call instead rather than any field.
      </p>
      <p>
        All four are unchanged under <code>Convenience</code> and in a dry run —
        the posture&apos;s switch or the caller&apos;s — where the tier names
        fields anyway, and the refusal audit still records the real field, as it
        does for every refusal whose caller-facing path is{" "}
        <code>&quot;*&quot;</code>. Code switching on{" "}
        <code>AmbiguousFieldName</code> under <code>Strict</code>, or reading{" "}
        <code>FieldPath</code> off any of the four, sees the change.
      </p>

      <h2 id="nav-cap-alias">35. <code>MaxNavigationDepth</code> on a Name the Caller Wrote as One Token</h2>
      <p>
        The cap counts the canonical path, so an alias standing for a deep path
        was refused with <code>CapExceeded</code> and an origin stating that
        path&apos;s depth — where a name matching nothing got the clause&apos;s
        own refusal and no origin. Under <code>Strict</code> outside a dry run
        such a name is refused as an unknown name is since{" "}
        <strong>3.3.0</strong>. A caller who wrote the path themselves already
        knows its depth and still meets the cap, as every over-long request
        does, and the trace keeps the cap and the depth for the operator.
      </p>

      <h2 id="audit-unnamed-read">36. <code>[DwAudit]</code> Records a Read the Request Did Not Name</h2>
      <p>
        A request that sends no <code>Selects</code> receives the row. Until{" "}
        <strong>3.3.0</strong> only a field the request spelled out was
        recorded, so that caller read every audited member of the row with
        nothing written down — one token past a control whose whole purpose is
        to answer who read a field.
      </p>
      <p>
        Every audited member a projection the caller did not name hands back is
        now recorded for <code>Select</code>: the members the synthesized
        projection keeps where one is built, and every member the caller may
        select where none is, since the row then comes back whole. One event per
        query rather than one per row, and only for a field{" "}
        <code>[DwAudit]</code> names, so a type with nothing audited records
        nothing. A deployment already running the control sees more events than
        it did, and <code>DwCaps.MaxAuditEvents</code> — which refuses rather
        than dropping a record — can now be reached by traffic that did not
        reach it before. Raise the cap, or drain per request with{" "}
        <code>app.UseDwPolicyAudit()</code>.
      </p>

      <h2 id="beneath-framework-member">37. A Path Beneath a Framework-Typed Member Takes That Member&apos;s Policy</h2>
      <p>
        The attribute walk descends into an application&apos;s own types and
        nowhere else, so no attribute can be placed beneath a member the
        framework declares the type of. The pipeline validates such a path and
        the provider translates it all the same:{" "}
        <code>Salary.Value</code> and <code>Salary.HasValue</code> on a{" "}
        <code>decimal?</code>, <code>Secret.Length</code> on a{" "}
        <code>string</code>, <code>Born.Year</code> or{" "}
        <code>Born.Date.Year</code> on a <code>DateTime</code>,{" "}
        <code>Bag.Count</code> on a dictionary, and <code>Lines.Count</code> on
        an application&apos;s own collection class — the collection&apos;s own
        member, not an element&apos;s. No fragment named any of them, so each
        resolved as allowed.
      </p>
      <Callout tone="danger" title="Fixed (security): one segment past a denied member there was no policy at all">
        Until <strong>3.3.0</strong> a <code>[DwDenied] decimal?</code> was
        filtered on, sorted by, grouped by with its values as the group keys,
        aggregated as <code>MAX(Salary.Value)</code> and handed back by a
        dynamic projection, under <code>Strict</code>. A transformed member gave
        its stored value the same way, a <code>[DwAudit]</code> member was read
        with nothing recorded, a <code>[DwCost]</code> member cost the default,
        and a <code>[DwOperators]</code> restriction did not hold. The behaviour
        is in 3.2.0 and earlier, in both tiers.
      </Callout>
      <p>
        Such a path now takes every fragment of the member it reads, whichever
        provider supplied it — an attribute and a store rule on{" "}
        <code>Salary</code> both cover <code>Salary.Value</code>: the deny
        effects per feature, the <code>[DwOperators]</code> restriction
        (intersected), the <code>[DwCost]</code> weight and the audited
        features. It does not take what is said to the caller about the member:
        the alias, the required filter — a filter on{" "}
        <code>TenantId.Value</code> does not satisfy a{" "}
        <code>[DwRequireWhere]</code> on <code>TenantId</code> — the forced
        scope, and the descriptive facts. A rule naming the sub-path itself
        still applies alongside.
      </p>
      <p>
        One feature is one feature: <code>[DwNoWhere] Born</code> refuses{" "}
        <code>WHERE Born.Year</code> and still allows{" "}
        <code>GROUP BY Born.Year</code>. A member nothing denies is read beneath
        exactly as before, so <code>Name.Length</code> still runs. Where the
        member is transformed there is no member beneath it to apply the chain
        to, so <code>Select</code>, <code>Group</code> and{" "}
        <code>Aggregate</code> on the path are refused rather than answered with
        the stored value. And a member only a subtype of the navigated type
        declares is <em>not</em> such a path: <code>Zone.Parent</code>, where a
        subclass of Zone&apos;s type declares <code>Parent</code>, is decided by
        the fragments naming it, as before, so a grant of <code>Zone</code>{" "}
        under a <code>&quot;*&quot;</code> deny does not grant it.
      </p>
      <p>
        <strong>Who is affected:</strong> any deployment whose callers can name
        a path one segment beneath a denied, masked, audited, weighted or
        operator-restricted member. Such a request now behaves as it does on the
        member itself: a filter, a grouping or an aggregate on it is refused in
        both tiers, and a select or an order is refused under{" "}
        <code>Strict</code> and dropped under <code>Convenience</code>. Nothing
        to do, unless a caller relied on reading <code>Salary.Value</code>, in
        which case allow the member.
      </p>

      <h2 id="unwalked-transform">38. A Transformed Member No Path Reaches Is Transformed</h2>
      <p>
        The outbound walk transforms along the paths the policy names — the
        declared types, four segments deep — and a value can sit in the
        materialized rows where none of them goes. A{" "}
        <code>[DwMask]</code> member five segments down an included or in-memory
        graph (<code>B.C.D.E.Card</code>, while <code>B.C.D.Pin</code> four
        segments down was masked), a masked member only a subtype of the
        row&apos;s type declares (<code>Dog.Chip</code> on rows typed{" "}
        <code>Animal</code>, in memory or in a TPH hierarchy), a masked member
        of an object a dictionary holds, and the far side of a cycle each came
        back exactly as stored — with no <code>Selects</code>, with a navigation
        named whole in <code>Selects</code>, and in a dynamic projection holding
        a real object.
      </p>
      <Callout tone="danger" title="Fixed (security): default configuration, both tiers, at the default caps">
        No cap had to be raised and no option set. A column masked four segments
        down was returned in the clear five segments down, under{" "}
        <code>Strict</code>, until <strong>3.3.0</strong>.
      </Callout>
      <p>
        The rows are now also walked by run-time type, and a member that
        declares a transform attribute and was not transformed along a named
        path is transformed by its own attributes, exactly once — an object
        reached both ways is not transformed twice. Only members that declare a
        transform or an audit for <code>Select</code>, or that can lead to one,
        are read, so a navigation whose type can reach neither is never touched
        and a lazy loader behind it is not woken, and a model that declares
        neither anywhere pays for no second pass.
        The transform is the member&apos;s own attributes: no rule can speak to
        such a member, since no path names it, which is the same answer as
        &quot;no runtime rule can unmask a field&quot;, and a resolver built
        over no <code>AttributePolicyProvider</code> reads no attribute here
        either. It runs in a dry run, as transforms always have, and the trace
        records the path with its stages and the note{" "}
        <code>(declared on the member; no path of the policy names it)</code>.
      </p>
      <p>
        <strong>Who is affected:</strong> results that used to carry stored
        values now carry transformed ones, which is the point of the fix and a
        change to what a caller receives. A transformed member with no setter
        there now fails the query with <code>InvalidOperationException</code>,
        as one along a named path always has: give the member a setter, or
        project into a type that has one. A member typed <code>object</code>, or
        a collection that is not generic, still says nothing about what it holds
        and is not read into.
      </p>

      <h2 id="depth-limit-cycle">39. A Forced Scope on a Type First Met at the Depth Limit Applies</h2>
      <p>
        The attribute walk leaves out what is meaningless around a cycle: a
        forced scope, a required filter and an alias on a type reached from
        itself. It returned at its depth limit with the type still marked as
        being inside it, so a type <em>first</em> met at the fourth segment read
        as a cycle wherever it was met again in the same walk — and the three
        were then left out of a shorter path reaching that type directly.
      </p>
      <Callout tone="danger" title="Fixed (security): which member was declared first decided whether a tenant scope applied">
        Two members of one type, one reached at the depth limit and one
        directly, and the order the properties were declared in decided whether
        the <code>[DwForceWhere]</code> on the navigated type reached the
        shorter path. Until <strong>3.3.0</strong>.
      </Callout>
      <p>
        The scope, the requirement and the alias now apply on every path within
        four segments that is not around a cycle, as the documentation always
        said they did.
      </p>
      <p>
        <strong>Who is affected:</strong> a query that ran unscoped is now
        scoped, so it returns fewer rows; a{" "}
        <code>[DwRequireWhere]</code> that was never demanded may now be
        demanded, with <code>RequiredFilterMissing</code>; and a member that was
        reachable only by its real path now also answers to its{" "}
        <code>[DwAlias]</code>. Check a model that declares any of the three on
        a type reached both at four segments and nearer.
      </p>

      <h2 id="past-the-walk">40. Paths Past Four Segments When <code>MaxNavigationDepth</code> Is Raised</h2>
      <p>
        <code>Caps.MaxNavigationDepth</code> defaults to <strong>4</strong>, the
        depth the attribute walk reads to, and a host may raise it. A request
        could then name a path of five or more segments, which no attribute
        fragment reached, so a <code>[DwDenied]</code> member at segment five
        was filtered on, grouped by and returned, under <code>Strict</code>.
        Default configuration was never exposed to this one.
      </p>
      <p>
        The attributes of the member at the end of such a path are read directly
        now: the deny family, <code>[DwOperators]</code>, the transform stages,{" "}
        <code>[DwCost]</code>, <code>[DwAudit]</code>,{" "}
        <code>[DwDescribe]</code> and allowed values. What is declared about the
        queried entity itself is not read there, as it is not around a cycle:{" "}
        <code>[DwAlias]</code>, <code>[DwRequireWhere]</code>,{" "}
        <code>[DwForceWhere]</code>. Only a resolver that reads attributes does
        this, which every resolver <code>DwPolicy.Configure</code> builds does.
      </p>
      <p>
        A transformed member there is still a member, so a row that carries it
        carries it transformed: <code>Selects</code> naming it returns it
        transformed, in a typed projection and in a generated row alike, because
        the chains of the members a projection names past the walk are handed to
        the outbound walk beside the type&apos;s own list. A grouping key and an
        aggregated field are columns of a generated row, which a summary&apos;s
        own transform finds by that list, and the list stops at four segments,
        so those two are refused with <code>FieldDeniedForGroup</code> and{" "}
        <code>FieldDeniedForAggregate</code>. Filtering and ordering run on the
        stored value, as at any depth.
      </p>
      <p>
        <strong>Who is affected:</strong> only a deployment that raised the cap.
        A request naming a denied member past four segments is refused where it
        ran, and one naming a transformed member past four segments receives the
        transformed value where it received the stored one.
      </p>

      <h2 id="page-offset-overflow">41. A Page Number Whose Offset Passes <code>Int32</code> Is an Empty Page</h2>
      <p>
        The offset a page skips is{" "}
        <code>(PageNumber - 1) * PageSize</code>, and it was worked out in 32
        bits. For a large enough page number the product wrapped: a negative
        offset is an error on SQL Server and PostgreSQL, so the request became a
        five-hundred, and the first page again on SQLite and in memory, so a
        page far past the last row returned rows.
      </p>
      <p>
        It is worked out in 64 bits and held to <code>int.MaxValue</code> now,
        in <code>Page</code> and in the three summary methods, guarded or not.
        A page past the last row is an empty page however far past it is, as it
        always was for a page number that did not wrap.
      </p>
      <p>
        <strong>Who is affected:</strong> any endpoint that passes a page number
        through from a caller. The policy layer caps <code>PageSize</code>{" "}
        through <code>MaxPageSize</code> and never <code>PageNumber</code>, so a
        guarded query took the same path. Code that treated the five-hundred as
        the signal for an out-of-range page now gets an empty page instead.
      </p>

      <h2 id="unmaterialized-unnamed-transform">42. A Query You Run Yourself Is Refused Where Only an Unnamed Member Is Transformed</h2>
      <p>
        <code>SelectDynamic</code>, <code>Group</code>,{" "}
        <code>FilterDynamic</code> and <code>Summary</code> on the guarded
        handle hand back a query for the caller to run, which the library never
        sees materialized. They are refused with{" "}
        <code>TransformRequiresMaterialization</code> on a type whose values are
        transformed on the way out, because nothing would apply the transform to
        the rows the caller reads.
      </p>
      <Callout tone="danger" title="Fixed (security): a type transformed only off the named paths was handed its query">
        Whether a type is one was read from the paths the policy names. A type
        whose only transforms sit off them — on a member only a subtype
        declares, one five segments down, one of an object a dictionary holds —
        got the query, and its rows exactly as stored: the same gap the outbound
        walk&apos;s second pass closed for the terminals (point&nbsp;38), one
        method call away from them. Until <strong>3.3.0</strong>.
      </Callout>
      <p>
        The refusal now asks what a row of the type can hold as well — any
        transform attribute anywhere in what the type can reach — which only a
        resolver that reads attributes is asked. With no named column to list it
        names the clause: <code>FieldPath</code> is{" "}
        <code>&quot;*&quot;</code> in both tiers, where under{" "}
        <code>Convenience</code> it otherwise lists the transformed columns. The
        origin, which names the method and what to call instead, is unchanged. A
        type nothing transforms anywhere still gets its query.
      </p>
      <p>
        <strong>Who is affected:</strong> a caller that composed one of those
        four methods on such a type receives a refusal where it received a
        query. Materialize through <code>ToListDynamic</code> or{" "}
        <code>ToList(Summary)</code>, which transform the rows, or leave the
        policy deliberately with <code>AsUnguardedQueryable()</code>.
      </p>

      <h2 id="unnamed-audit">43. <code>[DwAudit]</code> Records a Member No Path Names</h2>
      <p>
        Point&nbsp;36 closed the read a request did not spell out. This closes
        the read the policy has no path for at all. The gate records a use by
        path, before the query runs, and a member only a subtype of the
        row&apos;s type declares, or one past the four segments the attribute
        walk reads, has no path it could ask about — so, handed back inside a
        row returned whole or a navigation kept whole, it was read with nothing
        written down.
      </p>
      <Callout tone="danger" title="Fixed (security): default configuration, both tiers">
        In a probe with four audited members, two were recorded: the
        subtype&apos;s and the one at segment five were not. It is the same gap
        the outbound walk&apos;s second pass closed for transforms
        (point&nbsp;38), and the pass that finds those members finds these.
      </Callout>
      <p>
        That pass now reports each audited member it meets where the policy
        names no path to it, and the terminal records it: one{" "}
        <code>DwAuditEvent</code> per path per query, not per row, with{" "}
        <code>Feature</code> <code>Select</code>, <code>Effect</code>{" "}
        <code>Mask</code> where the member is transformed as well and{" "}
        <code>Allow</code> otherwise, <code>EntityType</code> the queried
        type&apos;s full name, and <code>FieldPath</code> the path through the
        rows — <code>B.C.D.E.Five</code>, or <code>Hidden</code> for a
        subtype&apos;s member at the root.
      </p>
      <ul>
        <li>
          Only a member its own <code>[DwAudit]</code> audits for{" "}
          <code>Select</code>, and only where the projection carries it: a
          member the projection left out is not a read.
        </li>
        <li>
          A member the declared types hold within four segments is the
          gate&apos;s and is left to it, and so is a path the projection spells
          out however long it is. Neither is recorded twice.
        </li>
        <li>
          Recorded in a dry run too, as every audited use is, and read only by a
          resolver that reads attributes. A model that declares neither an audit
          for <code>Select</code> nor a transform anywhere pays for no second
          pass.
        </li>
        <li>
          At <code>DwCaps.MaxAuditEvents</code> it fails closed as the gate
          does, and the rows are withheld: under <code>Strict</code> outside a
          dry run the clause&apos;s own refusal with <code>FieldPath</code>{" "}
          <code>&quot;*&quot;</code> — <code>FieldDeniedForSegment</code> inside
          a segment — and <code>CapExceeded</code> otherwise, whose origin names
          the cap and the undrained buffer.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> a deployment already running the
        control sees more events for models with such members, and{" "}
        <code>MaxAuditEvents</code> can be reached by traffic that did not reach
        it before. Raise the cap, or drain per request with{" "}
        <code>app.UseDwPolicyAudit()</code>.
      </p>

      <h2 id="number-values">44. A <code>Number</code> Value Is Read the Way the Parser Reads It</h2>
      <p>
        The predicate builder writes a <code>DataType.Number</code> value into the
        generated expression unquoted, exactly as sent, and validation checked it
        with <code>byte</code> / <code>short</code> / <code>int</code> /{" "}
        <code>long</code> / <code>float</code> / <code>double</code> /{" "}
        <code>decimal</code> <code>TryParse</code> in the host&apos;s culture. The
        two disagreed.
      </p>
      <Callout tone="danger" title="Fixed: a malformed number was a five-hundred, and a host's culture decided">
        <code>&quot;1,000&quot;</code>, <code>&quot;5-&quot;</code>,{" "}
        <code>&quot;+5&quot;</code>, <code>&quot;.5&quot;</code>,{" "}
        <code>&quot;5.&quot;</code>, <code>&quot;-.5&quot;</code>,{" "}
        <code>&quot;1.e5&quot;</code>, <code>&quot;NaN&quot;</code>,{" "}
        <code>&quot;Infinity&quot;</code>, <code>&quot;-Infinity&quot;</code> and
        an integer past <code>UInt64</code> — or below <code>Int64</code> when
        negative — all passed validation and then threw{" "}
        <code>System.Linq.Dynamic.Core.Exceptions.ParseException</code> when the
        query was built, which a host maps to a server error.{" "}
        <code>&quot;1,5&quot;</code> passed on a German host and was refused on an
        English one. And <code>&quot;NaN&quot;</code> and{" "}
        <code>&quot;Infinity&quot;</code> were written into the expression as
        identifiers, so on a type with a member of that name the condition
        compared two columns instead of filtering. Until{" "}
        <strong>3.3.0</strong>.
      </Callout>
      <p>
        A value is read in two steps now. First the parser&apos;s own grammar, in
        the invariant culture and ASCII digits only: optional white space, an
        optional minus, digits, an optional fraction — a point with a digit on
        both sides — and an optional exponent. No leading plus, no thousands
        separator, no trailing sign, no parentheses, no <code>NaN</code> and no{" "}
        <code>Infinity</code>. An integer must fit <code>UInt64</code>, or{" "}
        <code>Int64</code> when negative; a real has no bound, so{" "}
        <code>1e400</code> still reads as infinity. A suffix (<code>5L</code>,{" "}
        <code>5m</code>), hex and <code>- 5</code> are refused as they always
        were, though the parser would read them.
      </p>
      <p>
        Then, in a <code>Where</code> condition and for the operators that write
        the value into a comparison — <code>Equal</code>, <code>NotEqual</code>,{" "}
        <code>In</code>, <code>NotIn</code>, the four orderings,{" "}
        <code>Between</code> and <code>NotBetween</code> — the literal has to
        compare with the member the condition names. The parser itself is asked,
        against the member&apos;s declared type, so these are refused where the
        parser used to throw:
      </p>
      <ul>
        <li>
          a literal written with a point and no exponent (<code>1.5</code>) on a{" "}
          <em>nullable</em> integral member (<code>int?</code>,{" "}
          <code>long?</code>, …). A non-nullable <code>int</code> still takes{" "}
          <code>1.5</code>, exactly as before;
        </li>
        <li>
          an exponent form (<code>1e5</code>, <code>1E-7</code>) on{" "}
          <code>decimal</code> or <code>decimal?</code>, and a real with more
          digits than a <code>decimal</code> holds;
        </li>
        <li>
          an integer above <code>Int64.MaxValue</code> on a signed integral
          member: it reads as a <code>ulong</code>, which none of them converts
          to;
        </li>
        <li>a negative number on <code>ulong</code> or <code>ulong?</code>;</li>
        <li>
          any number on a <code>string</code>, <code>bool</code>,{" "}
          <code>Guid</code>, <code>DateTime</code> or <code>char</code> member, or
          on a collection of simple values such as <code>List&lt;int&gt;</code>;
        </li>
        <li>a nullable enum under an ordering operator — equality still works.</li>
      </ul>
      <p>
        A <code>Having</code> condition reads the grammar and stops there: an
        alias names an aggregate, so there is no member type to ask the parser
        about. Every refusal is <code>LogicException</code> with{" "}
        <code>InvalidFormat</code>, and it is the same in both policy tiers — a
        denied field is still <code>FieldDeniedForWhere</code> before any value is
        read. Nothing that ran before is refused now: every value refused is one
        the parser refused.
      </p>
      <Callout tone="warn" title="JSON.stringify writes small numbers in exponent form">
        JavaScript&apos;s <code>JSON.stringify(0.0000001)</code> is{" "}
        <code>1e-7</code>, which a <code>decimal</code> member refuses. Send it as
        the string <code>&quot;0.0000001&quot;</code>.
      </Callout>
      <p>
        <strong>Who is affected:</strong> an endpoint that passed a number through
        from a caller and mapped <code>ParseException</code> to a{" "}
        <code>500</code> now gets a <code>LogicException</code> and a{" "}
        <code>400</code>, which is what it always should have been. A client
        sending a locale-formatted number — a comma decimal separator, a thousands
        separator — is refused on every host instead of working on some. A number
        a C# caller puts in <code>Values</code> is still written in the invariant
        culture and is unaffected, except that <code>double.NaN</code> is now{" "}
        <code>InvalidFormat</code>. See{" "}
        <Link href="/docs/enums/data-type#number-values"><code>DataType</code> → Number values</Link>.
      </p>

      <h2 id="null-entries">45. A <code>null</code> Entry in a Request&apos;s List Is a Malformed Request</h2>
      <p>
        A request body can say <code>{`"conditions": [null]`}</code>,{" "}
        <code>{`"subConditionGroups": [null]`}</code>,{" "}
        <code>{`"conditionSets": [null]`}</code>,{" "}
        <code>{`"orders": [null]`}</code>,{" "}
        <code>{`"aggregateBy": [null]`}</code> or{" "}
        <code>{`"selects": [null]`}</code>. Nothing read a list expecting that.
      </p>
      <Callout tone="danger" title="Fixed: a malformed body surfaced as a server error">
        The null surfaced wherever it was first touched: a{" "}
        <code>NullReferenceException</code> from the sort-order check, from the
        ordering, or — under a policy — from inside the copy the sanitizer takes
        before it reads anything; and an <code>ArgumentNullException</code> for
        a null aggregate (parameter <code>&quot;aggregate&quot;</code>), a null
        summary order (parameter <code>&quot;order&quot;</code>) and, from the
        name lookup, a null or blank <code>Selects</code> entry (parameter{" "}
        <code>&quot;name&quot;</code>). A
        host maps those to a five-hundred, for a request that was simply
        malformed. Until <strong>3.3.0</strong>.
      </Callout>
      <p>
        Each is a <code>LogicException</code> now:{" "}
        <code>ListOf[Conditions]MustNotHasNullEntry</code>,{" "}
        <code>ListOf[SubConditionGroups]MustNotHasNullEntry</code>,{" "}
        <code>ListOf[ConditionSets]MustNotHasNullEntry</code>,{" "}
        <code>ListOf[Orders]MustNotHasNullEntry</code> and{" "}
        <code>ListOf[AggregateBy]MustNotHasNullEntry</code>. A{" "}
        <code>Selects</code> entry that is null <em>or</em> blank — empty or white
        space — is <code>ConditionMustHasValidFieldName</code>, the refusal a null
        or blank <code>GroupBy.Fields</code> entry has always had.
      </p>
      <p>
        The walk runs in every method that takes a shape, before anything else
        reads the lists, with or without a policy, in both tiers, sync and async:
        the composables <code>Where(ConditionGroup)</code>,{" "}
        <code>Order(List&lt;OrderBy&gt;)</code>, <code>Select</code>,{" "}
        <code>SelectDynamic</code>, <code>Group</code> and <code>Summary</code>,
        and every terminal for a <code>Filter</code>, a <code>Segment</code> and a{" "}
        <code>Summary</code>. <code>Filter</code> and{" "}
        <code>FilterDynamic</code> compose <code>Where</code>,{" "}
        <code>Order</code> and <code>Select</code>, so each list is walked as its
        clause is reached. Under <code>ApplyPolicy</code> it runs at the top of
        the sanitizer, before the caps and before the gate: it is about the
        request&apos;s shape, not a policy decision.
      </p>
      <ul>
        <li>
          A list that is itself <code>null</code> still means what it meant — most
          readers read it as empty.
        </li>
        <li>
          A <code>ConditionSet</code> whose <code>ConditionGroup</code> is null is
          still <code>ArgumentNullException</code>. A null{" "}
          <code>Summary.GroupBy</code> was one too, until <strong>3.5.0</strong>{" "}
          refused it as an empty grouping is refused (point&nbsp;55).
        </li>
        <li>
          A null element inside <code>Condition.Values</code> still reads as the
          empty string: <code>Text</code> and <code>Enum</code> compare with it,
          and every other data type refuses it with <code>InvalidFormat</code>.
        </li>
        <li>
          <code>Filter.Clone()</code>, <code>Segment.Clone()</code> and{" "}
          <code>Summary.Clone()</code> copy a null entry as a null entry instead
          of throwing <code>NullReferenceException</code>, so the refusal belongs
          to the method that runs the request and reads the same for a copy.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> any endpoint binding a request body it
        does not validate itself. Such a body used to produce a{" "}
        <code>500</code> and now produces a <code>LogicException</code>, which
        middleware written for this library already maps to a{" "}
        <code>400</code>. Code matching on <code>NullReferenceException</code> or
        on the <code>ArgumentNullException</code> parameter names{" "}
        <code>&quot;name&quot;</code>, <code>&quot;order&quot;</code> or{" "}
        <code>&quot;aggregate&quot;</code> to detect this needs updating. See{" "}
        <Link href="/docs/errors">Error Codes Reference</Link>.
      </p>

      <h2 id="purpose-page-caps">46. A Declared Purpose Can Carry Page Caps of Its Own</h2>
      <p>
        <code>MaxPageSize</code> and <code>DefaultPageSize</code> bound what one
        response carries, and a deployment sets them for its screens. An export
        or a report read the same rows under the same field policy and was held
        to the same page: it stopped at the first page, or walked the rest one
        page at a time — a statement and a count per page, and no single
        snapshot of the data.
      </p>
      <p>
        Since <strong>3.4.0</strong>{" "}
        <Link href="/docs/policies/configuration#purposes"><code>DwCaps.Purposes</code></Link>{" "}
        gives a declared purpose page caps of its own. It is a{" "}
        <code>DwPurposeCaps</code>, an{" "}
        <code>IDictionary&lt;string, DwPageCaps&gt;</code>, and a{" "}
        <code>DwPageCaps</code> holds <code>int? MaxPageSize</code> and{" "}
        <code>int? DefaultPageSize</code>. A query runs under them when its{" "}
        <code>DwPolicyContext.Purpose</code> names that purpose, trimmed and
        compared without regard to letter case, as a purpose-bound rule matches.
      </p>
      <Code lang="csharp">{`// appsettings: "Caps": { "MaxPageSize": 1000, "DefaultPageSize": 100,
//   "Purposes": { "excel": { "MaxPageSize": 10000, "DefaultPageSize": 10000 } } }

context.Purpose = "excel";                       // before the read, set by the host
FilterResult<TenantRow> file = await rows
    .ApplyPolicy(context)
    .ToListAsync(filter, cancellationToken);     // one statement, up to 10,000 rows
bool truncated = file.TotalCount > file.Data.Count;`}</Code>
      <ul>
        <li>
          A context naming no purpose, or one no entry names, runs under the
          deployment&apos;s caps, so a read that forgets to declare itself is
          bounded like a screen&apos;s.
        </li>
        <li>
          A value left null takes the deployment&apos;s cap. A value set is at
          least 1, so no purpose can switch a bound off, and the default page
          a purpose runs under is bounded by the maximum it runs under.
        </li>
        <li>
          Only the two page caps are replaced. A page above the purpose&apos;s
          maximum is refused with <code>CapExceeded</code>, in both tiers, never
          trimmed: <code>ToList</code> and <code>ToListAsync</code>, typed and
          dynamic, a <code>Summary</code>&apos;s page, a <code>Segment</code>&apos;s
          page and the composable <code>Page(PageBy)</code>.
        </li>
        <li>
          It binds from <code>Caps:Purposes:&lt;name&gt;:MaxPageSize</code> and{" "}
          <code>:DefaultPageSize</code>, where any other key refuses to start,
          freezes with the posture, and is compared by the caps that apply when{" "}
          <code>DwPolicy.Configure</code> is called again.
        </li>
      </ul>
      <Callout tone="warn" title="The purpose is the host's statement, never the caller's">
        A request that could name its own purpose could name its own page caps,
        and whatever purpose-bound grants exist. Set it in the endpoint that
        serves the export; never bind it from a request header, a query string
        or a body.
      </Callout>
      <p>
        <strong>Who is affected:</strong> nobody who declares no purpose. A
        second <code>DwPolicy.Configure</code> declaring a purpose the first did
        not, with caps that differ from the deployment&apos;s, asks for a
        different posture and is refused.
      </p>

      <h2 id="purpose-trimmed">47. A Context Stores Its Purpose Trimmed</h2>
      <p>
        Setting <code>DwPolicyContext.Purpose</code> stores the value trimmed,
        and a null, empty or blank value is stored as null. A rule&apos;s purpose
        was already trimmed where the rule is built, and both compare without
        regard to letter case, so a context declaring{" "}
        <code>&quot; export &quot;</code> now matches a purpose-bound rule for{" "}
        <code>export</code> — it used to match none — and means to a rule what it
        means to a purpose&apos;s page caps (point&nbsp;46).
      </p>
      <p>
        <strong>Who is affected:</strong> a host that set a purpose with
        surrounding spaces: its purpose-bound rules apply to it now. A blank
        purpose reads back as null.
      </p>

      <h2 id="struct-parts">48. The Parts of a Struct Take the Struct Member&apos;s Policy</h2>
      <p>
        A path beneath a member whose type is an application&apos;s own struct —
        a value type outside the <code>System</code> namespaces — or a
        collection of them takes that member&apos;s policy, as a path beneath a
        framework-typed member has since 3.3.0 (point&nbsp;37). A struct is a
        value, not a navigation. The attribute walk read one as a navigation
        whose members are separate fields, so a denial of the struct reached
        none of them.
      </p>
      <Callout tone="danger" title="Fixed (security): a denied struct's parts had no policy">
        With <code>[DwDenied]</code> on an <code>Iban</code> struct,{" "}
        <code>Iban.Number</code> was filtered on — a test for a guessed value —
        sorted by, grouped by with its values as the group keys and handed back
        by a dynamic projection, under <code>Strict</code>. Until{" "}
        <strong>3.4.0</strong>, in both tiers.
      </Callout>
      <ul>
        <li>
          Taken from the struct member, from every provider, attributes and rules
          alike: its deny effects per feature, its <code>[DwOperators]</code>{" "}
          restriction (intersected with the path&apos;s own), its{" "}
          <code>[DwCost]</code> weight and its audited features. Not taken: its
          alias, required filter, forced scope and descriptive facts, which come
          from the path&apos;s own member.
        </li>
        <li>
          The path&apos;s own attributes still apply beside the struct
          member&apos;s (<code>[DwNoOrder]</code> on <code>LocalizedText.En</code>),
          and precedence decides as usual: a rule allowing{" "}
          <code>Soft.Number</code> replaces an overridable deny on{" "}
          <code>Soft</code>, and no rule replaces a sealed{" "}
          <code>[DwDenied]</code> on the struct.
        </li>
        <li>
          Every struct on the path decides it: <code>Card.Inner.Ar</code> takes{" "}
          <code>Card</code>&apos;s and <code>Inner</code>&apos;s policy. A struct
          inside a class navigation counts (<code>Owner.Name.Ar</code> takes{" "}
          <code>Owner.Name</code>&apos;s); the class itself does not, so a denial
          of <code>Customer</code> still denies only that path.
        </li>
        <li>
          A struct member that is itself transformed refuses <code>Select</code>,{" "}
          <code>Group</code> and <code>Aggregate</code> on its parts; a part that
          declares its own transform is transformed as any member is.
        </li>
        <li>
          Past the attribute walk&apos;s depth the attributes of each struct the
          path passes through, and of the path&apos;s own member, are read
          directly.
        </li>
        <li>
          <code>PolicyResolver.Explain</code> names the struct member&apos;s
          attribute as <code>DecidedBy</code>, and{" "}
          <code>PolicySchemaBuilder.Describe</code> (<code>POST /schema</code>)
          reports each part with its struct member&apos;s denials.
        </li>
      </ul>
      <Code lang="csharp">{`// Name.Ar and Name.En: FieldDeniedForWhere, and FieldDeniedForOrder under Strict; still selectable
[DwNoWhere, DwNoOrder]
public LocalizedText Name { get; set; }`}</Code>
      <Callout tone="note" title="A nullable struct too">
        A member declared <code>Iban?</code> is named through{" "}
        <code>Value</code> — <code>Iban.Value.Number</code> — and since 3.4.0
        the policy reads such a path as it names it, <code>Iban.Number</code>,
        so the same rules hold there (point&nbsp;53).
      </Callout>
      <Callout tone="warn" title="A filter on the whole struct fails in the builder">
        A condition whose field is the struct itself — <code>Name</code>, not{" "}
        <code>Name.Ar</code> — fails with <code>InvalidOperationException</code>{" "}
        (&quot;The binary operator NotEqual is not defined for the types
        &apos;…&apos; and &apos;System.Object&apos;.&quot;), guarded or not, in
        both tiers. <code>[DwNoWhere]</code> on the member turns it into a
        refusal.
      </Callout>
      <p>
        <strong>Who is affected:</strong> a caller that filtered, sorted, grouped
        or selected a part of a denied, restricted, weighted or audited struct
        member is refused, dropped, charged or recorded now, as for the member
        itself: a filter, a grouping or an aggregate on a denied part is refused
        in both tiers, and a select or an order is refused under{" "}
        <code>Strict</code> and dropped under <code>Convenience</code>.
      </p>

      <h2 id="constructed-member">49. Under <code>Strict</code>, a Path Through a Member a Constructor Builds Is Refused</h2>
      <p>
        EF Core follows a member only through an initializer&apos;s binding.{" "}
        <code>new LocalizedText(t.NameAr, t.NameEn).Ar</code> cannot be
        translated, while{" "}
        <code>new LocalizedText &#123; Ar = t.NameAr, En = t.NameEn &#125;.Ar</code>{" "}
        is <code>t.NameAr</code> and translates to the column. Point&nbsp;30 left a
        projection built with a constructor with arguments alone, reading it as
        saying nothing about which member each value sets.
      </p>
      <Callout tone="danger" title="Fixed: a five-hundred where the strict tier promises a refusal">
        A filter, an order, a grouping key, an aggregated field or a segment
        condition naming <code>Name.Ar</code> over{" "}
        <code>new LocalizedText(t.NameAr, t.NameEn)</code> passed every check the
        policy made, and EF Core threw <code>InvalidOperationException</code>{" "}
        (&quot;could not be translated&quot;). Until <strong>3.4.0</strong>.
      </Callout>
      <p>
        Under <code>Strict</code>, outside a dry run, such a path is now refused
        as an unknown name is: the clause&apos;s own <code>FieldDeniedFor*</code>{" "}
        code and <code>FieldPath</code> <code>&quot;*&quot;</code>, and the trace
        records{" "}
        <code>the member exists on the type and the query cannot compute it, so it is refused as an unknown name is</code>.
      </p>
      <ul>
        <li>
          A row built by its own constructor, a positional record row
          (<code>Select(t =&gt; new TenantRecord(t.Id, t.NameAr))</code>), has
          every member a clause names refused; an unfiltered, unsorted read of it
          still works.
        </li>
        <li>
          A clause on the constructed member itself,{" "}
          <code>ORDER BY Name</code>, is refused too: EF Core can neither order
          by nor compare a value it would have to build on the client. It can
          still be selected.
        </li>
        <li>
          A constructor with an initializer beside it
          (<code>new Money(t.Amount) &#123; Currency = t.Currency &#125;</code>): a
          member the initializer binds (<code>Money.Currency</code>) stays usable,
          and a member left to the constructor (<code>Money.Amount</code>) is
          refused.
        </li>
        <li>
          A conditional: a constructor in either branch refuses what that branch
          leaves unbound, whatever the other branch binds, because EF Core reads
          the member through both.
        </li>
        <li>
          Left alone, as before: an anonymous type, whose constructor names its
          members; the framework&apos;s own types
          (<code>new DateTime(y, 1, 1)</code>), which a provider may translate; a
          collection; a type the EF Core model stores as a column on any entity,
          through a value converter or as a spatial point; a projection with no EF
          Core entity behind it; a provider that is not EF Core&apos;s own; rows
          in memory; the convenience tier and a dry run, which fail as the
          unguarded query does.
        </li>
        <li>
          A selection through such a member still works: EF Core evaluates the
          last projection on the client.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> no query that ran — each refused
        request failed inside the provider before. To make the parts usable,
        build the member with an initializer.
      </p>

      <h2 id="typed-struct-select">50. A Typed Selection Through a Struct Returns Its Values</h2>
      <p>
        The typed projection —{" "}
        <Link href="/docs/extensions/select"><code>Select&lt;T&gt;</code></Link>, and
        a <code>Filter</code>&apos;s or a <code>Segment</code>&apos;s{" "}
        <code>Selects</code> on the typed terminals — skipped every value-typed
        member a path went beneath.
      </p>
      <Callout tone="danger" title="Fixed: a struct's part came back as its default">
        <code>Select([&quot;Name.Ar&quot;])</code> over a{" "}
        <code>LocalizedText</code> struct returned the struct&apos;s default, an
        empty name, with nothing refused, guarded or not. Until{" "}
        <strong>3.4.0</strong>.
      </Callout>
      <p>
        An application&apos;s own struct is built member by member now, as a
        class navigation is: the row carries what was named and nothing beside
        it, so <code>Name.En</code> keeps its default when only{" "}
        <code>Name.Ar</code> is named. Nested structs are built level by level, a
        collection inside a struct is carried, and the struct is read with a
        plain member access, so it works on EF Core, through the
        projection&apos;s initializer or evaluated on the client, and in memory.
        A nullable struct is named through <code>Value</code>{" "}
        (<code>Alias.Value.Ar</code>), as the path validator reads it, and built
        where it has a value; <code>Alias.Value</code> named whole, or{" "}
        <code>Alias.HasValue</code> alone, leaves it unbound.
      </p>
      <ul>
        <li>
          Still unbound: a class navigation inside a struct, whose siblings are
          built; a struct in which nothing named can be set; and a path beneath a
          framework-typed member (<code>Born.Year</code>,{" "}
          <code>Code.Length</code>) — a typed row cannot hold the year apart from
          the date, and binding the date whole would return more than the path
          names. The dynamic terminals carry such a path as it is named.
        </li>
        <li>
          A projection the policy synthesizes for a request with no{" "}
          <code>Selects</code> narrows a member holding an application&apos;s own
          struct with a denied member, held directly or in a list, any type a list
          can be assigned to, or an array, as it narrows a class: the allowed
          members come back and the denied one does not. It used to read a struct
          as a type the core cannot build and leave it out whole —{" "}
          <code>left out whole: the core cannot build &apos;…&apos;, which it narrows into</code>{" "}
          — so the allowed members came back empty. A nullable struct, or structs
          in a collection of another shape, are still left out whole.
        </li>
      </ul>
      <p>
        A guarded selection through a struct carries only what was named. The
        gate added the key, <code>Id</code>, of every node a selected path
        passes through, since the builder adds a class&apos;s key, and read a
        struct as one: <code>DeniedBy.Value.Why</code> came back with the
        struct&apos;s <code>Id</code> beside it, typed and dynamic, and a struct
        whose <code>Id</code> is denied had a selection of its other members
        refused and was left out of a synthesized projection. Neither builder
        adds a struct&apos;s key, so neither does the gate.
      </p>
      <p>
        <strong>Who is affected:</strong> a typed query naming a path beneath a
        struct receives the values instead of defaults, a guarded query with
        no <code>Selects</code> over a row holding such a struct receives its
        allowed members instead of an empty struct, and a guarded selection
        through a struct holding an <code>Id</code> no longer receives that key
        unless it names it.
      </p>

      <h2 id="struct-collection-select">51. A Typed Selection Beneath a Collection of Structs Carries Only What It Names</h2>
      <p>
        The typed projection bound every collection of values whole. That is
        right for strings, numbers and dates, which have no member a policy
        names. A struct has.
      </p>
      <Callout tone="danger" title="Fixed (security): each element came back whole, a denied member included">
        <code>Pairs.Shown</code> over a <code>List&lt;Pair&gt;</code> handed back
        every <code>Pair</code> whole, a <code>[DwDenied]</code> member included,
        in both tiers, while the policy had approved only{" "}
        <code>Pairs.Shown</code>. Selecting <code>Pairs</code> whole was, and is,
        refused when an element member is denied, and the dynamic terminals were
        never affected: they project{" "}
        <code>Pairs.Select(v =&gt; new(v.Shown))</code>. Present since the policy
        layer shipped in 3.0.0.
      </Callout>
      <p>
        Each element of a collection of an application&apos;s own structs is
        built member by member now,{" "}
        <code>Pairs.Select(v =&gt; new Pair &#123; Shown = v.Shown &#125;).ToList()</code>,
        into a <code>List&lt;T&gt;</code>, any member type a{" "}
        <code>List&lt;T&gt;</code> can be assigned to, or a <code>T[]</code>. It
        works on EF Core, where the projection reads the list from a query, and in
        memory.
      </p>
      <ul>
        <li>A null collection stays null.</li>
        <li>
          A collection of nullable structs, a collection of another shape, and an
          element in which nothing named can be set are left unbound: nothing is
          carried rather than everything.
        </li>
        <li>
          A collection of scalars — strings, numbers, dates — is still bound
          whole.
        </li>
      </ul>
      <Callout tone="warn" title="Changed beside it: a list a projection builds with a collection initializer">
        <code>Pairs = new List&lt;Pair&gt; &#123; new Pair &#123; … &#125; &#125;</code>{" "}
        in the source projection is a list EF Core cannot select from again, so a
        typed selection beneath it now fails with{" "}
        <code>InvalidOperationException</code> (&quot;could not be
        translated&quot;), guarded or not, as the dynamic terminals always did; it
        used to return each element whole. Build such a list from a query,{" "}
        <code>o.Lines.Select(l =&gt; new Pair &#123; … &#125;).ToList()</code>, or
        name the collection whole where nothing in it is denied.
      </Callout>
      <p>
        <strong>Who is affected:</strong> a typed selection naming a member
        beneath a collection of structs receives that member and nothing beside
        it. One over a list a projection builds with a collection initializer, on
        EF Core, fails until the list is built from a query.
      </p>

      <h2 id="struct-transforms">52. A Transform on a Member of a Struct Is Applied</h2>
      <p>
        The outbound walk read a struct as a boxed copy, and the compiled setter
        unboxed a second copy to write into, so a transform declared on a member
        of an application&apos;s own struct landed on a temporary.
      </p>
      <Callout tone="danger" title="Fixed (security): every transform on a struct's member was skipped">
        <code>[DwMask]</code> with any strategy — <code>Hash</code> and{" "}
        <code>Tokenize</code> included — <code>[DwGeneralize]</code>,{" "}
        <code>[DwFormat]</code>, <code>[DwTruncate]</code>,{" "}
        <code>[DwDefault]</code> and <code>[DwMutate]</code> on a struct&apos;s
        member emitted the stored value: in both tiers, from rows in memory and
        from EF Core, typed and dynamic, wherever the struct came back in a whole
        row or was selected whole. A class member was never affected, nor a
        dynamic selection of a path beneath the struct, which builds an object of
        its own. Present since the policy layer shipped in 3.0.0.
      </Callout>
      <p>
        The setter writes into the box in place now, and both passes of the walk
        write each changed struct back where it was read from, innermost first:
        into the member that held it, into its position in a list or an array, or
        into the outer struct that held it. Nullable structs returned whole, lists
        and arrays of structs, structs inside structs, a struct inside a class
        navigation and a struct past the attribute walk&apos;s depth are all
        transformed, and a member the policy names is transformed once, by the
        pass along its path. A source of rows in memory is still transformed in
        place, its structs included, as class members are.
      </p>
      <Callout tone="warn" title="Behaviour change (fail-closed): a struct that cannot be written back fails the query">
        A struct a transform changed that cannot be written back now fails the
        query with <code>InvalidOperationException</code> rather than emit the
        stored value: a struct held by a member with no setter (the message says
        it passes through a struct held by a member with no setter), structs
        held in a collection that cannot be written by position such as a{" "}
        <code>HashSet&lt;T&gt;</code> (the message asks to hold the structs in a
        list or an array), and a struct that is a dictionary&apos;s value (the
        message says it cannot be written back where it was read from).
      </Callout>
      <p>
        <strong>Who is affected:</strong> every deployment with a transform on a
        struct&apos;s member returns the transformed value where it returned the
        stored one. One that holds such a struct where it cannot be written back
        sees the query fail until the member gets a setter or the structs move
        into a list or an array. A member inside a nullable struct that a
        selection names through <code>Value</code> is transformed as well
        (point&nbsp;53). See{" "}
        <Link href="/docs/policies/transforms#graph">Transforms</Link>.
      </p>

      <h2 id="nullable-struct-parts">53. A Member of a Nullable Struct Is Policed as the Policy Names It</h2>
      <p>
        A query reaches a member of an <code>Iban?</code> through the nullable,{" "}
        <code>Iban.Value.Number</code>, because that is the member it compiles.
        The attribute walk looks through the nullable and names the same member{" "}
        <code>Iban.Number</code>, and so do the type&apos;s transforms, audits
        and fragments. Looked up as the query spells it, the path matched none of
        them.
      </p>
      <Callout tone="danger" title="Fixed (security): a nullable struct's members had no policy">
        A <code>[DwDenied]</code> on the nullable member, or on a member of the
        struct, did not stop a filter, a sort, a grouping key or a selection of
        that member, typed or dynamic, under <code>Strict</code>;{" "}
        <code>Iban.HasValue</code> was open; and a mask on a member of the struct
        was not applied when a selection named it through <code>Value</code>, as
        a result column or as a group key. Present since the policy layer shipped
        in 3.0.0; the typed selection change of this release (point&nbsp;50) had
        widened it to the typed terminal before release.
      </Callout>
      <p>
        A <code>Value</code> after a nullable struct of the application&apos;s is
        now dropped wherever the policy reads a path — the resolver, the outbound
        walk, the summary&apos;s key and aggregate transforms, the group floor and
        the past-depth transforms — so <code>Iban.Value.Number</code> is decided
        as <code>Iban.Number</code> and <code>Iban.Value</code> as{" "}
        <code>Iban</code>, and the nullable&apos;s own members,{" "}
        <code>HasValue</code> included, are read as the nullable member. A
        framework nullable, <code>Salary.Value</code>, is unchanged.
      </p>
      <ul>
        <li>
          With <code>[DwDenied] Iban? Iban</code>,{" "}
          <code>Iban.Value.Number</code> and <code>Iban.HasValue</code> are
          refused as <code>Iban</code> is: in every clause under{" "}
          <code>Strict</code>, and as a filter, a group or an aggregate under{" "}
          <code>Convenience</code>.
        </li>
        <li>
          A <code>[DwDenied]</code> member inside a nullable struct
          (<code>Pair.Value.Hidden</code>) is refused, and an allowed one
          (<code>Pair.Value.Shown</code>) stays usable.
        </li>
        <li>
          A mask on a member inside a nullable struct
          (<code>Pair.Value.Code</code>) is applied where a selection names it
          through <code>Value</code>: on the typed terminal, on the dynamic one —
          the walk steps through <code>Value</code> on the generated row — as a
          group key (<code>PairValueCode</code>) and past the walk&apos;s depth.
          The group floor a masked member declares applies.
        </li>
        <li>
          <code>PolicyResolver.Resolve</code> and <code>Explain</code> report the
          path as the policy names it, <code>Iban.Number</code>; the trace keeps
          the caller&apos;s spelling.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> a caller that reached a denied, masked,
        restricted or audited member of a nullable struct through{" "}
        <code>Value</code> is refused, dropped, masked or recorded now, as
        through the member itself.
      </p>

      <h2 id="bind-refusal">54. <code>Bind</code> Reports a Refused Value as <code>InvalidOperationException</code></h2>
      <p>
        <code>DwPolicyConfiguration.Bind</code> documents{" "}
        <code>InvalidOperationException</code> for a value a property refuses: a
        cap below one, a purpose&apos;s page cap below one, a hash salt too short,
        a snapshot age or refresh interval that is not positive. The binder calls
        each setter by reflection, so such a value arrived as a{" "}
        <code>TargetInvocationException</code> instead. Changed in{" "}
        <strong>3.4.0</strong>.
      </p>
      <p>
        It arrives as the documented <code>InvalidOperationException</code> now.
        The message starts{" "}
        <code>A configured policy value was refused:</code> and{" "}
        <code>InnerException</code> is the property&apos;s own exception
        (<code>ArgumentOutOfRangeException</code>,{" "}
        <code>ArgumentException</code>), however deep the binder wrapped it. A
        purpose&apos;s page cap is bound inside a dictionary, where
        Microsoft.Extensions.Configuration.Binder 8 adds an{" "}
        <code>InvalidOperationException</code> of its own around the{" "}
        <code>TargetInvocationException</code>; it is reported the same way.{" "}
        <code>AddDwPolicies</code> binds
        through <code>Bind</code>, so a host that starts with such a value fails
        the same way.
      </p>
      <p>
        <strong>Who is affected:</strong> code that caught{" "}
        <code>TargetInvocationException</code> around <code>Bind</code> or{" "}
        <code>AddDwPolicies</code> catches <code>InvalidOperationException</code>{" "}
        instead. A host that let startup fail sees a different exception type.
        See <Link href="/docs/policies/configuration#from-a-file">Configuration from a file</Link>.
      </p>

      <h2 id="summary-without-groupby">55. A <code>Summary</code> With No <code>GroupBy</code> Is a Malformed Request</h2>
      <p>
        A request body that leaves out <code>&quot;groupBy&quot;</code> binds a{" "}
        <code>Summary</code> whose <code>GroupBy</code> is null. A summary groups or
        it is not one.
      </p>
      <Callout tone="danger" title="Fixed: a missing groupBy surfaced as a server error">
        It reached validation and left as an <code>ArgumentNullException</code>{" "}
        (parameter <code>&quot;GroupBy&quot;</code>), which a host maps to a
        five-hundred, for a request that was simply malformed. Until{" "}
        <strong>3.5.0</strong>.
      </Callout>
      <p>
        It is refused now as an empty grouping has always been refused: a{" "}
        <code>LogicException</code> whose message is{" "}
        <code>GroupByMustHasAtLeastOneField</code>{" "}
        (<code>ErrorCode.GroupByMustHaveFields</code>).
      </p>
      <ul>
        <li>
          <code>ToList</code> with a <code>Summary</code>, on a query and on an{" "}
          <code>IEnumerable&lt;T&gt;</code>, <code>ToListAsync</code> with a{" "}
          <code>Summary</code> and the composable <code>Summary</code> refuse it,
          guarded or not, before anything reads the request. It is the first check
          of the walk that refuses a null list entry (point&nbsp;45), which runs
          ahead of validation and, under <code>ApplyPolicy</code>, at the top of
          the sanitizer.
        </li>
        <li>
          Under a policy it is a <code>LogicException</code>, not a{" "}
          <code>PolicyException</code>, so{" "}
          <Link href="/docs/policies/configuration#audit-refusals"><code>AuditRefusals</code></Link>{" "}
          does not record it, as it records no other malformed request.
        </li>
        <li>
          <code>PolicySimulator.Simulate</code> with such a summary throws the same{" "}
          <code>LogicException</code>, where it used to report a summary that
          would run.
        </li>
        <li>
          A null argument to <code>Group</code> is still an{" "}
          <code>ArgumentNullException</code> for <code>groupBy</code>, guarded or
          not: <code>Group</code> takes the grouping itself, so a null one is a bad
          call rather than a malformed request.
        </li>
        <li>
          Unchanged: a <code>ConditionSet</code> whose <code>ConditionGroup</code>{" "}
          is null is still <code>ArgumentNullException</code>.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> an endpoint that turned that{" "}
        <code>ArgumentNullException</code> into a response of its own, or matched
        its parameter name <code>&quot;GroupBy&quot;</code>, now gets a{" "}
        <code>LogicException</code>, which middleware written for this library
        already maps to a <code>400</code>. See{" "}
        <Link href="/docs/validation/summary">Summary validation</Link>.
      </p>

      <h2 id="refuse-selects">56. A Row Type Can Refuse a Caller&apos;s <code>Selects</code></h2>
      <p>
        New in <strong>3.5.0</strong>.{" "}
        <code>[DwEntity(RefuseSelects = true)]</code> declares a type that is read
        whole, such as a read-only projection, where a partial row would report a
        default value for every member the caller did not name. A guarded query
        that sends a non-empty <code>Selects</code> for it is refused with{" "}
        <code>PolicyException</code> and the new{" "}
        <code>PolicyErrorCode.SelectsRefused</code> (23), <code>FieldPath</code>{" "}
        <code>&quot;*&quot;</code>, <code>Feature</code> <code>Select</code> and{" "}
        <code>SourceOrigin</code>{" "}
        <code>&quot;DwEntityAttribute(RefuseSelects = true)&quot;</code>, in both
        tiers.
      </p>
      <ul>
        <li>
          The names are gated first, as on any type: under <code>Strict</code> a
          denied or unknown name is still <code>FieldDeniedForSelect</code>,
          audited under its own path, and under either tier a list whose every
          name was dropped is still <code>AllSelectsDenied</code>. Only a list of
          names the caller may select reaches <code>SelectsRefused</code>.
        </li>
        <li>
          The refusal is the gate&apos;s own, so it is traced, audited when{" "}
          <code>AuditRefusals</code> is on, and reported by the simulator and{" "}
          <code>POST /simulate</code> — none of which a host refusing the list in
          its endpoint could do.
        </li>
        <li>
          A null or empty <code>Selects</code>, and the projection the policy
          synthesizes to withhold a denied member, never raise it: null returns
          the whole row, and an empty list means what it means on any type.
        </li>
        <li>
          An unguarded query never reads the flag, so pair it with{" "}
          <code>RequirePolicy</code>; <code>PolicyModelValidator</code> warns when
          it stands alone. <code>PolicySchema.RefusesSelects</code>,{" "}
          <code>refusesSelects</code> in <code>POST /schema</code>, says it once
          for the entity, and a field&apos;s <code>canSelect</code> keeps its
          meaning.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> nobody who does not set the flag. Code
        that switches over <code>PolicyErrorCode</code> meets a new member,
        appended after <code>MissingTokenVault</code>, so every existing number is
        unchanged. See{" "}
        <Link href="/docs/policies/attributes#refuse-selects">Refusing a caller&apos;s projection</Link>.
      </p>

      <h2 id="ilike">57. On PostgreSQL the Pattern Operators Can Match With <code>ILIKE</code></h2>
      <p>
        New in <strong>3.5.0</strong>, and opt-in. <code>IContains</code> compiles
        to <code>lower(column) LIKE &apos;%value%&apos;</code>, which a{" "}
        <code>pg_trgm</code> index on the column cannot serve.
      </p>
      <Code lang="csharp">{`DwText.Configure(o => o.CaseInsensitive = TextMatching.ILike);   // once, at startup

// IContains "ab" on Name, on Npgsql:
//   i."Name" IS NOT NULL AND i."Name" ILIKE '%ab%' ESCAPE '\\'`}</Code>
      <ul>
        <li>
          <code>IContains</code>, <code>INotContains</code>,{" "}
          <code>IStartsWith</code>, <code>INotStartsWith</code>,{" "}
          <code>IEndsWith</code> and <code>INotEndsWith</code> compile to{" "}
          <code>ILIKE</code> through Npgsql&apos;s <code>EF.Functions.ILike</code>,
          which such an index can serve, with <code>%</code>, <code>_</code> and
          the backslash in a value escaped, so it still matches as text.{" "}
          <code>IEqual</code>, <code>INotEqual</code>, <code>IIn</code>,{" "}
          <code>INotIn</code> and <code>Having</code> stay lowered.
        </li>
        <li>
          The choice is the process&apos;s. Every EF Core query in the process is
          rewritten, so a process that also queries another database through EF
          Core must not choose it: such a query fails translation with{" "}
          <code>InvalidOperationException</code>. LINQ to objects and a provider
          wrapping EF Core&apos;s keep lowering.
        </li>
        <li>
          A deployment that cannot load{" "}
          <code>Npgsql.EntityFrameworkCore.PostgreSQL</code> refuses to start, and
          a second <code>DwText.Configure</code> asking for a different choice is
          refused; one asking for the same choice does nothing.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> nobody who does not opt in. Without{" "}
        <code>DwText.Configure</code>, or with <code>TextMatching.Lower</code>,
        every query is the one 3.4.0 ran. See{" "}
        <Link href="/docs/enums/operator#text-matching">case-insensitive matching</Link>.
      </p>

      <h2 id="joins">58. A Request Can Carry Joins, and <code>Join</code> Is a Seventh Feature</h2>
      <p>
        New in <strong>3.6.0</strong>. <code>Filter.Joins</code> and{" "}
        <code>Summary.Joins</code> join the sources a host passes as{" "}
        <code>joinSources</code>; see{" "}
        <Link href="/docs/classes/join-by">JoinBy &amp; JoinCondition</Link>. A
        request without them runs as in 3.5.0, but for points&nbsp;59 to 61.
      </p>
      <ul>
        <li>
          <code>PolicyFeature</code> gains <code>Join</code> (64), and{" "}
          <code>PolicyFeature.All</code> is 127. <code>PolicyErrorCode</code>{" "}
          gains <code>FieldDeniedForJoin</code> (24),{" "}
          <code>JoinTargetDenied</code> (25) and <code>JoinsRefused</code> (26),
          appended, so every existing number is unchanged.{" "}
          <code>PolicySchema</code> gains <code>RefusesJoins</code> and{" "}
          <code>PolicySchemaField</code> <code>CanJoin</code>, and an explanation
          lists seven features.
        </li>
        <li>
          An enum value is built into the code that names it. An assembly
          compiled against 3.5.0 that writes{" "}
          <code>[DwDeny(PolicyFeature.All)]</code>, or builds a rule from it,
          still means the first six until it is recompiled.{" "}
          <code>[DwDenied]</code> and a rule stored as <code>All</code> cover the
          seventh at once; a rule stored as the six names stays those six.
        </li>
        <li>
          A process still on 3.5.0 refuses to read a stored rule that names{" "}
          <code>Join</code>. Upgrade every process sharing a store before writing
          one.
        </li>
        <li>
          A request carrying <code>joins</code> to a method that takes no{" "}
          <code>joinSources</code> is refused with{" "}
          <code>JoinSourcesRequiredWhenJoinsAreSpecified</code>, where the unknown
          property used to be ignored.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> a host that names{" "}
        <code>PolicyFeature.All</code> in its own code, code that switches over{" "}
        <code>PolicyErrorCode</code> or asserts six features in an explanation, and
        a client already sending a <code>joins</code> property.
      </p>

      <h2 id="operator-names">59. A Name the Expression Parser Reads as an Operator Is Refused by Name</h2>
      <p>
        Changed in <strong>3.6.0</strong>. The parser reads <code>and</code>,{" "}
        <code>andalso</code>, <code>or</code>, <code>orelse</code>,{" "}
        <code>not</code>, <code>mod</code>, <code>eq</code>, <code>equal</code>,{" "}
        <code>ne</code>, <code>neq</code>, <code>notequal</code>, <code>lt</code>,{" "}
        <code>lessthan</code>, <code>le</code>, <code>lessthanequal</code>,{" "}
        <code>gt</code>, <code>greaterthan</code>, <code>ge</code> and{" "}
        <code>greaterthanequal</code> as operators wherever a name can stand,
        whatever the letter case.
      </p>
      <ul>
        <li>
          An <code>AggregateBy.Alias</code> of such a name threw the parser&apos;s
          own <code>ParseException</code>, which a host answers as a server error.
          It is <code>AggregationMustHasValidAlias</code> now, and so is one named{" "}
          <code>new</code>, <code>null</code> or another word the parser keeps where{" "}
          <code>Having</code> or <code>Orders</code> reads it.
        </li>
        <li>
          A property of such a name, at any depth, is refused with{" "}
          <code>{`FieldPath[{path}]StartsWithReservedName`}</code> in a condition, an
          order, a grouping, an aggregate and a dynamic <code>Selects</code>, where
          it threw the same exception. A typed <code>Selects</code> still returns it,
          and a <code>DefaultOrder</code> skips it and reports it at startup. Rename
          the property and map the column with <code>[Column]</code>.
        </li>
        <li>
          Fixed beside it: a property or an alias called <code>Item</code> can be a
          column of a dynamic result. Against a database, <code>SelectDynamic</code>,{" "}
          <code>FilterDynamic</code>, <code>ToListDynamic</code> and every{" "}
          <code>Summary</code> threw <code>AmbiguousMatchException</code> for one, so
          an order line could not be read with its <code>Item.Name</code>.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> nobody whose requests ran. Code that
        catches <code>ParseException</code> for these names catches{" "}
        <code>LogicException</code> instead.
      </p>

      <h2 id="caller-aliases">60. Aliases a Caller Makes Up No Longer Take Memory for Good</h2>
      <p>
        Fixed in <strong>3.6.0</strong>. Every new set of{" "}
        <code>AggregateBy.Alias</code> names made the expression parser emit a type,
        which is never unloaded: some 25&nbsp;KB each, and slower to emit as they add
        up. A client putting an id in its aliases, or meaning harm, grew the process
        until it ended.
      </p>
      <ul>
        <li>
          The first 1,000 sets a process meets are used as they are. After that a new
          set runs under fixed names, and its rows are handed back under the
          caller&apos;s. Join aliases are counted the same way.
        </li>
        <li>
          This covers every method that reads rows: <code>ToList</code> and{" "}
          <code>ToListAsync</code> with a <code>Summary</code>, and with{" "}
          <code>Joins</code> <code>ToListDynamic</code> and{" "}
          <code>ToListAsyncDynamic</code> too, guarded or not.
        </li>
        <li>
          A row past the limit has the same columns in the same order, read through{" "}
          <code>dynamic</code>, by index (<code>{`row["Total"]`}</code>) and as JSON.
          It has no property for reflection to find and is not a{" "}
          <code>DynamicClass</code>, and <code>QueryString</code> shows the fixed
          names.
        </li>
        <li>
          The composable <code>Summary</code>, <code>Group</code> and{" "}
          <code>FilterDynamic</code> hand back a query whose element type has the
          columns, so they still emit a type for each set. Do not give them aliases a
          caller chose.
        </li>
        <li>
          Each new choice or order of <code>Selects</code> in a dynamic projection,
          and of grouping fields, also emits a type. These are bounded by the
          entity&apos;s members, not by the limit.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> an application with more than 1,000 sets of
        aliases, where it reads rows by reflection.
      </p>

      <h2 id="absent-navigation">61. What Is Beneath an Absent Navigation Is Null, in Every Clause</h2>
      <p>
        Fixed in <strong>3.6.0</strong>. A database answers null beneath a navigation
        that is not there, and reading that null as a plain <code>int</code>,{" "}
        <code>DateTime</code> or enum threw <code>InvalidOperationException</code>,{" "}
        <em>Nullable object must have a value.</em>
      </p>
      <ul>
        <li>
          A <code>Summary</code> grouped by <code>Category.Rank</code> failed for the
          one row with no category, as did <code>Minimum</code>, <code>Maximum</code>{" "}
          and <code>Average</code> over it, and a dynamic <code>Selects</code> of{" "}
          <code>Lines.Product.Price</code>. Each is null now.
        </li>
        <li>
          <code>FirstOrDefault</code> and <code>LastOrDefault</code> reported the
          type&apos;s default, such as a date in the year&nbsp;1. They are null now.
        </li>
        <li>
          Over rows in memory every clause threw <code>NullReferenceException</code>{" "}
          for such a path, and answers as the database does.
        </li>
        <li>
          Fixed beside it: two grouping fields that end in the same name,{" "}
          <code>Name</code> with <code>Category.Name</code>, group together, where
          every such request threw.
        </li>
        <li>
          Two result columns that would have one name are refused, where one of them
          disappeared from the rows: an alias <code>CategoryName</code> beside the
          field <code>Category.Name</code>, and the fields <code>CategoryName</code>{" "}
          and <code>Category.Name</code> together.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> code reading such a column by reflection,
        whose property is now <code>int?</code> where it was <code>int</code>; a
        client that took the default of <code>FirstOrDefault</code> or{" "}
        <code>LastOrDefault</code> for a missing value; and a request that named one
        column twice.
      </p>

      <h2 id="from">62. A Request Can Name Its Root Source With <code>From</code></h2>
      <p>
        New in <strong>3.8.0</strong>. <code>Filter.From</code>,{" "}
        <code>Summary.From</code> and <code>Segment.From</code> name the root
        source of a request run on a dictionary of named sources, or on the{" "}
        <code>PolicySources</code> that <code>ApplyPolicy</code> returns for
        one; see <Link href="/docs/extensions/from"><code>.From&lt;T&gt;</code></Link>.
        No existing signature changes. Three answers about a join target do,
        the last three points below.
      </p>
      <ul>
        <li>
          The three shapes serialize the new member. A <code>Filter</code>,{" "}
          <code>Summary</code> or <code>Segment</code> written as JSON carries{" "}
          <code>&quot;from&quot;: null</code> when it is unset, as{" "}
          <code>&quot;joins&quot;: null</code> has been since 3.6.0.
        </li>
        <li>
          A class deriving from one of the three that declares a member named{" "}
          <code>From</code> now hides the inherited one, and the compiler warns
          with <code>CS0108</code>. A build that treats warnings as errors
          fails until the member is renamed or marked <code>new</code>.
        </li>
        <li>
          A typed call ignores <code>From</code>, as it ignored an unknown{" "}
          <code>from</code> in a body before:{" "}
          <code>db.Orders.ToListAsync(filter)</code> and{" "}
          <code>db.Orders.ApplyPolicy(caller).ToListAsync(filter)</code> read
          orders whatever the request says, and refuse nothing.
        </li>
        <li>
          <code>PolicyErrorCode</code> gains <code>FromSourceDenied</code> (27),
          appended, so every existing number is unchanged.{" "}
          <code>PolicySchema</code> gains <code>RefusesFrom</code>, and{" "}
          <code>POST /schema</code> <code>refusesFrom</code>.{" "}
          <code>DwPolicyOptions</code> gains <code>RequireFrom</code>,{" "}
          <code>DefaultFrom</code> and <code>RequireCatalogForFrom</code>, which
          a second <code>DwPolicy.Configure</code> compares.
        </li>
        <li>
          A <code>Segment</code> run by <code>From</code> returns whole rows of
          the source&apos;s type, as the typed segment does. One dictionary is
          both the list of roots and the list of join targets, and{" "}
          <code>[DwEntity(RefuseFrom = true)]</code> closes a type as a root
          without hiding it from a join.
        </li>
        <li>
          Without a policy, a join target whose row type is marked{" "}
          <code>[DwEntity(RequirePolicy = true)]</code> is still refused with{" "}
          <code>PolicyRequired</code>, and its <code>FieldPath</code> is now
          the <code>Target</code> the request wrote, where it was the joined
          type&apos;s name: the caller chose a key and never saw the type.
        </li>
        <li>
          Under <code>ApplyPolicy</code>, a join target that is not an{" "}
          <code>IQueryable&lt;T&gt;</code> of its own row type, as a wrapper
          that is not generic is not, is refused with{" "}
          <code>JoinSourceMustBeClassType(target)</code>, and{" "}
          <code>JoinTargetDenied</code> under <code>Strict</code>. It failed
          with an <code>ArgumentException</code> that named CLR types.
        </li>
        <li>
          Under <code>ApplyPolicy</code>, a join target that matches nothing is
          named by at most its first 256 characters, followed by{" "}
          <code>…</code> when it was longer, in{" "}
          <code>JoinTargetNotFound(target)</code> and in the trace. A longer
          key the host did list is still joined.
        </li>
      </ul>
      <p>
        <strong>Who is affected:</strong> a client or a test that compares a
        serialized request member for member, a host that subclasses a request
        shape with a <code>From</code> of its own, code that switches over{" "}
        <code>PolicyErrorCode</code>, and code that reads the{" "}
        <code>FieldPath</code> of a <code>PolicyRequired</code> raised for a
        join target.
      </p>

      <h2 id="utc-datetime">63. <code>DateTime</code> Members Can Be Declared UTC, and Echoed Names Are Bounded</h2>
      <p>
        New in <strong>3.9.0</strong>. A condition on a <code>DateTime</code>{" "}
        member has always compared wall-clock time: the value is a{" "}
        <code>DateTime</code> of no kind. That is what a{" "}
        <code>timestamp without time zone</code> column holds. Npgsql 6 and
        later map every <code>DateTime</code> to{" "}
        <code>timestamp with time zone</code> unless{" "}
        <code>Npgsql.EnableLegacyTimestampBehavior</code> is set, and take only
        a UTC value for it, so on such a model every{" "}
        <code>DataType.DateTime</code> condition was refused when the SQL was
        built and every <code>DataType.Date</code> one when it ran.{" "}
        <code>DwDateOptions.UtcDateTime</code> is the setting for that model;
        see <Link href="/docs/enums/data-type#utc-datetime"><code>DataType</code> → <code>DateTime</code> members that hold UTC</Link>.
      </p>
      <ul>
        <li>
          <strong>Off by default, and off nothing changes.</strong> A
          deployment on <code>timestamp without time zone</code> columns, or
          one that sets the legacy switch, keeps every answer it had.
        </li>
        <li>
          <strong>On, a zoned value means its instant.</strong> A value with{" "}
          <code>Z</code> or an offset is its UTC instant and no longer the
          host&apos;s local wall time, a forced predicate or scope written that
          way included. On a host at UTC+3,{" "}
          <code>&gt;= 2026-09-01T00:00:00+03:00</code> is from 31 August 21:00
          UTC with the setting on, and from 1 September 00:00 with it off.{" "}
          <code>DataType.Date</code> compares the UTC day.
        </li>
        <li>
          <strong>One setting for the whole model.</strong> With it on, Npgsql
          refuses a <code>DateTime</code> member whose column is declared{" "}
          <code>timestamp without time zone</code>. A model holding both kinds
          of column has no setting for both: give the instants a{" "}
          <code>DateTimeOffset</code> member, which never needed the setting.
        </li>
        <li>
          <strong>Four error texts bound the name they echo.</strong>{" "}
          <code>{`JoinTarget[{target}]NotFound`}</code>,{" "}
          <code>{`JoinAlias[{alias}]MustBeUnique`}</code>,{" "}
          <code>{`HavingField[{f}]MustExistInAggregateByAliases`}</code> and{" "}
          <code>{`SummaryOrderField[{f}]MustExistInGroupByFieldsOrAggregateByAliases`}</code>{" "}
          carry at most the first 256 characters of the name, then{" "}
          <code>…</code>, with control, format and separator characters and an
          unpaired surrogate written as escapes. A name within the bound with
          none of them is answered exactly as before. Code that parses the name
          back out of such a message sees the difference only for a name no
          real field or source has.
        </li>
        <li>
          <strong>A join source that states no element type is refused.</strong>{" "}
          <code>{`JoinSource[{target}]ElementTypeMustBeReferenceType`}</code>,
          where the runtime&apos;s own <code>NullReferenceException</code> or{" "}
          <code>ArgumentNullException</code> escaped before.
        </li>
        <li>
          <strong>Under the strict tier, an unusable join target is hidden.</strong>{" "}
          A listed join source that holds no rows of a class is answered with{" "}
          <code>JoinTargetDenied</code>, as a name that matches nothing is,
          where it was answered with{" "}
          <code>{`JoinSource[{target}]ElementTypeMustBeReferenceType`}</code>.
          The other tiers answer as before.
        </li>
      </ul>
      <p>
        <strong>What to check:</strong> a deployment on Npgsql without the
        legacy switch whose date filters on <code>DateTime</code> members
        fail, which now has a setting; and code that compares one of the four
        messages above against a name longer than 256 characters.
      </p>

      <h2 id="next">See also</h2>
      <ul>
        <li>
          <Link href="/docs/errors">Error Codes Reference →</Link> the 54 stable
          validation messages.
        </li>
        <li>
          <Link href="/docs/enums/data-type"><code>DataType</code> →</Link>{" "}
          context for points 14 and 15, and how a deployment{" "}
          <Link href="/docs/enums/data-type#date-formats">declares its date formats</Link>.
        </li>
        <li>
          <Link href="/docs/classes/filter-result"><code>FilterResult&lt;T&gt;</code> →</Link>{" "}
          context for point 16.
        </li>
        <li>
          <Link href="/docs/cache/configuration">Cache configuration →</Link>{" "}
          context for point 8.
        </li>
        <li>
          <Link href="/docs/extensions/select-dynamic"><code>SelectDynamic</code> →</Link>{" "}
          context for points 1 and 10.
        </li>
        <li>
          <Link href="/docs/classes/aggregate-by"><code>AggregateBy</code> →</Link>{" "}
          context for point 13.
        </li>
        <li>
          <Link href="/docs/enums/operator#in"><code>Operator</code> →</Link>{" "}
          context for the long-list fix in point 12.
        </li>
        <li>
          <Link href="/docs/policies/configuration">Policy configuration →</Link>{" "}
          context for points 21 to 26: the caps, the trace on a result, what a
          strict refusal carries, and what a denied field does to a projection.
        </li>
        <li>
          <Link href="/docs/policies/security#probing">Security &amp; k-anonymity →</Link>{" "}
          why the strict tier hides which fields exist (point 23), and{" "}
          <Link href="/docs/policies/security#beneath">the denials the gate could not see</Link>{" "}
          (points 25, 26 and 29).
        </li>
        <li>
          <Link href="/docs/policies/attributes#default-order">Default order →</Link>{" "}
          context for point 27.
        </li>
        <li>
          <Link href="/docs/extensions#materialization">Materialization →</Link>{" "}
          context for point 28: every async terminal and its overloads.
        </li>
        <li>
          <Link href="/docs/policies/configuration#purposes">Page caps per purpose →</Link>{" "}
          context for points 46 and 47.
        </li>
        <li>
          <Link href="/docs/policies/attributes#access">Access control →</Link>{" "}
          context for point 48: the parts of a struct.
        </li>
        <li>
          <Link href="/docs/extensions/select#structs"><code>Select&lt;T&gt;</code> → structs</Link>{" "}
          context for points 50 and 51.
        </li>
        <li>
          <Link href="/docs/policies/transforms#graph">Transforms → through the graph</Link>{" "}
          context for point 52.
        </li>
        <li>
          <Link href="/docs/policies/attributes#access">Access control → a nullable struct</Link>{" "}
          context for point 53.
        </li>
        <li>
          <Link href="/docs/policies/configuration#from-a-file">Configuration from a file →</Link>{" "}
          context for point 54.
        </li>
        <li>
          <Link href="/docs/validation/summary">Summary validation →</Link>{" "}
          context for point 55.
        </li>
        <li>
          <Link href="/docs/policies/attributes#refuse-selects">Attributes → refusing a caller&apos;s projection</Link>{" "}
          context for point 56.
        </li>
        <li>
          <Link href="/docs/enums/operator#text-matching"><code>Operator</code> → case-insensitive matching</Link>{" "}
          context for points 3 and 57.
        </li>
      </ul>
    </DocPage>
  );
}
