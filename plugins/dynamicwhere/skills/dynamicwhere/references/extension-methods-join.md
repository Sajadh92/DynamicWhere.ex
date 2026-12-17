<!-- Generated from llms.txt section 6 (part 2 of 3, start with extension-methods.md) by build/skill/generate.mjs. Do not edit. -->

### Dynamic JOIN overloads (`joinSources`, 3.6.0)

Every `Filter` and `Summary` composable and terminal on `IQueryable<T>` (and its mirror on `PolicyQueryable<T>`) plus
the three `IEnumerable<T>` terminals has overloads taking `IReadOnlyDictionary<string, IQueryable> joinSources`:
- `Filter<T>(Filter, joinSources)` -> `IQueryable<T>`
- `FilterDynamic<T>(Filter, joinSources)` -> `IQueryable`
- `ToList<T>(Filter, joinSources, bool getQueryString = false)` -> `FilterResult<T>` (+ `IEnumerable<T>`)
- `ToListAsync<T>(Filter, joinSources, bool getQueryString = false)` / `(Filter, joinSources, CancellationToken)` / `(Filter, joinSources, bool, CancellationToken)` -> `Task<FilterResult<T>>`
- `ToListDynamic<T>(Filter, joinSources, bool getQueryString = false)` -> `FilterResult<dynamic>` (+ `IEnumerable<T>`)
- `ToListAsyncDynamic<T>(Filter, joinSources, bool getQueryString = false)` / `(Filter, joinSources, CancellationToken)` / `(Filter, joinSources, bool, CancellationToken)` -> `Task<FilterResult<dynamic>>`
- `Summary<T>(Summary, joinSources)` -> `IQueryable`
- `ToList<T>(Summary, joinSources, bool getQueryString = false)` -> `SummaryResult` (+ `IEnumerable<T>`)
- `ToListAsync<T>(Summary, joinSources, bool getQueryString = false)` / `(Summary, joinSources, CancellationToken)` / `(Summary, joinSources, bool, CancellationToken)` -> `Task<SummaryResult>`

Rules & translation:
- When `Joins` is `null` or empty, the query is the one the overload without `joinSources` runs.
- Calling a non-`joinSources` overload with non-empty `Joins` throws `JoinSourcesRequiredWhenJoinsAreSpecified`.
- `Inner` compiles to `Queryable.Join`; `Left` compiles to `Queryable.GroupJoin` + `SelectMany(g => g.DefaultIfEmpty())`.
- Keys automatically lift `T` <-> `Nullable<T>` and widen numeric types (`byte`/`short`/`int`/`long`, and to `decimal` or
  `double`). `decimal` with `float` or `double`, and any other two types, are refused as incompatible.
- An empty key matches nothing, on `Inner` and `Left` joins alike. A composite key (2 to 8 columns) first leaves out the
  target rows whose key is empty.
  - Where both columns may be null, EF Core compares with `a = b OR (a IS NULL AND b IS NULL)`, which no database can
    hash. Text, number, Guid, boolean and enum columns are coalesced on the target side, so the SQL is
    `a = COALESCE(b, '')` and can be. A date or a value object is not: give such a join another key column, or make the
    column required on one side. A column the model requires is compared as it is.
- With `Selects` null, a row carries the root's columns and the navigations the query includes by name or automatically,
  as the same query without the join would. No navigation is loaded because of the join, and one included through an
  operator (`Include(o => o.Lines.Where(...))`) is left out, since projecting it would return what the filter left out.
- A path with no alias is the root's in every clause: with a `Name` on both sides, `"Name"` reads the root and
  `"upload.Name"` the joined source, and they never share an output column. A name only the joined source holds throws
  `ConditionMustHasValidFieldName` when written without its alias.
- `Inner` and `Left` are the only join types. A right join is a `Left` join with root and target swapped. There is no full
  or cross join: `On` needs at least one pair of equal columns.
- A join matching several rows repeats the root row. `TotalCount` and paging count joined rows, a typed `FilterResult<T>`
  holds the same entity several times, and `Sumation`, `Average` and `Count` over a root field count it once per match.
- `IgnoreQueryFilters()` must be on every query joined, the root included, or on none: EF Core applies it to the whole
  statement. A mix throws `JoinSource[<target>]QueryFiltersMismatch`. Only the sources a request names are compared.
- Every joined query must come from one `DbContext` instance, or all from memory.
- A `Segment` takes no joins.
- On dynamic `FilterResult<dynamic>`, joined selections (`"upload.FileName"`, whole `"upload"`, or `Selects == null`) materialize under nested `"upload": { ... }`, or `"upload": null` on unmatched `Left` rows.
- On `SummaryResult`, dotted joined group keys strip dots (`"upload.Status"` -> `"uploadStatus"`), avoiding leaf collisions with root `"Status"`.
- Under `ApplyPolicy`, each joined `IQueryable` is enforced against its own `TargetType`: `[DwEntity(RequirePolicy = true)]`, `AsNoTracking()`, `[DwForceWhere]` on `innerQuery` (preserving `Left` outer rows!), `[DwRequireWhere]` (`IsNull` in outer `WHERE` never satisfies `Left` join requirements), `[DwNoJoin]`, `[DwAlias]`, `[DwMask]`, `[DwAudit]`, `[DwCost]`, `MinGroupSize`, and `DwCaps.MaxJoins`.
- Under `ApplyPolicy`, a field is a join key only when the caller may use it for `Join`, filter it with `Equal`, and select
  it untransformed. A join compares its key, and the other side's column then holds the same value, so anything less would
  read a withheld field in full. `[DwNoJoin]`, `[DwNoWhere]`, `[DwNoSelect]`, `[DwOperators]` without `Equal`, a transform,
  or a rule to the same effect → `FieldDeniedForJoin` (24), on either side, both tiers. `CanJoin` reports the sum of them;
  `Explain` still reports each feature on its own, so `Join` may read `Allow` on a field `[DwNoWhere]` keeps from joining.
- To close a whole table to joins, store a rule denying `PolicyFeature.Join` on `FieldPath` `"*"` for its type: every field is
  then refused as a key, as root, target or earlier alias, for the rule's subject, and the table stays readable on its own.
  An `Allow` rule for `Join` on one field opens that key again. In code, for every caller: `[DwEntity(RefuseJoins = true)]`
  (section 13). `[DwNoJoin]` withholds one key. No policy tells `Inner` from `Left`.
- Under `DwTier.Strict`, a join alias spelled like a root value the caller may use in no clause is taken like any other
  alias, and means the joined source; refusing it would confirm the name. A forced filter and the `MinGroupSize` floor still
  read the root's own field. Any other collision is refused with `JoinAlias[<alias>]CollidesWithRootMember`, as in
  `DwTier.Convenience`.
- Under `ApplyPolicy`, a join whose key repeats on both sides is refused: `CapExceeded` (9), `FieldPath` `"*"`,
  `SourceOrigin` `"join '<alias>' matches on a key that repeats on both sides, ...; AllowManyToManyJoins is off"`, both tiers.
  - Read over the rows joined so far, not over one table. Allowed: many to one, one to many, and a chain of them
    (customer → orders → lines). Refused: a low-cardinality column on both sides; staff → department → staff of that
    department; and two one-to-many joins from the same root.
  - A key is a primary key, an alternate key or a unique index of the EF Core model, named whole. A projection that
    copies it keeps it. With no model key — a keyless type, rows in memory, a projection copying none — the row type
    declares one: members marked `[Key]` (System.ComponentModel.DataAnnotations), else a member named `Id` or
    `<Type>Id`. Rows projected from a `GroupBy`, `SelectMany` or `Join` need `[Key]`; a `Concat` has no key.
  - `DwCaps.AllowManyToManyJoins = true` takes any key. A simulation holds no query and does not check this.
- Under `ApplyPolicy`, the group floor counts records rather than joined rows (section 19), and `DefaultOrderAsTiebreak`
  also appends the key of every source that repeats the root, less a field this caller may not order by.

### Join<T> and JoinedQuery<T> (3.7.0)

```
On IQueryable<T> query — starts a joined chain
  Join<T>(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)          -> JoinedQuery<T>
  Join<T>(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)   -> JoinedQuery<T>

JoinedQuery<T> where T : class        sealed class, namespace DynamicWhere.ex.Source; no public constructor;
                                      immutable; not an IQueryable
Clauses, each returning a new JoinedQuery<T>
  Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)
  Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
  Where(Condition condition)
  Where(ConditionGroup group)
  Order(OrderBy order)
  Order(List<OrderBy> orders)
  Page(PageBy page)
Composable endings, executing nothing
  SelectRoot()                                                                        -> IQueryable<T>
  Select(List<string> fields)                                                         -> IQueryable<T>
  SelectDynamic(List<string> fields)                                                  -> IQueryable
  Group(GroupBy groupBy)                                                              -> IQueryable
  Filter(Filter filter)                                                               -> IQueryable<T>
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

There is no `ToListAsync(Segment)`, no `IEnumerable<T>` overload of `Join` (use `list.AsQueryable().Join(...)`), and
no `AsQueryable()` on the joined query. Under `ApplyPolicy` use `PolicyQueryable<T>.Join`, which returns
`PolicyJoinedQuery<T>` (section 13); call `ApplyPolicy` before `Join`.

- Why a type of its own: `Where`, `Order` and `Page` take and return `IQueryable<T>`, and after a join a row is no longer
  a T, so an `IQueryable<T>` has nowhere to keep the aliases. The joined query records each clause; the ending runs them
  as the `Filter` or `Summary` carrying the same `Joins` would run, through the `joinSources` overloads: the same SQL.
- `SelectRoot()` = the whole root rows the joins and conditions keep, ordered and paged as the chain says; the way back
  to plain LINQ and EF Core: `joined.SelectRoot().ToListAsync()`. `Select` names root fields only (a joined one throws
  `TypedSelectField[<field>]CannotReferenceJoinedAlias`); `SelectDynamic` names root fields, `alias.Field` or a whole alias.
- `Join`: a later call's joins follow the joins already made, whatever their `Sort`; a `Sort` orders a join among the
  joins of its own call only. An empty list joins nothing and the chain runs as a plain query. Only the joins' own
  targets are read from `joinSources` (trimmed, ignoring case), and the query found is kept for the rest of the chain.
- `Where`: several are combined by AND. An AND group, or an OR group holding one item, is merged into the AND, so a chain
  of plain conditions grows no deeper (`DwCaps.MaxConditionDepth`); any other group becomes a sub-group.
- `Order`: a later call replaces the earlier orders, as on a plain query; an empty list changes nothing.
- `Page`: the last clause. After it `Join`, `Where`, `Order`, `Page`, `Group`, `Summary`, `ToList(Summary)`,
  `ToListAsync(Summary, ...)`, and a filter ending the chain that brings a condition (at any depth), an order or a page,
  throw `JoinedQueryTakesNoClauseAfterPage`. `SelectRoot`, `Select`, `SelectDynamic` and a filter with only `Selects`
  are fine: they read the page.
- Ending with a filter: conditions = the chain's AND the filter's; orders = the filter's when it has any, else the
  chain's; page = the filter's, else the chain's; `Selects` = the filter's.
- Ending with a summary or `Group`: conditions = the chain's AND the summary's; the chain's orders are left out (they
  order rows); the summary's own `Orders`, `Having` and `Page` apply as given.
- A filter or summary ending the chain whose `Joins` holds any entry throws `JoinedQueryTakesJoinsThroughJoin`. Null or
  empty is fine.
- A target is one query for the whole chain: two `Join` calls handing over different query references under one target
  name (ignoring case) throw `JoinSource[<target>]MustBeOneQuery`. `db.X.AsNoTracking()` is a new reference on every
  call, so build the dictionary once and pass it to every `Join`.
- Arguments are copied when each method is called and never modified (unlike the plain methods, section 6 rules), so a
  later edit changes nothing and one joined query can end several times: a list and a summary of the same rows.
- Without a policy a clause is checked by the call that writes it: an unknown field, alias or target, a bad page or a
  bad join throws `LogicException` there, so a condition on an alias goes after the `Join` that makes it. `Join` runs
  the `[DwEntity(RequirePolicy = true)]` guard for T and for every joined type.
- Null arguments throw `ArgumentNullException` naming the parameter, before anything else is read.

