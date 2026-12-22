<!-- Generated from llms.txt section 17 by build/skill/generate.mjs. Do not edit. -->

## 17. Enforcement by tier and dry run

Under `Strict` outside a dry run, a path that exists on the type but names no value the query can compute is refused
as an unknown name is (3.3.0), with the clause's own code and `FieldPath` `"*"`, in every clause the database has to
compute: a filter, an order, a grouping key, an aggregated field, and a filter or an order inside a `Segment`. Since
3.4.0 that includes a path through a member the projection builds by calling an application type's constructor with
arguments, which EF Core cannot follow (below).

`Selects` is not one of them. A projection is the last thing the provider builds, and EF Core evaluates that one on
the client when it cannot translate it, so `Selects` naming such a member returns its value exactly as before.

What decides:

```
Source of the rows                                   What the set of producible members is read from   Name.IsEmpty
entity query                                         EF Core model of the queried type: columns
                                                     (shadow included), owned, complex, navigations    refused
Select(...) before ApplyPolicy building the row      that initializer's assignments, at every level,
                                                     both branches of a conditional included           refused
  ... a member assigned from something else: a       nothing; the assignment is not one this shape
      method call, a captured value, a subquery,     reads
      two branches building it two ways                                                                left alone
  ... a member it copies whole: Name = role.Name     the model, beneath the copied member              refused
  ... a member or a row it builds by calling an      the members an initializer beside the
      application type's constructor with            constructor binds; EF Core follows no other
      arguments (3.4.0)                                                                                refused
rows in memory (EnumerableQuery)                     nothing; the getter runs                          runs
beneath a column, converted or not                   nothing; the converter decides                    left alone
a framework member: Length, Year, HasValue           nothing; the provider translates it               runs
a source the library cannot read into                nothing                                           left alone
a provider in front of EF Core                       nothing; it rewrites what EF Core cannot
                                                     translate                                         left alone
a column only a subtype maps, through the base       the queried type's model, which EF Core
                                                     translates against                                refused
a projection another provider ran                    nothing; its rules are its own                    left alone
```

- The `Length, Year, HasValue` row says whether such a path is computable, and it is. Its *policy* is the
  member's own since 3.3.0 (section 14), so it runs only where that member may be used for that feature.
- A projection is read only as far as its initializer can be read: a nested initializer, a member copied from the
  entity, a value built and left empty, and a conditional over those, a null branch included. A member assigned
  nothing but a null is left alone. Past `MaxComplexDepth` (eight levels) it stops reading and stops speaking. Such
  a path reaches the provider and fails there, as before 3.3.0.
- `left alone` is not a promise that the path runs: the policy does not refuse it, so it behaves
  exactly as it does unguarded. `Name.IsEmpty` beneath a column mapped through a value converter
  still fails inside the provider.
- An unmapped getter on the entity itself (`Display => $"{Code}:{Id}"`) is refused for the same reason.
- The rule is EF Core's own provider's — that exact type, from EF Core's own assembly. A provider that wraps EF
  Core — LinqKit's `AsExpandable()`, DelegateDecompiler's `Decompile()` — rewrites what EF Core cannot translate, so
  its rows are left alone, over a projection and over an entity alike. Every other provider is left alone for the
  same reason turned around, a host's own through `ReplaceService<IAsyncQueryProvider, …>` included: the library
  cannot tell one that rewrites from one that passes straight through, and refusing on that guess would take back a
  query the rewriting host answers today. A rewrite inside EF Core's own pipeline — a member-translator plugin, a
  replaced query preprocessor — leaves EF Core's own provider in place, so such a member is refused.
- An anonymous type has no member refused here, and neither does a member assigned from a subquery (below): EF Core
  follows each member of an anonymous type to its argument.
- A row or a member an application type's constructor builds with arguments has every member the constructor leaves
  unbound refused (3.4.0): EF Core follows a member only through an initializer's binding. So
  `new LocalizedText(t.NameAr, t.NameEn).Ar` cannot be translated, while
  `new LocalizedText { Ar = t.NameAr, En = t.NameEn }.Ar` is `t.NameAr` and translates to the column. Build such a
  member with an initializer. The trace records the reason given below.
  - A row built by its own constructor, a positional record row (`Select(t => new TenantRecord(t.Id, t.NameAr))`),
    has every member a clause names refused. An unfiltered, unsorted read of it still works.
  - A clause on the constructed member itself is refused too (`ORDER BY Name`, `Label IsNotNull`): EF Core can
    neither order by nor compare a value it would have to build on the client. Selecting it still works.
  - A constructor with an initializer beside it (`new Money(t.Amount) { Currency = t.Currency }`): a member the
    initializer binds (`Money.Currency`) stays usable, and a member left to the constructor (`Money.Amount`) is
    refused.
  - A conditional: a constructor in either branch refuses what that branch leaves unbound, whatever the other
    branch binds, because EF Core reads the member through both branches.
  - Left alone, as before: an anonymous type, whose constructor names its members; the framework's own types
    (`new DateTime(y, 1, 1)`), which a provider may translate; a collection; a type the EF Core model stores as a
    column on any entity, through a value converter or as a spatial point; a projection with no EF Core entity
    behind it; a provider that is not EF Core's own; rows in memory. `Convenience` and a dry run fail as the
    unguarded query does.
  - A selection through such a member still works: EF Core evaluates the last projection on the client.
  - 3.3.0 read a constructor with arguments as saying nothing about which member each value sets and refused no
    member of such a row, so every clause on one went on to fail inside the provider: a five-hundred.
- A member assigned through a sequence operator — `Lines = o.Lines.ToList()`, `o.Lines.Where(…).ToList()`, a
  subquery building rows of its own — is left alone as well: what the row holds is not what the navigation holds,
  and reading it as the navigation would refuse a member the row carries.
- A row the library itself projected reads like any other: the core's typed `Select` null-guards every nested node
  it builds, and both branches of that guard are read, so `Select` composed and then filtered refuses what the bare
  handle refuses.
- The refusal raises no `[DwAudit]` event, as an unknown name raises none: no field was read and the refusal names
  none. `AuditRefusals` records it, and so does the trace.
- `Convenience` and a dry run are unchanged: the provider throws, as it does unguarded.
- The rule is the model's: a member it maps nowhere is refused, whatever a provider extension could compute.
- The trace records it: `the member exists on the type and the query cannot compute it, so it is refused as an unknown name is`.

The count caps are checked first, before any name is resolved (3.1.0). Names are then resolved to canonical paths,
`MaxNavigationDepth` is checked, and the cost budget is checked before field policies — except under `Strict` outside
dry run, where it is checked after them (3.1.0). Nothing is clamped.

```
Request                                                      Convenience       Strict   Error code
WHERE on a field denied for Where (any depth, any set)       throw             throw    FieldDeniedForWhere
WHERE with an operator the field does not allow              throw             throw    OperatorNotAllowed
HAVING through a key or alias of such a field or operator    throw             throw    one of the two above
ORDER BY a field denied for Order (also a summary key/alias) drop              throw    FieldDeniedForOrder
SELECT a field denied for Select                             drop              throw    FieldDeniedForSelect
SELECT a navigation with a denied field beneath it           allowed leaves    throw    FieldDeniedForSelect
SELECT a navigation that cannot be narrowed around a denied
  field: its key a.Id is denied, or a path through it is one
  the core cannot project (3.2.0)                            throw             throw    FieldDeniedForSelect
SELECT a.b when the key a.Id is denied                       throw             throw    FieldDeniedForSelect
SELECT a member that can carry a denied field no path names:
  past four segments, in a framework generic, on a subtype,
  or unasked under a "*" deny (3.2.0)                        allowed leaves,   throw    FieldDeniedForSelect
                                                             or throw where it
                                                             cannot be narrowed
every requested SELECT dropped                               throw             -        AllSelectsDenied
any SELECT left after the rows above, on a type declaring
  [DwEntity(RefuseSelects = true)] (3.5.0)                   throw             throw    SelectsRefused
Joins on a type declaring [DwEntity(RefuseJoins = true)]
  (3.6.0); a join target declaring it                        throw             throw    JoinsRefused; JoinTargetDenied
From naming a source whose type declares
  [DwEntity(RefuseFrom = true)], or one outside the
  catalogue under RequireCatalogForFrom (3.8.0)              throw             throw    FromSourceDenied
From naming no source, or From<T> asking for another
  row type than the source's (3.8.0)                         throw             throw    Convenience: FromSource[<from>]NotFound
                                                                                        Strict: FromSourceDenied
From naming a source no request can run on (3.8.0)           throw             throw    Convenience: FromSource[<from>]
                                                                                        ElementTypeMustBeReferenceType
                                                                                        Strict: FromSourceDenied
a join target that is not an IQueryable<T> of its own
  row type (3.8.0)                                           throw             throw    Convenience: JoinSource[<target>]
                                                                                        ElementTypeMustBeReferenceType
                                                                                        Strict: JoinTargetDenied
a join target outside the catalogue under
  RequireCatalogForFrom, through PolicySources (3.8.0)       throw             throw    Convenience: JoinTarget[<target>]NotFound
                                                                                        Strict: JoinTargetDenied
no Selects while a denied field can reach the result (3.2.0) allowed members   allowed members
GROUP BY a denied field                                      throw             throw    FieldDeniedForGroup
AGGREGATE a denied field, or a transformed field lacking
  AllowAggregate on a stage                                  throw             throw    FieldDeniedForAggregate
any clause on a path the attribute walk cannot name:
  Salary.Value beneath a framework-typed member, or a
  path past four segments with MaxNavigationDepth
  raised (3.3.0)                                             the member's      same     the member's own code
                                                             own decision
any clause on a part of an application's struct,
  Iban.Number, or of a struct in a collection (3.4.0)        the struct        same     the struct member's or the
                                                             member's and its           part's own code
                                                             own decision
WHERE, ORDER, GROUP or AGGREGATE on a path through a
  member a projection builds by constructor (3.4.0)          provider throws   throw    that clause's FieldDeniedFor*
SELECT a path beneath a transformed member, Bonus.Value:
  no member there to apply the chain to (3.3.0), or a
  part of a transformed struct member (3.4.0)                drop              throw    FieldDeniedForSelect
SELECT a transformed member past four segments (3.3.0)       transformed       transformed
GROUP BY or AGGREGATE a path of either kind whose member
  is transformed (3.3.0)                                     throw             throw    FieldDeniedForGroup /
                                                                                        FieldDeniedForAggregate
field denied for Segment used anywhere in a Segment          throw             throw    FieldDeniedForSegment
Segment condition on a field denied for Select               allowed           throw    FieldDeniedForSegment
any other field refusal inside a Segment (3.1.0)             the rows above    throw    Strict: FieldDeniedForSegment
[DwRequireWhere] not satisfied                               throw             throw    RequiredFilterMissing
ContextValue missing or null                                 throw             throw    MissingContextValue
MaxConditions / MaxConditionDepth / MaxConditionSets /
  MaxConditionValues / MaxAggregates (3.1.0) /
  MaxOrderFields / MaxPageSize /
  MaxNavigationDepth exceeded                                throw             throw    CapExceeded
total cost above MaxQueryCost                                throw             throw    QueryCostExceeded
getQueryString: true                                         SQL returned      throw    QueryStringDenied
a path that matches nothing on T (3.1.0)                     throw             throw    Convenience: ConditionMustHasValidFieldName
                                                                                        Strict: that clause's FieldDeniedFor* code
DefaultOrder field the caller may not order by (3.1.0)       left out          left out
DefaultOrder field denied for Segment, in a Segment (3.1.0)  left out          left out
```

- "drop" removes the entry and records `Dropped`. A Strict throw records `Denied`.
- The guarded composable `Order(...)` and `Select(...)` drop and throw the same way.
- "allowed leaves": when `Selects` names a navigation with a denied field beneath it, it is replaced by the allowed
  leaf paths beneath it. A navigation with nothing denied beneath it is kept as written, unless a transform beneath it
  lands on a property with no setter, which the outbound walk could not write back: it is then narrowed around that
  property (3.2.0).
  - The fields beneath are read the way the attribute walker reads them (3.2.0): through any collection type, so a
    member typed `IReadOnlyList<T>` or an application's own collection no longer hides its denied fields, and no
    deeper than the walker's four segments. The providers' fragments are asked too, so a denied property with no
    setter and a rule on a path reached through a cycle count (3.2.0).
  - A named member can also carry a field denied for Select that no path names (3.2.0): deeper than four segments,
    inside a framework generic such as `Dictionary<string, T>`, or declared by a subtype of the member's type (a
    derived entity, a subclass, an interface's implementation). What it can carry is read from the source. On an
    entity it is read from the EF Core model, so only what loads counts: the navigation's columns, a converted one
    included, its owned chain at any depth, the navigations beneath it that an include, an automatic include or a
    lazy loader fills, and each member the model does not map, read as its type, since its getter can hand out what
    EF Core loaded; for its type and every type the model derives from it. On a projected row it is the type the
    initializer constructs the member as, when it says (`Contact = new ContactRow { … }`), and otherwise the
    member's type and every loaded subtype of it, as on a row in memory. Under a policy with a `"*"` deny, a path
    the walk never asks about (past four segments, with no setter, or on a subtype) is a denied one unless the
    policy names it; around a cycle, where the paths never end, it always is.
  - Such a member is refused with `FieldDeniedForSelect` under Strict. Under Convenience it is narrowed to the
    allowed leaves where the core can narrow the path's first member, which builds the declared type and so drops a
    subtype's fields; a path that names a framework generic itself narrows to nothing and is dropped. Where the core
    cannot narrow it (a column, complex or JSON member at the top of T, or a member of a row in memory) it is
    refused in both tiers.
  - A narrowing that cannot be built as gated is refused with `FieldDeniedForSelect`, in both tiers (3.2.0). The
    core's typed projection adds the key (`Id`) of every nested class it builds (never of a struct, which it builds
    with exactly what was named, 3.4.0), so a narrowing whose nodes carry a denied key would return it; a path through a collection the core does not unwrap fails its validation; and a
    column, complex property or JSON-stored member, a member of a row in memory, or one a projection builds some way
    the core cannot narrow, cannot be narrowed at all.
  - A navigation named through another, `Main.Lead`, gates the key of every node it passes through, which the
    builder adds, as a dotted path to a value always did (3.2.0). A denied one refuses the projection. Only a
    class's key: a struct's is neither added nor gated, since no builder adds it (3.4.0).
- "allowed members" (3.2.0; "allowed scalars" before) applies when `Selects` is null or empty and a field is denied
  for Select where its value can reach the result. It runs for a whole-`Filter` terminal and for a Segment, not for a
  single-clause composable call.
  - A denial at the top of T always counts, whatever the member holds: a scalar, a blob, a list, an owned object, a
    JSON column (3.2.0; 3.1.0 asked only about simple members, so a denied `byte[]` or owned member came back).
  - A denial beneath a member counts when its value can reach the result. A rule may spell its path in any letter
    case.
    - On an entity: beneath a column, an owned or complex member, or a navigation something loads. That is an
      `Include` or `ThenInclude` on the query, an automatic include, or a lazy loader: proxies, an injected
      `ILazyLoader`, a loader delegate or `ILazyLoader` the constructor takes, kept in a field or any property, the
      asynchronous loader delegate EF Core 7 added, or an injected `DbContext`, any of which fills a navigation
      after the query. Every navigation counts as loaded when the library cannot read which the query loads: an
      include in a form it cannot read, an include off the query's own chain (on a join's inner source, say), and a
      chain that reaches its rows through anything but the root's own rows (`Select(o => o.Customer)`, a
      `SelectMany`, a `Join`, a `GroupBy`) when it also has an include, which EF Core applies from the root to the
      entities it reaches, or when one of its lambdas hands its rows an object: one it builds (a projection behind an
      identity `Select`, or an object built inside an anonymous row or a conditional), which loads whatever it
      assigns; one an application's method returns from what the lambda gives it; or one it captured, another query
      with its own include or projection, or an object in memory. A call that reads nothing of the lambda's and returns
      a query or an expression (a specification, a repository's query, `FromSql`, a context's `Set` through an
      interface) is evaluated as EF Core evaluates it, and what it returns is read; a context's own query function is a
      query root; an anonymous object that only carries what the rows hold (query-syntax range variables, a
      composite key) builds nothing; and what only feeds a predicate or a key is a value and hands a row nothing. Such
      a chain with none of these is read from the model. A denial beneath a navigation nothing loads never leaves the database
      and needs no projection,
      so a connected model is read as it was in 3.1.0. A member EF Core does not map counts as loaded: its getter can
      hand out a mapped field or a private navigation, so its type is read whole.
    - On a row a projection builds: beneath a member its initializer assigns. A constructor with arguments counts
      every member as assigned; an initializer after it still says what its own bindings hold.
    - On a row in memory: beneath any member.
  - So does a member whose value can hold a field denied for Select that no path names (deeper than the walker's
    four segments, inside a framework generic such as `Dictionary<string, T>`, or declared by a subtype of its
    type), read as for a named member above, so on an entity only what loads counts. Under a policy with a `"*"`
    deny, so does a member whose value can hold a path the walk never asks about and the policy does not name.
  - A member that can hold an object of any type, one typed `object`, a framework interface such as `IComparable`,
    an unbound type parameter, or a collection that is not generic (`IEnumerable`, `ArrayList`, `Array`, an
    application's own), asks for nothing on its own: the policy cannot see into it whether or not a projection is
    built. An application's own such collection still has its own members read, as any type's are.
  - A row can be a subtype of T. On an entity, each member a type the model derives from T declares, and what loads
    beneath it, counts as one of T's own would; on a row in memory, each member any loaded subtype declares; on a
    row a projection builds, each member the type its initializer constructs declares below T. The projection builds
    T, so it leaves them all out, recorded as `Dropped` with a reason starting `left out: a type derived`.
  - A subtype is any type loaded outside the framework's own assemblies that derives from the type or implements it:
    an open generic one, `Tagged<T> : Creature`, and an application's subclass of a framework class, an `Exception`
    or a `Stream`, included. A rule on a path through a subtype's member (`Org.Swift`, where `Swift` is the bank's),
    or through one of two members whose names differ only in letter case, counts beneath a member as a rule on the
    declared type's own path does.
  - The denials beneath a member come from the providers' fragments as well as from walking the type, so a denied
    property with no setter, a rule on a path reached through a cycle, and a rule deeper than the walk all count.
  - A forced scope beneath a member asks for no projection on its own: it filters the rows that hold the member, as it
    always has. When a projection is needed anyway, the member is left out whole (below).
  - The projection is what an unguarded call would return, less what the policy withholds:
    - every allowed member holding a value, a simple type (primitive, enum, `string`, `decimal`, `DateTime`,
      `DateOnly`, `TimeOnly`, `DateTimeOffset`, `TimeSpan`, `Guid`) or a collection of one (`byte[]`, `string[]`,
      `List<string>`), that the source carries: every one a projection assigns, every one of a row in memory, and
      every one EF Core maps on an entity. A value EF Core does not map is left out: computing it would make EF Core
      read the whole entity, the denied columns included, and it holds only its initial value anyway;
    - every allowed member holding an object or a list of them that the source carries: a member a projection's
      initializer assigns, and an entity's columns (converted or JSON), owned and complex members. It is kept whole
      when nothing beneath it is denied, nothing its value can hold is denied, it cannot hold an object of any type
      (asked of a projected row, a row in memory, and an entity's column a value converter hands back, directly or
      inside a complex property: what EF Core materializes itself never holds one), under a
      `"*"` deny every path beneath it the walk skips is one the policy names, no forced scope is beneath it, and no
      transform beneath it lands on a property with no setter;
    - otherwise it is narrowed to the allowed leaves beneath it, to four segments, as a caller naming it would get,
      when the core's narrowing translates: an object the projection's initializer builds, a list a subquery reads
      into a type the core can bind (not an array or a set), a navigation that is neither complex nor stored as JSON,
      or an entity's owned member not stored as JSON. The narrowing builds the member's declared type, so a
      subtype's fields are dropped. A leaf that can hold what the policy cannot name is left out;
    - otherwise it is left out whole, recorded as `Dropped` on `Select` with a reason starting `left out whole`: a
      scope forced beneath it; a column, complex property or JSON-stored member, which EF Core reads whole; one the
      projection builds some other way, by a constructor with arguments, a conditional or an unassigned member; a
      denied key the core's projection would add back; a path the core cannot project; a node type the core cannot
      construct (an interface, an abstract class, one with no public parameterless constructor); nothing beneath it
      left to select;
    - an application's own struct holding a denied member is narrowed as a class is (3.4.0): the typed projection
      builds one member by member, held directly or in a list, any type a list can be assigned to, or an array, so
      its allowed members come back and the denied one does not. Until 3.4.0 the gate read a struct as a type the
      core cannot build and left it out whole (`left out whole: the core cannot build '…', which it narrows into`),
      so its allowed members came back empty. A nullable struct, or structs in a collection of another shape, are
      still left out whole;
  - Never kept: an entity's navigation, included or not, since projecting it would load it (under Convenience, name
    it in `Selects` to get it narrowed; under Strict, name its allowed fields); an object held by a row in memory,
    since a kept object is the caller's own and a transform would change it in place; a member with no setter; a
    member named with one of the parser's words. Each one the unguarded call would have returned, an included
    navigation or an object in memory, is recorded as `Dropped` with a reason starting `left out:` (3.2.0).
  - A `Select` handing back an entity, `Select(o => o.Customer)`, builds no row and is read as an entity query, with
    every navigation counted as loaded when the query has an include (above).
  - A narrowed reference that is null in the source comes back as an empty object, as it does for a caller's own
    dotted `Selects`.
  - A narrowed member carries every allowed leaf beneath it. An entity reached beneath it has its own navigations
    projected and so loaded, which the source may not have included, exactly as `Selects` naming the member does.
  - Each denied field whose value can reach the result, at the top or beneath, is recorded as `Dropped` on `Select`.
  - It never throws for the denied field. It throws `AllSelectsDenied` only when no field is left. A typed terminal
    projects into T, so a T with no public parameterless constructor, an abstract one among them, fails there with
    `SelectTypeMustHaveParameterlessConstructor`; the dynamic terminals build their own class.
  - With nothing counted, `Selects` stays null and the query is the one an unguarded call runs.
- A path the attribute walk cannot name takes the policy of the member it reads (3.3.0, section 14): one that
  continues beneath a member whose type the framework declares — `Salary.Value` and `Salary.HasValue` on a
  `decimal?`, `Secret.Length` on a `string`, `Born.Year` on a `DateTime`, `Bag.Count` on a dictionary,
  `Lines.Count` on an application's own collection class — and, where a host raised `MaxNavigationDepth`, one
  longer than the walk's four segments.
  - The deny effects per feature, the `[DwOperators]` restriction, the `[DwCost]` weight and the audited features
    come from the member; its alias, its required filter, its forced scope and its descriptive facts do not. A
    rule naming the sub-path itself still applies alongside, and `Explain` names the member's fragment as the
    source.
  - Where the member it reads is transformed, a path beneath it has no member to apply the chain to, so every
    way it hands a value back is refused: `Select`, `Group` and `Aggregate`, with a `Selects` entry dropped under
    `Convenience` as any field denied for Select is. A transformed member past the walk is itself a member, so
    `Selects` naming it returns it transformed (section 18); only `Group` and `Aggregate` are refused there,
    because a summary's own transform finds a generated row's columns by the type's list, which stops at four
    segments. `Where` and `Order` follow the member's own decision and run on the stored value, as they do along
    a named path.
  - A member only a subtype of the navigated type declares is not such a path: it is decided by the fragments
    naming it, as before.
  - The member a path reads is found whatever the providers are, an attribute and a store rule alike. The
    attributes past the walk's depth are read only by a resolver that reads attributes.
- A part of an application's struct takes the policy of every struct member above it, beside its own (3.4.0,
  section 14): `Iban.Number` beneath a `[DwDenied] Iban` is refused in every clause, as `Iban` is, and so is
  `Iban.Value.Number` beneath a `[DwDenied] Iban?`, which the policy reads as `Iban.Number`. The same split
  as above holds: the deny effects, operators, cost and audit come from the struct member, and its alias, required
  filter, forced scope and descriptive facts do not.
- A path that matches nothing on `T` (3.1.0):
  - Convenience, and dry run in either tier: validation throws `LogicException`
    `ConditionMustHasValidFieldName` before any policy decision, as it does unguarded.
  - Strict, outside dry run: the name is kept and gated as a field denied for every feature, at the step a
    denial is raised, after the caps. It throws the code a `[DwDenied]` field throws in the same clause:
    `FieldDeniedForWhere`, `FieldDeniedForSelect`, `FieldDeniedForOrder`, `FieldDeniedForGroup` or
    `FieldDeniedForAggregate`, and `FieldDeniedForSegment` in any clause of a Segment.
  - A name padded with dots or blank segments is normalized as a real path is, empty segments dropped (3.1.0):
    `NoSuchColumn....`, `....X` and `. . . . X` are gated as `NoSuchColumn` and `X`, and refused as a padded real
    field is. Kept whole, it would fail `MaxNavigationDepth` where a padded real field passes.
  - It covers condition fields, `Selects`, `Orders`, `GroupBy.Fields` and `AggregateBy.Field`. `Having` and
    summary `Orders` name aliases and group keys, which validation still checks. A null or blank name is
    refused the same way in both tiers.
- Under `Strict`, field and cap refusals name no field (3.1.0). Every `FieldDeniedFor*` refusal carries
  `FieldPath = "*"`, `RuleId = null` and `SourceOrigin = null`, for a denied field, an alias and an unknown name
  alike, so their messages are identical. Every `CapExceeded` refusal carries `FieldPath = "*"` as well, and
  keeps its `SourceOrigin`. `MissingContextValue` carries `FieldPath = "*"` and `SourceOrigin = null`, naming
  neither the scope's column nor the context key it reads. `OperatorNotAllowed` and `RequiredFilterMissing` still name
  their field. `AmbiguousFieldName` is not raised under this tier at all since 3.3.0: an ambiguous name is
  refused as an unknown name is.
  - Inside a `Segment` every field refusal is `FieldDeniedForSegment` with `Feature = Segment`, whichever clause
    refused it: a condition in any set, an order, a select, or taking part at all (3.1.0). Answered by clause, a field
    denied for every clause but not for `Segment` would say `FieldDeniedForOrder` where a name that matches nothing
    says `FieldDeniedForSegment`. The Convenience tier keeps per-clause codes, and filters and summaries keep them in
    both tiers.
  - The cost budget is checked after every field gate (3.1.0). A weighted field the caller may not use is refused
    as denied before its weight counts, exactly as a name that matches nothing is; an allowed weighted field still
    gets `QueryCostExceeded`.
  - The trace keeps the real path and reason; an unknown name is recorded as `Denied` with reason
    `names nothing on <TypeName>`. A refusal event under `AuditRefusals` names the field too (section 22).
  - Convenience names the field as the caller wrote it, with `RuleId` and `SourceOrigin`.
- "left out" (3.1.0): a guarded query that sends no orders takes the type's `DefaultOrder` less every field
  this caller may not order by, in both tiers, and in a `Segment` less every field this caller may not use in a
  segment. Each field left out is recorded as `Dropped` on `Order`, with a reason starting
  `left out of the default order`, and never refused. Dry run keeps it and still records it (section 13).
- These throw regardless of tier and dry run: `GroupTooSmall`, `AmbiguousGroupKey`,
  `CapExceeded` from a full audit buffer, `MissingHashSalt`, `MissingTokenVault`,
  `TransformRequiresMaterialization`, `StoreUnavailable` and `PolicyContextNotPrepared`. `PolicyRequired`
  is raised on unguarded calls only. `AmbiguousFieldName` throws under `Convenience` and in a dry run; under
  `Strict` the name is refused as an unknown one instead (3.3.0).
- Dry run is on when `DwPolicyOptions.DryRun` or `DwPolicyContext.DryRun` is true. It records every other
  throw and drop in the trace, applies none of them, and leaves the clause as written. In dry run:
  - no forced predicate is injected and no projection is synthesized;
  - the group-size column is added without its predicate;
  - a default order keeps the fields the caller may not order by;
  - a path that matches nothing fails validation with `ConditionMustHasValidFieldName`, in both tiers;
  - a `From` that `RefuseFrom` or `RequireCatalogForFrom` would refuse is recorded and read, and so is a join target
    outside the catalogue; a `From` that names no source fails with `FromSource[<from>]NotFound`, and one naming a
    source no request can run on with `FromSource[<from>]ElementTypeMustBeReferenceType`, in both tiers
    (3.8.0, section 13);
  - output transforms still run.
  - a dry run therefore returns what the policy would have withheld: denied fields, and rows a forced
    predicate would have excluded. Only the transforms still apply.

---

