<!-- Generated from llms.txt section 25 by build/skill/generate.mjs. Do not edit. -->

## 25. Dynamic rules

Rules a store supplies at runtime, merged with attributes by precedence level. Types live in `DynamicWhere.ex.Policies.Storage` (rule, stores, serializers), `DynamicWhere.ex.Policies.Resolution` (`StorePolicyProvider`) and `DynamicWhere.ex.Policies.DTOs` (`ForcedPredicate`, `FieldFacts`, transform stages).

### PolicyRule — immutable; every check runs in the constructor

```
new PolicyRule(
  DwSubjectKind subjectKind,                          must be a defined member
  string? subjectKey,                                 required unless Global; trimmed; Global stores null
  string entityType,                                  Type.FullName; trimmed; must contain '.'
  string fieldPath,                                   a path or "*"; trimmed, segments trimmed, empty segments dropped
  PolicyFeature features,                             no bit outside All
  PolicyEffect effect,                                must be a defined member
  int priority = 0,                                   tiebreak within a level; higher wins
  bool enabled = true,                                false: kept in the store, never applied
  DateTimeOffset? validFrom = null,                   inclusive; null = already valid
  DateTimeOffset? validTo = null,                     exclusive; null = never ends
  string? purpose = null,                             trimmed; blank -> null
  TransformStage? transform = null,                   one stage of the field's chain
  IReadOnlyList<Operator>? allowedOperators = null,   copied; null = says nothing
  string? alias = null,
  ForcedPredicate? forced = null,
  IReadOnlyList<Operator>? requiredOperators = null,  copied; null = no requirement, empty = nothing satisfies it
  FieldFacts? facts = null,
  Guid? id = null,                                    null -> Guid.NewGuid()
  string? createdBy = null, DateTimeOffset? createdAt = null,
  string? updatedBy = null, DateTimeOffset? updatedAt = null)
```

Get-only properties: `Id SubjectKind SubjectKey Level EntityType FieldPath Features Effect Priority Enabled ValidFrom ValidTo Purpose Transform AllowedOperators Alias Forced RequiredOperators Facts CreatedBy CreatedAt UpdatedBy UpdatedAt IsBroad`

```
static string? NormalizeSubjectKey(string? key)   Trim().ToLowerInvariant(); blank -> null
bool AppliesAt(DateTimeOffset now)                (ValidFrom null or <= now) and (ValidTo null or now < ValidTo)
bool MatchesSubject(DwPolicyContext context)      Global, or context holds SubjectKind:SubjectKey (OrdinalIgnoreCase)
bool MatchesPurpose(DwPolicyContext context)      Purpose null, or equal to context.Purpose (OrdinalIgnoreCase)
PolicyFragment ToFragment()                       fragment at Level; source renders "Rule {Id} [{Describe()}]"
string Describe()                                 "Global" or "Kind:Key"
string ToString()                                 "{Describe()} {EntityType}.{FieldPath} {Features} => {Effect}"
bool IsBroad                                      SubjectKind != User
```

The constructor refuses:
- `ArgumentOutOfRangeException` when `subjectKind` or `effect` is not a defined member.
- `ArgumentException` for any of these:
  - `features` with an unknown bit.
  - `features` None when the rule carries nothing (no alias, operator list, forced predicate, transform or facts).
  - `features` None with any effect other than Allow.
  - A blank `entityType`, or one with no '.'.
  - A blank `fieldPath`, or one with no segment.
  - A non-Global rule with no `subjectKey`.
  - `validTo <= validFrom`.
- On `"*"` it also refuses an alias, `requiredOperators`, a `transform`, and `facts` with a label, description, group, order or allowedValues. A forced predicate, a cost weight and an audit are accepted on `"*"`.

Not checked by the constructor, by any store or by POST /rules. These are stored, then throw `ArgumentException` on the query path for every caller the rule applies to:
- An alias that is blank, contains '.', or is `"*"`.
- A rule with a real field path whose `forced` predicate names a different field.

The level comes from the subject kind and is never stored:
```
Global -> DynamicGlobal=5   Tenant -> DynamicTenant=4   Custom -> DynamicTenant=4
Role   -> DynamicRole=3     User   -> DynamicUser=2     no stored rule reaches SealedAttribute=1
```

How a rule applies, evaluated on every query:
- **Entity:** `EntityType` equals `Type.FullName`, case-insensitive.
- **Field:** an exact path, case-insensitive. `"*"` means every field of the type.
  - There is no partial wildcard: `"Orders.*"` matches nothing.
  - A rule on a navigation does not cover the fields beneath it.
- **Subject:** a Custom identity carries no dimension name, so every Custom subject with the same value matches.
- **Purpose:** a rule with a purpose never applies to a caller whose `Purpose` is null. Write a denial that must always hold without a purpose.
  Both sides are trimmed and compared ignoring case: the rule where it is built, the context where `Purpose` is set
  (3.4.0), so `" Export "` on a context matches a rule for `export`; it used to match nothing. The same name selects
  the purpose's page caps (section 12).
- **Validity window:** tested against UtcNow on each query, never at load.
- **Disabled rules** never reach a snapshot.
- **Transform stages** elect one winner per stage. A rule can add a stage on top of a sealed chain but cannot replace a sealed stage.

### Building rule parts in code

`ForcedPredicate` and `FieldFacts` are listed in section 21 and the transform stage classes in section 18.
`MutateStage` can be built in code, but the Redis and EF Core stores refuse to save it.

```csharp
var deny = new PolicyRule(DwSubjectKind.Role, "Support", typeof(Employee).FullName!, "Position",
    PolicyFeature.Select | PolicyFeature.Order, PolicyEffect.Deny, priority: 10,
    validTo: DateTimeOffset.UtcNow.AddDays(30));

// Carries a predicate and decides nothing: features None, effect Allow.
var scope = new PolicyRule(DwSubjectKind.Global, null, typeof(Employee).FullName!, "*",
    PolicyFeature.None, PolicyEffect.Allow,
    forced: ForcedPredicate.FromContext("TenantId", Operator.Equal, DataType.Number, "TenantId"));

// The caller's institution or none (3.1.0): injects (InstitutionId = x OR InstitutionId IS NULL).
var shared = new PolicyRule(DwSubjectKind.Global, null, typeof(Role).FullName!, "*",
    PolicyFeature.None, PolicyEffect.Allow,
    forced: ForcedPredicate.FromContext("InstitutionId", Operator.Equal, DataType.Number, "TenantId", allowNull: true));
```

### Rule document — `PolicyRuleDocument`

`PolicyRuleDocument` is the only JSON format for a whole rule. Redis stores the whole document; EF stores columns plus the `detail` object. POST /rules takes a different body, `RuleRequest`.

```
static string        PolicyRuleDocument.ToJson(PolicyRule rule)
static PolicyRule    PolicyRuleDocument.ToRule(string json)              goes through the PolicyRule constructor
static string?       PolicyRuleDocument.DetailToJson(PolicyRule rule)    null when the rule has no detail
static RuleDetail    PolicyRuleDocument.ReadDetail(string? json)         blank -> RuleDetail.None
static TEnum         PolicyRuleDocument.ToEnum<TEnum>(string? name, string what)
static PolicyFeature PolicyRuleDocument.ToFeatures(string? name)         e.g. "Where, Select"
new RuleDetail(TransformStage? transform, IReadOnlyList<Operator>? allowedOperators, string? alias,
               ForcedPredicate? forced, IReadOnlyList<Operator>? requiredOperators, FieldFacts? facts = null)   RuleDetail.None
static TransformStage PolicyPayload.ToStage(string json)      static string PolicyPayload.ToJson(TransformStage stage)
```

```jsonc
{
  "id": "0b4c2f1e-7d0a-4c1e-9a55-2f6f5d0e9b10",      // GUID; absent -> new id
  "subjectKind": "Role",                             // required
  "subjectKey": "Support",                           // absent for Global
  "entityType": "MyApp.Models.Employee",             // required
  "fieldPath": "Email",                              // required
  "features": "Select",                              // required; comma-separated flag names, "None" or "All"
  "effect": "Mask",                                  // required
  "priority": 10, "enabled": true,                   // defaults 0 and true
  "validFrom": "2026-09-01T00:00:00+00:00",          // ISO 8601; validTo the same; absent = null
  "purpose": "support",
  "createdBy": "ops", "createdAt": "2026-09-01T00:00:00+00:00", "updatedBy": "ops", "updatedAt": "...",
  "detail": {                                        // absent when the rule has none of these
    "transform": { "kind": "Mask", "allowAggregate": false, "minGroupSize": 0,
                   "strategy": "Email", "keepStart": 0, "keepEnd": 0, "maskChar": "*", "preserveLength": true },
    "allowedOperators": ["Equal", "In"],
    "requiredOperators": ["Equal"],
    "alias": "ContactEmail",
    "forced": { "fieldPath": "Email", "operator": "IsNotNull", "dataType": "Text" },
                                                     // a null check takes neither value nor contextValue; a comparison
                                                     // takes one of them, plus "allowNull": true to admit null (3.1.0)
    "facts": { "label": "Email", "description": "...", "group": "Contact", "order": 1,
               "allowedValues": ["a", "b"], "cost": 5, "audit": "Where, Select" }
  }
}
```

Transform payload keys, read by `PolicyPayload.ToStage`:
```
every stage  kind (required: Mask | Generalize | Format | Truncate | Default)   allowAggregate false   minGroupSize 0
Mask         strategy (required)  keepStart 0  keepEnd 0  maskChar "*" (exactly one char)  preserveLength true
             pattern  replacement  text  tokenScope
Generalize   mode (required)  step 0  part "Year"  decimals 0
Format       format (required)
Truncate     length (required)  ellipsis
Default      value; the key being present, even as null, means a value was supplied
```

Document rules:
- Property names must be exact camelCase. Unknown properties are ignored.
- Enums are names, matched case-insensitively. The following throw `ArgumentException`:
  - A JSON number.
  - A blank value, or a name that is not defined.
  - A string of digits, for the rule-level enums: `subjectKind`, `effect`, `features`, operators, `dataType` and `audit`.
- `"kind": "Mutate"` is refused both when reading and when writing.
- `forced` holds either `value` or `contextValue`, or neither for IsNull/IsNotNull. Both together throw `ArgumentException`.
  - A `contextValue` on IsNull/IsNotNull throws `ArgumentException` when the rule is read (3.1.0): the reader builds it
    through `ForcedPredicate.FromContext`, which refuses a null check (section 21). Such a rule never worked: the key was
    still required, and its value landed on a null check that validation refuses, so every guarded query on the type
    failed.
  - A `value` on IsNull/IsNotNull is still accepted and ignored.
- `forced.allowNull` (3.1.0): `true` injects `(field op value OR field IS NULL)`, as `[DwForceWhere(AllowNull = true)]` does.
  - It is written only when true, so a document for any other predicate is the one earlier releases wrote and read. Absent or JSON null reads as false.
  - Anything but a JSON boolean throws `ArgumentException` (the string `"true"` included).
  - `true` on a null check (`IsNull` / `IsNotNull`) throws `ArgumentException`, whether or not the object also carries a `value` or `contextValue` (3.1.0). A null check ignores a constant, and an `IsNotNull` rule widened this way would render `(field IS NOT NULL OR field IS NULL)`, a scope that scopes nothing. Without `allowNull`, a stray `value` on a null check is still ignored; a `contextValue` there is refused (above).
  - The document knows no member type, so `true` is not refused on a member that can never be null; there the rule injects the comparison alone (section 21).
- An absent operator list and an empty one stay distinct.
- A document or row that cannot be read is never skipped: it fails the load that reads it.
  - A broad rule fails the load: fatal at startup, and a refresh failure afterwards, where `StoreFailure` applies.
  - A `User` rule is read only when a context is prepared, so it fails `DwPolicy.PrepareAsync` for the callers it
    names, in every `StoreFailure` mode, and does not degrade the provider.

---

