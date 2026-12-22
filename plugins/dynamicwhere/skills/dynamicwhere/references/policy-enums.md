<!-- Generated from llms.txt section 15 by build/skill/generate.mjs. Do not edit. -->

## 15. Policy enums

Namespace `DynamicWhere.ex.Policies.Enums`, except `TransformKind`, which is in
`DynamicWhere.ex.Policies.DTOs`. Stored rules name enum members by name, never by number.

```
PolicyFeature     [Flags] None=0 Where=1 Select=2 Order=4 Group=8 Aggregate=16 Segment=32 Join=64 All=127
PolicyLevel       SealedAttribute=1 DynamicUser=2 DynamicRole=3 DynamicTenant=4 DynamicGlobal=5
                  OverridableAttribute=6
PolicyEffect      Allow=0 Mask=1 Deny=2
PolicyAction      Allowed=0 Denied=1 Dropped=2 Masked=3 Injected=4 Mutated=5 Defaulted=6 Generalized=7
DwTier            Convenience=0 Strict=1
DwSubjectKind     Global=0 Tenant=1 Role=2 User=3 Custom=4
MaskStrategy      Full=0 Partial=1 Email=2 Phone=3 Regex=4 Fixed=5 Hash=6 Null=7 Tokenize=8
GeneralizeMode    Round=0 Bucket=1 DatePart=2 Truncate=3
DatePart          Year=0 Quarter=1 Month=2 Day=3
TransformKind     Mutate=0 Generalize=1 Format=2 Mask=3 Truncate=4 Default=5
StoreFailureMode  LastKnownGood=0 FailClosed=1 StaticOnly=2
PolicyErrorCode   FieldDeniedForWhere=1 … SelectsRefused=23 (3.5.0) FieldDeniedForJoin=24 JoinTargetDenied=25 JoinsRefused=26
                  FromSourceDenied=27 (3.8.0); every member, numbered,
                  with when it is raised: section 30. Members are only appended, so a number never changes
```

```
Where / Select / Order     conditions (plus Having through a key or alias) / Selects / Orders
Group / Aggregate          GroupBy.Fields / AggregateBy.Field
Segment                    any use inside a Segment
PolicyFeature.None         fragment that only carries something: alias, operators, predicate,
                           requirement, facts
PolicyEffect.Mask          allowed and transformed on output; emitted on Select by transform attributes
PolicyAction.Allowed       untouched; also recorded when an alias renames an output column
PolicyAction.Denied        refused: thrown, or recorded in dry run
PolicyAction.Dropped       removed quietly: Convenience Order/Select, synthesized projection, group floor
PolicyAction.Injected      forced predicate added
Masked/Mutated/            one per transformed path; Defaulted > Mutated > Masked > Generalized;
  Defaulted/Generalized    a chain of only Format/Truncate records Masked
DwTier.Convenience         the default; refused Order and Select entries are dropped
DwTier.Strict              refused Order/Select throw; getQueryString and Segment filters on
                           select-denied fields are refused; results carry no trace unless
                           IncludeTraceInResult; an unknown path is refused as a denied field is,
                           and field and cap refusals name no field (3.1.0)
DwSubjectKind              rule level: User→DynamicUser, Role→DynamicRole, Tenant and Custom→DynamicTenant,
                           Global→DynamicGlobal (takes no key)
StoreFailureMode           LastKnownGood (default) serves the last snapshot up to MaxSnapshotAge;
                           FailClosed refuses guarded queries (StoreUnavailable); StaticOnly enforces
                           attributes alone
```

---

