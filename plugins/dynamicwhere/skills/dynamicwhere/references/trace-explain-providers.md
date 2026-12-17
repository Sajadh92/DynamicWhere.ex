<!-- Generated from llms.txt section 21 by build/skill/generate.mjs. Do not edit. -->

## 21. Trace, explain and custom providers

### PolicyTrace

```
PolicyTrace                                         sealed class, DynamicWhere.ex.Policies.DTOs
  PolicyTrace(DwTier tier, bool dryRun)
  Tier       : DwTier
  DryRun     : bool                               true when this query ran in dry run
  Decisions  : IReadOnlyList<PolicyDecision>      in the order taken; read-only view
  Add(PolicyDecision decision)                    null → ArgumentNullException

PolicyDecision                                      sealed class
  PolicyDecision(string fieldPath, PolicyFeature feature, PolicyAction action, string? reason)   blank path → ArgumentException
  FieldPath  : string          canonical path, never the alias typed; "*" = whole request; "__dwGroupSize" = group floor;
                               under Strict, a name that matches nothing as the caller sent it, trimmed and with
                               empty segments dropped (3.1.0)
  Feature    : PolicyFeature
  Action     : PolicyAction
  Reason     : string?

PolicyAction    Allowed=0  Denied=1  Dropped=2  Masked=3  Injected=4  Mutated=5  Defaulted=6  Generalized=7
PolicyFeature   None=0  Where=1  Select=2  Order=4  Group=8  Aggregate=16  Segment=32  Join=64  All=127   [Flags]
```

Where to read a trace:
- `FilterResult<T>.Policy` or `SummaryResult.Policy` (`SegmentResult<T>` inherits it). It is null on unguarded calls, and on guarded ones when `DwPolicyOptions.IncludeTraceInResult` withholds it: by default under `Strict` (3.1.0).
- `PolicyQueryable<T>.LastTrace`.
- `PolicySimulation<TClause>.Trace`.

A refused call throws, and `PolicyException` carries no trace. To see a refusal's decisions, run it in dry run or through `PolicySimulator`. A Strict refusal of a name that matches nothing shows only through `PolicySimulator`, because dry run fails that name in validation instead.

```
What is recorded
  Dropped      a field removed from a Convenience request (Select, Order); one per field
  Dropped      a DefaultOrder field left out for this caller (Order), both tiers, and in a Segment a field
               denied for Segment too; Reason starts "left out of the default order" (3.1.0)
  Dropped      a denied field a synthesized projection leaves out (Select), at the top or beneath a member;
               Reason names the policy's sources, such as "DwDeniedAttribute (sealed)" (3.2.0)
  Dropped      a member a synthesized projection leaves out whole (Select); Reason starts "left out whole" (3.2.0)
  Dropped      a member a type derived from T declares, which a synthesized projection building T leaves out
               (Select); Reason starts "left out: a type derived" (3.2.0)
  Dropped      a member a synthesized projection cannot keep that the unguarded call would have returned, an
               included navigation or an object of a row in memory (Select); Reason starts "left out:" (3.2.0)
  Dropped      a member a Convenience caller named that can hold a denied field no path names (Select); Reason
               "it holds a field denied for Select where no path can name it" (3.2.0)
  Denied       an audited member no path of the policy names that the audit buffer has no room for (Select),
               before the refusal that withholds the rows; Reason "MaxAuditEvents cap (<n>) reached with the
               buffer undrained" (3.3.0, section 22)
  Denied       a refusal: Strict denial, cap, cost, query string ("*"), required filter, segment inference,
               MaxAuditEvents; the throw follows unless dry run. Under Strict a name that matches nothing
               is Denied under that name, Reason "names nothing on <TypeName>" (3.1.0)
  Injected     a forced predicate added (Where); Reason "forced predicate (<Operator>)", or
               "forced predicate (<Operator>, or null)" when the term admits null (3.1.0)
  Masked | Mutated | Defaulted | Generalized
               once per transformed path per query (Select); Reason lists the stages ("Mask then Truncate");
               summary key and aggregate columns use Feature Aggregate
  Masked | Mutated | Defaulted | Generalized
               a member the run-time-type pass transformed because no path of the policy names it (Select),
               once per path per query; Reason is the stages followed by
               " (declared on the member; no path of the policy names it)" (3.3.0, section 18)
  Allowed      an aliased column renamed on output (dynamic and Summary rows); Reason "emitted as '<alias>'"
  Dropped      "__dwGroupSize", Aggregate: the floor was applied; in dry run, one record per group below it
```

- A chain records `Defaulted` if it has a `[DwDefault]` stage, else `Mutated`, else `Masked`, else `Generalized`. A Format/Truncate-only chain records `Masked`.
- A Convenience drop leaves no marker in `Data`. The trace is the only way to tell a dropped field from a null value.

### PolicyResolver and explanations

```
PolicyResolver                                      sealed class, DynamicWhere.ex.Policies.Resolution
  PolicyResolver(IEnumerable<IDwPolicyProvider> providers)   null → ArgumentNullException; null element → ArgumentException
  Resolve(Type entityType, string fieldPath, DwPolicyContext context)    -> FieldPolicy
  Explain(Type entityType, string fieldPath, DwPolicyContext context)    -> PolicyExplanation
  ResolveType(Type entityType, DwPolicyContext context)                  -> TypePolicy
```

```csharp
PolicyExplanation why = DwPolicy.Resolver.Explain(typeof(Employee), "Salary", caller);
```

- `PolicyResolver.Explain` is the only explain API in the core package.
- `new PolicyResolver(...)` does not add `AttributePolicyProvider`; only `DwPolicy.Configure` does. Include it yourself, or attributes are ignored.
- `fieldPath` must be the canonical property path. It is trimmed, empty segments are dropped, and matching is case-insensitive.
  - A `Value` after a nullable struct of the application's is dropped (3.4.0), so `Iban.Value.Number` resolves and
    explains as `Iban.Number`, and the `FieldPath` of the `FieldPolicy` and of the `PolicyExplanation` is that
    spelling. A framework nullable, `Salary.Value`, is left as written.
  - An alias is not translated, and the path is not checked for existence.
  - Either mistake explains as Allow for every feature, because only wildcard fragments match.
- Errors:
  - null type or context → `ArgumentNullException`;
  - blank path → `ArgumentException`;
  - a provider returning null or a null fragment → `InvalidOperationException` naming the provider.
- Resolution uses the context: with a store configured, an unprepared context throws `PolicyContextNotPrepared`.
- Explaining records no audit events.
- A path beneath a framework-typed member (3.3.0) or a part of an application's struct (3.4.0) is explained from the
  same fragments `Resolve` decides it from, so `DecidedBy` names the member above it where that member decided:
  `DwDeniedAttribute` on `Iban` for `Iban.Number`.

```
PolicyExplanation                                   sealed class, DynamicWhere.ex.Policies.DTOs
  EntityType  : string                              Type.FullName
  FieldPath   : string                              canonical
  Policy      : FieldPolicy                         the decision Resolve returns
  Features    : IReadOnlyList<FeatureExplanation>   Where, Select, Order, Group, Aggregate, Segment, Join, in that order

FeatureExplanation                                  sealed class
  Feature                 : PolicyFeature
  Effect                  : PolicyEffect                  Allow when nothing spoke
  DecidedBy               : PolicySource?                 null when nothing spoke
  Level                   : PolicyLevel?                  null when nothing spoke
  TiedWith                : IReadOnlyList<PolicySource>   equal to the winner on level, specificity, priority and effect
  Overrode                : IReadOnlyList<PolicySource>   outranked and discarded, not merged
  IsAttributionAmbiguous  : bool                          TiedWith.Count > 0; DecidedBy is one of several equals

PolicySource                                        sealed class
  Origin    : string     attribute type name, or "Rule <ruleId>"
  RuleId    : string?    null for an attribute
  Subject   : string?    null for an attribute
  IsSealed  : bool
  static FromAttribute(string attributeName, bool isSealed)   -> PolicySource   blank name → ArgumentException
  static FromRule(string ruleId, string subject)              -> PolicySource   blank argument → ArgumentException
  ToString()   "<Origin>", "<Origin> (sealed)", or "<Origin> [<Subject>]" for a rule

PolicyEffect   Allow=0  Mask=1  Deny=2
PolicyLevel    SealedAttribute=1  DynamicUser=2  DynamicRole=3  DynamicTenant=4  DynamicGlobal=5  OverridableAttribute=6
```

- `Effect` includes the resolver's own override. A transformed field without `AllowAggregate` reports `Aggregate` as `Deny`, even when `DecidedBy` is null or an Allow fragment.
- Fragments that decide no feature (an alias or facts only) appear in neither `TiedWith` nor `Overrode`.

```
FieldPolicy                                         sealed class
  FieldPath : string    Sources : IReadOnlyList<PolicySource>    IsSealed : bool
  EffectFor(PolicyFeature feature) -> PolicyEffect    Allow when no fragment spoke
  Allows(PolicyFeature feature)    -> bool            anything but Deny
  IsMasked(PolicyFeature feature)  -> bool            effect is Mask
  AllowedOperators : IReadOnlyList<Operator>?         null = unrestricted, empty = none allowed
  AllowsOperator(Operator op) -> bool
  Alias : string?    ForcedPredicates : IReadOnlyList<ForcedPredicate>
  RequiredOperators : IReadOnlyList<Operator>?    IsRequiredInWhere : bool    SatisfiesRequirement(Operator op) -> bool
  Transform : ValueTransform?    IsTransformed : bool
  Facts : FieldFacts?    Label, Description, Group : string?    Order : int?    AllowedValues : IReadOnlyList<string>?
  CostWeight : int?    AuditedFeatures : PolicyFeature?    IsAudited() -> bool    IsAudited(PolicyFeature feature) -> bool

TypePolicy                                          sealed class
  Aliases     : IReadOnlyDictionary<string, IReadOnlyList<string>>    public name → canonical paths
  Forced      : IReadOnlyList<ForcedPredicate>
  Required    : IReadOnlyDictionary<string, IReadOnlyList<Operator>>
  Transforms  : IReadOnlyDictionary<string, ValueTransform>
  IsEmpty     : bool
```

### Custom policy providers

```
IDwPolicyProvider                                   interface, DynamicWhere.ex.Policies.Resolution
  IReadOnlyList<PolicyFragment> GetFragments(Type entityType, DwPolicyContext context);

AttributePolicyProvider : IDwPolicyProvider         sealed class; public parameterless constructor; const int MaxDepth = 4
```

Pass providers in:

```
DwPolicy.Configure(options, providerA, providerB)
builder.Services.AddDwPolicies(section, configure, providerA, providerB)
new PolicyResolver(new IDwPolicyProvider[] { new AttributePolicyProvider(), providerA })
    // for the explicit ApplyPolicy, PolicySimulator and PolicySchemaBuilder
```

- `GetFragments` runs synchronously on the query path, per field per query. Do no I/O; serve from memory.
- Return every fragment for the type; the resolver does the path matching.
  - Return an empty list, never null and never a null element (either → `InvalidOperationException`).
- The resolver trusts the `Level` a fragment claims, `SealedAttribute` included.
- `DwPolicy.PrepareAsync` prepares only `StorePolicyProvider` instances. A custom provider gets no per-request async hook.

```
PolicyFragment                                      sealed class, DynamicWhere.ex.Policies.DTOs
  PolicyFragment(string fieldPath, PolicyFeature features, PolicyEffect effect, PolicyLevel level,
                 PolicySource source, int priority = 0, object? payload = null,
                 IReadOnlyList<Operator>? allowedOperators = null, string? alias = null,
                 ForcedPredicate? forced = null, IReadOnlyList<Operator>? requiredOperators = null,
                 TransformStage? transform = null, FieldFacts? facts = null)
  const string Wildcard = "*"
  FieldPath  Features  Effect  Level  Source  Priority  Payload  AllowedOperators  Alias  Forced
  RequiredOperators  Transform  Facts                        get-only; FieldPath normalized, Alias trimmed
  IsWildcard : bool
  Matches(string fieldPath)     -> bool    wildcard, or equal ignoring case
  Covers(PolicyFeature feature) -> bool    every bit of feature is in Features
  static NormalizePath(string fieldPath) -> string

ForcedPredicate                                     sealed class
  static FromConstant(string fieldPath, Operator op, DataType dataType, string value)        -> ForcedPredicate
  static FromConstant(string fieldPath, Operator op, DataType dataType, string value,
                      bool allowNull)                                                        -> ForcedPredicate   3.1.0
  static FromContext(string fieldPath, Operator op, DataType dataType, string contextValue)  -> ForcedPredicate
  static FromContext(string fieldPath, Operator op, DataType dataType, string contextValue,
                     bool allowNull)                                                         -> ForcedPredicate   3.1.0
  static FromNullCheck(string fieldPath, Operator op, DataType dataType)                     -> ForcedPredicate   op: IsNull | IsNotNull
  FieldPath  Operator  DataType  Value  ContextValue  ReadsContext  IsNullCheck  AllowNull (3.1.0)

FieldFacts                                          sealed class
  FieldFacts(string? label = null, string? description = null, string? group = null, int? order = null,
             IReadOnlyList<string>? allowedValues = null, int? costWeight = null, PolicyFeature? auditedFeatures = null)
  static ForCost(int weight)    static ForAudit(PolicyFeature features)    static ForLabel(string label)
  Label  Description  Group  Order  AllowedValues  CostWeight  AuditedFeatures  Describes
```

- `PolicyFragment` → `ArgumentException` for:
  - a blank path;
  - an alias that is blank, dotted or `"*"`;
  - on the wildcard: an alias, descriptive facts (label, description, group, order, allowed values), `requiredOperators` or a `transform`;
  - a field fragment whose `forced` names another field.
- A null `source` → `ArgumentNullException`.
- `FieldFacts` → `ArgumentException` when nothing is supplied, for blank text, for empty or blank `allowedValues`,
  or for `auditedFeatures` None or an unknown bit; `ArgumentOutOfRangeException` for `costWeight < 0` (0 is allowed).
- `ForcedPredicate` factories → `ArgumentException` for a blank `fieldPath`, `value` or `contextValue`;
  `FromNullCheck` takes only `IsNull` / `IsNotNull`.
- `FromConstant` and `FromContext` with `allowNull: true` and `IsNull` or `IsNotNull` → `ArgumentException`
  ("AllowNull widens a comparison, and a null check compares against nothing.") (3.1.0). A null check ignores
  a constant, and a widened `IsNotNull` would render `(field IS NOT NULL OR field IS NULL)`: a scope that scopes nothing.
  Without `allowNull`, `FromConstant` accepts a null check and ignores its value, as before.
- `FromContext` with `IsNull` or `IsNotNull` → `ArgumentException`, whatever `allowNull` says (3.1.0). Without
  `allowNull` the message is "'IsNull' compares against nothing, so it reads no context value; build it with
  FromNullCheck."; with it, the refusal above answers first. A null check has nowhere to put a context value, so
  the key is refused where the predicate is built.
  - Fixed in 3.1.0. The factory used to accept it, and the key was still required: a caller without it was refused
    with `MissingContextValue`, and a caller with it had the value added to a null check that validation refuses
    (`ConditionWithOperator[IsNull-IsNotNull]MustHasNoValues`). Every guarded query on the type failed.
- `AllowNull` (3.1.0): true injects `(field op value OR field IS NULL)` in a group of its own (section 14). The
  four-argument `FromConstant` and `FromContext` mean `allowNull: false`, and `FromNullCheck` never sets it.
  The factories know no member type, so nothing refuses `allowNull` on a member that can never be null. On a
  non-nullable value-type member of the queried type such a predicate injects the comparison alone, which is
  the same predicate, and its trace reason has no ", or null"; a path through a navigation is always widened,
  because the navigation can be absent.
- Transform stages derive from `TransformStage` and each has a public constructor: `MutateStage`, `GeneralizeStage`,
  `FormatStage`, `MaskStage`, `TruncateStage`, `DefaultStage` (signatures in section 18).

---

