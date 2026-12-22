<!-- Generated from llms.txt section 32 by build/skill/generate.mjs. Do not edit. -->

## 32. Traps — policies

Read before generating policy attributes.

1. **A transform without `[DwNoOrder]` leaks through sorting.** ORDER BY runs on the stored value, so
   paging ranks the real values. `ValidateModel` only warns.
2. **`AllowAggregate = true` needs a floor above 1.** Aggregation runs in SQL before any transform. The
   default `Caps.MinGroupSize` of 5 covers it, but `Caps.MinGroupSize = 1` with no per-field `MinGroupSize`
   lets `MAX` over one row return that row's value.
3. **What protects a masked but filterable column is `[DwOperators]`, not the mask.** Allow only `Equal`
   and `In`, so a caller can confirm a known value but cannot sweep for one.
4. **A forced predicate wraps the caller's group; it never merges into it.** The result is
   `(A OR B) AND TenantId = 5`. Do not hand-build the equivalent.
5. **`[DwDenied]` on a class navigation denies only that path; `Contact.Email` stays open.** Either decorate the
   members of the navigated type, which applies on every path reaching them (up to 4 segments), or deny
   each child path. A `"*"` rule denies every field of the entity, and `"Contact.*"` is not a wildcard.
   A class is a navigation whose members are separate fields. Two kinds of member are not, and a path beneath
   them takes their policy: one whose type the framework declares (`Salary.Value`, `Secret.Length`,
   `Born.Year`, `Bag.Count`, since 3.3.0), where nothing can be decorated, and one holding an application's own
   struct or a collection of them (`Iban.Number`, since 3.4.0), because a struct is a value. Either takes the
   member's denials, operators, cost and audit, never its alias, required filter, forced scope or description,
   and a struct's parts keep their own attributes beside it (section 14). A member declared as a nullable
   struct is covered too, its parts named through `Value` (trap 41).
6. **The default token scope is the field path relative to the queried entity.** Equal member paths on
   two entities share tokens, while the same member reached through a navigation gets different tokens.
   Set `TokenScope` wherever tokens must or must not match.
7. **Neither `Hash` nor `Tokenize` hides equality.** A caller who writes a value and reads it back learns
   its stand-in. `Hash` emits 64 hex characters and `Tokenize` 32, so switching strategies changes the
   column width.
8. **Prepare the context once per request.** Since 3.1.0 `ApplyPolicy(context)` raises
   `PolicyContextNotPrepared` for a context that skipped `PrepareAsync`, with or without a store; with
   attributes alone `PrepareAsync` reads nothing but records that it ran. With a store, adding a `User`
   subject after preparation also raises it.
9. **Transforms rewrite the returned instances**, which were loaded `AsNoTracking`. Never attach and save
   them. `AsUnguardedQueryable()` output is never transformed.
10. **The group floor removes rows; it never refuses.** It applies to every guarded summary by default
    (5). `TotalCount` excludes removed groups, and a result with only small groups is empty.
11. **Policy attributes on public fields are ignored.** `AttributeUsage` allows `Field`, but only
    properties are read.
12. **`RequirePolicy` guards only DynamicWhere.ex extension methods.** Plain LINQ or EF on the `DbSet` is
    not intercepted.
13. **No runtime rule can unmask a field.** An Allow rule on Select leaves the mask running. A sealed
    transform also adds a sealed Mask on Select, so no rule can deny Select either; mark the transform
    `Overridable` if a rule must be able to.
14. **`Overridable` does nothing on `[DwOperators]` or `[DwForceWhere]`.** A rule cannot widen a sealed
    `[DwAudit]` either.
15. **Aliases rename output columns only in dynamic filter results and summaries.** Typed results keep
    member names.
16. **`[DwAudit]` records what the request reads, not only what it names (3.3.0).** A field the request names
    and a `DefaultOrder` field the query orders by (3.1.0), plus every audited member a projection the caller
    did not name hands back, and every audited member the rows hand back where no path of the policy names it
    (sections 14 and 22) — one event per path per query. A default field left out for the caller still records
    nothing. Until 3.3.0 a request without `Selects` returned audited columns with no `Select` event at all, so a
    deployment upgrading sees more events and can reach `Caps.MaxAuditEvents` where it did not.
17. **`AmbiguousGroupKey` compares only the transformed keys.** A summary mixing untransformed and
    transformed keys can be refused even though its rows differ.
18. **`[DwFormat]` ignores its format for a string value.** `[DwGeneralize(GeneralizeMode.Round, ...)]`
    plus `[DwFormat("C0")]` on a string member returns the plain rounded number.
19. **The composable `Group` and `Summary` return a query you materialize yourself.** The floor and the forced
    predicates are applied, but nothing transforms or renames those rows, and a type whose values are
    transformed on the way out for this caller refuses both with `TransformRequiresMaterialization` — since
    3.3.0 including a type whose only transform sits where the policy names no path, on a member a subtype
    declares or five segments down (section 13).
20. **`ValidateModel` does not catch a malformed `[DwAlias]` name.** A blank, dotted or `"*"` alias throws
    `ArgumentException` on every guarded query of the type, and of any type that navigates to it. Since 3.1.0
    it does report a malformed `[DwForceWhere]`.
21. **Raising `Caps.MaxNavigationDepth` above 4 reaches past the attribute walk.**
    `AttributePolicyProvider.MaxDepth` is a constant 4, so no fragment of the walk names a path of 5 or more
    segments. Since 3.3.0 the attributes of the member at the end of such a path are read directly — the deny
    family, `[DwOperators]`, the transform stages, `[DwCost]`, `[DwAudit]`, `[DwDescribe]` and allowed values —
    by any resolver that reads attributes, and a transform declared there is applied wherever a row carries the
    member (section 18), so `Selects` naming it returns it transformed, though it cannot be a grouping key or an
    aggregated field. What is
    declared about the queried entity itself is not read there, as it is not around a cycle: `[DwAlias]`,
    `[DwRequireWhere]`, `[DwForceWhere]`. Until 3.3.0 such a member was allowed and untransformed. Since 3.4.0 the
    attributes of each application struct such a path passes through are read the same way.
22. **A guarded query over an in-memory source masks your objects.** `list.ApplyPolicy(ctx).ToList(filter)` without
    `Selects` returns the list's own instances and transforms them in place, so the list stays masked afterwards.
    EF Core queries run `AsNoTracking` and are unaffected. Query a copy, or send `Selects`.
23. **Dry run returns what the policy would withhold.** Denied fields come back, forced predicates are not applied
    (rows outside a tenant scope appear), caps and cost do not refuse. Only transforms still run. Never enable it
    for callers who must not see everything.
24. **A store provider renews its snapshot from the poll, not only from a reload.** A poll that reads back the
    version being served stamps the load time and clears the degraded flag. With `autoRefresh: false` nothing
    renews it: call `RefreshAsync` more often than `MaxSnapshotAge`, or every guarded query starts throwing
    `StoreUnavailable`. A context pinned before a renewal is refused either way — prepare one per request.
25. **`new PolicyResolver(...)` does not include `AttributePolicyProvider`.** With the four-argument `ApplyPolicy`,
    `PolicySimulator` or `PolicySchemaBuilder`, attributes are ignored unless the list contains
    `new AttributePolicyProvider()`. `DwPolicy.Resolver` always contains it.
26. **`ApplyPolicy` works without `DwPolicy.Configure`** — on a frozen default: Convenience tier, floor 5, no salt,
    no vault, no store. A startup path that forgets `Configure` silently runs the weaker tier.
27. **`DwPolicy.ValidateModel` throws when any error exists** (`InvalidOperationException` listing all of them), so
    code that checks `report.Errors` afterwards never runs. Use `PolicyModelValidator.Inspect` to get the report
    without throwing; log its `Warnings`.
28. **An existing `catch (LogicException)` also catches policy refusals and deployment faults** (`StoreUnavailable`,
    `MissingHashSalt`, `MissingTokenVault`, `PolicyContextNotPrepared`). Catch `PolicyException` first (section 30).
29. **Guarded dynamic and summary rows become `ExpandoObject`** when an alias renames a column or the group floor
    applied (every guarded `ToList(Summary)` with the default floor). System.Text.Json writes their keys as they
    are (`"Name"`, `"dept"`), not in the camelCase of the envelope.
30. **`AddDwPolicies` builds its own options instance.** A `StorePolicyProvider` reads `StoreFailure`,
    `MaxSnapshotAge` and `RefreshInterval` from the options given to `CreateAsync`; with a store, bind and configure
    by hand (section 12).
31. **POST /rules cannot write transforms, operator lists, forced predicates or facts.** Its body has no field for
    them. Write such rules with `IDwPolicyWritableStore.UpsertAsync(new PolicyRule(...))`.
32. **A stored rule can throw on every query.** No store and not POST /rules validates a rule's alias or its forced
    predicate's field; a bad one is saved and then throws `ArgumentException` on the query path for every caller it
    applies to. Build rules in a test with `new PolicyRule(...)` and `ToFragment()` first.
33. **Under the Strict tier `result.Policy` is null.** Since 3.1.0 a guarded result carries the trace only when
    `DwPolicyOptions.IncludeTraceInResult` allows it, and null follows the tier: off under Strict. Read
    `PolicyQueryable<T>.LastTrace` in-process. Setting the option to true sends the dropped fields, the attributes
    that sealed them and every injected predicate to whoever reads the result.
34. **Under the Strict tier a misspelt field is a policy refusal, not a validation error.** Since 3.1.0 a path that
    matches nothing throws `PolicyException` with its clause's `FieldDeniedFor*` code, exactly as a denied field
    does, instead of `LogicException("ConditionMustHasValidFieldName")`; under the section 30 mapping that is a
    403, not a 400. Its `FieldPath` is `"*"` and `RuleId` and `SourceOrigin` are null, as on every such refusal,
    so never build a message or a log line from them; a `PolicySimulator` trace and the `AuditRefusals` event
    name the field.
35. **`AllowNull = true` widens the rows, not the caller, and never satisfies `[DwRequireWhere]`.** A context
    without the value is still refused with `MissingContextValue`. The injected
    `(field op value OR field IS NULL)` is an `Or`, not a narrowing condition, so a `[DwRequireWhere]` on the
    same member still demands the caller's own filter.
36. **With `AuditRefusals` on, a sink receives refusals beside uses.** An event whose `ErrorCode` is not null
    records a refused query: its `Effect` is `Deny`, its `FieldPath` can be `"*"` or a name that matches nothing
    on the type, and it is written whether or not any field carries `[DwAudit]`. Branch on `ErrorCode` before
    counting an event as an access.
37. **`[DwEntity(DefaultOrder = ...)]` orders only guarded queries, and is a tiebreak only when asked.** Unguarded
    calls ignore it. A caller who sends any `Orders` gets exactly those, so rows tied on them can still move between
    pages, unless `DefaultOrderAsTiebreak` (3.5.0, on the type or the posture) ends them with the default, and an `IQueryable` ordered before `ApplyPolicy`, or by a composed `Order` before `Page`, keeps its own
    order; a list sorted in memory before `ApplyPolicy` is not seen as ordered and gets the default, so send the
    order with the filter. A projected query takes the default only when its outermost `Select` builds T in an
    object initializer assigning every default field a column (3.2.0); a computed value, even one EF Core could
    translate, leaves it unordered, and the guarded `Select` composed afterwards never takes it.
    A default field the caller may not order by is left out without an error. End every
    order meant for paging with a unique field, such as the key.
38. **A `[DwEntity]` on a derived type replaces its base type's.** The attribute allows one per type, and .NET
    inheritance hands a derived type its own when it declares one, so the base type's `RequirePolicy`,
    `DefaultOrder`, `DefaultOrderAsTiebreak`, `RefuseSelects` (3.5.0) and `RefuseJoins` (3.6.0) are gone rather than merged. `[DwEntity(DefaultOrder = "Id")]` on a
    subclass of a `RequirePolicy` type lets a DynamicWhere call on the subclass run without `ApplyPolicy`, and
    `[DwEntity(RequirePolicy = true)]` on a subclass of a `RefuseSelects` type lets its callers narrow it again.
    Repeat every setting on the derived type.
39. **The purpose is the host's, never the caller's (3.4.0).** `DwPolicyContext.Purpose` selects a purpose's page
    caps in `DwCaps.Purposes` and every purpose-bound rule. Bound from a request header, a query string or a body, it
    lets a caller pick the largest page any purpose allows, and whatever a purpose-bound rule grants. Set it in the
    endpoint that serves the export. A purpose no entry names runs under the deployment's caps with nothing said,
    so a misspelt name, in the configuration or in code, bounds the export like a screen.
40. **A projection built with a constructor hides its members from every clause (3.4.0).** EF Core follows a member
    only through an initializer's binding, so `Select(t => new Row { Name = new LocalizedText(t.NameAr, t.NameEn) })`
    leaves `Name.Ar` impossible to filter, order, group or aggregate: under `Strict` it is refused as an unknown name
    is, and elsewhere EF Core throws. Write `new LocalizedText { Ar = t.NameAr, En = t.NameEn }`. `Selects` is
    unaffected.
41. **A struct's parts share its denial, a nullable struct's included (3.4.0).** `[DwNoWhere]` on a
    `LocalizedText Name` refuses a filter on `Name.Ar` too, where a class navigation's denial would not. On a
    `LocalizedText? Alias` it refuses `Alias.Value.Ar`, which the policy reads as `Alias.Ar`, and `Alias.HasValue`.
    To keep one part filterable, deny the member with `Overridable = true` and allow the part with a rule.
42. **A struct a transform changes must be writable where it is held (3.4.0).** A struct is a copy, so a masked
    member of one is written back into the member, list position or outer struct that held it. A struct held by a
    member with no setter, structs in a collection that cannot be written by position (a `HashSet<T>`), and a
    struct that is a dictionary's value cannot be, and the query fails with `InvalidOperationException` rather than
    return the stored value. Give such a member a setter and hold such structs in a list or an array. Until 3.4.0
    no transform on a struct's member was applied at all (section 18).
43. **`RefuseSelects` refuses nothing without a policy (3.5.0).** `[DwEntity(RefuseSelects = true)]` is read by the
    gate, so only a guarded query refuses a caller's `Selects`. A type that sets it without `RequirePolicy` can still
    be queried with the core methods, and that query projects as asked: the partial row the flag exists to prevent.
    Write `[DwEntity(RequirePolicy = true, RefuseSelects = true)]`; `ValidateModel` warns about the flag alone, and a
    derived type that declares a `[DwEntity]` of its own needs both again.
44. **An unguarded join is bounded by nothing (3.6.0).** `MaxJoins`, `AllowManyToManyJoins` and the join-key check belong
    to the policy layer. A public endpoint that takes `joins` without `ApplyPolicy` lets a caller pair any two listed
    sources on any column, so one request can ask for more rows than the database can count. Guard it, or check the
    request's `Joins` before running it.
45. **`RefuseFrom` closes the root, not the table (3.8.0).** A request rooted at another source still joins a
    `[DwEntity(RefuseFrom = true)]` type and reads its rows, and the join answering says the type is there. Add
    `RefuseJoins = true` to close it to callers. And the flag refuses nothing without a policy: an unguarded
    dictionary call names the type as its root, so write `[DwEntity(RequirePolicy = true, RefuseFrom = true)]`.
46. **A dictionary of sources is an allow-list of whole tables (3.8.0).** Every key is a root and a join target for
    any caller of the endpoint. Go through `sources.ApplyPolicy(context)`, list only what those callers may read,
    and prefer `Strict` with `RequireCatalogForFrom`: an unknown, an unexposed and a closed name, and a listed
    source no request can run on, are then refused alike. Under `Convenience` the answers differ, so a caller can
    list the names the host holds.
47. **A typed call ignores `From` (3.8.0).** `db.Orders.ApplyPolicy(caller).ToListAsync(filter)` reads orders when
    the body says `"from": "Invoices"`, and refuses nothing. Only `PolicySources` and the dictionary extensions
    read `From`, so a body's `from` was not checked merely because the call was guarded.
48. **One dictionary, and one `PolicySources`, for each request (3.8.0).** A dictionary of `db.Orders` built once at
    startup shares one `DbContext` between concurrent requests, and EF Core fails the second query. Build both
    inside the handler, from the injected context and the prepared caller.
49. **`PolicySources.From<T>` is guarded; `AsUnguardedQueryable()` after it is not (3.8.0).** `From<T>` returns a
    `PolicyQueryable<T>`: finish with one of its terminals. Composing LINQ on `AsUnguardedQueryable()` reads every
    tenant's rows unmasked, as on any handle. The unguarded `sources.From<T>` is a plain `IQueryable<T>` from the
    start.
50. **A source typed as a base class obeys the base class's policy (3.8.0).** `["People"] = db.Managers.Cast<Employee>()`
    is a source of `Employee`: `Manager`'s `RefuseFrom`, `RequirePolicy`, forced scope and field policies are not
    read for it, exactly as for a typed `ApplyPolicy<Employee>`. List a source by the type whose policy it must obey.

---

