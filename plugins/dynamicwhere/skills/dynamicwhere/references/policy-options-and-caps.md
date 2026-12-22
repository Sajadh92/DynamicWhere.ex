<!-- Generated from llms.txt section 12 (part 2 of 2, start with policy-setup.md) by build/skill/generate.mjs. Do not edit. -->

### DwPolicyOptions

```
DwPolicyOptions                            sealed class; every setter throws InvalidOperationException once frozen
  Tier                    DwTier             Convenience
  DryRun                  bool               false
  IncludeTraceInResult    bool?              null          3.1.0. null follows the tier: off under Strict, on under Convenience
  AuditRefusals           bool               false         3.1.0. true also writes every refused guarded query to the audit
  DefaultOrderAsTiebreak  bool               false         3.5.0. true ends every guarded caller's orders with the type's
                                                           DefaultOrder fields they did not name, on every type declaring one
  RequireFrom             bool               false         3.8.0. true: a request run through PolicySources must name its From
  DefaultFrom             string?            null          3.8.0. the source a request with no From reads through
                                                           PolicySources; stored trimmed, blank → null
  RequireCatalogForFrom   bool               false         3.8.0. true: PolicySources reads, as root or as join target, only
                                                           a source Entities exposes under the name asked for
  HashSalt                string             ""            "" = none; null → ArgumentNullException; 1–15 chars → ArgumentException
  TokenVault              IDwTokenVault?     null          required only by MaskStrategy.Tokenize
  Services                IServiceProvider?  null          resolves [DwMutate] transformers
  StoreFailure            StoreFailureMode   LastKnownGood
  MaxSnapshotAge          TimeSpan           00:15:00      <= 0 → ArgumentOutOfRangeException
  RefreshInterval         TimeSpan           00:00:30      <= 0 → ArgumentOutOfRangeException
  Caps                    DwCaps             get-only
  Entities                DwEntityCatalog    get-only, empty
  IsFrozen                bool               get-only
  Freeze()                -> void            idempotent; also freezes Caps and Entities; Configure calls it
  MinimumHashSaltLength   const int = 16

DwTier            Convenience=0  Strict=1
StoreFailureMode  LastKnownGood=0  FailClosed=1  StaticOnly=2
```

- `Tier`:
  - a denied Select or Order is dropped in `Convenience` and thrown in `Strict`;
  - Where, Group and Aggregate denials throw in both tiers.
- `Strict` also refuses:
  - `getQueryString: true`, with `QueryStringDenied` (14);
  - a `Segment` condition on any field the caller may not Select, with `FieldDeniedForSegment` (6).
- `Strict` also discloses less (3.1.0):
  - a guarded result carries no trace unless `IncludeTraceInResult` is true;
  - outside dry run, a path that matches nothing on `T` is refused as a denied field is (section 17);
  - every `FieldDeniedFor*` and `CapExceeded` refusal names no field: its `FieldPath` is `"*"`;
  - inside a `Segment` every field refusal is `FieldDeniedForSegment`, whatever clause refused it;
  - `MissingContextValue` names neither the scoped field nor the context key: `FieldPath` `"*"`, no `SourceOrigin`;
  - outside dry run, `MaxQueryCost` is checked only after every field has passed its gate.
- `IncludeTraceInResult` (3.1.0) decides whether `FilterResult<T>.Policy`, `SummaryResult.Policy` and `SegmentResult<T>.Policy` carry the `PolicyTrace` from the guarded terminals.
  - null, the default, follows the tier: off under `Strict`, on under `Convenience`. `true` or `false` overrides the tier in either direction.
  - The trace names the fields a policy dropped, the attribute or rule that sealed each one, and every injected predicate: the detail `Strict` already refuses through `getQueryString`. An API that serializes a result sends it to the caller.
  - The trace is still recorded on `PolicyQueryable<T>.LastTrace`, and audit events do not depend on the setting.
- `AuditRefusals` (3.1.0, default false) also writes every refusal a guarded query raises to the caller's audit buffer, drained to `IDwAuditSink` like `[DwAudit]` events (section 22).
  - Off by default because it changes what reaches a sink, and the ASP.NET Core audit middleware warns on every request whose events find no sink.
- `DefaultOrderAsTiebreak` (3.5.0, default false) ends every guarded caller's orders with the fields of the type's `[DwEntity(DefaultOrder)]` the caller did not name, on every type that declares one, as `[DwEntity(DefaultOrderAsTiebreak = true)]` does for one type (section 13).
  - Off by default because it changes the order, and so the pages, a caller who sends orders has always received. A type cannot opt out while it is on; a type without a default is unaffected.
- `RequireFrom`, `DefaultFrom` and `RequireCatalogForFrom` (3.8.0) are read by `PolicySources`, the handle
  `sources.ApplyPolicy(context)` returns, and by the simulator's `fromSources` overloads (sections 13 and 23). An
  unguarded dictionary call has no posture and reads none of them, and a typed handle never reads `From` at all.
  - A request with no `From`: refused with `FromMustHasValidSource` when `RequireFrom` is true. Otherwise it reads
    `DefaultFrom` when one is set, otherwise the sole source of a one-entry dictionary, and otherwise is refused
    the same way.
  - `DefaultFrom` is gated as a name the caller wrote. A default that `RequireCatalogForFrom` or
    `[DwEntity(RefuseFrom = true)]` refuses fails every request relying on it, under `Strict` with a refusal that
    names nothing. `ValidateModel` reports that as an error, and a `DefaultFrom` beside `RequireFrom`, which is
    never read, as a warning (section 20).
  - `RequireCatalogForFrom`: a source is exposed when `Entities.Resolve(name)` answers with the source's own row
    type, so `options.Entities.Expose<Order>("Orders")` opens the name `"Orders"` over an `IQueryable<Order>` and
    nothing else. One allow-list then decides schema discovery and `From`. Any other source is refused with
    `FromSourceDenied` (27), whatever the dictionary holds.
  - It also limits the joins of a request run through the same `PolicySources`: their targets resolve among the
    exposed sources only, so a source closed as a root is refused as a join target exactly as one the host never
    listed. A typed handle, `From<T>` included, joins against the `joinSources` its own call is given, which this
    does not narrow.
  - All three freeze with the posture, bind from configuration under their own names, and are compared by a second
    `Configure`. Off, null and off by default: with none set, a guarded request names any key of the dictionary.
- `DryRun` takes effect per query as `DwPolicyOptions.DryRun || DwPolicyContext.DryRun`.
  - Decisions that would throw or drop are recorded in the trace and not enforced, and `PolicyTrace.DryRun` is true.
  - The group floor is recorded but not applied.
- Still enforced in dry run:
  - value transforms (results stay masked);
  - the `MaxAuditEvents` refusal;
  - `TransformRequiresMaterialization`;
  - `PolicyRequired`;
  - `PolicyContextNotPrepared` and `StoreUnavailable`.
- `HashSalt` keys `MaskStrategy.Hash`. Keep it stable for the life of a deployment: changing it changes every hashed value.
- `Services`: each `[DwMutate]` type is built through `Services.GetService(type)`, falling back to `Activator.CreateInstance(type)` (which needs a parameterless constructor).
  - One instance per transformer type is cached for the process lifetime, so transformers must be stateless and thread-safe.
  - A type that is not an `IValueTransformer`, or a null result → `InvalidOperationException`.
- `StoreFailure`, `MaxSnapshotAge` and `RefreshInterval` are read only by a `StorePolicyProvider`, from the options passed to its `CreateAsync`.
  - Once a context's pinned snapshot is older than `MaxSnapshotAge`, its queries throw `StoreUnavailable` (17) in every mode except `StaticOnly` while the provider is degraded, which serves attributes alone and never reaches the ceiling.
- `Entities` lists the types that discovery APIs may describe. Nothing is describable until it is exposed.

### DwCaps

```
DwCaps     sealed class; DwPolicyOptions.Caps. Setters: frozen → InvalidOperationException, below Min → ArgumentOutOfRangeException
  Cap                  Default  Min  Counts                                                             Refusal
  MaxPageSize          1000     1    Page.PageSize > cap; a request with no Page is bounded by DefaultPageSize
                                     instead, if one is set                                             CapExceeded (9)
  DefaultPageSize      0        0    3.1.0. 0 = off. When set, a guarded query that sends no Page is given
                                     PageNumber 1 and PageSize min(DefaultPageSize, MaxPageSize). A Page the
                                     caller did send is never replaced. Negative → ArgumentOutOfRangeException  refuses nothing
                                     Applies to Filter, Summary and Segment, terminal and composable alike: the
                                     composable Filter, FilterDynamic and Summary return the query already
                                     paged, so page through the request's Page, not a chained Page(). Where,
                                     Order, Select and Group take no page and are never given one.
  Purposes             empty    -    3.4.0. DwPurposeCaps, get-only: the page caps of each declared purpose,
                                     which replace MaxPageSize and DefaultPageSize for a query whose context
                                     names that purpose (below); every other cap applies to all alike   as the two above
  MaxConditions        50       1    conditions at every nesting depth; Summary: ConditionGroup + Having;
                                     Segment: all condition sets together                               CapExceeded (9)
  MaxConditionDepth    10       1    3.1.0. How deep SubConditionGroups nest, root group = depth 1. Summary:
                                     the deeper of ConditionGroup and Having; Segment: each set on its own  CapExceeded (9)
  MaxConditionSets     10       1    3.1.0. Segment.ConditionSets.Count, sets with no conditions included.
                                     Each set adds a condition or subquery to one statement             CapExceeded (9)
  MaxConditionValues   1000     1    3.1.0. Values carried by the largest single condition: the where
                                     clause, Having and every Segment set. An In / NotIn is one comparison
                                     per value, so one condition could build a predicate of any size    CapExceeded (9)
  MaxAggregates        50       1    3.1.0. Summary GroupBy.AggregateBy.Count: Summary terminals and the
                                     composable Group and Summary. The group floor's own count is not
                                     counted                                                            CapExceeded (9)
  MaxOrderFields       10       1    Orders.Count                                                       CapExceeded (9)
  MaxJoins             5        1    3.6.0. Joins.Count on Filter or Summary                            CapExceeded (9)
  AllowManyToManyJoins false    -    3.6.0, a bool. false refuses a join whose key repeats on both sides of the rows
                                     joined so far, which multiplies them (section 6)                   CapExceeded (9)
  MaxNavigationDepth   4        1    dot segments of any path ("A.B.C.D" passes, 5 segments refused) in
                                     conditions, Selects, Orders, GroupBy.Fields, AggregateBy.Field     CapExceeded (9)
                                     4 is also the depth the attribute walk reads to. Raised above it, a request
                                     can name a path no fragment of that walk reached; the member at the end of
                                     such a path is read for its own attributes (3.3.0, section 14)
  MaxQueryCost         1000     1    sum of cost over every field reference                             QueryCostExceeded (19)
  DefaultFieldCost     1        0    cost of one reference to a field with no [DwCost] or rule weight, and
                                     (3.1.0) of an aggregate with no Field, such as a Count
  MaxAuditEvents       10000    1    undrained audit events one context may hold                        CapExceeded (9);
                                     under Strict outside a dry run, the clause's own field refusal
  MinGroupSize         5        1    k-anonymity floor for guarded grouped summaries; 1 = off           groups suppressed
  SchemaDepth          2        1    default PolicySchemaRequest.Depth
  SchemaCycleLimit     2        1    times one type may appear on one schema path
  MaxSchemaFields      2000     1    fields in one PolicySchema; reaching it sets Truncated, never throws
  IsMinGroupSizeSet    bool, get-only; true once MinGroupSize has been assigned (code or configuration)
  DefaultMinGroupSize  const int = 5
```

- Caps apply only to guarded queries, simulations and schema building. Unguarded calls have no limits.
- The count caps — `MaxConditions`, `MaxConditionDepth`, `MaxConditionSets`, `MaxConditionValues`, `MaxAggregates`,
  `MaxOrderFields` and `MaxPageSize` — are checked before any name is resolved (3.1.0), so an oversized request is
  refused with `CapExceeded` even when it also names a field that does not exist; 3.0.0 resolved names first and
  answered `ConditionMustHasValidFieldName`. `MaxNavigationDepth` needs canonical paths and is checked after them.
- A Segment is one statement: its sets are combined, ordered and paged in the database (section 6), so `MaxPageSize`
  and `DefaultPageSize` bound what it reads as well as what it returns. `MaxConditionSets` bounds how many sets the
  statement carries; a set with no conditions spends nothing from `MaxConditions` or `MaxConditionDepth`.
- `MaxConditionValues` compares the one condition carrying the most values, wherever it is. `MaxConditions` and the
  cost budget see an `In` of any length as one condition and one field.
- Cost charges every reference, duplicates included, before gating, so a later-dropped field still costs.
  - Filter: conditions, Orders, and the Selects the caller wrote.
  - Summary: conditions, `GroupBy.Fields`, and every `AggregateBy` entry: its `Field`, or `DefaultFieldCost` for
    one with no field, such as a `Count` (3.1.0; it was free). Having and Orders are not charged.
  - Segment: every field it names.
  - A projection the library synthesizes is free.
  - The weight is the elected `[DwCost]` or rule weight, else `DefaultFieldCost`. Under `Strict`, a name that matches nothing costs `DefaultFieldCost` too.
  - Where the total is checked depends on the tier (3.1.0). The Convenience tier and every dry run check it before gating. The Strict tier, outside dry run, checks it after every field has passed its gate: a field the caller may not use, weighted or not, is refused as denied first, exactly as a name that matches nothing is, so the budget cannot tell the two apart. An allowed weighted field still gets `QueryCostExceeded` in both tiers.
- Caps and cost count what the caller sent. Forced predicates, the group floor and a default order are added afterwards and count toward neither.
- A cap or cost refusal records a `Denied` decision before throwing.
  - `FieldPath` is `"*"`, or, in the Convenience tier, the path for `MaxNavigationDepth`. Under `Strict` every `CapExceeded` refusal carries `"*"` (3.1.0); the trace keeps the path.
  - `Reason` and `SourceOrigin` name the cap, e.g. `"MaxConditions cap (50), request had 51"`, `"MaxConditionValues cap (1000), request had 1001"`, `"MaxAggregates cap (50), request had 51"`.
  - In dry run it is recorded and not thrown.
- `MaxAuditEvents` throws even in dry run, with `FieldPath` = the audited field. Under `Strict` outside a dry run
  it throws the clause's own field refusal instead of `CapExceeded`, with `FieldPath` `"*"` (3.3.0).
- `MinGroupSize`:
  - The effective floor is the largest of `Caps.MinGroupSize` and the `MinGroupSize` of the transform chain on any aggregated field.
  - Above 1, a guarded `Summary` with a `GroupBy` gets a `Count` column `__dwGroupSize` plus `HAVING __dwGroupSize >= floor` in SQL.
  - `TotalCount` and `PageCount` therefore count only surviving groups.
  - `ToList` / `ToListAsync(Summary)` remove the column from the rows.
  - A summary that itself uses `__dwGroupSize` (as an alias, in Having or in Orders) → `GroupTooSmall` (20).
  - Every guarded grouping path applies it: `ToList` / `ToListAsync(Summary)` and the composable `Group` and `Summary`.
- `MinGroupSize = 1` switches the floor off with no warning. `IsMinGroupSizeSet` distinguishes that from a deployment that never set it.

### Page caps per purpose — DwCaps.Purposes (3.4.0)

`MaxPageSize` and `DefaultPageSize` bound what one response carries, and a deployment sets them for its screens. An
export or a report reads the same rows under the same field policy and was held to the same page: it stopped at the
first page, or walked the rest one page at a time, a statement and a count per page and no single snapshot of the
data. A purpose gives such a read page caps of its own without raising the screens'.

```
DwPurposeCaps : IDictionary<string, DwPageCaps>             sealed class, DynamicWhere.ex.Policies.Config; DwCaps.Purposes
  this[string purpose] : DwPageCaps                         get: a name with none → KeyNotFoundException;
                                                            set: a null value → ArgumentNullException
  Add(string key, DwPageCaps value)                         a name already there, in any case → ArgumentException
  Add(KeyValuePair<string, DwPageCaps> item)
  Remove(string key) -> bool
  Remove(KeyValuePair<string, DwPageCaps> item) -> bool     only where that name holds that instance
  Clear()
  TryGetValue(string key, out DwPageCaps value) -> bool     a null or blank name → false
  ContainsKey(string key) -> bool                           a null or blank name → false
  Contains(KeyValuePair<string, DwPageCaps> item) -> bool   that name holds that instance
  Keys : ICollection<string>                                trimmed, casing as first written
  Values : ICollection<DwPageCaps>    Count : int
  IsReadOnly : bool                                         true once frozen
  CopyTo(KeyValuePair<string, DwPageCaps>[] array, int arrayIndex)    GetEnumerator()
  a null or blank name → ArgumentException (the indexer, Add, Remove);
  once frozen → InvalidOperationException (the indexer's set, Add, Remove, Clear)

DwPageCaps                                                  sealed class, DynamicWhere.ex.Policies.Config
  DwPageCaps()
  MaxPageSize : int? { get; set; }                          null = DwCaps.MaxPageSize; below 1 → ArgumentOutOfRangeException
  DefaultPageSize : int? { get; set; }                      null = DwCaps.DefaultPageSize; below 1 → ArgumentOutOfRangeException
  a set once the posture is frozen → InvalidOperationException, for an instance assigned before startup too
```

```csharp
// appsettings: "Caps": { "MaxPageSize": 1000, "DefaultPageSize": 100,
//   "Purposes": { "excel": { "MaxPageSize": 10000, "DefaultPageSize": 10000 } } }
// or in code, before Configure:
options.Caps.Purposes["excel"] = new DwPageCaps { MaxPageSize = 10_000, DefaultPageSize = 10_000 };
options.Caps.Purposes["audit-logs"] = new DwPageCaps { MaxPageSize = 5000 };   // default page: the deployment's

// The export handler.
context.Purpose = "excel";                       // before the read, set by the host
FilterResult<TenantRow> file = await rows
    .ApplyPolicy(context)
    .ToListAsync(filter, cancellationToken);     // one statement, up to 10,000 rows
bool truncated = file.TotalCount > file.Data.Count;
```

- A query runs under a purpose's page caps when its `DwPolicyContext.Purpose` names that purpose. The name is
  trimmed and compared without regard to letter case, the way a purpose-bound rule matches (section 25). A context
  naming no purpose, or one no entry names, runs under the deployment's caps, so a read that forgets to declare
  itself is bounded like a screen's.
- Only the two page caps are replaced. Every other cap, the cost budget, the field policy and the group floor apply
  to every purpose alike.
- A value left null takes the deployment's cap. A value set is at least 1, so a purpose bounds a read differently
  and cannot switch a bound off. The default page a purpose runs under is bounded by the maximum it runs under, as
  the deployment's is by its own: page 1 at min(DefaultPageSize, MaxPageSize), each the purpose's where it sets one, so
  a default above the maximum is applied as the maximum. A purpose may lower the caps as well as raise them.
  - With the deployment's `DefaultPageSize` at 0 (off), a purpose that sets only `MaxPageSize` leaves a request with
    no page unpaged, as the deployment does. Give the purpose a `DefaultPageSize` to bound one.
- A page above the purpose's maximum is refused, never trimmed: `CapExceeded` (9), `SourceOrigin`
  `"MaxPageSize cap (10000), request had 10001"`, `FieldPath` `"*"`, in both tiers. The
  purpose's caps apply wherever the deployment's do: `ToList`, `ToListAsync` and the dynamic pair with a `Filter`, a
  `Summary`'s page, a `Segment`'s page, and the composable `Page(PageBy)`, `Filter`, `FilterDynamic` and `Summary`.
- A simulation copies the context's purpose, so `PolicySimulator` and `/simulate` answer under the same caps.
- Names: any, and as many as a deployment has (`excel`, `csv`, `pdf`, `audit-logs`). Several names may share one
  `DwPageCaps` instance. Keys are stored trimmed.
- Configuration: `Caps:Purposes:<name>:MaxPageSize` and `Caps:Purposes:<name>:DefaultPageSize`, bound by `Bind` and
  `AddDwPolicies` with `ErrorOnUnknownConfiguration`. A misspelt key inside a purpose, or any other cap there
  (`MaxConditions`), refuses to start with `InvalidOperationException`, and so does a value below 1.
  Environment variables, for a section at `DynamicWhere:Policies`:
  `DynamicWhere__Policies__Caps__Purposes__excel__MaxPageSize=10000`.
- Frozen with the posture: after startup, adding, replacing, removing or clearing a purpose, and setting a value on
  any `DwPageCaps` it holds, one assigned before startup included, throws `InvalidOperationException`, and
  `IsReadOnly` is true.
- A second `DwPolicy.Configure` compares purposes by the caps that apply (above).
- **The purpose is the host's statement, never the caller's.** A request that could name its own purpose could name
  its own page caps, and whatever purpose-bound grants exist. Set it in the endpoint that serves the read; never
  bind it from a request header, a query string or a body. `DwClaimsOptions.Purpose` is a constant for the same
  reason (section 29).

### DwPolicyContext and DwSubject

```
DwPolicyContext                                     sealed class
  DwPolicyContext()
  Subjects            : IReadOnlyList<DwSubject>         read-only view, insertion order
  DryRun              : bool     { get; set; }           dry run for this caller only
  IsPrepared          : bool     { get; }                3.1.0. True once DwPolicy.PrepareAsync has run against it,
                                                         with or without a store. ApplyPolicy(ctx) refuses a
                                                         context where this is false
  Purpose             : string?  { get; set; }           stored trimmed, a blank value as null (3.4.0); matched by
                                                         purpose-bound rules and by DwCaps.Purposes; copied into
                                                         audit events
  PendingAuditEvents  : IReadOnlyList<DwAuditEvent>      a copy of the undrained buffer
  WithSubject(DwSubjectKind kind, string identity)       -> DwPolicyContext    mutates this instance, returns this
  WithValue(string key, object? value)                   -> DwPolicyContext    mutates this instance, returns this
  Identities(DwSubjectKind kind)                         -> IEnumerable<string>
  TryGetValue(string key, out object? value)             -> bool

DwSubject                                           sealed class : IEquatable<DwSubject>
  DwSubject(DwSubjectKind kind, string identity)
  Kind      : DwSubjectKind
  Identity  : string                                 trimmed, casing kept; "" for Global
  Equals / GetHashCode                               Kind + Identity compared OrdinalIgnoreCase
  ToString()                                         "Global" | "<Kind>:<Identity>"

DwSubjectKind   Global=0  Tenant=1  Role=2  User=3  Custom=4
```

- `WithSubject` and `WithValue` return the same instance. Nothing is copied, and a context is not immutable.
- `WithSubject`:
  - a null or whitespace identity → `ArgumentException`, except for `Global`, whose identity is ignored;
  - adding the same kind and identity again (case-insensitive) does nothing.
- `WithValue`:
  - a blank key → `ArgumentException`;
  - an existing key is replaced; keys are case-sensitive;
  - values feed `[DwForceWhere(ContextValue = "key")]`, and an absent key → `MissingContextValue` (12).
- Use one context per request, built completely before `PrepareAsync`.
  - A `User` subject added after `PrepareAsync` makes store-backed queries throw `PolicyContextNotPrepared`.
  - Calling `PrepareAsync` again replaces what was pinned.
- A context serves the one snapshot pinned at `PrepareAsync`. Once it is older than `MaxSnapshotAge`, store-backed queries throw `StoreUnavailable`, so never cache contexts across requests.
- Queries may share one context concurrently, because the audit buffer is locked. Subjects and values are not synchronized: finish building before querying.
- `Purpose` is stored trimmed, and a null, empty or blank value is stored as null (3.4.0). A rule's purpose was
  already trimmed where the rule is built, so `" export "` on a context now means to a purpose-bound rule what it
  means to a purpose's page caps; it used to match no rule. The host sets it, never the caller (page caps per
  purpose, above).
- There is no public correlation id or attachment API; `IsPrepared` (3.1.0) says only that `PrepareAsync` ran.

---

