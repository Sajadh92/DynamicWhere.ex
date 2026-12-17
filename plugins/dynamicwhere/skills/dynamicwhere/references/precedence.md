<!-- Generated from llms.txt section 16 by build/skill/generate.mjs. Do not edit. -->

## 16. Precedence

```
Level  PolicyLevel           Comes from
1      SealedAttribute       attribute with Overridable = false (the default)
2      DynamicUser           rule for DwSubjectKind.User
3      DynamicRole           rule for DwSubjectKind.Role
4      DynamicTenant         rule for DwSubjectKind.Tenant or DwSubjectKind.Custom
5      DynamicGlobal         rule for DwSubjectKind.Global
6      OverridableAttribute  attribute with Overridable = true
```

`DwPolicy.Configure` always adds `AttributePolicyProvider`. No rule can reach level 1.

Resolution for one field path and one feature (`Where`, `Select`, `Order`, `Group`, `Aggregate`,
`Segment`):

1. A fragment matches when its path equals the field path, compared case-insensitively after trimming
   each segment and dropping empty ones. A path of `"*"` also matches: it means every field of the entity,
   nested paths included. `"Contact.*"` is a literal path, not a wildcard.
2. Among matching fragments whose `Features` include the feature, the winner is decided by, in order:
   - the lowest level;
   - an exact path over `"*"`;
   - the higher `Priority` (rules only; attributes are 0);
   - the stronger `PolicyEffect`: `Deny` > `Mask` > `Allow`.

   A complete tie keeps the first fragment found, which has the same effect anyway.
3. Weaker levels are discarded, not merged. When nothing matches, the feature is allowed.
4. Afterwards, if the field has a transform stage and any stage lacks `AllowAggregate`, `Aggregate` is set
   to `Deny`, overriding whatever won.

```
Fragment from          Enters the feature contest as     Also carries
DwDeny family          Deny on Features                  -
transform attribute    Mask on Select                    one transform stage
every other attribute  PolicyFeature.None (no contest)   operators / predicate / alias / requirement / fact
```

```
Carrier                                        Combined how
AllowedOperators                               intersected across every match at every level (empty = none)
forced predicates                              all kept, ANDed
Alias, RequiredOperators                       elected by the ranking above
each TransformKind stage                       elected separately per stage kind
Label Description Group Order AllowedValues    elected separately per fact
CostWeight                                     elected; ties at the winning rank take the largest
AuditedFeatures                                elected; ties at the winning rank are unioned
```

- Sealed means no rule can win anything a sealed attribute decides:
  - its Deny;
  - the Mask on Select that a transform attribute adds, so no rule can deny Select on a field with a
    sealed transform;
  - its stage kind, alias, requirement, fact, weight and audit.

  A rule can still decide features the attribute does not touch, and can add stages of other kinds.
- An `Overridable` attribute loses to any rule, at any dynamic level, that decides the same feature or
  carries the same stage kind or fact.
- `Overridable` does nothing on `[DwOperators]`, which are intersected, or `[DwForceWhere]`, which are
  collected.
- A rule never removes a transform stage. It can only win that stage kind with a stage of its own, and a
  stored rule cannot carry `Mutate`. An Allow rule on Select leaves the mask running.
- Level is compared first. A user rule beats a role rule. A `"*"` rule at a stronger level beats an exact
  rule at a weaker one.
- Within one level, an exact-path Allow beats a `"*"` Deny, and a higher-Priority Allow beats a Deny.
  Conflicting role rules land on the stricter effect only when they tie on specificity and Priority.
- If a field is both denied and transformed at the same level, Deny wins: the field is dropped or refused,
  not masked.
- Every store and the admin endpoint call `SealedFields.Refuse` before saving a rule. It rejects a rule
  whose path and features overlap a sealed attribute, provided the store can resolve the entity type.
  Resolution enforces the ceiling regardless.

The resolver, fragment and provider types are listed in section 21.

---

