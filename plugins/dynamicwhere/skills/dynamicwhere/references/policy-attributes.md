<!-- Generated from llms.txt section 14 by build/skill/generate.mjs. Do not edit. -->

## 14. Policy attributes

Namespace `DynamicWhere.ex.Policies.Attributes`; `[DwX]` is class `DwXAttribute`. There are 22
attributes plus the abstract base `DwPolicyAttribute`.

```
AttributeUsage (every attribute: Inherited = true)
  DwEntity                                                 Class           AllowMultiple = false
  DwDeny DwDenied DwNoWhere DwNoSelect DwNoOrder DwNoGroup
  DwNoAggregate DwNoJoin DwOperators DwForceWhere          Property|Field  AllowMultiple = true
  every other attribute                                    Property|Field  AllowMultiple = false
```

- Only public instance properties are read, including properties reached through navigations and
  collection elements, up to paths of 4 segments. An attribute on a field compiles and does nothing.
- A request can name a longer path only where a host raises `Caps.MaxNavigationDepth` above 4. The attributes of
  the member at the end of such a path are then read directly (3.3.0): the deny family, `[DwOperators]`, the
  transform stages, `[DwCost]`, `[DwAudit]`, `[DwDescribe]` and `[DwAllowedValues]`. What is declared about the
  queried entity itself is left out there, as it is around a cycle: `[DwAlias]`, `[DwRequireWhere]`,
  `[DwForceWhere]`. Only a resolver that reads attributes does this, which every resolver `DwPolicy.Configure`
  builds does. Until 3.3.0 no fragment reached such a path, so a `[DwDenied]` member at segment five was filtered
  on, grouped by and returned, under `Strict`. Since 3.4.0 the attributes of each application struct such a path
  passes through are read the same way, so `A.B.C.D.Price.Amount` takes `Price`'s policy as `Price.Amount` does.
- A type first met at the fourth segment used to read as a type reached from itself wherever it was met again in
  the same walk, so what a cycle leaves out — `[DwForceWhere]`, `[DwRequireWhere]`, `[DwAlias]` — was left out of a
  shorter path reaching that type directly, and which of two members was declared first decided whether a forced
  tenant scope applied. Fixed in 3.3.0: the three apply on every path within 4 segments that is not around a
  cycle.
- Every attribute except `DwEntity` derives from `DwPolicyAttribute` and has `Overridable:bool = false`.
  False places it at `PolicyLevel.SealedAttribute`; true places it at `PolicyLevel.OverridableAttribute`.
- A type's attributes are read once and cached. A malformed one throws `ArgumentException` on every
  guarded query of that type, and of every type that navigates to it.

```
Access control
  [DwEntity]                                     RequirePolicy:bool = false  DefaultOrder:string? = null (3.1.0)
                                                 DefaultOrderAsTiebreak:bool = false (3.5.0)
                                                 RefuseSelects:bool = false (3.5.0)
                                                 RefuseJoins:bool = false (3.6.0)
                                                 RefuseFrom:bool = false (3.8.0)
  [DwDeny(PolicyFeature features)]               Features:PolicyFeature
  [DwDenied]                                     DwDeny(PolicyFeature.All)
  [DwNoWhere]                                    DwDeny(PolicyFeature.Where)
  [DwNoSelect]                                   DwDeny(PolicyFeature.Select)
  [DwNoOrder]                                    DwDeny(PolicyFeature.Order)
  [DwNoGroup]                                    DwDeny(PolicyFeature.Group)
  [DwNoAggregate]                                DwDeny(PolicyFeature.Aggregate)
  [DwNoJoin]                                     DwDeny(PolicyFeature.Join)
  [DwOperators]                                  Allow:Operator[]? = null  Deny:Operator[]? = null
                                                 Resolve() -> IReadOnlyList<Operator>
Injection
  [DwAlias(string name)]                         Name:string
  [DwForceWhere(Operator op)]                    Operator:Operator  Value:string? = null
                                                 ContextValue:string? = null  AllowNull:bool = false (3.1.0)
  [DwRequireWhere]                               Operators:Operator[]? = null  Resolve() -> IReadOnlyList<Operator>
                                                 static DefaultOperators = { Equal, IEqual, In, IIn }
Transformation (each also has AllowAggregate:bool = false  MinGroupSize:int = 0)
  [DwMask(MaskStrategy strategy)]                Strategy  KeepStart:int = 0  KeepEnd:int = 0
                                                 MaskChar:char = '*'  PreserveLength:bool = true
                                                 Pattern:string? = null  Replacement:string? = null
                                                 Text:string? = null  TokenScope:string? = null
  [DwMutate(Type transformer)]                   Transformer:Type
  [DwDefault]  [DwDefault(string value)]         Value:string?  HasValue:bool (true only via the string ctor)
  [DwGeneralize(GeneralizeMode mode)]            Mode  Step:int = 0  Part:DatePart = DatePart.Year
                                                 Decimals:int = 0
  [DwTruncate(int length)]                       Length:int  Ellipsis:string? = null
  [DwFormat(string format)]                      Format:string
Discovery, budget, audit
  [DwDescribe]                                   Label:string?  Description:string?  Group:string?  Order:int
  [DwAllowedValues(params string[] values)]      Values:string[]
  [DwCost(int weight)]                           Weight:int
  [DwAudit]  [DwAudit(PolicyFeature features)]   Features:PolicyFeature (no-arg ctor = PolicyFeature.All)
```

No named attribute refuses `Segment`: write `[DwDeny(PolicyFeature.Segment)]`.

### DwEntity

- `RequirePolicy = true`: any DynamicWhere.ex extension method on this `T` throws `PolicyException`
  `PolicyRequired` when called outside a guarded call. That covers `Select`, `SelectDynamic`, `Where`,
  `Order`, `Page`, `Group`, `Filter`, `FilterDynamic`, `Summary` and every `ToList*`, on `IQueryable<T>`
  and `IEnumerable<T>`. The exception's `FieldPath` is the type name and `Tier` is `Strict`.
- It is checked whether or not `DwPolicy.Configure` ran. Plain LINQ or EF on the `DbSet` is not
  intercepted.
- `DefaultOrder` (3.1.0), e.g. `[DwEntity(DefaultOrder = "CreatedAt desc, Id")]`: the order a guarded query
  takes when its caller sends none, less the fields this caller may not order by. Unguarded calls ignore it.
  Entry syntax, entry points and exclusions are in section 13; `ValidateModel` checks it (section 20).
- `DefaultOrderAsTiebreak` (3.5.0), e.g. `[DwEntity(DefaultOrder = "CreatedAt desc, Id", DefaultOrderAsTiebreak = true)]`:
  a guarded caller's orders end with every `DefaultOrder` field they did not name, so tied rows keep one order from
  page to page. `DwPolicyOptions.DefaultOrderAsTiebreak` does it for every type. Details in section 13.
- `RefuseSelects` (3.5.0), e.g. `[DwEntity(RequirePolicy = true, RefuseSelects = true)]`: a guarded query that
  sends a non-empty `Selects` is refused with `PolicyException` `SelectsRefused` (23), in both tiers, once the names
  have been gated. Null or empty `Selects` and a synthesized projection never raise it. Unguarded calls ignore
  it, so pair it with `RequirePolicy`; `ValidateModel` warns when it stands alone. Details in section 13.
- `RefuseJoins` (3.6.0): no guarded query joins the type, as the root (`JoinsRefused`, 26) or as a target (`JoinTargetDenied`,
  25), in both tiers. Unguarded calls ignore it, so pair it with `RequirePolicy`. Details in section 13.
- `RefuseFrom` (3.8.0): no request run through `PolicySources` names the type's source as its `From`
  (`FromSourceDenied`, 27), in both tiers. It closes the root only: a request rooted elsewhere still joins the type,
  unless `RefuseJoins` is set too. Unguarded calls and typed handles ignore it, so pair it with `RequirePolicy`.
  Details in section 13.
- A derived type reads its own `[DwEntity]` when it has one, and that attribute replaces the base type's whole: set
  `RequirePolicy`, `DefaultOrder`, `DefaultOrderAsTiebreak`, `RefuseSelects`, `RefuseJoins` and `RefuseFrom` again on it.

### DwDeny family

- Each attribute refuses its features on that exact path. Several on one member all apply.
- A denial on a class navigation (`Contact`) covers only `Contact`. `Contact.Email` is a separate field: it is
  declared by an application's own type, so an attribute can be placed on it. Decorate it, or deny its path. A
  struct is not a navigation: a denial on one covers its parts (3.4.0, below).
- A path that continues beneath a member whose type the framework declares is not a separate field (3.3.0). No
  attribute can be placed on `Salary.Value` or `Salary.HasValue` on a `decimal?`, `Secret.Length` on a `string`,
  `Born.Year` or `Born.Date.Year` on a `DateTime`, `Bag.Count` on a dictionary, or `Lines.Count` on an
  application's own collection class — the collection's own member, not an element's — and no fragment named such
  a path, so it resolved as allowed: a `[DwDenied] decimal?` was filtered on, sorted by, grouped by with its
  values as the group keys, aggregated (`MAX(Salary.Value)`) and handed back by a dynamic projection, under
  `Strict`. Such a path now takes every fragment of the member it reads, whichever provider supplied it — an
  attribute and a store rule on `Salary` both cover `Salary.Value`: the deny effects per feature, the
  `[DwOperators]` restriction (intersected), the `[DwCost]` weight and the audited features. A rule naming the
  sub-path itself still applies alongside.
  - One feature is one feature: `[DwNoWhere] Born` refuses `WHERE Born.Year` and still allows
    `GROUP BY Born.Year`. A member nothing denies is read beneath exactly as before, so `Name.Length` still runs.
  - It does not take what is said to the caller about the member: the alias, the required filter
    (`[DwRequireWhere]` on `TenantId` is not satisfied by a filter on `TenantId.Value`), the forced scope, and the
    descriptive facts — label, description, group, order, allowed values.
  - Where the member it reads is transformed, `Select`, `Group` and `Aggregate` on the sub-path are refused
    (section 18): there is nothing beneath the member to apply the transform to.
  - A member only a subtype of the navigated type declares is not such a path: `Zone.Parent`, where a subclass of
    Zone's type declares `Parent`, is decided by the fragments naming it, as before, so a grant of `Zone` under a
    `"*"` deny does not grant it.
- A path beneath a member whose type is an application's own struct — a value type outside the `System`
  namespaces, nullable or not — or a collection of them takes that member's policy as well (3.4.0). A struct is a
  value, not a navigation: with `[DwDenied]` on an `Iban` struct, `Iban.Number` was filtered on (a test for a
  guessed value), sorted by, grouped by with its values as the group keys and handed back by a dynamic projection,
  under `Strict`.
  - Taken from the struct member, from every provider, attributes and rules alike: its deny effects per feature,
    its `[DwOperators]` restriction (intersected with the path's own), its `[DwCost]` weight and its audited
    features. Not taken: its alias, required filter, forced scope and descriptive facts (label, description,
    group, order, allowed values), which come from the path's own member.
  - The path's own attributes still apply beside the struct member's (`[DwNoOrder]` on `LocalizedText.En`), and
    precedence decides between them as usual: a sealed attribute beats every rule and a rule beats an overridable
    attribute, so a rule allowing `Soft.Number` replaces an overridable deny on `Soft`, and no rule replaces a
    sealed `[DwDenied]` on the struct.
  - Every struct on the path decides it: `Card.Inner.Ar` takes both `Card`'s and `Inner`'s policy. A struct inside
    a class navigation counts (`Owner.Name.Ar` takes `Owner.Name`'s); the class itself does not.
  - A struct member that is itself transformed (`[DwMask]` on `Price`) refuses `Select`, `Group` and `Aggregate`
    on its parts: its chain has no member of theirs to apply to. A part that declares its own transform is
    transformed as any member is and stays selectable (section 18).
  - Past the attribute walk's depth the attributes of each struct the path passes through, and of the path's own
    member, are read directly.
  - `Explain` names the struct member's attribute as `DecidedBy`, and `PolicySchemaBuilder.Describe`
    (`POST /schema`) reports each part with its struct member's denials.
  - A member declared as a nullable struct (`Iban?`) is covered too (3.4.0). A query names its parts through
    `Value` (`Iban.Value.Number`), where the attribute walk, the transforms and the fragments name them without it
    (`Iban.Number`), so the policy reads such a path as the walk names it: a `Value` after a nullable struct of
    the application's is dropped, `Iban.Value.Number` is decided as `Iban.Number` and `Iban.Value` as `Iban`, and
    the nullable's own members, `Iban.HasValue` among them, are read as the nullable member `Iban`. A framework
    nullable is unchanged: `Salary.Value` reads `Salary`, as in 3.3.0. With `[DwDenied] Iban? Iban`,
    `Iban.Value.Number` and `Iban.HasValue` are decided as `Iban` is, typed and dynamic: refused in every clause
    under `Strict`, and under `Convenience` refused as a filter, a group or an aggregate and dropped as a select
    or a sort. A `[DwDenied]` member inside a nullable struct (`Pair.Value.Hidden`) is decided the same way, an
    allowed one (`Pair.Value.Shown`) stays usable, and a mask on a member inside one is applied where a selection
    names it through `Value` (section 18). `Resolve` and `Explain` report the path as the policy names it, `FieldPath` `Iban.Number`; the trace
    keeps the caller's spelling. Until 3.4.0 such a path matched no fragment and was allowed, in every clause and
    both terminals; the typed selection change of this release (section 6) had widened it to the typed terminal
    before it was fixed.
  - `[DwNoWhere, DwNoOrder] public LocalizedText Name { get; set; }` on a row refuses `Name.Ar` and `Name.En` as
    filters (`FieldDeniedForWhere`, both tiers) and as sorts (`FieldDeniedForOrder` under `Strict`; dropped under
    `Convenience`), and both can still be selected.
- `[DwDeny(PolicyFeature.None)]` refuses nothing, and nothing reports it.
- `[DwNoSelect]` leaves the field filterable, sortable, groupable and aggregatable, so it can still be
  counted.
- One on another declaration of the member applies to the path too (3.2.0): on the interface member a class, or a
  loaded subtype of it, implements with the member; on an override of either accessor a loaded subtype declares; on
  a public member a loaded subtype hides with `new`; and on the implementation a loaded type gives an interface
  member, explicit, inherited from a base class or declared by an open generic class, through that interface or an
  instantiation variance lets stand for it (`IFeed<VisaCard>` for a member typed `IFeed<Card>`, with `out T`). A row read through the base type or
  the interface is still that subtype, and its member returns what the subtype's declaration returns, so the denial
  holds for the path on every row, Where, Order, Group and Select alike. A member hidden with `new` counts because
  whether it reads the member it hides cannot be told from outside, and a row serialized as its own type writes it
  under the same name. Only the deny family is read this way; aliases, transforms and the other attributes are read
  from the declaration walked.

### DwOperators

- `Resolve()` returns `Allow` (every `Operator` when null) minus `Deny`. An operator in both lists is
  refused. `Allow = new Operator[0]` permits nothing, so the field cannot be filtered at all.
- Every restriction matching the field is intersected: repeated attributes, rules at any level, and `"*"`
  rules. A rule can only narrow the set, so `Overridable` changes nothing. A path beneath a member whose type the
  framework declares intersects that member's restriction too (3.3.0), so a restriction on `Salary` holds for
  `Salary.Value`, and so does a part of an application's struct with its struct member's (3.4.0): a restriction
  on `Iban` holds for `Iban.Number`, intersected with any on `Number`.
- It is checked on every WHERE condition at any depth and in every Segment set. It is also checked on a
  `Having` condition that reaches the field through a group key or an aggregate alias.
- A failure throws `OperatorNotAllowed` in both tiers. If the field is also denied for Where,
  `FieldDeniedForWhere` is raised instead.
- It is never applied to forced predicates.

### DwAlias

- `Name` is trimmed. A blank, dotted (`a.b`) or `"*"` name throws `ArgumentException`.
- Two members of one type with the same alias (case-insensitive) is a `ValidateModel` error.
- The alias is accepted wherever a path is: condition `Field`, `Selects`, `Orders`, `GroupBy.Fields` and
  `AggregateBy.Field`. It is also accepted in `Having` and summary `Orders` names that refer to an aliased
  group key.
- Matching is case-insensitive, and the real path still works.
- A name that could mean two fields throws `AmbiguousFieldName` under `Convenience` and in a dry run. That
  happens when an alias equals another real path or another alias. Under `Strict` outside a dry run it is
  refused as an unknown name is — the clause's own code, `FieldPath` `"*"` — because a name matching two
  fields matches at least one (3.3.0); the trace records which fields it matched.
- Exception: one member reached both at the root and through navigations (`Code`, `Manager.Code`)
  resolves to the root.
- `PolicyException.FieldPath` carries the name the caller wrote. The trace records the canonical path,
  with the alias in the reason. Under the Strict tier a `FieldDeniedFor*` or `CapExceeded` refusal names no
  field at all, alias or path: its `FieldPath` is `"*"` (3.1.0, section 17).
- Output renaming happens only in `ToListDynamic`, `ToListAsyncDynamic` and
  `ToList`/`ToListAsync(Summary)`.
  - A row holding an aliased column is rebuilt as an `ExpandoObject` with that column under the alias.
  - A nested path's column is matched by its path without dots.
  - Typed `FilterResult<T>` and `SegmentResult<T>` rows keep their member names.
  - An alias that stands for more than one path is not renamed.
- An alias is not applied on a type reached from itself (`Employee.Manager.Code`). Until 3.3.0 a type first met
  at the fourth segment counted as reached from itself wherever it was met again in the same walk, which dropped
  the alias from a shorter path reaching that type directly.
- A path beneath a member whose type the framework declares does not take that member's alias (3.3.0): an alias
  is a public name for the member, and `Salary.Value` is not the member. Nor does a part of an application's
  struct take its struct member's alias (3.4.0).

### DwForceWhere

- Set exactly one of `Value` or `ContextValue`. `Operator.IsNull` and `Operator.IsNotNull` take neither.
  Any other combination throws `ArgumentException` on every guarded query of the type. Since 3.1.0
  `ValidateModel` reports it at startup, and so it does an unsupported member type and a misused
  `AllowNull`.
- `DataType` comes from the member's CLR type:
  - enum → `Enum`
  - `string`, `char` → `Text`
  - `Guid` → `Guid`
  - `bool` → `Boolean`
  - `DateOnly` → `Date`
  - `DateTime`, `DateTimeOffset` → `DateTime`
  - any numeric type → `Number`
  - any other type throws `ArgumentException`.
- `Value` is the injected condition's only value, parsed by the query pipeline.
- `ContextValue` is a key looked up with `DwPolicyContext.TryGetValue`. Keys are set by `WithValue` and
  are case-sensitive.
- A missing or null context value throws `MissingContextValue` in both tiers. In dry run it is recorded
  and nothing is injected.
  - Convenience: `FieldPath` is the scoped field and `SourceOrigin` names it and the context key.
  - Strict (3.1.0): `FieldPath` is `"*"` and `SourceOrigin` is null, so the message names neither the scope's
    column nor the key it reads, which together describe how rows are partitioned. The trace keeps both, and an
    `AuditRefusals` event records the scoped field's canonical path.
- Each predicate carries one value, or none for a null check, so `Between` and `NotBetween` cannot be
  forced.
- `AllowNull = true` (3.1.0) lets a row whose member is null through as well: the injected term is
  `(field op value OR field IS NULL)`. It is for a row that belongs to one tenant or to none, such as a
  system role no institution owns. Two forced predicates on one member are joined by `And`, so no
  combination of them can say "or null".
  - `[DwForceWhere(Operator.Equal, ContextValue = "TenantId", AllowNull = true)] public int? InstitutionId`
  - It works with every operator that takes a value. With `Operator.IsNull` or `Operator.IsNotNull`, or on
    a member that can never be null (a non-nullable value type), it throws `ArgumentException` when the
    type's policy is resolved, and `ValidateModel` reports it.
  - A `ContextValue` is still required: a missing or null one throws `MissingContextValue`. The rows that
    pass widen; the caller's own scope does not.
  - The term is a disjunction, so it does not satisfy a `[DwRequireWhere]` on the same member.
  - Dry run injects nothing, as for every forced predicate.
- The predicate is added after gating. It is never checked against the caller's own policy and never
  counts toward caps or cost. Shape:
  `ConditionGroup { Sort = 0, Connector = And, Conditions = forced (Sort 0,1,…), SubConditionGroups =
  [caller's group, Sort reset to 0, then one Or group per AllowNull predicate (Sort 1,2,…)] }`. With no
  caller group, only the forced terms are sent. The result reads `(A OR B) AND TenantId = 5`, or with
  `AllowNull` `(A OR B) AND (InstitutionId = 5 OR InstitutionId IS NULL)`: a caller's `Or` never merges
  with a forced term.
- It applies to `Filter`, to `Summary.ConditionGroup` (not `Having`), to every Segment condition set, and
  to the guarded composable methods.
  - A Segment with no sets gets one set holding the scope.
  - The trace records `PolicyAction.Injected` on `Where`, with reason `forced predicate (Equal)`, or
    `forced predicate (Equal, or null)` for a term that admits null (the operator name varies).
- Predicates are collected and ANDed, never elected: repeated attributes, rules at every level, `"*"`
  rules. No rule can remove one, so `Overridable` changes nothing.
- A predicate declared on a navigated type is injected through the navigation, up to 4 segments, except
  onto a type reached from itself. For example, a query on `Order` injects `Buyer.TenantId`; through a
  collection the condition becomes `Any`.
  - Until 3.3.0 a type first met at the fourth segment read as a type reached from itself wherever it was met
    again in the same walk, so its forced scope was dropped from a shorter path reaching it directly, and which
    of two members was declared first decided whether the scope applied. It applies on every path within 4
    segments that is not around a cycle now. A query that ran unscoped is scoped.
  - A path beneath a member whose type the framework declares takes no forced scope from that member (3.3.0): the
    scope is about the rows, not about the value one segment down. Nor does a part of an application's struct
    take one from its struct member (3.4.0).

### DwRequireWhere

- `Operators = null` means `DefaultOperators` (Equal, IEqual, In, IIn). An empty array means nothing
  satisfies the requirement, so every query on the type is refused.
- It is satisfied only by a WHERE condition on the field whose operator is in the set and that is in a
  narrowing position. The condition's group and every ancestor group must use `Connector.And` or hold at
  most one child (conditions plus subgroups).
  - `Status = A OR TenantId = 5` does not satisfy it.
  - A `Having` condition never does.
- It is checked after injection, so a `[DwForceWhere]` on the same field satisfies it when its operator
  is in the set. Dry run injects nothing. A forced predicate with `AllowNull = true` never satisfies it:
  its term sits in an `Or` group, which is not a narrowing position, so the caller must still filter on
  the field (3.1.0).
- A missing filter throws `RequiredFilterMissing` in both tiers. `FieldPath` is the field's alias when it
  has one.
- In a Segment, every condition set must satisfy it.
- It is checked on every guarded call, so a lone `.Order(...)` or `.Page(...)` on the handle also throws.
- It follows navigations the same way `[DwForceWhere]` does: a query on `Order` can require
  `Buyer.Division`, and since 3.3.0 on every path within 4 segments that is not around a cycle, so a type first
  met at the fourth segment no longer drops it from a shorter path. A requirement a caller was never asked for
  may now be demanded.
- A filter on a path beneath the member does not satisfy it (3.3.0): `[DwRequireWhere]` on `TenantId` asks for a
  filter on `TenantId`, which `TenantId.Value` is not. A part of a struct takes no requirement from its struct
  member either (3.4.0).
- It is elected: a rule cannot lift a sealed requirement but may add one where none exists. A `"*"` rule
  cannot carry one.

### DwDescribe, DwAllowedValues

- Both are schema metadata and decide nothing. `[DwAllowedValues]` is not enforced: a filter on an
  unlisted value is allowed.
- `Label`, `Description`, `Group`, `Order` and `AllowedValues` are each elected separately. A rule that
  sets only a label keeps the attribute's other values.
- An unset `Order` reads as 0 but counts as not set.
- `[DwDescribe]` with nothing set, or `[DwAllowedValues]` with no values, is a `ValidateModel` error. A
  blank text value or blank list entry throws `ArgumentException`.
- A `"*"` rule cannot carry either.

### DwCost

- `Weight = 0` means the field is free. A negative weight is a `ValidateModel` error and throws
  `ArgumentOutOfRangeException`.
- Every reference the caller writes is charged before gating, so a denied field costs the same as an
  allowed one.
  - Filter: each condition at any depth, and each `Orders` and `Selects` entry.
  - Summary: `ConditionGroup` conditions, `GroupBy.Fields`, and each `AggregateBy` entry — its `Field`, or
    `Caps.DefaultFieldCost` for an aggregate with no field, such as a `Count` (3.1.0; before, it was free).
  - Segment: every field in every clause.
- Not charged: a synthesized projection, `Having`, summary `Orders`, forced predicates and the group-size
  count.
- An unweighted field costs `Caps.DefaultFieldCost` (default 1, may be 0).
- A path beneath a member whose type the framework declares costs that member's weight (3.3.0): `Notes.Length`
  costs what `Notes` costs, where it used to cost the default. A part of an application's struct takes its struct
  member's weight beside its own (3.4.0), elected as below: of two sealed attribute weights, the larger.
- A total above `Caps.MaxQueryCost` (default 1000) throws `QueryCostExceeded` in both tiers. In dry run
  it is only recorded.
  - The Convenience tier checks the total before gating. The Strict tier checks it after every field gate
    (3.1.0), so a weighted field the caller may not use is refused as denied, exactly as a name that matches
    nothing is, before its weight could set the two apart.
- The weight is elected: the top-ranked one wins, and among fragments tied at that rank the largest wins.
  A `"*"` rule may set a weight for every field.

### DwAudit

- `PolicyFeature.None`, or a value with an undefined bit, is a `ValidateModel` error and throws
  `ArgumentException`.
- One `DwAuditEvent` is recorded per use of an audited feature on a field the request names, whether the
  use is allowed or refused. A field named twice is recorded twice. Events are buffered on the context
  until drained.
- A field the type's `DefaultOrder` adds is recorded too (3.1.0): audited for `Order`, it is an `Order` use,
  `Effect` `Allow`, each time a guarded query orders by it (section 13).
- Not recorded:
  - a `DefaultOrder` field left out for this caller, outside a dry run
  - forced predicates
  - applying an output transform, which is no use of its own
  - columns returned because the request had no `Selects` — until 3.3.0, which records every audited member the
    query hands back (below)
- If the context already holds `Caps.MaxAuditEvents` (default 10000) events, the query is refused, in both tiers
  and in dry run. `CapExceeded`, except under `Strict` outside a dry run, where it is the clause's own field
  refusal instead (3.3.0): only a real, audited field can reach the cap, so answering with the cap's own code
  would set such a field apart from a name that matches nothing.
- A use is what the request reads: a field it names, a default-order field the query adds, and — since 3.3.0 —
  every audited member a projection the caller did not name hands back, recorded for `Select`. One event per query,
  not per row. Until 3.3.0 an empty `Selects` returned the value with nothing written down.
- A path beneath a member whose type the framework declares is audited as that member is (3.3.0): reading
  `Salary.Value` records what reading `Salary` records, where it used to record nothing. A part of an
  application's struct is audited as its struct member is, beside its own `[DwAudit]` (3.4.0).
- A member the rows hand back where no path of the policy names it is recorded once the rows show it (3.3.0).
  The gate records a use by path, before the query runs, and a member only a subtype of the row's type declares,
  or one past the four segments the attribute walk reads, has no path it could ask about: handed back inside a
  row returned whole or a navigation kept whole, it was read with nothing written down. The outbound walk's
  second pass reports each one it meets and the terminal records it (section 22): one event per path per query,
  `Feature` `Select`, `Effect` `Mask` where the member is transformed as well and `Allow` otherwise.
  - Only a member its own `[DwAudit]` audits for Select, and only where the projection carries it: a member the
    projection left out is not a read.
  - A member the declared types hold within four segments is the gate's and is left to it, and so is a path the
    projection spells out, however long — neither is recorded twice.
  - Read only by a resolver that reads attributes. A model that declares neither an audit for Select nor a
    transform anywhere pays for no second pass.
- What is handed back is read strictly: a member kept whole records the audited paths inside it; a navigation
  nothing loads records nothing, since the caller receives null for it; a value the source does not carry records
  nothing. A dry run applies no projection, so everything the row carries is recorded, a denied member included.
- A refusal becomes an event of its own, with an `ErrorCode`, only when `DwPolicyOptions.AuditRefusals` is
  on, and then for every refused guarded query, audited field or not (3.1.0, section 22).
- It is elected: the top-ranked audit wins outright, and fragments tied with it are unioned. A rule can
  neither widen nor narrow a sealed `[DwAudit]`. A `"*"` rule may audit every field.

---

