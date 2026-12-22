<!-- Generated from llms.txt section 20 by build/skill/generate.mjs. Do not edit. -->

## 20. Model validation

```
DwPolicy.ValidateModel(params Type[] types)                             -> PolicyModelReport
DwPolicy.ValidateModel(DwPolicyOptions? options, params Type[] types)   -> PolicyModelReport
    throws InvalidOperationException listing every error, if there is any
PolicyModelValidator.Inspect(IEnumerable<Type> types)                   -> PolicyModelReport (never throws)
PolicyModelValidator.Inspect(IEnumerable<Type> types, DwPolicyOptions? options)
PolicyModelReport   Errors:IReadOnlyList<string>  Warnings:IReadOnlyList<string>  IsValid (no errors)
```

```csharp
DwPolicyOptions options = new() { HashSalt = secret, TokenVault = vault };
options.Entities.Expose<Employee>("Employee");

PolicyModelReport report = DwPolicy.ValidateModel(options, options.Entities.ToArray());   // throws when invalid
foreach (string warning in report.Warnings) logger.LogWarning("{Warning}", warning);

DwPolicy.Configure(options, providers);
```

- Validation never runs automatically.
- It reads only the public instance properties of the listed types, so pass DTO and navigated types too.
- It does not check runtime rules.
- Each message starts with `Type.Member: `, except the `DefaultOrder`, `DefaultOrderAsTiebreak`, `RefuseSelects`,
  `RefuseJoins` and `RefuseFrom` messages, which start with `Type: `, and the three about the posture's default
  source (3.8.0), which start with `DwPolicyOptions.DefaultFrom: `.
- The posture's `DefaultFrom` is checked once per call, whatever types are listed, and only when `options` is passed
  and sets one (3.8.0).

Errors:
- two members of one type with the same `[DwAlias]`, compared case-insensitively
- `[DwDescribe]` that sets nothing
- `[DwAllowedValues]` with no values
- a negative `[DwCost]`
- `[DwAudit]` with `None` or an undefined bit
- a `[DwForceWhere]` that resolving the type's policy would refuse, with that refusal's message (3.1.0; before,
  it surfaced only on the first guarded query):
  - neither or both of `Value` and `ContextValue`, or either one with `IsNull` / `IsNotNull`
  - a member type with no `DataType` (section 14)
  - `AllowNull = true` with `IsNull` / `IsNotNull`, or on a member that can never be null
- `[DwEntity(DefaultOrder = ...)]` (3.1.0):
  - an entry that is not a field optionally followed by `asc` or `desc`:
    `"{Type}: DefaultOrder entry '{entry}' is not a field optionally followed by asc or desc, so guarded queries skip it."`
  - a field whose name begins with one of the parser's own words (section 5), judged before the type is asked
    whether it has the member, because the type may well have it:
    `"{Type}: DefaultOrder names '{field}', which starts with a name the expression parser keeps for itself, so no query can use it. Rename the member."`
  - a field no query can order by, a path ending on a collection of entities:
    `"{Type}: DefaultOrder names '{field}', which no query can order by, so guarded queries skip it."`
  - a field the type's own attributes deny for ordering, unless every one of those denials is `Overridable` (then a
    warning, below). The attributes include those of the member's other declarations, an interface member it
    implements, a subtype's override and a public member a subtype hides with `new` (3.2.0):
    `"{Type}: DefaultOrder names '{field}', which its attributes deny for ordering, so every guarded query leaves it out."`
- a stage that cannot be built:
  - `Round` or `Bucket` with `Step <= 0`, or `Truncate` with `Decimals < 0`
  - a blank `[DwFormat]`
  - a negative `KeepStart` or `KeepEnd`
  - `Regex` without `Pattern`, or `Fixed` without `Text`
  - a blank `TokenScope`
  - a negative `[DwTruncate]` length
- `[DwDefault]` together with another transform attribute
- `[DwMutate]` naming a type that does not implement `IValueTransformer`
- when `options` is passed: `Hash` with an empty `HashSalt`, or `Tokenize` with a null `TokenVault`
- output type (skipped for chains with `[DwMutate]`):
  - a `[DwDefault("v")]` that cannot convert
  - `MaskStrategy.Null` on a non-nullable value type
  - `Format`, `Truncate`, `Bucket`, or any mask other than `Null`, on a member that is not `string`
    (after unwrapping `Nullable<T>`)
- `DwPolicyOptions.DefaultFrom` naming a source the gate refuses (3.8.0), so that every request relying on the
  default fails, under `Strict` with a refusal that names nothing:
  - the catalogue does not expose the name while `RequireCatalogForFrom` is set:
    `"DwPolicyOptions.DefaultFrom: '{name}' is not exposed in Entities while RequireCatalogForFrom is set, so every request that omits From is refused."`
  - the catalogue answers the name with a type declaring `[DwEntity(RefuseFrom = true)]`:
    `"DwPolicyOptions.DefaultFrom: '{name}' names {Type}, which declares RefuseFrom, so every request that omits From is refused."`
  - Only the catalogue says which type a name stands for, so a default it does not hold is not checked for the
    second. Neither reads the host's dictionary: a default naming a key no request's dictionary holds is not seen.

Warnings:
- the member has a transform other than `[DwDefault]`, and no DwDeny-family attribute on it covers `Order`.
  The message ends "Add [DwNoOrder] unless that is intended."
- `DefaultOrder` names a field the type does not have (3.1.0):
  `"{Type}: DefaultOrder names '{field}', which {Type} does not have, so guarded queries skip it."`
- `DefaultOrder` names a field denied for ordering only by overridable attributes on the member its path ends on,
  such as `[DwNoOrder(Overridable = true)]`, which a rule can lift for some callers (3.1.0):
  `"{Type}: DefaultOrder names '{field}', which its attributes deny for ordering unless a rule allows it, so guarded queries leave it out until one does."`
- `DefaultOrder` names a field the attributes allow ordering but deny for segments (3.1.0):
  `"{Type}: DefaultOrder names '{field}', which its attributes deny for segments, so guarded segments leave it out."`
- `[DwEntity(RefuseSelects = true)]`, declared or inherited, without `RequirePolicy` (3.5.0). Only a guarded query
  makes the refusal, so the type can still be queried unguarded, and that query honours `Selects`. A warning rather
  than an error, because a host that never queries the type unguarded loses nothing:
  `"{Type}: RefuseSelects is set without RequirePolicy, so a query that does not apply a policy still honours Selects."`
- `[DwEntity(RefuseJoins = true)]` without `RequirePolicy`, for the same reason (3.6.0):
  `"{Type}: RefuseJoins is set without RequirePolicy, so a query that does not apply a policy still joins it."`
- `[DwEntity(RefuseFrom = true)]` without `RequirePolicy`, for the same reason (3.8.0): an unguarded dictionary call
  still names the type's source as its root:
  `"{Type}: RefuseFrom is set without RequirePolicy, so a query that does not apply a policy can still select it via From."`
- `DwPolicyOptions.DefaultFrom` set while `RequireFrom` is set too (3.8.0). Nothing fails, but the default is never
  read, so one of the two is not what the host meant:
  `"DwPolicyOptions.DefaultFrom: '{name}' is never read, because RequireFrom refuses a request that omits From."`
- `[DwEntity(DefaultOrderAsTiebreak = true)]`, declared or inherited, on a type whose `DefaultOrder` names no usable
  field (3.5.0), so nothing is appended. Whether the default ends with a unique field is not checked: without the
  model a key configured in code is invisible to the scan. The posture's switch is never reported:
  `"{Type}: DefaultOrderAsTiebreak is set, but DefaultOrder names no field a query can order by, so nothing is appended to a caller's orders."`

Not checked; these throw at query time:
- a blank, dotted or `"*"` alias
- a blank describe value or a blank listed value
- an invalid regex
- `Round`, `Truncate` or `DatePart` on a value of the wrong kind

Attributes on fields are neither checked nor applied.

---

