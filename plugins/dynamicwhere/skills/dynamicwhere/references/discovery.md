<!-- Generated from llms.txt section 23 by build/skill/generate.mjs. Do not edit. -->

## 23. Discovery: catalogue, schema, simulation

### DwEntityCatalog

```
DwEntityCatalog                                     sealed class, DynamicWhere.ex.Policies.Discovery; DwPolicyOptions.Entities
  DwEntityCatalog()
  Expose<T>(string? name = null)              -> DwEntityCatalog    chainable
  Expose(Type type, string? name = null)      -> DwEntityCatalog
  Resolve(string? name)                       -> Type?     public name (case-insensitive), then exact Type.FullName; else null
  NameOf(Type type)                           -> string?   public name; null when never exposed
  ToArray()                                   -> Type[]
  Entities                                    : IReadOnlyDictionary<Type, string>   read-only view
  IsEmpty                                     : bool
  Freeze()                                    -> void
```

- A null or blank `name` means `type.Name`; names are trimmed.
- Errors:
  - a name already held by another type → `ArgumentException`;
  - null type → `ArgumentNullException`;
  - exposing after `Configure` → `InvalidOperationException`.
- Exposing a type again under another name keeps the old name resolvable, and `NameOf` returns the newest.
- Only exposed types can be described. `Resolve` gives the same null for a type that does not exist and one never exposed.

### PolicySchemaBuilder

```
PolicySchemaBuilder                                 static class
  Describe(Type entityType, DwEntityCatalog catalogue, DwPolicyContext context, DwPolicyOptions options,
           PolicyResolver resolver, PolicySchemaRequest? request = null)        -> PolicySchema
  ResolveNavigation(Type entityType, string path, DwPolicyContext context,
                    DwPolicyOptions options, PolicyResolver resolver)           -> string?   canonical navigation path or null

PolicySchemaRequest                                 sealed class; every member optional
  Paths  : IReadOnlyList<string>?  { get; init; }   navigation roots, canonical or alias per segment; null/empty = the entity
  Depth  : int?                    { get; init; }   levels from each root; null = Caps.SchemaDepth; 1 = the root's own fields
```

```csharp
PolicySchema schema = PolicySchemaBuilder.Describe(
    typeof(Employee), DwPolicy.Options.Entities, caller, DwPolicy.Options, DwPolicy.Resolver,
    new PolicySchemaRequest { Paths = new[] { "Manager" }, Depth = 2 });
```

```
PolicySchema                                        sealed class
  Entity      : string                              catalogue name
  EntityType  : string                              Type.FullName, what rules match on
  Roots       : IReadOnlyList<string>               canonical roots; empty when rooted at the entity
  Depth       : int                                 levels actually covered after clamping (largest over roots)
  MaxDepth    : int                                 Caps.MaxNavigationDepth
  Truncated   : bool                                MaxSchemaFields cut Fields short
  RefusesSelects : bool { get; init; }              (3.5.0) the entity declares [DwEntity(RefuseSelects = true)]: its
                                                    guarded queries refuse any Selects the caller sends and return
                                                    whole rows. Said once for the entity, whatever Paths roots the view
  RefusesJoins   : bool { get; init; }              (3.6.0) the entity declares [DwEntity(RefuseJoins = true)]: no
                                                    guarded query joins it, and CanJoin is false for every field
  RefusesFrom    : bool { get; init; }              (3.8.0) the entity declares [DwEntity(RefuseFrom = true)]: no
                                                    request run through PolicySources names it as its From. It
                                                    can still be a join target, unless RefusesJoins is true too
  Fields      : IReadOnlyList<PolicySchemaField>    by Group (ungrouped last), Order (null last), Name; case-insensitive
  Nodes       : IReadOnlyList<PolicySchemaNode>     by Path

PolicySchemaField                                   sealed class
  Path              : string                        canonical path; what a rule names
  Name              : string                        alias, else Path; what a caller-facing UI shows
  Parent            : string?                       navigation path it hangs under; null for the entity's own fields
  DataType          : DataType
  CanWhere  CanSelect  CanOrder  CanGroup  CanAggregate  CanSegment  CanJoin : bool
  Can(PolicyFeature feature) -> bool
  IsMasked          : bool                          Select effect is Mask: the value is transformed on output
  AllowedOperators  : IReadOnlyList<Operator>?      null = unrestricted
  AllowedValues     : IReadOnlyList<string>?
  IsRequiredInWhere : bool
  CostWeight        : int                           elected weight, else Caps.DefaultFieldCost
  Label  Description  Group : string?    Order : int?

PolicySchemaNode                                    sealed class
  Path            : string
  Name            : string                          alias, else Path
  Parent          : string?                         null at the root of the view
  Entity          : string?                         catalogue name of the navigation's type; null when not exposed
  Depth           : int                             level of this node's own fields; the entity's fields are level 1
  Expanded        : bool                            the walk listed its fields
  RemainingDepth  : int                             navigation levels a request rooted here could still return; 0 = nothing to open
```

- A field is listed only when:
  - its type maps to a `DataType`, and
  - the caller may use it for at least one feature.
- A fully denied field (`[DwDenied]`) never appears. Audited fields are not marked.
- A part of an application's struct is described as its struct member's policy leaves it (3.4.0):
  `[DwNoWhere, DwNoOrder]` on `LocalizedText Name` lists `Name.Ar` with `CanWhere` and `CanOrder` false and
  `CanSelect` true.
- On an entity with `RefusesSelects` (3.5.0) each field's `CanSelect` keeps its meaning, whether the field's value
  comes back: every field the caller may select still does, in a row the caller cannot narrow. A front end offers no
  column picker for such an entity rather than hiding its columns.
- The entity is level 1; a root path of n segments is level n + 1. A root at level L walks to `min(L + Depth - 1, MaxNavigationDepth)`.
  - A larger `Depth` is clamped, never refused; read `Depth` and `MaxDepth` back.
  - `Depth < 1` → `ArgumentException`.
- A navigation is expanded while it is below that level and its type has appeared fewer than `SchemaCycleLimit` times on the path.
  - The count restarts at each requested root, so `Manager.Manager` is described by requesting it as a root.
- Expanded nodes with nothing usable beneath them are removed. Unexpanded nodes are listed without checking beneath.
- Overlapping roots list each field and node once.
- Reaching `MaxSchemaFields` stops the walk and sets `Truncated`.
- `Describe` → `ArgumentException` when:
  - the type is not exposed;
  - a root names nothing;
  - a root names a simple field the caller can see;
  - a root has `>= MaxNavigationDepth` segments.
- A root naming a field the caller cannot use is answered as naming nothing.
- `ResolveNavigation` returns null for nothing, and throws `ArgumentException` for a blank path, a visible simple field, or a path too deep.
- A schema is resolved for the caller on every call and never cached. With a store configured, the context must be prepared.

### PolicySimulator

```
PolicySimulator                                     static class
  Simulate<T>(Filter filter, DwPolicyContext context, DwPolicyOptions options, PolicyResolver resolver)    -> PolicySimulation<Filter>
  Simulate<T>(Summary summary, DwPolicyContext context, DwPolicyOptions options, PolicyResolver resolver)  -> PolicySimulation<Summary>
  Simulate<T>(Segment segment, DwPolicyContext context, DwPolicyOptions options, PolicyResolver resolver)  -> PolicySimulation<Segment>
  Simulate<TClause>(Type entityType, TClause clause, DwPolicyContext context,
                    DwPolicyOptions options, PolicyResolver resolver)                                      -> PolicySimulation<TClause>
  where T : class; where TClause : class

With joins (3.6.0): each JoinBy.Target is the type joinTargets maps it to
  Simulate<T>(Filter filter, IReadOnlyDictionary<string, Type> joinTargets, DwPolicyContext context,
              DwPolicyOptions options, PolicyResolver resolver)                                            -> PolicySimulation<Filter>
  Simulate<T>(Summary summary, IReadOnlyDictionary<string, Type> joinTargets, DwPolicyContext context,
              DwPolicyOptions options, PolicyResolver resolver)                                            -> PolicySimulation<Summary>
  where T : class

By From, not generic (3.8.0): the root is the type fromSources maps the request's From to
  Simulate(Filter filter, IReadOnlyDictionary<string, Type> fromSources, DwPolicyContext context,
           DwPolicyOptions options, PolicyResolver resolver)                                               -> PolicySimulation<Filter>
  Simulate(Summary summary, IReadOnlyDictionary<string, Type> fromSources, DwPolicyContext context,
           DwPolicyOptions options, PolicyResolver resolver)                                               -> PolicySimulation<Summary>
  Simulate(Segment segment, IReadOnlyDictionary<string, Type> fromSources, DwPolicyContext context,
           DwPolicyOptions options, PolicyResolver resolver)                                               -> PolicySimulation<Segment>

PolicySimulation<TClause> where TClause : class     sealed class
  PolicySimulation(TClause? clause, PolicyTrace trace, PolicyException? refusal)
  Clause    : TClause?            sanitized copy: drops applied, forced predicates injected, names canonical; null when refused
  Trace     : PolicyTrace
  Refusal   : PolicyException?    null when it would run
  WouldRun  : bool                Refusal is null
```

```csharp
PolicySimulation<Filter> sim = PolicySimulator.Simulate<Employee>(filter, caller, DwPolicy.Options, DwPolicy.Resolver);
if (!sim.WouldRun) logger.LogInformation("{Code}", sim.Refusal!.ErrorCode);
```

- It sanitizes only: no database, no transforms, and no audit events on `context`, because it runs on a copy. The clause passed in is not modified.
- A `PolicyException` becomes `Refusal`. Any other exception propagates, unwrapped even from the runtime overload.
  - Under `Strict`, outside dry run, a path that matches nothing is therefore a `Refusal` with the clause's `FieldDeniedFor*` code and `FieldPath` `"*"`, not a `LogicException` (3.1.0). The `Trace` names it.
  - A `Summary` whose `GroupBy` is null throws `LogicException` `GroupByMustHasAtLeastOneField` (3.5.0), as the
    query refuses it. Until 3.5.0 the sanitizer read past it and the simulation reported a summary that would run.
  - A `Filter` or `Segment` that sends a non-empty `Selects` for a type declaring `[DwEntity(RefuseSelects = true)]`
    is a `Refusal` with `SelectsRefused`, `FieldPath` `"*"`, `Feature` `Select` and `SourceOrigin`
    `"DwEntityAttribute(RefuseSelects = true)"` (3.5.0), once its names have been gated as the query gates them, so a
    denied name under `Strict` is still `FieldDeniedForSelect` there. The `Trace` holds the `Denied` decision on `"*"`.
- A simulated `Filter` or `Segment` that sends no orders gets the type's `DefaultOrder` in `Clause.Orders`, less the fields the caller may not order by (3.1.0).
  One that sends orders gets them followed by the default's fields they do not name when `DefaultOrderAsTiebreak`
  asks for it, on the type or the posture (3.5.0, section 13); so does the `filter` `POST /simulate` returns.
- A simulation has no source, so it reads T as a source it cannot see into (3.2.0): every denial beneath a member
  counts, and with no `Selects` a synthesized `Clause.Selects` keeps only members holding a value. The guarded query
  over a projected row keeps its assigned objects, one over an entity keeps its columns, owned and complex members
  and asks only about denials whose value it loads, and one in memory keeps values only.
- Runtime overload errors:
  - a value-type `entityType`, or a `TClause` other than `Filter`, `Summary` or `Segment` → `ArgumentException`;
  - null entity, context or options → `ArgumentNullException`.
- The `joinTargets` overloads (3.6.0) simulate a `Filter` or a `Summary` that carries `Joins` on a root `T`.
  `joinTargets` maps each target name the request may join to its row type, and stands for the `joinSources` of the
  guarded call: a target is found by the key written exactly as it, or else by the one key equal to it ignoring
  case and outer spaces, and one the map does not hold is refused as the guarded call refuses a target absent from
  `joinSources`. The two overloads without the map resolve a request's targets from `options.Entities` instead. A
  null `joinTargets` → `ArgumentNullException`.
- The `fromSources` overloads (3.8.0) simulate a request run through `PolicySources` (section 13). `fromSources` maps
  each name a guarded call would offer to its row type, and stands for the dictionary of queries.
  - `From` passes the gate the guarded call passes it through, with the same `RequireFrom`, `DefaultFrom`,
    `RequireCatalogForFrom` and `RefuseFrom`, so a refused source is a `Refusal` equal to the one enforcement
    raises, member for member: `FromSourceDenied`, with `Feature` `Segment` for a segment.
  - What the guarded call throws as a `LogicException` propagates here too: `FromMustHasValidSource`, and,
    outside the strict tier or in a dry run, `FromSource[<from>]NotFound` and
    `FromSource[<from>]ElementTypeMustBeReferenceType` for a name mapped to a type that is not a class other than
    `string` and `object`: a value type, an interface, an open generic type such as `typeof(List<>)`, a pointer or
    a by-reference type. Under `Strict`, outside a dry run, each is the `FromSourceDenied` `Refusal` of a name the
    map does not hold. A map holds types, so it cannot say a source is a wrapper that is not generic.
  - A filter's or a summary's joins are simulated against the same map, limited to the exposed names under
    `RequireCatalogForFrom` as the guarded call limits them.
  - A null clause, map, context, options or resolver → `ArgumentNullException`. Nothing is audited.
- Handle-level refusals are not simulated: `QueryStringDenied`, `TransformRequiresMaterialization`, `PolicyRequired`,
  and the `PolicyContextNotPrepared` that `ApplyPolicy(context)` raises. The simulator never reads `IsPrepared`, so
  without a store an unprepared context simulates as `WouldRun`; a store provider still refuses a context it never
  prepared.
- A simulated Summary's `Clause` includes the floor's `__dwGroupSize` aggregate and its HAVING.

---

