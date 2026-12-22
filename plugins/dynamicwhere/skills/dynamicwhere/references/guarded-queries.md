<!-- Generated from llms.txt section 13 by build/skill/generate.mjs. Do not edit. -->

## 13. Guarded queries

### ApplyPolicy

```
PolicyExtensions                                                          static class, DynamicWhere.ex.Policies.Source
  ApplyPolicy<T>(this IQueryable<T> query, DwPolicyContext context)       -> PolicyQueryable<T>   reads DwPolicy.Options + DwPolicy.Resolver
  ApplyPolicy<T>(this IEnumerable<T> query, DwPolicyContext context)      -> PolicyQueryable<T>   in-memory, via AsQueryable()
  ApplyPolicy<T>(this IQueryable<T> query, DwPolicyContext context,
                 DwPolicyOptions options, PolicyResolver resolver)        -> PolicyQueryable<T>   explicit posture; DwPolicy not read
  ApplyPolicy(this IReadOnlyDictionary<string, IQueryable> sources,
              DwPolicyContext context)                                    -> PolicySources        3.8.0; reads DwPolicy.Options + DwPolicy.Resolver
  ApplyPolicy(this IReadOnlyDictionary<string, IQueryable> sources,
              DwPolicyContext context,
              DwPolicyOptions options, PolicyResolver resolver)           -> PolicySources        3.8.0; explicit posture; DwPolicy not read
  where T : class; any null argument → ArgumentNullException
```

- `ApplyPolicy` builds the handle and resolves no policy. The overloads that read `DwPolicy`, the dictionary one included (3.8.0), refuse an unprepared context at the call, with `PolicyContextNotPrepared` (3.1.0), and write that refusal to the context's audit buffer when `DwPolicy.Options.AuditRefusals` is on; the four-argument overload checks nothing. Every other refusal comes from the method called on the handle.
- A resolver built with `new PolicyResolver(...)` for the four-argument overload does not include `AttributePolicyProvider`. Add `new AttributePolicyProvider()` yourself, or attributes are ignored.

### PolicyQueryable<T>

```
PolicyQueryable<T> where T : class                                      sealed class; no public constructor

Composable: sanitize one clause, apply the type's forced predicates, return a new handle
  Select(List<string> fields)         -> PolicyQueryable<T>
  Where(Condition condition)          -> PolicyQueryable<T>
  Where(ConditionGroup group)         -> PolicyQueryable<T>
  Order(OrderBy order)                -> PolicyQueryable<T>
  Order(List<OrderBy> orders)         -> PolicyQueryable<T>
  Page(PageBy page)                   -> PolicyQueryable<T>
  Filter(Filter filter)               -> PolicyQueryable<T>

Joined chain (3.7.0): records the joins; nothing is judged until the chain ends
  Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)          -> PolicyJoinedQuery<T>
  Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)   -> PolicyJoinedQuery<T>

Composable, returning a query the caller materializes; each throws TransformRequiresMaterialization (16)
on a type whose values are transformed on the way out for this caller
  SelectDynamic(List<string> fields)  -> IQueryable
  Group(GroupBy groupBy)              -> IQueryable
  FilterDynamic(Filter filter)        -> IQueryable
  Summary(Summary summary)            -> IQueryable

Terminal: sanitize, run, transform, set result.Policy (null under Strict unless IncludeTraceInResult)
  ToList(Filter filter, bool getQueryString = false)              -> FilterResult<T>
  ToListAsync(Filter filter, bool getQueryString = false)         -> Task<FilterResult<T>>
  ToListDynamic(Filter filter, bool getQueryString = false)       -> FilterResult<dynamic>
  ToListAsyncDynamic(Filter filter, bool getQueryString = false)  -> Task<FilterResult<dynamic>>
  ToList(Summary summary, bool getQueryString = false)            -> SummaryResult
  ToListAsync(Summary summary, bool getQueryString = false)       -> Task<SummaryResult>
  ToListAsync(Segment segment)                                    -> Task<SegmentResult<T>>

Terminal, cancellable (3.2.0): the same, with the token passed to the count and the read
  ToListAsync(Filter filter, CancellationToken cancellationToken)                             -> Task<FilterResult<T>>
  ToListAsync(Filter filter, bool getQueryString, CancellationToken cancellationToken)        -> Task<FilterResult<T>>
  ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken)                      -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, bool getQueryString, CancellationToken cancellationToken) -> Task<FilterResult<dynamic>>
  ToListAsync(Summary summary, CancellationToken cancellationToken)                           -> Task<SummaryResult>
  ToListAsync(Summary summary, bool getQueryString, CancellationToken cancellationToken)      -> Task<SummaryResult>
  ToListAsync(Segment segment, CancellationToken cancellationToken)                           -> Task<SegmentResult<T>>

Other
  AsUnguardedQueryable()              -> IQueryable<T>
  LastTrace                           : PolicyTrace?
```

How this differs from the unguarded surface:
- Composables return `PolicyQueryable<T>`, not `IQueryable<T>`. Finish with a terminal method or `AsUnguardedQueryable()`.
- There are no `IEnumerable<T>` overloads on the handle; use `ApplyPolicy(IEnumerable<T>)` instead.
- There is no synchronous Segment method, same as core.

Rules:
- Every guarded query runs over `AsNoTracking()`. Returned EF Core entities are detached, so a masked value is never
  saved back. Through a provider that wraps EF Core's, as LinqKit's `AsExpandable` and DelegateDecompiler's
  `Decompile` do, EF Core's extension would hand the query back still tracking, so the call is put into the query
  itself (3.2.0). An in-memory source has no such copy: without `Selects` and with nothing denied, the rows returned are
  the source objects themselves, transformed in place. When a projection is synthesized the rows are new, and they
  hold no member of an object type, so the source objects are left as they were.
- Chaining keeps decisions: each composable returns a new handle, and the terminal's trace includes the earlier links' decisions.
- The terminal's trace is on `result.Policy` only when `DwPolicyOptions.IncludeTraceInResult` allows it: null follows the tier (off under `Strict`, on under `Convenience`), and `true` or `false` overrides it (3.1.0). `LastTrace` holds it whatever the setting.
- `getQueryString: true` under `Strict` → `QueryStringDenied` (14). This is checked before sanitizing; dry run records it instead.
- `TransformRequiresMaterialization` depends on the type, not on the fields named.
  - It is thrown even in dry run, and `FieldPath` lists the transformed paths — except under `Strict` outside a
    dry run (3.3.0), and except where the policy names no transformed path at all, where it is `"*"` in both
    tiers (3.3.0).
  - It asks two questions since 3.3.0: whether the policy names a transformed path, and whether a row of the
    type can hold a member that declares a transform attribute anywhere in what the type can reach — a member
    only a subtype declares, one five segments down, one of an object a dictionary holds. The outbound walk
    transforms those from their own attributes (section 18), so a type whose only transforms sit there is
    transformed on the way out as well; reading the named paths alone handed such a type its query, and its rows
    came back exactly as stored. The second question is asked only of a resolver that reads attributes.
  - With no named column to list, the refusal names the clause: `FieldPath` is `"*"` in both tiers, where under
    `Convenience` it otherwise lists the transformed columns. The `AuditRefusals` event records the same text.
  - A type nothing transforms anywhere still gets its query.
  - Use `ToListDynamic` or `ToList(Summary)`, or leave deliberately with `AsUnguardedQueryable()`.
- `Where`, `Order` and `Page` never fail with `AllSelectsDenied`: no projection is synthesized for a single clause.
- `Group(GroupBy)` runs its sanitized summary through the summary pipeline, so forced predicates and the
  `MinGroupSize` floor both apply, as they would on `ToList(Summary)`. Core `Group` takes no `Having`, which is
  why it is not the path used. A null `groupBy` is checked first, as core `Group` checks it:
  `ArgumentNullException` for `groupBy`, never the refusal a summary with no grouping gets (3.5.0).
- `Summary(Summary)` applies the floor's HAVING too. Neither returns the floor's own `__dwGroupSize` column —
  both project it back out — and both keep canonical column names, because alias renaming happens on
  materialized rows.
- `AsUnguardedQueryable()` returns the handle's source as a plain `IQueryable<T>`.
  - It keeps what earlier composable calls applied: forced predicates, clauses, `AsNoTracking`.
  - It skips everything after: no gating, no transforms (values come back unmasked), no trace.
  - On a fresh handle it is the original, tracked source with no predicates.
  - Calling a DynamicWhere extension on it for a `RequirePolicy` type → `PolicyRequired`.
- `LastTrace` is set on the handle the method was called on, not on the handle it returns.
- `LastTrace` is assigned before the request is sanitized (3.3.0), so a refused request leaves its own trace
  readable. It used to be assigned after, so a refusal left the previous request's trace, or null. A strict refusal
  names no field, and the trace is where the real path and reason are.
  - It holds the latest call the handle made: one that got past sanitizing, one sanitizing refused, or a
    `QueryStringDenied` refusal.
- Refusals throw `PolicyException` (a `LogicException`) from the handle method.
  - With `DwPolicyOptions.AuditRefusals` on, the terminal and composable methods also write the refusal to the context's audit buffer on its way out, once, without changing or catching it (section 22).

### PolicyJoinedQuery<T> (3.7.0)

```
PolicyJoinedQuery<T> where T : class   sealed class, namespace DynamicWhere.ex.Policies.Source; no public constructor;
                                       immutable; not an IQueryable. Returned by PolicyQueryable<T>.Join.
  LastTrace                                                                           : PolicyTrace?
Clauses, each returning a new PolicyJoinedQuery<T>
  Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)
  Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
  Where(Condition condition)
  Where(ConditionGroup group)
  Order(OrderBy order)
  Order(List<OrderBy> orders)
  Page(PageBy page)
Composable endings
  SelectRoot()                                                                        -> PolicyQueryable<T>
  Select(List<string> fields)                                                         -> PolicyQueryable<T>
  SelectDynamic(List<string> fields)                                                  -> IQueryable
  Group(GroupBy groupBy)                                                              -> IQueryable
  Filter(Filter filter)                                                               -> PolicyQueryable<T>
  FilterDynamic(Filter filter)                                                        -> IQueryable
  Summary(Summary summary)                                                            -> IQueryable
Terminal endings
  ToList(Filter filter, bool getQueryString = false)                                  -> FilterResult<T>
  ToListAsync(Filter filter, bool getQueryString = false)                             -> Task<FilterResult<T>>
  ToListAsync(Filter filter, CancellationToken cancellationToken)                     -> Task<FilterResult<T>>
  ToListAsync(Filter filter, bool getQueryString, CancellationToken cancellationToken) -> Task<FilterResult<T>>
  ToListDynamic(Filter filter, bool getQueryString = false)                           -> FilterResult<dynamic>
  ToListAsyncDynamic(Filter filter, bool getQueryString = false)                      -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken)              -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, bool getQueryString, CancellationToken cancellationToken) -> Task<FilterResult<dynamic>>
  ToList(Summary summary, bool getQueryString = false)                                -> SummaryResult
  ToListAsync(Summary summary, bool getQueryString = false)                           -> Task<SummaryResult>
  ToListAsync(Summary summary, CancellationToken cancellationToken)                   -> Task<SummaryResult>
  ToListAsync(Summary summary, bool getQueryString, CancellationToken cancellationToken) -> Task<SummaryResult>
```

- The guarded mirror of `JoinedQuery<T>` (section 6), method for method, with the same chain rules and the same three
  error strings. The ending hands the whole request, a `Filter` or `Summary` carrying the joins, to the handle's
  `joinSources` methods, so it is judged once by the code that judges that filter: forced predicates, masks, join keys,
  cardinality, caps, the group floor, the audit.
- At a clause only null arguments, the request's shape (null entries, a join of no known type), `MustBeOneQuery` and
  the `Page`-is-last rule are checked. Names, types and permissions are judged when the chain ends, so nothing is
  refused, traced or audited twice, and no early check tells a `Strict` caller what a field is.
- `DwCaps.MaxJoins`, `MaxConditions`, `MaxConditionDepth` and the other caps count the whole chain, the host's own
  clauses included: six `Join` calls of one join each are `CapExceeded` (9) under the default `MaxJoins` of 5.
- `SelectRoot`, `Select` and `SelectDynamic` take `DwCaps.DefaultPageSize` when the chain has no `Page` and the
  deployment sets one. `Group` takes no page, not even the default.
- `SelectDynamic`, `Group`, `FilterDynamic` and `Summary` throw `TransformRequiresMaterialization` (16) when a value
  would be transformed for this caller, and name themselves in `SourceOrigin`. Use `ToListDynamic` or `ToList(Summary)`.
- `LastTrace` is the handle's `PolicyQueryable<T>.LastTrace`: set by the method that ends the chain, and the only place
  a composable ending's decisions can be read.

### PolicySources (3.8.0)

```
PolicySources                          sealed class, namespace DynamicWhere.ex.Policies.Source; no public constructor.
                                       Returned by sources.ApplyPolicy(context). One per request.
  LastTrace                                                                           : PolicyTrace?
Composable
  From<T>(string? from = null)  where T : class                                       -> PolicyQueryable<T>
  FilterDynamic(Filter filter)                                                        -> IQueryable
  Summary(Summary summary)                                                            -> IQueryable
Terminal
  ToListDynamic(Filter filter, bool getQueryString = false)                           -> FilterResult<dynamic>
  ToListAsyncDynamic(Filter filter, bool getQueryString = false)                      -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken)              -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, bool getQueryString, CancellationToken cancellationToken) -> Task<FilterResult<dynamic>>
  ToList(Summary summary, bool getQueryString = false)                                -> SummaryResult
  ToListAsync(Summary summary, bool getQueryString = false)                           -> Task<SummaryResult>
  ToListAsync(Summary summary, CancellationToken cancellationToken)                   -> Task<SummaryResult>
  ToListAsync(Summary summary, bool getQueryString, CancellationToken cancellationToken) -> Task<SummaryResult>
  ToListAsync(Segment segment)                                                        -> Task<SegmentResult<dynamic>>
  ToListAsync(Segment segment, CancellationToken cancellationToken)                   -> Task<SegmentResult<dynamic>>
```

- The guarded mirror of the 13 dictionary extensions (section 6), method for method. Each call resolves `From`,
  passes it through one gate, and runs the request on the `PolicyQueryable<T>` of the source it names, so forced
  predicates, masks, transforms, caps, the group floor, the default order, joins and the audit are that handle's.
  `FilterDynamic` and `Summary` throw `TransformRequiresMaterialization` as they do there.
- Nothing here hands a source back as a plain query. `From<T>` returns a guarded `PolicyQueryable<T>`, which carries
  what the gate recorded, and `AsUnguardedQueryable()` on it is the one way out. `T` is the source's exact element
  type.
- The name: `From`, trimmed and resolved as in section 6 (a key the dictionary finds, else the one key equal to it
  ignoring case and outer spaces; 256 characters at most). With no `From`: `FromMustHasValidSource` when
  `DwPolicyOptions.RequireFrom` is set; else `DefaultFrom`; else the sole source of a one-entry dictionary; else
  `FromMustHasValidSource` (section 12).
- The gate, in order:
  1. no source answers to the name, or `From<T>` asks for another row type than the source's;
  2. `DwPolicyOptions.RequireCatalogForFrom` is on and `Entities.Resolve(name)` is not the source's row type;
  3. the row type declares `[DwEntity(RefuseFrom = true)]`;
  4. no request can run on the source: its rows are not of a class, or it is not an `IQueryable<T>` of them. The
     host's mistake and not the caller's, so it fails on the first call.

```
                               Convenience                               Strict, outside a dry run
1 unknown name, other type     LogicException                            PolicyException FromSourceDenied (27),
                               FromSource[<from>]NotFound                FieldPath "*", SourceOrigin null
2 outside the catalogue        FromSourceDenied, FieldPath the name,     the refusal of row 1
                               SourceOrigin
                               "DwPolicyOptions.RequireCatalogForFrom"
3 RefuseFrom                   FromSourceDenied, FieldPath the name,     the refusal of row 1
                               SourceOrigin
                               "DwEntityAttribute(RefuseFrom = true)"
4 no request can run on it     LogicException FromSource[<from>]         the refusal of row 1
                               ElementTypeMustBeReferenceType
```

- Under `Strict` the four are one answer, member for member, so a caller cannot tell a table that does not exist
  from one it may not read, or from one the host listed and no request can run on, and cannot list the names. An
  answer of its own for row 4 would say the name is listed. `Feature` is `None`, and `Segment` for a segment.
  - The reason is in `LastTrace`: a `Denied` decision whose `FieldPath` is the name sent and whose reason is
    `Unlisted From source`, `DwPolicyOptions.RequireCatalogForFrom`, `DwEntityAttribute(RefuseFrom = true)` or
    `From source is not a typed query of a class`.
  - With `AuditRefusals` it is also in the audit: one `DwAuditEvent` for each refusal, carrying the name, and as
    `EntityType` the row type the source holds (`System.Object` for a name that matches nothing).
- A dry run hides nothing, in either tier: rows 2 and 3 are recorded and the query runs, and rows 1 and 4 are the
  plain `FromSource[<from>]NotFound` and `FromSource[<from>]ElementTypeMustBeReferenceType`, since there is nothing
  to read.
- The policy is the source's own element type's, exactly as for a typed `ApplyPolicy<T>`. A source the host typed
  as a base class, by `Cast<BaseRow>()` or as an `IQueryable<BaseRow>`, is read under `BaseRow`'s policy even where
  every row in it is of a derived type: the derived type's `RefuseFrom`, `RequirePolicy`, forced predicates and
  field policies do not apply to it, and the catalogue compares `BaseRow`. List a source by the type whose policy it
  must obey. The other direction is inherited: a derived type with no `[DwEntity]` of its own takes its base
  type's, `RefuseFrom` included (section 14).
- Joins: a request's `Joins` resolve their targets among the same sources. With `RequireCatalogForFrom`, among the
  exposed ones only: a target outside the catalogue is refused exactly as one absent from the dictionary,
  `JoinTargetDenied` (25) under `Strict` and `JoinTarget[<target>]NotFound` under `Convenience`. A dry run joins it
  and records `join target '<target>': DwPolicyOptions.RequireCatalogForFrom`. `RefuseFrom` is not read for a target;
  `[DwEntity(RefuseJoins = true)]` closes that. A `PolicyQueryable<T>` from `From<T>` joins against the `joinSources`
  its own call is given, which the catalogue does not narrow.
  - The exposed sources are worked out from the dictionary for each joined request and kept by none: a key the
    host removes is gone from the joins of the next request on the same handle, as it is gone as a root.
- `ToListAsync(Segment)` returns `SegmentResult<dynamic>` whose rows are whole entities of the source's type, with
  the values the typed guarded segment returns.
- `LastTrace` is set by every call that reaches the gate, refused or not, whatever the tier.
- A null shape → `ArgumentNullException`. The asynchronous methods are `async`: every refusal arrives in the task.
- One `PolicySources` for each request, built from that request's `DbContext` and its prepared context, as a
  `PolicyQueryable<T>` is. Never share one between concurrent requests: it keeps the last trace, and its sources
  would share one `DbContext`.

### Default order — `[DwEntity(DefaultOrder = ...)]` (3.1.0)

```csharp
[DwEntity(DefaultOrder = "CreatedAt desc, Id")]      // DynamicWhere.ex.Policies.Attributes
public class Ticket { … }
```

- The order a guarded query takes when its caller sends none. Comma-separated entries, each a field path
  (navigations allowed) optionally followed by `asc` or `desc` in any letter case; ascending when neither. A blank
  entry, such as the one a trailing comma leaves, is ignored, and a field named twice is used once.
- Applied only under `ApplyPolicy`, when `Orders` is null or empty: `ToList`, `ToListAsync`, `ToListDynamic` and
  `ToListAsyncDynamic` with a `Filter`; `ToListAsync(Segment)`; the composable `Filter` and `FilterDynamic`; and the
  composable `Page` on a source nothing has ordered and whose projection hides no default field.
- Never applied:
  - by an unguarded call. The core methods of section 6 on a plain `IQueryable<T>` or `IEnumerable<T>`, `Page`
    included, never read the attribute and order only as their caller asks, exactly as in 3.0; so does a DynamicWhere
    method called on what `AsUnguardedQueryable()` returns;
  - in place of the caller's orders. When the caller sends orders, the default is appended to them only as a
    tiebreak, when the type or the posture asks for it (3.5.0, below);
  - to a source already ordered, before it was guarded (`db.Tickets.OrderBy(t => t.Title).ApplyPolicy(ctx)`) or by
    a composed `Order` earlier in the chain — even one whose every order the policy dropped, because the caller
    still sent orders. A composed `Filter` that sent orders counts the same way (3.2.0). Only the query's expression
    is read, so a sequence sorted in memory before `ApplyPolicy(IEnumerable<T>)` does not count as ordered: send
    `Orders` for it;
  - to a source whose projection could hide a default field. Only the outermost `Select` of the chain counts, because
    it makes the rows the default orders. Since 3.2.0 it hides nothing when it builds T itself in an object
    initializer, `Select(t => new Row { Code = t.Code, … })`, and assigns every field the default names, at every
    level of a nested path (`"Owner.Name"` needs `Owner = new OwnerRow { Name = … }`), a column. On EF Core a column
    is a member the model maps on the entity the `Select` reads, read directly, through reference navigations
    (`t.Owner.Name`) or through `EF.Property` (a shadow property included); the default then applies, because EF
    Core translates an order by a column the projection assigned. In memory any assigned field is ordered by. A
    value the projection computes, by a method (`Regex.Replace`, `ToUpper`, the application's own) or an operator
    (`t.First + " " + t.Last`), a member the model does not map, a constructor with arguments, a default field the
    initializer does not assign, or a nested path through anything but an initializer leaves the query in its own
    order, as every projection did in 3.1.0: ordering by it could fail where the unguarded query ran;
  - after a projection composed on the handle: the guarded `Select`, or a guarded `Filter` whose `Selects` is set,
    leaves the rest of the chain unordered even when it keeps every default field, so
    `guarded.Select(["Id", "Title"]).Page(page)` pages as it did in 3.0.0, unordered. The default is for the rows the
    caller's source makes;
  - to a `Summary`, or by the composable `Where`, `Select` and `Order`; a composed `Order` takes it only as a
    tiebreak.
- A type that declares no `DefaultOrder` is never ordered by the library, guarded or not; only a caller's own
  orders apply. End a default with a unique field, such as the key, or rows sharing the leading values can still
  change places between pages.
- `[DwEntity]` allows one attribute per type and is inherited the .NET way: a `[DwEntity]` on a derived type replaces
  its base type's instead of merging with it. `[DwEntity(RequirePolicy = true)]` on a type whose base declares
  `DefaultOrder` has no default order, and the reverse drops `RequirePolicy`; either drops a base type's
  `DefaultOrderAsTiebreak` and `RefuseSelects` (3.5.0), `RefuseJoins` (3.6.0) and `RefuseFrom` (3.8.0). Repeat every setting on the derived type.
- An entry naming a field the type does not have, one that is not a field and a direction (`"Id sideways"`), one
  the core refuses to order by, a path ending on a collection of entities (`"Tags"`), or one whose name the parser
  keeps for itself (`"Null"`, section 5) is skipped, never refused, and `PolicyModelValidator` reports all four
  (section 20). A path through a collection to a value (`"Tags.Value"`) is
  kept and sorted as section 6 sorts it, by the smallest value ascending or the largest descending.
- The sanitizer applies it for this caller, after the caller's own orders are gated:
  - a default field this caller may not order by is left out, never refused, and recorded as a `Dropped` decision
    on `Order` whose reason starts `left out of the default order`. Ordering by it would rank rows by a value the
    caller may not see;
  - in a `Segment`, a default field this caller may not use in a segment is left out too, recorded the same way,
    because a segment refuses that field in any clause. A `Filter` still takes it;
  - a dry run keeps the field and still records the decision;
  - a field the default keeps is a use of that field. One audited for `Order`, by `[DwAudit]` or a rule, is recorded
    as a use, `Effect` `Allow`, each time a guarded query orders by it, as a caller's own order is. A field the
    default leaves out is not recorded: the query does not order by it, and the caller never named it. A dry run
    keeps the field, so it records it, with its `Order` effect (`Deny` for a field the caller may not order by) and
    `DryRun` true (section 22);
  - a caller whose sent orders were all dropped (Convenience) gets no default in their place, unless the default is
    a tiebreak, which then follows an empty list;
  - it is added after the caps and after the cost is counted, so it counts toward no cap and costs nothing.

### [DwEntity(DefaultOrderAsTiebreak = true)] (3.5.0)

```csharp
[DwEntity(DefaultOrder = "CreatedAt desc, Id", DefaultOrderAsTiebreak = true)]
public class Instruction { … }

DwPolicy.Configure(new DwPolicyOptions { DefaultOrderAsTiebreak = true });   // the same for every type with a default
```

- Why: a caller who orders by a field many rows share (a status, a count, a timestamp one batch wrote) leaves the
  order of the tied rows to the database. PostgreSQL may return them differently on every query, by index walk or
  by sort, so `Page`, `Skip` and `Take` can show a row on two pages and another on none while `totalCount` is right.
- What: after the caller's orders are gated, every field of the default the caller did not name follows the
  caller's last `Sort`, in its declared direction. A caller ordering by `Status` reads
  `ORDER BY Status, CreatedAt DESC, Id`; one sending `Id desc` reads `ORDER BY Id DESC, CreatedAt DESC`, because a
  field the caller names keeps the caller's place and direction and is not added again. The sanitized copy applies
  the caller's orders by `Sort`, as the pipeline always did, numbered from zero, then the default's; the caller's
  `Filter` is never modified.
- The default's rules hold for what is appended: a field this caller may not order by is left out and recorded
  (`Dropped`, reason `left out of the default order`), in either tier; in a `Segment` so is a field the caller may
  not use there; a field audited for `Order` is recorded as a use when appended, and a field the caller named is
  recorded once, for the caller's order; a dry run keeps every field.
- A caller whose orders were all dropped under `Convenience` gets the whole default. `Strict` still refuses that
  caller with `FieldDeniedForOrder`.
- Like the default, it is added after the caps and the cost: `MaxOrderFields` and `MaxQueryCost` bound the caller's
  own orders, and the appended fields count toward neither.
- Applies wherever a guarded query takes a caller's orders: `ToList`, `ToListAsync`, `ToListDynamic` and
  `ToListAsyncDynamic` with a `Filter`; `ToListAsync(Segment)`; the composable `Filter`, `FilterDynamic` and `Order`,
  so `guarded.Order(byStatus).Page(page)` is total too; and `PolicySimulator` (section 23), whose sanitized clause
  shows it. A source ordered before `ApplyPolicy` takes it after the caller's orders, which replace that order.
- Skipped where the default is: a projection that could hide a default field, and a `Select`, or a `Filter` with
  `Selects`, composed earlier on the handle, whose rows the caller orders. A `Summary` never takes it; unguarded
  calls never read it.
- Total only when the default ends with a unique field, such as the key: rows tied on every default field can still
  change places.
- Switches: the attribute turns it on for one type; `DwPolicyOptions.DefaultOrderAsTiebreak` (section 12) for every
  type that declares a usable default, with no per-type opt-out. A type without a default is unaffected by either.
  The option freezes with the posture, binds from `DefaultOrderAsTiebreak`, and `DwPolicy.Configure` compares it.
  `ValidateModel` warns when the attribute is set on a type whose `DefaultOrder` names no usable field (section 20).

### [DwEntity(RequirePolicy = true)] enforcement

- All 61 public methods of `DynamicWhere.ex.Source.Extension` run the guard. The 48 on `IQueryable<T>` and
  `IEnumerable<T>` (the 18 taking `joinSources` and the two `Join` included) run it first, and those also run it for the type of every joined source.
  The 13 on a dictionary of named sources (3.8.0) run it for the row type of the source `From` names, once that source is found.
  - They throw `PolicyException` with `ErrorCode = PolicyRequired` (10) when `T` requires a policy and the call is not running inside a `PolicyQueryable<T>` method.
- Composables such as `Select` and `Where` throw when called, not when enumerated.
- The exception carries:
  - `FieldPath` = `typeof(T).Name`; from a dictionary method (3.8.0) the name the request sent instead, since the
    caller chose a key and never saw the type behind it; for a joined source the `JoinBy.Target` as written,
    trimmed (3.8.0; the joined type's short name until then), from every method that takes joins;
  - `Feature` = `None`;
  - `Tier` = `Strict` (whatever is configured);
  - `SourceOrigin` = `"DwEntityAttribute(RequirePolicy = true)"`.
- Neither dry run nor `DwPolicy.IsConfigured` affects it.
- It checks `T`, the query's element type. The attribute is inherited by subclasses, and the answer is cached per type for the process lifetime.
  - A subclass that declares a `[DwEntity]` of its own, for a `DefaultOrder` say, replaces the inherited one, and its `RequirePolicy` is false unless it says `true` again.
- Not guarded:
  - plain EF Core or LINQ on the type (`db.Employees.ToListAsync()`, `.Where(e => ...)`);
  - anything done with `AsUnguardedQueryable()` that avoids DynamicWhere extension methods.

### [DwEntity(RefuseSelects = true)] (3.5.0)

```csharp
[DwEntity(RequirePolicy = true, RefuseSelects = true)]   // a read-only row, read whole
public class TicketRow
{
    public int Id { get; set; }
    public string? Code { get; set; }
    [DwNoSelect] public string? Secret { get; set; }
}
```

- For a type meant to be read whole, such as a read-only projection, where a partial row would report a default
  value for every member the caller did not name. A guarded query that sends a non-empty `Selects` for it throws
  `PolicyException` `SelectsRefused` (23), `FieldPath` `"*"`, `Feature` `Select`, `SourceOrigin`
  `"DwEntityAttribute(RefuseSelects = true)"`, in both tiers. `Convenience` does not drop the list, because the whole
  row would then answer a request the caller did not make.
- The names are gated first, exactly as on any type, and the refusal comes after them:
  - under `Strict`, a name the caller may not select, or one that matches nothing, is refused as
    `FieldDeniedForSelect` (inside a segment `FieldDeniedForSegment`), with `FieldPath` `"*"`, and audited under its
    real path;
  - under `Convenience`, a denied name is dropped (a `Dropped` decision) and a name that matches nothing fails
    validation with `ConditionMustHasValidFieldName`, as on any type;
  - under either tier, a list whose every name was dropped is `AllSelectsDenied`;
  - only a list of names the caller may select reaches `SelectsRefused`.
- In the sanitizer it is raised after the caps are checked and the conditions and orders gated, and before the strict
  cost check, the forced predicates and `RequiredFilterMissing`.
- Surfaces: `ToList`, `ToListAsync`, `ToListDynamic` and `ToListAsyncDynamic` with a `Filter`; `ToListAsync` with a
  `Segment`; the composable `Filter`, `FilterDynamic`, `Select` and `SelectDynamic`; and `PolicySimulator`, so
  `POST /simulate` too (section 23). The composable `Where`, `Order`, `Page`, `Group` and `Summary` take no projection.
- Never refused: a `Selects` that is null or empty, which asks for no projection (null returns the whole row; an
  empty list means what it means on any type: the policy synthesizes a projection where a denied field needs one,
  and otherwise the pipeline refuses `[]` with `MustHasFields`); and the projection the policy synthesizes to withhold
  denied fields, which is the library's, not the caller's.
- The trace records a `Denied` decision with `FieldPath` `"*"`, `Feature` `Select` and reason
  `DwEntityAttribute(RefuseSelects = true)`. A dry run records it and runs the projection as written. With
  `AuditRefusals` on, the refusal is one `DwAuditEvent` with `FieldPath` `"*"`, `Feature` `Select`, `Effect` `Deny`
  and `ErrorCode` `SelectsRefused`.
- An unguarded query never reads the flag: a type without `RequirePolicy` can be queried unguarded, and that query
  honours `Selects`. `PolicyModelValidator` warns when the flag stands alone (section 20).
- Read from the `[DwEntity]` the type carries or inherits, once per type. A `[DwEntity]` on a derived type replaces
  the base type's, so a subclass declaring `[DwEntity(RequirePolicy = true)]` takes projections again.
- `PolicySchema.RefusesSelects`, `refusesSelects` in `POST /schema`, is true for such an entity (section 23). A
  field's `CanSelect` keeps meaning whether its value comes back.
- Why in the gate rather than the endpoint: a host refusing the list before `ApplyPolicy` records nothing in the
  trace, the refusal audit or the simulator, and a probe for a denied member would go unrecorded; the gate refuses
  that probe as itself, under the member's own path.

### [DwEntity(RefuseJoins = true)] (3.6.0)

```csharp
[DwEntity(RequirePolicy = true, RefuseJoins = true)]   // combined with nothing
public class Payslip { public int Id { get; set; } }
```

- A guarded query on the type with a non-empty `Joins` throws `PolicyException` `JoinsRefused` (26), `FieldPath` `"*"`,
  `Feature` `Join`, `SourceOrigin` `"DwEntityAttribute(RefuseJoins = true)"`, after the caps and before any name in a join is
  read. A guarded query on another type naming it as `JoinBy.Target` throws `JoinTargetDenied` (25). Both tiers.
- Under `Strict`, outside a dry run, a closed target is refused exactly as one absent from `joinSources`: `SourceOrigin` null.
  The trace records `join target '<name>': DwEntityAttribute(RefuseJoins = true)`. `Convenience` carries the `SourceOrigin`.
- A dry run records the decision and runs the join. A null or empty `Joins` is never refused; the type is still read alone.
- Judged on the element type a source hands back, so a projection into another type is that type's. A navigation to the
  type is not a join.
- It closes the type for every caller. For some callers, or to leave keys open, store a rule denying `Join` on `"*"`.
- `PolicySchema.RefusesJoins`, `refusesJoins` in `POST /schema`, is true, and `CanJoin` is false for every field.
- An unguarded query never reads it; `PolicyModelValidator` warns when it stands without `RequirePolicy`:
  `"{Type}: RefuseJoins is set without RequirePolicy, so a query that does not apply a policy still joins it."` A `[DwEntity]`
  on a derived type replaces it.

### [DwEntity(RefuseFrom = true)] (3.8.0)

```csharp
[DwEntity(RequirePolicy = true, RefuseFrom = true)]   // joined by other requests, never the root of one
public class Currency { public int Id { get; set; } public string? Code { get; set; } }
```

- A request run through `PolicySources` that names the type's source as its `From` throws `PolicyException`
  `FromSourceDenied` (27), in both tiers. Under `Convenience` `FieldPath` is the name sent and `SourceOrigin` is
  `"DwEntityAttribute(RefuseFrom = true)"`. Under `Strict`, outside a dry run, it is the refusal an unknown name gets:
  `FieldPath` `"*"`, `SourceOrigin` null (PolicySources, above). A dry run records the decision and runs the query.
- It closes the root only, and hides nothing a join reaches. A request rooted at another source that names this type
  as a `JoinBy.Target` reads its rows, and the join answering tells a caller the type is there. Set `RefuseJoins` as
  well to close it to callers altogether. A lookup table other requests join is what the flag alone is for.
- Read for the name a request sent, for `DefaultFrom` and for `PolicySources.From<T>` alike. A typed handle,
  `db.Currencies.ApplyPolicy(context)`, never reads it, so server code still queries the type.
- An unguarded dictionary call never reads it either, so pair it with `RequirePolicy`; `PolicyModelValidator` warns
  when it stands alone:
  `"{Type}: RefuseFrom is set without RequirePolicy, so a query that does not apply a policy can still select it via From."`
- `PolicySchema.RefusesFrom`, `refusesFrom` in `POST /schema`, is true. A `[DwEntity]` on a derived type replaces it.

---

